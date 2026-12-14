using Vanta.Core;

internal static class ContinuousCommandScreen
{
    internal static void Run()
    {
        const string input="source clip 한글.mp4",output=".vanta-stage.mp4";
        var plan=new Plan("Command test","libx264",720,2_000_000,0,"veryfast",false);
        string[] prefix=["-progress","pipe:1","-nostats","-loglevel","error","-hide_banner","-nostdin","-n","-xerror"];
        string[] mapping=["-i",input,"-map","0:V:0"];
        string[] tail(string tag,string dest)=>["-map","0:a?","-c:a","copy","-tag:v",tag,"-movflags","+faststart",dest];
        void Check(ContinuousEncodeCommand command,string tag,string[] body)
        {
            string[] expected=[..prefix,..body,..tail(tag,output)];
            var first=command.ForStagingOutput(output);
            if(!first.SequenceEqual(expected))throw new InvalidDataException("Continuous argv mismatch: "+string.Join(" | ",first));
            if(!command.ForStagingOutput("other.mp4").SequenceEqual(expected.Take(expected.Length-1).Append("other.mp4"))||!first.SequenceEqual(expected))
                throw new InvalidDataException("Prepared command mutated across output calls");
        }
        EncodeExecutionRequest.ContinuousCpu Cpu(Plan p, int? threads = null, int? crf = null, MotionSearchMode motion = MotionSearchMode.Default) =>
            (EncodeExecutionRequest.ContinuousCpu)EncodeExecutionRequest.FromLegacy(p, threads: threads, crf: crf, motionSearch: motion);
        EncodeExecutionRequest.Hardware Gpu(Plan p, string backend, bool resident, bool fast, int? depth = null) =>
            (EncodeExecutionRequest.Hardware)EncodeExecutionRequest.FromLegacy(p, backend: backend, resident: resident, fast: fast, asyncDepth: depth);
        Check(Cpu(plan).Command(input,plan,720,false),"avc1",
            [..mapping,"-c:v","libx264","-preset","veryfast","-b:v","2000000","-fps_mode","passthrough"]);
        Check(Cpu(plan,4,motion:MotionSearchMode.DiamondSubme1).Command(input,plan,1080,false),"avc1",
            [..mapping,"-c:v","libx264","-preset","veryfast","-b:v","2000000","-x264-params","me=dia:subme=1","-fps_mode","passthrough","-threads","4","-vf","scale=-2:720"]);
        Check(Cpu(plan,2,23).Command(input,plan,720,false),"avc1",
            [..mapping,"-c:v","libx264","-preset","veryfast","-crf","23","-fps_mode","passthrough","-threads","2"]);
        var hevc=plan with{Codec="libx265",Preset="medium"};
        Check(Cpu(hevc,4).Command(input,hevc,720,true),"hvc1",
            [..mapping,"-c:v","libx265","-preset","medium","-b:v","2000000","-pix_fmt","yuv420p10le","-profile:v","main10","-fps_mode","passthrough","-threads","4"]);
        Check(Gpu(hevc,"hevc_qsv",false,true).Command(input,hevc,"h264",1080,false),"hvc1",
            [..mapping,"-c:v","hevc_qsv","-b:v","2000000","-preset","veryfast","-pix_fmt","yuv420p","-fps_mode","passthrough","-vf","scale=-2:720"]);
        string device=OperatingSystem.IsWindows()?"qsv=vanta:hw,child_device_type=d3d11va":"qsv=vanta:hw";
        Check(Gpu(hevc,"hevc_qsv",true,true,8).Command(input,hevc,"h264",1080,true),"hvc1",
            ["-init_hw_device",device,"-hwaccel","qsv","-hwaccel_device","vanta","-hwaccel_output_format","qsv","-c:v","h264_qsv","-extra_hw_frames","16",..mapping,"-c:v","hevc_qsv","-b:v","2000000","-preset","veryfast","-async_depth","8","-fps_mode","passthrough","-vf","vpp_qsv=w=-2:h=720","-pix_fmt","+qsv"]);
        Check(Gpu(hevc,"hevc_nvenc",true,false).Command(input,hevc,"hevc",720,true),"hvc1",
            ["-hwaccel","cuda","-hwaccel_output_format","cuda",..mapping,"-c:v","hevc_nvenc","-b:v","2000000","-fps_mode","passthrough","-pix_fmt","+cuda"]);
        Console.WriteLine("Continuous command: seven exact argv controls and repeated-output immutability checks passed.");
    }
}
