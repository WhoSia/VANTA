using System.Diagnostics;
using System.Globalization;
namespace Vanta.Core;

// Opt-in verification tier. Full is the default and keeps the research contract.
public enum VerificationTier { Full, Fast }

// Fast tier: no full-frame decode and no per-frame text parsing. Video timing is
// compared from packet headers; decodability is checked on three 3-second windows
// (start, middle, end) with strict decoding; audio is compared by packet timing
// and a copy-stream payload hash. Damage inside unsampled frames that decodes
// without error is not detected by this tier.
internal static partial class FastVerification
{
    internal const double WindowSeconds=3;
    internal const double Tolerance=.002;

    internal static async Task<VerificationMeasurements> VerifyAsync(string ffmpeg,string ffprobe,string input,string output,int audioTracks,bool extendedAudio,double outputSeconds,CancellationToken ct)
    {
        var clock=Stopwatch.StartNew();
        var video=await Task.WhenAll(PacketRows(ffprobe,input,"v:0","packet=pts_time,dts_time",ct),PacketRows(ffprobe,output,"v:0","packet=pts_time,dts_time",ct));
        ComparePackets("video pts",Column(video[0],0),Column(video[1],0));
        ComparePackets("video dts",Column(video[0],1),Column(video[1],1));
        if(audioTracks>0)
        {
            var audio=await Task.WhenAll(PacketRows(ffprobe,input,"a","packet=stream_index,pts_time",ct),PacketRows(ffprobe,output,"a","packet=stream_index,pts_time",ct));
            CompareAudio(audio[0],audio[1],audioTracks);
        }
        var timeline=clock.Elapsed;

        clock.Restart();
        double span=Math.Max(0,outputSeconds-WindowSeconds);
        foreach(double start in new[]{0,span/2,span})
            await Checked(ffmpeg,["-v","error","-xerror","-nostdin","-ss",Num(start),"-t",Num(WindowSeconds),"-i",output,"-map","0:V:0","-f","null","-"],ct);
        var decode=clock.Elapsed;

        clock.Restart();
        if(audioTracks>0)
        {
            await OutputVerifier.ValidateAudioAsync(ffmpeg,input,output,ct,parallel:true);
            if(extendedAudio)await DecodedAudioIdentity.ValidateAsync(ffmpeg,input,output,audioTracks,ct);
        }
        var audioHash=clock.Elapsed;
        return new(TimeSpan.Zero,timeline,audioHash,decode,null,null);
    }

    private static string Num(double x)=>x.ToString("0.######",CultureInfo.InvariantCulture);

    private static async Task Checked(string exe,IEnumerable<string> args,CancellationToken ct)
    {
        var r=await ProcessRunner.RunAsync(exe,args,ct);
        if(r.ExitCode!=0||!string.IsNullOrWhiteSpace(r.Error))throw new InvalidOperationException("Fast window decode failed: "+r.Error);
    }
}
