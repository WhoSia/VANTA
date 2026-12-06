using Vanta.Core;

internal static class SingleDecodeScreen
{
    private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    internal static async Task ReferenceAsync(Toolchain tools,string source,string output,int audioTracks,CancellationToken ct)
    {
        await PacketTimeline.ValidateAsync(tools.Ffprobe,source,output,audioTracks,ct,compareAudioPayloads:true);
        var r=await ProcessRunner.RunAsync(tools.Ffmpeg,["-v","error","-xerror","-nostdin","-i",output,"-map","0:V:0","-map","0:a?","-f","null","-"],ct);
        Check(r.ExitCode==0&&string.IsNullOrWhiteSpace(r.Error),"Independent strict full decode rejected candidate");
    }
    internal static async Task LongCompareAsync(Toolchain tools,string source,string output,CancellationToken ct)
    {
        // Reuse the already verified 120s HEVC output; no extra encode or SSIM.
        // Both lanes include identical independent streamhash and audio timing.
        for(int rep=0;rep<3;rep++)
        foreach(bool single in rep%2==0?new[]{false,true}:new[]{true,false})
        {
            var sw=System.Diagnostics.Stopwatch.StartNew();
            if(single)
                await PacketTimeline.ValidateSingleDecodeAsync(tools.Ffmpeg,tools.Ffprobe,source,output,1,ct);
            else
            {
                await PacketTimeline.ValidateAsync(tools.Ffprobe,source,output,1,ct);
                var r=await ProcessRunner.RunAsync(tools.Ffmpeg,["-v","error","-xerror","-nostdin","-i",output,"-map","0:V:0","-map","0:a?","-f","null","-"],ct);
                Check(r.ExitCode==0&&string.IsNullOrWhiteSpace(r.Error),"Long baseline strict decode");
            }
            await Encoder.ValidateAudioAsync(tools.Ffmpeg,source,output,ct);
            Console.WriteLine("SINGLE_DECODE_LONG "+System.Text.Json.JsonSerializer.Serialize(new {rep,single,seconds=sw.Elapsed.TotalSeconds,codec="hevc",duration=120,tracks=1,scope="validation-only"}));
        }
    }
    internal static async Task RunAsync(Toolchain tools,string root,string input,string output,string shifted,string changed,string vfr,string vfrOut,Plan plan,CancellationToken ct)
    {
        Check(Math.Abs(PacketTimeline.ParseStrictFrame("1 1001 1/30000",1)-.033367)<1e-12,"NTSC rational clock");
        Check(PacketTimeline.ParseStrictFrame("0 -1 1/1000",0)==-.001,"Negative clock");
        foreach(string row in new[]{"1 0 1/30","0 -9223372036854775808 1/30","0 9223372036854775807 1/30","0 0 1/0","0 0 -1/30","0 N/A 1/30","0 1 1/30 junk",""})
        {
            bool rejected=false;
            try{PacketTimeline.ParseStrictFrame(row,0);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"Invalid strict frame accepted: "+row);
        }
        await PacketTimeline.ValidateSingleDecodeAsync(tools.Ffmpeg,tools.Ffprobe,input,output,1,ct);
        await PacketTimeline.ValidateSingleDecodeAsync(tools.Ffmpeg,tools.Ffprobe,vfr,vfrOut,2,ct);
        async Task Reject(string path,int tracks)
        {
            bool rejected=false;
            try{await PacketTimeline.ValidateSingleDecodeAsync(tools.Ffmpeg,tools.Ffprobe,input,path,tracks,ct);}
            catch(InvalidDataException){rejected=true;}
            Check(rejected,"Single-decode accepted negative control");
        }
        await Reject(shifted,1);
        // Payload check is separate; same-PTS substituted audio must still fail.
        await PacketTimeline.ValidateSingleDecodeAsync(tools.Ffmpeg,tools.Ffprobe,input,changed,1,ct);
        bool badAudio=false;
        try{await Encoder.ValidateAudioAsync(tools.Ffmpeg,input,changed,ct);}catch(InvalidDataException){badAudio=true;}
        Check(badAudio,"Independent audio hash missed substitution");
        string truncated=Path.Combine(root,"single-decode-truncated.mp4");
        File.Copy(output,truncated);
        using(var stream=File.Open(truncated,FileMode.Open,FileAccess.Write))stream.SetLength(stream.Length/2);
        await Reject(truncated,1);
        string shorter=Path.Combine(root,"single-decode-shorter.mp4");
        var cut=await ProcessRunner.RunAsync(tools.Ffmpeg,["-v","error","-xerror","-nostdin","-n","-i",input,"-t","1","-map","0:v:0","-an","-c:v","libx264","-preset","veryfast",shorter],ct);
        Check(cut.ExitCode==0&&string.IsNullOrWhiteSpace(cut.Error),"Short negative fixture");
        await Reject(shorter,0);
        string dest=Path.Combine(root,"single-decode-vfr.mp4");
        var observed = new List<EncodeProgress>();
        var result=await Encoder.EncodeResearchAsync(tools.Ffmpeg,tools.Ffprobe,vfr,dest,plan,ct,
            progress:new ImmediateProgress(observed.Add),singleDecodeValidation:true);
        var counts = observed.Where(x => x.VideoFramesCompared.HasValue).ToArray();
        Check(counts.Length > 0 && counts[0].VideoFramesCompared == 1 &&
            counts.All(x => x.Verification == VerificationPhase.Combined && x.Fraction is null && x.DisplayPercent is null),
            "Combined VFR actual frame observations, not percentages");
        Check(counts.Zip(counts.Skip(1)).All(pair => pair.First.VideoFramesCompared < pair.Second.VideoFramesCompared),
            "Combined observations strictly increase");
        Check(result.SingleDecodeValidation&&result.FullDecode==TimeSpan.Zero&&result.Validation<=result.Total&&File.Exists(dest),"Single-decode report and publication");
        await ReferenceAsync(tools,vfr,dest,2,ct);
        using var canceled=new CancellationTokenSource();canceled.Cancel();
        bool canceledOk=false;
        try{await PacketTimeline.ValidateSingleDecodeAsync(tools.Ffmpeg,tools.Ffprobe,input,output,1,canceled.Token);}catch(OperationCanceledException){canceledOk=true;}
        Check(canceledOk,"Single-decode pre-cancel");
        Console.WriteLine("Single-decode reference, VFR, malformed row, shifted audio, changed payload, truncated/short output and cancellation controls passed.");
    }
}
