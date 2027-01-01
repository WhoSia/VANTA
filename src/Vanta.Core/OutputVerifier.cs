using System.Diagnostics;
using System.Runtime.ExceptionServices;
namespace Vanta.Core;

// Verify a staged output without publishing it. The caller owns the source
// lease, scratch reservation, admission, cancellation and commit point.
internal sealed record VerificationMeasurements(TimeSpan OutputProbe,TimeSpan Timeline,TimeSpan AudioHash,TimeSpan Decode,TimeSpan? Overlap,int? AudioPending);

internal static class OutputVerifier
{
    internal static async Task<VerificationMeasurements> VerifyAsync(string ffmpeg,string ffprobe,string input,string temp,Plan plan,MediaDetails details,VerificationPolicy policy,bool tenBitSdr,bool extendedAudioResearch,SourceClockSnapshot? sourceClockSnapshot,Action<VerificationPhase> VerifyPhase,Func<TimeSpan> Lap,CancellationToken ct,Action<VerificationPhase,long>? reportFrames=null)
    {
        var source=details.Info;
        VerifyPhase(VerificationPhase.Metadata);
        var actualDetails=await Probe.InspectResearchAsync(ffprobe,temp,ct,tenBitSdr,extendedAudioResearch);
        if(!actualDetails.Supported) throw new InvalidDataException(actualDetails.Reason);
        var actual=actualDetails.Info;
        if(actual.Height!=plan.Height || actual.Codec!=(plan.Codec=="libx265"?"hevc":"h264")) throw new InvalidDataException("Output codec or height mismatch");
        if(details.Visual is null||actualDetails.Visual is null)throw new InvalidDataException("Visual metadata unavailable");
        details.Visual.ValidateOutput(actualDetails.Visual);
        if(actualDetails.PixelFormat!=details.PixelFormat)throw new InvalidDataException("Pixel format or bit depth changed");
        AudioMetadata.ValidateOutput(details.Audio,actualDetails.Audio);
        Timeline.Validate(details.Timing,actualDetails.Timing,source.Fps);
        if(actual.AudioTracks!=source.AudioTracks || Math.Abs(actual.Seconds-source.Seconds)>0.25) throw new InvalidDataException("Output stream count or duration mismatch");
        var outputProbe=Lap();
        if(policy.Tier==VerificationTier.Fast)
        {
            VerifyPhase(VerificationPhase.Timeline);
            var fast=await FastVerification.VerifyAsync(ffmpeg,ffprobe,input,temp,source.AudioTracks,policy.ExtendedAudio,actual.Seconds,ct);
            return new(outputProbe,fast.Timeline,fast.AudioHash,fast.Decode,null,null);
        }
        TimeSpan timeline,decode,audioHash=TimeSpan.Zero;
        TimeSpan? overlap=null;
        int? audioPending=null;
        // Compared frames are observations, not an overall completion percentage.
        var frameClock = Stopwatch.StartNew();
        long lastReported = 0;
        TimeSpan lastFrameReport = TimeSpan.Zero;
        Action<long>? frameProgress = reportFrames is null ? null : count =>
        {
            if (count != 1 && count % 32 != 0) return;
            TimeSpan now = frameClock.Elapsed;
            if (count <= lastReported || (lastReported != 0 && now - lastFrameReport < TimeSpan.FromMilliseconds(750))) return;
            lastReported = count;
            lastFrameReport = now;
            reportFrames(policy.SingleDecode || policy.ParallelDecode ? VerificationPhase.Combined : VerificationPhase.Timeline, count);
        };
        Task CheckTimeline(CancellationToken token)=>PacketTimeline.ValidateAsync(ffprobe,input,temp,source.AudioTracks,token,compareAudioPayloads:policy.FusedAudio||policy.ExtendedAudio,videoFramesCompared:frameProgress);
        Task CheckDecode(CancellationToken token)=>Checked(ffmpeg,["-v","error","-xerror","-nostdin","-i",temp,"-map","0:V:0","-map","0:a?","-f","null","-"],token);
        if(policy.SingleDecode)
        {
            VerifyPhase(VerificationPhase.Combined);
            if(policy.Interleaved)
                audioPending=policy.InterleavedFallback
                    ?await PacketTimeline.ValidateSingleDecodeInterleavedWithFallbackAsync(ffmpeg,ffprobe,input,temp,details.AudioStreamIndices,actualDetails.AudioStreamIndices,ct,sourceClockSnapshot,frameProgress)
                    :await PacketTimeline.ValidateSingleDecodeInterleavedAsync(ffmpeg,ffprobe,input,temp,details.AudioStreamIndices,actualDetails.AudioStreamIndices,ct,sourceClockSnapshot,frameProgress);
            else await PacketTimeline.ValidateSingleDecodeAsync(ffmpeg,ffprobe,input,temp,source.AudioTracks,ct,sourceClockSnapshot,compareAudioPayloads:policy.ExtendedAudio,videoFramesCompared:frameProgress);
            timeline=Lap();decode=TimeSpan.Zero;
            if(source.AudioTracks>0&&!policy.Interleaved){VerifyPhase(VerificationPhase.AudioIdentity);await ValidateAudioAsync(ffmpeg,input,temp,ct);audioHash=Lap();}
        }
        else if(policy.ParallelDecode)
        {
            VerifyPhase(VerificationPhase.Combined);
            // Join both before leaving this scope, even when either fails, and keep
            // the real cause instead of its sibling's downstream cancellation.
            var durations=await JoinTimedAsync(CheckTimeline,CheckDecode,ct);
            timeline=durations[0];decode=durations[1];overlap=Lap();
            if(source.AudioTracks>0){VerifyPhase(VerificationPhase.AudioIdentity);await ValidateAudioAsync(ffmpeg,input,temp,ct);audioHash=Lap();}
        }
        else
        {
            VerifyPhase(VerificationPhase.Timeline);
            await CheckTimeline(ct);timeline=Lap();
            if(source.AudioTracks>0&&!policy.FusedAudio)
            {
                VerifyPhase(VerificationPhase.AudioIdentity);
                // Same result as serial hashing; the two copy-hash reads are independent.
                await ValidateAudioAsync(ffmpeg,input,temp,ct,parallel:true);
                audioHash=Lap();
            }
            VerifyPhase(VerificationPhase.FullDecode);
            await CheckDecode(ct);decode=Lap();
        }
        // New codecs require exact decoded PCM too: packet bytes do not
        // capture edit-list, priming and discard effects.
        if(policy.ExtendedAudio)
        {
            VerifyPhase(VerificationPhase.DecodedAudio);
            await DecodedAudioIdentity.ValidateAsync(ffmpeg,input,temp,source.AudioTracks,ct);
            audioHash+=Lap();
        }
        return new(outputProbe,timeline,audioHash,decode,overlap,audioPending);
    }
    // Runs two dependent checks under one linked token and returns their
    // durations. When one fails the sibling only sees cancellation, so the first
    // non-cancellation failure is rethrown as the root cause: a decode error must
    // not be reported as a bare cancel.
    internal static async Task<TimeSpan[]> JoinTimedAsync(Func<CancellationToken,Task> first,Func<CancellationToken,Task> second,CancellationToken ct)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(ct);
        Exception? root=null;
        async Task<TimeSpan> Timed(Func<CancellationToken,Task> work)
        {
            var timer=Stopwatch.StartNew();
            try{await work(linked.Token);return timer.Elapsed;}
            catch(Exception ex)
            {
                if(ex is not OperationCanceledException)root??=ex;
                linked.Cancel();
                throw;
            }
        }
        var a=Timed(first);
        var b=Timed(second);
        try{return await Task.WhenAll(a,b);}
        catch(Exception)
        {
            // A user cancellation keeps its own cancellation contract.
            if(!ct.IsCancellationRequested&&root is Exception cause)ExceptionDispatchInfo.Capture(cause).Throw();
            throw;
        }
    }

    // Same contract for a bounded worker fan-out.
    internal static async Task JoinAllAsync(IReadOnlyCollection<Func<CancellationToken,Task>> work,CancellationToken ct)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(ct);
        Exception? root=null;
        async Task Run(Func<CancellationToken,Task> item)
        {
            try{await item(linked.Token);}
            catch(Exception ex)
            {
                if(ex is not OperationCanceledException)root??=ex;
                linked.Cancel();
                throw;
            }
        }
        try{await Task.WhenAll(work.Select(Run));}
        catch(Exception)
        {
            if(!ct.IsCancellationRequested&&root is Exception cause)ExceptionDispatchInfo.Capture(cause).Throw();
            throw;
        }
    }
    internal static async Task ValidateAudioAsync(string exe,string source,string output,CancellationToken ct,bool parallel=false)
    {
        async Task<string> Hash(string path)
        {
            var r=await ProcessRunner.RunAsync(exe,["-v","error","-nostdin","-i",path,"-map","0:a","-c:a","copy","-f","streamhash","-hash","sha256","-"],ct);
            if(r.ExitCode!=0 || !string.IsNullOrWhiteSpace(r.Error) || string.IsNullOrWhiteSpace(r.Output)) throw new InvalidDataException("Audio payload hash unavailable");
            return r.Output.Trim();
        }
        string a,b;
        if(parallel)
        {
            var hashes=await Task.WhenAll(Hash(source),Hash(output));
            a=hashes[0];b=hashes[1];
        }
        else{a=await Hash(source);b=await Hash(output);}
        if(a!=b)throw new InvalidDataException("Copied audio payload changed");
    }
    private static async Task Checked(string exe,IEnumerable<string> args,CancellationToken ct)
    {
        var r=await ProcessRunner.RunAsync(exe,args,ct);
        if(r.ExitCode!=0||!string.IsNullOrWhiteSpace(r.Error)) throw new InvalidOperationException("Validation failed: "+r.Error);
    }
}
