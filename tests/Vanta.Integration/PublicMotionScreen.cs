using System.Security.Cryptography;
using System.Text.Json;
using Vanta.Core;

internal static class PublicMotionScreen
{
    private sealed record Trial(double Seconds,double Encoding,long Bytes,double Mean,double Worst,int Frames,string Sha);
    private static string Hash(string path){using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));}
    private static string Str(JsonElement e,string key)=>e.GetProperty(key).GetString()??throw new InvalidDataException("Missing "+key);
    private static void Check(bool ok,string reason){if(!ok)throw new InvalidDataException(reason);}
    private static bool EqualHash(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    internal static async Task RunAsync(string id,string manifest,string reportPath,CancellationToken ct)
    {
        Check(new[]{"animation-bbb","waterfall-portrait","screen-recording","slow-motion-drops"}.Contains(id),"Unexpected public motion fixture");
        using var input=JsonDocument.Parse(await File.ReadAllTextAsync(manifest,ct));
        Check(input.RootElement.ValueKind==JsonValueKind.Array&&input.RootElement.GetArrayLength()==1,"One pinned fixture required");
        var item=input.RootElement[0];
        Check(Str(item,"id")==id&&Str(item,"origin")=="public"&&Str(item,"status")=="ready","Wrong or incomplete intake");
        string source=Str(item,"fixture"),raw=Str(item,"raw"),pin=Str(item,"sha256"),before=Hash(source);
        Check(EqualHash(Hash(raw),pin)&&EqualHash(Str(item,"raw_sha256"),pin)&&EqualHash(before,Str(item,"fixture_sha256")),"Pinned source identity");
        var tools=await Toolchain.DiscoverAsync(ct);
        var info=await Probe.InspectAsync(tools.Ffprobe,source,ct);Check(info.Supported,info.Reason);
        var m=info.Info;var clock=await PacketTimeline.CaptureSourceClockAsync(tools.Ffprobe,source,ct);
        long rate=(long)Math.Clamp((m.VideoStreamRate??m.Bytes*8d/m.Seconds)*.65,PlanRules.MinimumVideoRate,PlanRules.MaximumVideoRate);
        var plan=new Plan("Public motion","libx264",m.Height,rate,0,"veryfast",false);
        var stamp=SourceStamp.Capture(source);
        string root=Path.Combine(Path.GetTempPath(),"VANTA-public-motion-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath))!);
        using var writer=new StreamWriter(reportPath,false){AutoFlush=true};
        void Row(object value){var line=JsonSerializer.Serialize(value);writer.WriteLine(line);Console.WriteLine("PUBLIC_MOTION "+line);}
        try
        {
            var ff=await ProcessRunner.RunAsync(tools.Ffmpeg,["-version"],ct);
            Check(ff.ExitCode==0&&string.IsNullOrWhiteSpace(ff.Error),"Tool version");
            Row(new{kind="environment",commit=Environment.GetEnvironmentVariable("GITHUB_SHA"),ffmpeg=ff.Output.Split('\n')[0],ffmpegSha=Hash(tools.Ffmpeg),ffprobeSha=Hash(tools.Ffprobe),cpus=Environment.ProcessorCount});
            Row(new{kind="fixture",id,sourceSha=before,rawSha=pin,m.Width,m.Height,m.Fps,m.Seconds,m.AudioTracks,frames=clock.Count,rate,threads=4,origin="normalized-public"});
            (string Id,string Preset,MotionSearchMode Search)[] modes=[("veryfast","veryfast",MotionSearchMode.Default),("subme1","veryfast",MotionSearchMode.DiamondSubme1),("superfast","superfast",MotionSearchMode.Default)];
            (string Anchor,string Candidate)[] comparisons=[("veryfast","subme1"),("veryfast","superfast"),("superfast","subme1")];
            var comparisonsByMode=comparisons.ToDictionary(x=>x,x=>new List<(double Reduction,bool Matched,bool Directional)>());
            var memo=new Dictionary<string,(int Frames,double Mean,double Minimum,double WorstSecond,double P05)>();
            for(int rep=0;rep<3;rep++)
            {
                var trials=new Dictionary<string,Trial>();
                foreach(var mode in modes.Skip(rep).Concat(modes.Take(rep)))
                {
                    string output=Path.Combine(root,$"{rep}-{mode.Id}.mp4");
                    try
                    {
                        var result=await Encoder.EncodeResearchAsync(tools.Ffmpeg,tools.Ffprobe,source,output,plan with{Preset=mode.Preset},ct,encoderThreads:4,expectedSource:stamp,motionSearch:mode.Search);
                        Check(!result.SingleDecodeValidation&&result.HardwareEncoder is null&&result.RequestedEncoderThreads==4,"Unexpected encoding path");
                        await SingleDecodeScreen.ReferenceAsync(tools,source,output,m.AudioTracks,ct);
                        if(m.AudioTracks>0)await Encoder.ValidateAudioAsync(tools.Ffmpeg,source,output,ct);
                        string sha=Hash(output);
                        bool hit=memo.TryGetValue(sha,out var q);
                        if(!hit){q=await PublicCorpusScreen.Quality(tools,source,output,m.Fps,ct);memo.Add(sha,q);}
                        Check(q.Frames==clock.Count&&Hash(source)==before,"Frame/source identity");
                        var trial=new Trial(result.Total.TotalSeconds,result.Encoding.TotalSeconds,result.OutputBytes,q.Mean,q.WorstSecond,q.Frames,sha);
                        trials.Add(mode.Id,trial);
                        Row(new{kind="trial",id,rep,mode=mode.Id,trial,qualityCacheHit=hit});
                    }
                    catch(Exception ex){Row(new{kind="failure",id,rep,mode=mode.Id,error=ex.GetType().Name,message=ex.Message});throw;}
                    finally{if(File.Exists(output))File.Delete(output);}
                }
                foreach(var pair in comparisons)
                {
                    var a=trials[pair.Anchor];var b=trials[pair.Candidate];
                    double bytes=(double)b.Bytes/a.Bytes-1,mean=b.Mean-a.Mean,worst=b.Worst-a.Worst,delta=1-b.Seconds/a.Seconds;
                    bool matched=a.Frames==b.Frames&&Math.Abs(bytes)<=.05&&Math.Abs(mean)<=.001&&Math.Abs(worst)<=.005;
                    bool directional=a.Frames==b.Frames&&bytes<=.05&&mean>=-.001&&worst>=-.005;
                    comparisonsByMode[pair].Add((delta,matched,directional));
                    Row(new{kind="pair",id,rep,anchor=pair.Anchor,candidate=pair.Candidate,matched,directional,exact=a.Sha==b.Sha,byteDelta=bytes,meanDelta=mean,worstDelta=worst,encodingReduction=1-b.Encoding/a.Encoding,timeReduction=delta});
                }
            }
            foreach(var pair in comparisons)
            {
                var observations=comparisonsByMode[pair];var values=observations.Select(x=>x.Reduction).Order().ToArray();
                int matched=observations.Count(x=>x.Matched),directional=observations.Count(x=>x.Directional);
                Row(new{kind="comparison-summary",id,anchor=pair.Anchor,candidate=pair.Candidate,pairs=values.Length,matched,directional,median=values[1],min=values[0],max=values[^1],screeningGate=matched==3&&values[1]>=.15});
            }
            Check(Hash(source)==before&&EqualHash(Hash(raw),pin)&&!Directory.EnumerateFileSystemEntries(root,".vanta-*").Any(),"Source changed or staging leak");
            Row(new{kind="summary",id,trials=9,pairs=9,scope="known public derivatives; no adaptive selector or promotion"});
        }
        finally{Directory.Delete(root,true);}
    }
}
