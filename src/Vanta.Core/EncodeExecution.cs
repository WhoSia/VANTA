namespace Vanta.Core;

// Execution strategies produce a candidate at a caller-owned staging path.
// Neither strategy may validate, publish, or dispose the caller's leases.
// The transaction owns all later integrity gates.
internal interface IEncodeExecution
{
    Task ExecuteAsync(string stagingPath,IProgress<EncodeProgress>? progress,CancellationToken ct);
}

internal sealed class ContinuousExecution(string ffmpeg,ContinuousEncodeCommand command,double sourceSeconds):IEncodeExecution
{
    public async Task ExecuteAsync(string stagingPath,IProgress<EncodeProgress>? progress,CancellationToken ct)
    {
        var args=command.ForStagingOutput(stagingPath);
        progress?.Report(new("Encoding",0));
        var parser=new ProgressParser(sourceSeconds,progress);
        var encoded=await ProcessRunner.RunAsync(ffmpeg,args,ct,parser.Read);
        if(encoded.ExitCode!=0||!string.IsNullOrWhiteSpace(encoded.Error))
            throw new InvalidOperationException("Encoding failed: "+encoded.Error);
    }
}

internal sealed class SegmentedExecution(string ffmpeg,string ffprobe,string input,MediaDetails details,Plan plan,int? threads,int segments,int workers,bool keyframeAligned,int? crf,bool longestFirst):IEncodeExecution
{
    public async Task ExecuteAsync(string stagingPath,IProgress<EncodeProgress>? progress,CancellationToken ct)
    {
        progress?.Report(new("Experimental split",null));
        await ExperimentalSplit.EncodeVideoAndMuxAsync(ffmpeg,ffprobe,input,stagingPath,details,plan,ct,threads,segments,workers,keyframeAligned,crf,longestFirst);
    }
}
