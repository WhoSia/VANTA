"""Research transport screen: tagged clock and audio framehash share stdout.
Do not assume writes by separate FFmpeg output contexts are atomic.
"""
import argparse
import importlib.util
import json
from pathlib import Path
import statistics
import subprocess
import tempfile
import time

spec = importlib.util.spec_from_file_location(
    'factorial', Path(__file__).with_name('selective-demux-factorial.py'))
factorial = importlib.util.module_from_spec(spec)
spec.loader.exec_module(factorial)

def check(path, root, threads, mixed, ref, parser_spool=False):
    audio = root / 'audio.framehash'
    common = ['ffmpeg','-v','error','-xerror','-nostdin','-n','-copyts',
              '-threads',str(threads),'-i',str(path),'-map','0:V:0','-map','0:a?',
              '-fps_mode','passthrough','-stats_enc_pre:v','pipe:1',
              '-stats_enc_pre_fmt:v','V {n} {ptsi} {tbi}' if mixed else '{n} {ptsi} {tbi}',
              '-f','null','-','-map','0:a','-c:a','copy','-avoid_negative_ts','disabled',
              '-f','framehash','-hash','sha256','pipe:1' if mixed else str(audio)]
    start = time.perf_counter()
    try:
        text = factorial.run(common)
        if mixed:
            lines = text.splitlines()
            video = '\n'.join(x[2:] for x in lines if x.startswith('V '))
            audio_text = '\n'.join(x for x in lines if not x.startswith('V '))
            if parser_spool:
                audio.write_text(audio_text)
                obs = factorial.observations(video, audio)
            else:
                obs = factorial.observations_text(video, audio_text)
        else:
            obs = factorial.observations(text, audio)
        elapsed = time.perf_counter()-start
        factorial.compare(ref, obs)
        return {'pass':True,'seconds':elapsed,'stdout_chars':len(text)}
    except (AssertionError, ValueError, KeyError, RuntimeError, subprocess.SubprocessError) as exc:
        return {'pass':False,'error':type(exc).__name__+': '+str(exc)[:300]}
    finally:
        audio.unlink(missing_ok=True)

def main():
    p=argparse.ArgumentParser()
    p.add_argument('output',type=Path)
    p.add_argument('--parser-spool', action='store_true')
    a=p.parse_args()
    result={'ffmpeg':factorial.run(['ffmpeg','-version']).splitlines()[0], 'parser_spool':a.parser_spool,'fixtures':[]}
    with tempfile.TemporaryDirectory(prefix='vanta-mixed-') as temp:
        root=Path(temp)
        for name,rate,filter_,duration in [('cfr120',120,'null',12),
                                          ('vfr',60,"select=not(mod(n\\,3))+not(mod(n\\,7))",18)]:
            path=root/(name+'.mp4')
            factorial.run(['ffmpeg','-v','error','-xerror','-nostdin','-f','lavfi',
                           '-i',f'testsrc2=size=640x360:rate={rate}:duration={duration}',
                           '-f','lavfi','-i',f'sine=frequency=440:duration={duration}',
                           '-f','lavfi','-i',f'sine=frequency=660:duration={duration}',
                           '-map','0:v','-map','1:a','-map','2:a','-vf',filter_,
                           '-fps_mode','vfr','-c:v','libx264','-threads:v','4',
                           '-preset','ultrafast','-g','120','-c:a','aac',str(path)])
            ref=factorial.reference(path)
            digest=factorial.sha(path)
            f={'name':name,'sha256':digest,'bytes':path.stat().st_size,
               'video_frames':len(ref[0]),'audio_packets':[len(x) for x in ref[1]],'runs':[]}
            for threads in (1,4):
                for rep in range(4):
                    for mixed in ([False,True] if rep%2==0 else [True,False]):
                        r=check(path,root,threads,mixed,ref,a.parser_spool)
                        assert factorial.sha(path)==digest
                        f['runs'].append({'threads':threads,'rep':rep,'mixed':mixed,**r})
            print(name, 'passes',sum(r['pass'] for r in f['runs']), '/',len(f['runs']),flush=True)
            result['fixtures'].append(f)
            a.output.write_text(json.dumps(result,indent=2)+'\n')
    for f in result['fixtures']:
        for t in (1,4):
            rows=[r for r in f['runs'] if r['threads']==t]
            if all(r['pass'] for r in rows):
                pair=[(next(r for r in rows if r['rep']==i and not r['mixed']),
                       next(r for r in rows if r['rep']==i and r['mixed'])) for i in range(4)]
                print(f['name'],t,'median reduction',
                      round(100*statistics.median(1-b['seconds']/a['seconds'] for a,b in pair),2))
if __name__=='__main__':
    main()
