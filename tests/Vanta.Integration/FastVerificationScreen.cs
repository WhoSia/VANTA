using System.Diagnostics;
using Vanta.Core;

// Negative controls for both verification tiers. Every mutated output must be
// rejected by Fast and Full; the unmodified encode must pass both.
internal static class FastVerificationScreen
{
    private static void Check(bool ok,string message){if(!ok)throw new InvalidDataException(message);}

    internal static Func<TimeSpan> Lapper(){var sw=Stopwatch.StartNew();return()=>{var t=sw.Elapsed;sw.Restart();return t;};}

    // The encoder's post-stage verification call, without publishing.
    internal static async Task VerifyStagedAsync(string ffmpeg,string ffprobe,string source,string staged,VerificationTier tier,CancellationToken ct)
    {
        var details=await Probe.InspectResearchAsync(ffprobe,source,ct,false,false);
        Check(details.Supported,details.Reason);
        var plan=new Plan("Fast verify","libx264",details.Info.Height,2_000_000,0,"veryfast",false);
        var policy=VerificationPolicy.Resolve(VerificationRequest.Create(RequestedVerification.Serial).WithTier(tier),false,details.Info.AudioTracks);
        await OutputVerifier.VerifyAsync(ffmpeg,ffprobe,source,staged,plan,details,policy,false,false,null,_=>{},Lapper(),ct);
    }

    internal static async Task RunProcessAsync(string ffmpeg,IEnumerable<string> args,CancellationToken ct)
    {
        var r=await ProcessRunner.RunAsync(ffmpeg,args,ct);
        Check(r.ExitCode==0&&string.IsNullOrWhiteSpace(r.Error),"Fixture command failed: "+r.Error);
    }

    internal static async Task RunAsync(string ffmpeg,string ffprobe,string root,CancellationToken ct)
    {
        string source=Path.Combine(root,"source.mp4");
        await RunProcessAsync(ffmpeg,["-v","error","-nostdin","-n","-f","lavfi","-i","testsrc2=s=1280x720:r=30:d=12","-f","lavfi","-i","sine=f=440:r=48000:d=12",
            "-c:v","libx264","-preset","ultrafast","-crf","23","-g","30","-c:a","aac","-b:a","128k","-shortest",source],ct);
        var plan=new Plan("Fast verify","libx264",720,2_000_000,0,"veryfast",false);
        string good=Path.Combine(root,"good-fast.mp4"),goodFull=Path.Combine(root,"good-full.mp4");
        await Encoder.EncodeAsync(ffmpeg,ffprobe,source,good,plan,ct,verificationTier:VerificationTier.Fast);
        await Encoder.EncodeAsync(ffmpeg,ffprobe,source,goodFull,plan,ct);
        foreach(var tier in Enum.GetValues<VerificationTier>())
        {
            await VerifyStagedAsync(ffmpeg,ffprobe,source,good,tier,ct);
            Console.WriteLine($"FAST_VERIFY_POSITIVE tier={tier} passed");
        }
        bool refused=false;
        try{VerificationRequest.Create(RequestedVerification.Interleaved).WithTier(VerificationTier.Fast);}catch(ArgumentException){refused=true;}
        Check(refused,"Fast accepted a research route");
        var mutants=new (string Name,string[] Args)[]
        {
            ("truncated",["-c","copy","-t","9"]),
            ("dropped-frame",["-vf","select=not(eq(n\\,150))","-fps_mode","passthrough","-c:v","libx264","-preset","ultrafast","-c:a","copy"]),
            ("audio-payload",["-c:v","copy","-af","volume=0.5","-c:a","aac","-b:a","128k"]),
            ("audio-length",["-c:v","copy","-af","atrim=end=11.5","-c:a","aac","-b:a","128k"]),
        };
        foreach(var (name,extra) in mutants)
        {
            string mutant=Path.Combine(root,$"mutant-{name}.mp4");
            await RunProcessAsync(ffmpeg,["-v","error","-nostdin","-n","-i",good,..extra,mutant],ct);
            foreach(var tier in Enum.GetValues<VerificationTier>())
            {
                string message="accepted";
                try{await VerifyStagedAsync(ffmpeg,ffprobe,source,mutant,tier,ct);}
                catch(Exception ex) when(ex is not OperationCanceledException){message=ex.Message;}
                Check(message!="accepted",$"{tier} tier accepted mutant {name}");
                Console.WriteLine($"FAST_VERIFY_NEGATIVE mutant={name} tier={tier} rejected: {message}");
            }
        }
        Console.WriteLine("Fast verification positive and negative controls passed.");
    }
}
