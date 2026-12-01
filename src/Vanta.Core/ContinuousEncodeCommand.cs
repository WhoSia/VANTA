using System.Globalization;
namespace Vanta.Core;

// A prepared continuous command is data only; it cannot launch a process,
// inspect files, or publish output. The caller retains transaction ownership.
internal sealed class ContinuousEncodeCommand
{
    private readonly string[] common;
    private readonly string tag;
    private ContinuousEncodeCommand(List<string> args,Plan plan)
    {common=args.ToArray();tag=plan.Codec=="libx265"?"hvc1":"avc1";}

    private static List<string> Prefix()=>["-hide_banner","-nostdin","-n","-xerror"];
    private static void AddInput(List<string> args,string input)=>args.AddRange(["-i",input,"-map","0:V:0"]);

    internal static ContinuousEncodeCommand Software(string input,Plan plan,int sourceHeight,int? threads,int? crf,MotionSearchMode motionSearch,bool tenBitSdr)
    {
        var args=Prefix();
        AddInput(args,input);
        args.AddRange(["-c:v",plan.Codec,"-preset",plan.Preset,crf.HasValue?"-crf":"-b:v",(crf.HasValue?(long)crf.Value:plan.VideoBitsPerSecond).ToString(CultureInfo.InvariantCulture)]);
        if(motionSearch!=MotionSearchMode.Default)args.AddRange(["-x264-params",motionSearch==MotionSearchMode.Diamond?"me=dia":"me=dia:subme=1"]);
        if(tenBitSdr)args.AddRange(["-pix_fmt","yuv420p10le","-profile:v","main10"]);
        args.AddRange(["-fps_mode","passthrough"]);
        if(threads is int n)args.AddRange(["-threads",n.ToString(CultureInfo.InvariantCulture)]);
        if(plan.Height!=sourceHeight)args.AddRange(["-vf",$"scale=-2:{plan.Height}"]);
        return new(args,plan);
    }

    internal static ContinuousEncodeCommand Hardware(string input,Plan plan,string sourceCodec,int sourceHeight,string backend,bool resident,bool fast,int? asyncDepth)
    {
        var args=Prefix();
        args.AddRange(HardwareEncoderPolicy.InputArguments(resident,backend,sourceCodec,asyncDepth));
        AddInput(args,input);
        args.AddRange(HardwareEncoderPolicy.Arguments(backend,plan,resident,fast,asyncDepth));
        args.AddRange(["-fps_mode","passthrough"]);
        if(resident)args.AddRange(HardwareEncoderPolicy.ResidentFilter(plan,backend,sourceHeight));
        else if(plan.Height!=sourceHeight)args.AddRange(["-vf",$"scale=-2:{plan.Height}"]);
        return new(args,plan);
    }

    internal IReadOnlyList<string> ForStagingOutput(string temp)
    {
        var args=new List<string>(common);
        args.AddRange(["-map","0:a?","-c:a","copy","-tag:v",tag,"-movflags","+faststart",temp]);
        args.InsertRange(0,["-progress","pipe:1","-nostats","-loglevel","error"]);
        return args.AsReadOnly();
    }
}
