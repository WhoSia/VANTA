using System.Diagnostics;
using Vanta.Core;

internal static class OverlapScreen
{
    private sealed class Sink(Action<BatchUpdate> report):IProgress<BatchUpdate>
    {
        public void Report(BatchUpdate value)=>report(value);
    }

    // Opt-in overlapped CPU path on generated clips. Contract checks: every job reaches
    // Complete with a real output, and the fail-safe rejects Fast on research routes.
    // The encoder and validation slots are enforced by the core gates; the progress
    // stream cannot observe slot occupancy race-free, so it is reported, not asserted.
    internal static async Task RunAsync(string root,CancellationToken ct)
    {
        var tools=await Toolchain.DiscoverAsync(ct);
        var jobs=new List<BatchJob>();
        for(int i=0;i<3;i++)
        {
            string input=Path.Combine(root,$"clip{i}.mp4");
            await Run(tools.Ffmpeg,["-y","-v","error","-f","lavfi","-i","testsrc=duration=3:size=640x360:rate=30","-c:v","libx264","-pix_fmt","yuv420p",input],ct);
            jobs.Add(new BatchJob(input,Path.Combine(root,$"out{i}.mp4"),new Plan("Custom","libx264",360,128000,0,"veryfast",false)));
        }
        object gate=new();
        var phase=new Dictionary<int,JobPhase>();
        int encoding=0,validating=0,maxEncoding=0,maxValidating=0;
        bool overlap=false;
        var clock=Stopwatch.StartNew();
        var progress=new Sink(update=>
        {
            lock(gate)
            {
                phase.TryGetValue(update.Index,out var before);
                var now=update.Phase;
                if(before==JobPhase.Encoding&&now!=JobPhase.Encoding)encoding--;
                if(before==JobPhase.Validating&&now!=JobPhase.Validating)validating--;
                if(now==JobPhase.Encoding&&before!=JobPhase.Encoding)encoding++;
                if(now==JobPhase.Validating&&before!=JobPhase.Validating)validating++;
                phase[update.Index]=now;
                maxEncoding=Math.Max(maxEncoding,encoding);
                maxValidating=Math.Max(maxValidating,validating);
                if(encoding>0&&validating>0)overlap=true;
            }
        });
        var terminal=await BatchEncoder.RunOverlappedAsync(tools,jobs,progress,ct,totalEncoderThreads:4);
        double wall=clock.Elapsed.TotalSeconds;
        Check(terminal.Count==jobs.Count,"Every job has one terminal result");
        Check(terminal.All(t=>t.Phase==JobPhase.Complete),"Every overlapped job completes");
        Check(jobs.All(j=>File.Exists(j.Output)&&new FileInfo(j.Output).Length>0),"Every completed job writes a non-empty output");
        var fast=VerificationRequest.Create(RequestedVerification.Parallel);
        bool refused=false;
        try{fast.WithTier(VerificationTier.Fast);}catch(ArgumentException){refused=true;}
        Check(refused,"Fast verification is refused on a research route");
        Console.WriteLine($"overlap-screen: jobs={jobs.Count} complete={terminal.Count(t=>t.Phase==JobPhase.Complete)} overlapObservedInStream={overlap} wallSeconds={wall:F2}");
    }

    private static void Check(bool condition,string name){if(!condition)throw new Exception(name);}

    private static async Task Run(string program,IEnumerable<string> args,CancellationToken ct)
    {
        var info=new ProcessStartInfo(program){UseShellExecute=false};
        foreach(var a in args)info.ArgumentList.Add(a);
        using var process=Process.Start(info)??throw new InvalidOperationException("ffmpeg did not start.");
        await process.WaitForExitAsync(ct);
        if(process.ExitCode!=0)throw new InvalidOperationException("Fixture generation failed.");
    }
}
