"""Synthetic matched decoder/fusion screen. No production or GPU claim."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import resource
import statistics
import subprocess
import tempfile
import time
from fractions import Fraction

def run(argv):
    p = subprocess.run(argv, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                       text=True, timeout=120, check=True)
    if p.stderr.strip():
        raise RuntimeError(p.stderr)
    return p.stdout

def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()

def probe(path, section, args):
    return json.loads(run(['ffprobe', '-v', 'error', *args,
                           '-of', 'json', str(path)]))[section]

def reference(path):
    frames = probe(path, 'frames', ['-select_streams', 'v:0', '-show_frames',
                   '-show_entries', 'frame=best_effort_timestamp_time'])
    packets = probe(path, 'packets', ['-select_streams', 'a', '-show_packets',
                    '-show_data_hash', 'sha256', '-show_entries',
                    'packet=stream_index,pts_time,data_hash'])
    tracks = {}
    for p in packets:
        tracks.setdefault(p['stream_index'], []).append(
            (float(p['pts_time']), p['data_hash'].split(':')[1].lower()))
    return [float(f['best_effort_timestamp_time']) for f in frames], [
        tracks[k] for k in sorted(tracks)]

def observations(text, audio):
    return observations_text(text, audio.read_text())

def observations_text(text, audio_text):
    frames = []
    for line in text.splitlines():
        n, pts, tb = line.split()
        assert int(n) == len(frames)
        frames.append(float(int(pts) * Fraction(tb)))
    bases, tracks = {}, {}
    algorithm = False
    for line in audio_text.splitlines():
        if line.startswith('#hash:'):
            assert line == '#hash: SHA256'
            algorithm = True
        elif line.startswith('#tb '):
            track, base = line[4:].split(':')
            bases[int(track)] = Fraction(base.strip())
        elif line and not line.startswith('#'):
            idx, _, pts, _, _, digest, *_ = [x.strip() for x in line.split(',')]
            idx = int(idx)
            assert len(digest) == 64
            tracks.setdefault(idx, []).append(
                (float(int(pts) * bases[idx]), digest.lower()))
    assert algorithm
    return frames, [tracks[k] for k in sorted(tracks)]

def compare(ref, actual):
    a, b = ref
    x, y = actual
    assert len(a) == len(x) and a and len(b) == len(y) == 2
    assert all(abs(p-q) <= 0.00000051 for p,q in zip(a,x))
    for u,v in zip(b,y):
        assert len(u) == len(v) and u
        assert all(abs(p-q) <= 0.00000051 and h == k
                   for (p,h),(q,k) in zip(u,v))

def measure(path, threads, fused, scratch, full_decode):
    common = ['ffmpeg','-v','error','-xerror','-nostdin','-n','-copyts',
              '-threads',str(threads),'-i',str(path)]
    video = ['-map','0:V:0', *(['-map','0:a?'] if full_decode else ['-an']),
             '-fps_mode','passthrough','-stats_enc_pre:v','pipe:1',
             '-stats_enc_pre_fmt:v','{n} {ptsi} {tbi}','-f','null','-']
    dest = scratch / 'audio.framehash'
    audio = ['-map','0:a','-c:a','copy','-avoid_negative_ts','disabled',
             '-f','framehash','-hash','sha256',str(dest)]
    before = resource.getrusage(resource.RUSAGE_CHILDREN)
    start = time.perf_counter()
    try:
        if fused:
            text = run(common + video + audio)
        else:
            text = run(common + video)
            run(common + audio)
        obs = observations(text, dest)
        elapsed = time.perf_counter() - start
        after = resource.getrusage(resource.RUSAGE_CHILDREN)
        cpu = after.ru_utime + after.ru_stime - before.ru_utime - before.ru_stime
        return obs, {'wall_s':elapsed, 'child_cpu_s':cpu}
    finally:
        dest.unlink(missing_ok=True)

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('output', type=Path)
    parser.add_argument('--repeats', type=int, default=4)
    args = parser.parse_args()
    assert 1 <= args.repeats <= 20
    result = {'ffmpeg':run(['ffmpeg','-version']).splitlines()[0],
              'logical_cpus':os.cpu_count(), 'repeats':args.repeats, 'fixtures':[]}
    with tempfile.TemporaryDirectory(prefix='vanta-factorial-') as temp:
        root = Path(temp)
        for name, resolution, filters, duration in [
            ('ordinary','960x540','null',6),
            ('noisy','1920x1080','noise=alls=35:allf=t+u',4)]:
            path = root / (name+'.mp4')
            run(['ffmpeg','-v','error','-xerror','-nostdin','-f','lavfi',
                 '-i',f'testsrc2=size={resolution}:rate=30:duration={duration}',
                 '-f','lavfi','-i',f'sine=frequency=440:duration={duration}',
                 '-f','lavfi','-i',f'sine=frequency=660:duration={duration}',
                 '-map','0:v','-map','1:a','-map','2:a','-vf',filters,
                 '-c:v','libx264','-threads:v','4','-preset','ultrafast',
                 '-crf','15','-c:a','aac','-video_track_timescale','90000',str(path)])
            digest = sha(path)
            ref = reference(path)
            fixture = {'name':name,'bytes':path.stat().st_size,'sha256':digest,
                       'frames':len(ref[0]),'audio_packets':[len(x) for x in ref[1]],'runs':[]}
            for full in (False, True):
                cases = [(1,False),(1,True),(4,False),(4,True)]
                for rep in range(args.repeats):
                    # Rotate a fixed order; every treatment occupies each position over four blocks.
                    for threads,fused in cases[rep%4:]+cases[:rep%4]:
                        obs, metrics = measure(path,threads,fused,root,full)
                        compare(ref,obs)
                        assert sha(path) == digest
                        fixture['runs'].append({'full_av_decode':full,'rep':rep,
                                                'threads':threads,'fused':fused,**metrics})
            result['fixtures'].append(fixture)
            print(name, fixture['bytes'], 'all observations matched', flush=True)
    args.output.write_text(json.dumps(result,indent=2)+'\n')
    for fixture in result['fixtures']:
        for full in (False,True):
            for threads in (1,4):
                rows = [r for r in fixture['runs'] if r['full_av_decode']==full and r['threads']==threads]
                a = [r['wall_s'] for r in rows if not r['fused']]
                b = [r['wall_s'] for r in rows if r['fused']]
                print(fixture['name'],full,threads,round(statistics.median(a),3),
                      round(statistics.median(b),3),
                      round(100*statistics.median(1-y/x for x,y in zip(a,b)),2))
if __name__ == '__main__':
    main()
