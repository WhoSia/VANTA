using System.Diagnostics;
namespace Vanta.Core;

// Verify a staged output without publishing it. The caller owns the source
// lease, scratch reservation, admission, cancellation and commit point.
internal sealed record VerificationMeasurements(TimeSpan OutputProbe,TimeSpan Timeline,TimeSpan AudioHash,TimeSpan Decode,TimeSpan? Overlap,int? AudioPending);

internal static class OutputVerifier
{
    internal static async Task<VerificationMeasurements> VerifyAsync(string ffmpeg,string ffprobe,string input,string temp,Plan plan,MediaDetails details,VerificationPolicy policy,bool tenBitSdr,bool extendedAudioResearch,SourceClockSnapshot? sourceClockSnapshot,Action<VerificationPhase> VerifyPhase,Func<TimeSpan> Lap,CancellationToken ct)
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
        TimeSpan timeline,decode,audioHash=TimeSpan.Zero;
        TimeSpan? overlap=null;
        int? audioPending=null;
        Task CheckTimeline(CancellationToken token)=>PacketTimeline.ValidateAsync(ffprobe,input,temp,source.AudioTracks,token,compareAudioPayloads:policy.FusedAudio||policy.ExtendedAudio);
        Task CheckDecode(CancellationToken token)=>Checked(ffmpeg,["-v","error","-xerror","-nostdin","-i",temp,"-map","0:V:0","-map","0:a?","-f","null","-"],token);
        if(policy.SingleDecode)
        {
            VerifyPhase(VerificationPhase.Combined);
            if(policy.Interleaved)
                audioPending=policy.InterleavedFallback
                    ?await PacketTimeline.ValidateSingleDecodeInterleavedWithFallbackAsync(ffmpeg,ffprobe,input,temp,details.AudioStreamIndices,actualDetails.AudioStreamIndices,ct,sourceClockSnapshot)
                    :await PacketTimeline.ValidateSingleDecodeInterleavedAsync(ffmpeg,ffprobe,input,temp,details.AudioStreamIndices,actualDetails.AudioStreamIndices,ct,sourceClockSnapshot);
            else await PacketTimeline.ValidateSingleDecodeAsync(ffmpeg,ffprobe,input,temp,source.AudioTracks,ct,sourceClockSnapshot,compareAudioPayloads:policy.ExtendedAudio);
            timeline=Lap();decode=TimeSpan.Zero;
            if(source.AudioTracks>0&&!policy.Interleaved){VerifyPhase(VerificationPhase.AudioIdentity);await ValidateAudioAsync(ffmpeg,input,temp,ct);audioHash=Lap();}
        }
        else if(policy.ParallelDecode)
        {
            VerifyPhase(VerificationPhase.Combined);
            using var linked=CancellationTokenSource.CreateLinkedTokenSource(ct);
            async Task<TimeSpan> Timed(Func<CancellationToken,Task> work)
            {
                var timer=Stopwatch.StartNew();
                try{await work(linked.Token);return timer.Elapsed;}
                catch{linked.Cancel();throw;}
            }
            var t=Timed(CheckTimeline);
            var d=Timed(CheckDecode);
            // Join both before leaving this scope, even when either fails.
            var durations=await Task.WhenAll(t,d);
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
                await ValidateAudioAsync(ffmpeg,input,temp,ct,policy.ParallelAudioHash);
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
