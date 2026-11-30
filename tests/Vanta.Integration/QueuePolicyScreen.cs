using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Vanta.Core;

// Actual default two-worker queue versus a stage-pipelined candidate, equal
// total requested encoder thread budget. Thread-dependent encoding bytes are
// not assumed equal; all outputs receive an independent oracle and quality gate.
internal static class QueuePolicyScreen
{
    private sealed record Fixture(string Id,int Width,int Height,int Fps,int Seconds,int Tracks,string Codec);
    private sealed record Observation(string Sha,long Bytes,int Frames,double Mean,double Worst);
    private sealed class Progress:IProgress<BatchUpdate>{public void Report(BatchUpdate value){}}
    private static string Hash(string p){using var f=File.OpenRead(p);return Convert.ToHexString(SHA256.HashData(f));}
    private static void Check(bool ok,string reason){if(!ok)throw new InvalidDataException(reason);}
    internal static async Task RunAsync(string reportPath,CancellationToken ct)
    {
        var tools=await Toolchain.DiscoverAsync(ct);
        string root=Path.Combine(Path.GetTempPath(),"VANTA-queue-policy-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var writer=new StreamWriter(reportPath,false){AutoFlush=true};
            void Row(object row){var line=JsonSerializer.Serialize(row);writer.WriteLine(line);Console.WriteLine("QUEUE_POLICY "+line);}
            Fixture[] fixtures=[new("motion-1080p60",1920,1080,60,12,2,"libx264"),new("mixed-810p30-silent",1440,810,30,24,0,"libx264"),new("motion-1080p30-hevc",1920,1080,30,16,1,"libx265")];
            var sources=fixtures.Select(f=>Path.Combine(root,f.Id+".mp4")).ToArray();
            var plans=new Plan[fixtures.Length];var expectedFrames=new int[fixtures.Length];
            for(int i=0;i<fixtures.Length;i++)
            {
                var f=fixtures[i];
                var args=new List<string>{"-v","error","-xerror","-nostdin","-n","-f","lavfi","-i",$"testsrc2=s={f.Width}x{f.Height}:r={f.Fps}:d={f.Seconds}"};
                for(int k=0;k<f.Tracks;k++)args.AddRange(["-f","lavfi","-i",$"sine=frequency={440+110*k}:sample_rate=48000:duration={f.Seconds}"]);
                args.AddRange(["-map","0:v"]);for(int k=1;k<=f.Tracks;k++)args.AddRange(["-map",$"{k}:a"]);
                if(i==1)args.AddRange(["-vf","drawbox=x=0:y=0:w=iw:h=ih:color=gray:t=fill:enable=between(t\\,6\\,18)"]);
                args.AddRange(["-c:v","libx264","-preset","ultrafast","-crf","18","-threads","4","-pix_fmt","yuv420p"]);
                if(f.Tracks>0)args.AddRange(["-c:a","aac","-b:a","128k"]);
                args.Add(sources[i]);
                var made=await ProcessRunner.RunAsync(tools.Ffmpeg,args,ct);
                Check(made.ExitCode==0&&string.IsNullOrWhiteSpace(made.Error),"Fixture generation: "+made.Error);
                var details=await Probe.InspectAsync(tools.Ffprobe,sources[i],ct);
                Check(details.Supported&&details.Info.AudioTracks==f.Tracks,"Fixture unsupported: "+details.Reason);
                var clock=await PacketTimeline.CaptureSourceClockAsync(tools.Ffprobe,sources[i],ct);
                expectedFrames[i]=clock.Count;
                plans[i]=new("Queue policy",f.Codec,f.Height,6000000,0,"veryfast",false);
                Row(new{kind="fixture",f.Id,f.Width,f.Height,f.Fps,f.Seconds,f.Tracks,f.Codec,sourceSha=Hash(sources[i]),sourceBytes=details.Info.Bytes,frames=clock.Count});
            }
            var hashes=sources.Select(Hash).ToArray();var stamps=sources.Select(SourceStamp.Capture).ToArray();
            var version=await ProcessRunner.RunAsync(tools.Ffmpeg,["-version"],ct);
            Row(new{kind="environment",commit=Environment.GetEnvironmentVariable("GITHUB_SHA"),ffmpeg=version.Output.Split('\n')[0],ffmpegSha=Hash(tools.Ffmpeg),ffprobeSha=Hash(tools.Ffprobe),logicalProcessors=Environment.ProcessorCount,totalRequestedThreads=4,scope="mixed synthetic queue, not natural-media acceptance"});
            bool focused=Environment.GetEnvironmentVariable("VANTA_QUEUE_POLICY_FOCUS")=="parallel-combined";
            string[] modes=focused?["default-two","default-repeat","combined-two"]:["default-two","serial","combined-pipeline"];
            int repeats=3;
            var reductions=new List<double>();int eligible=0,exactPairs=0,unresolvedPairs=0;
            var qualityCache=new Dictionary<(int,string),(int Frames,double Mean,double Worst)>();
            for(int rep=0;rep<repeats;rep++)
            {
                var observations=new Dictionary<string,(double Seconds,Observation[] Jobs)>();
                foreach(var mode in modes.Skip(rep%modes.Length).Concat(modes.Take(rep%modes.Length)))
                {
                    BatchJob[] jobs=sources.Select((s,i)=>new BatchJob(s,Path.Combine(root,$"{rep}-{mode}-{i}.mp4"),plans[i],stamps[i])).ToArray();
                    var sw=Stopwatch.StartNew();
                    var terminal=mode is "default-two" or "default-repeat"?await BatchEncoder.RunAsync(tools,jobs,2,new Progress(),ct,4)
                        :mode=="combined-two"?await BatchEncoder.RunParallelCombinedResearchAsync(tools,jobs,new Progress(),ct,4)
                        :await BatchEncoder.RunPipelineResearchAsync(tools,jobs,new Progress(),ct,mode=="combined-pipeline",4,combinedValidation:mode=="combined-pipeline");
                    var seconds=sw.Elapsed.TotalSeconds;
                    Check(terminal.Count==jobs.Length&&terminal.All(x=>x.Stage=="Complete"&&x.Report is not null),"Queue failed: "+string.Join(" | ",terminal.Select(x=>x.Detail)));
                    var result=new Observation[jobs.Length];
                    for(int i=0;i<jobs.Length;i++)
                    {
                        var f=fixtures[i];var report=terminal[i].Report!;
                        Check(report.RequestedEncoderThreads==(mode is "default-two" or "default-repeat" or "combined-two"?2:4)&&report.SingleDecodeValidation==(mode is "combined-pipeline" or "combined-two"),"Unexpected execution policy");
                        await SingleDecodeScreen.ReferenceAsync(tools,jobs[i].Input,jobs[i].Output,f.Tracks,ct);
                        if(f.Tracks>0)await Encoder.ValidateAudioAsync(tools.Ffmpeg,jobs[i].Input,jobs[i].Output,ct);
                        var sha=Hash(jobs[i].Output);bool cached=qualityCache.TryGetValue((i,sha),out var q);
                        if(!cached){var fresh=await PublicCorpusScreen.Quality(tools,jobs[i].Input,jobs[i].Output,f.Fps,ct);q=(fresh.Frames,fresh.Mean,fresh.WorstSecond);qualityCache.Add((i,sha),q);}
                        Check(q.Frames==expectedFrames[i],"Frame count mismatch");
                        result[i]=new(sha,report.OutputBytes,q.Frames,q.Mean,q.Worst);
                        Row(new{kind="job",rep,mode,index=i,f.Id,sha,report,q.Frames,q.Mean,q.Worst,qualityCacheHit=cached});
                        File.Delete(jobs[i].Output);
                    }
                    Check(sources.Select(Hash).SequenceEqual(hashes),"Source changed");
                    observations.Add(mode,(seconds,result));Row(new{kind="trial",rep,mode,seconds});
                }
                var a=observations["default-two"];
                if(focused)
                {
                    var candidate=observations["combined-two"];var repeat=observations["default-repeat"];
                    bool exact=true,focusedMatched=true,focusedDirectional=true,unresolved=false;
                    for(int i=0;i<a.Jobs.Length;i++)
                    {
                        var x=a.Jobs[i];var y=repeat.Jobs[i];var z=candidate.Jobs[i];
                        bool aaExact=x.Sha==y.Sha,abExact=x.Sha==z.Sha,bbExact=y.Sha==z.Sha;
                        exact&=abExact&&bbExact;
                        // A stable A/A reference with a different B remains unresolved.
                        // A variable baseline is evidence of nondeterminism, not proof
                        // that a candidate mismatch was caused by that variability.
                        bool unknown=aaExact&&!abExact;unresolved|=unknown;
                        bool Match(Observation anchor,Observation output)=>Math.Abs((double)output.Bytes/anchor.Bytes-1)<=.05&&Math.Abs(output.Mean-anchor.Mean)<=.001&&Math.Abs(output.Worst-anchor.Worst)<=.005;
                        bool Directional(Observation anchor,Observation output)=>(double)output.Bytes/anchor.Bytes-1<=.05&&output.Mean-anchor.Mean>=-.001&&output.Worst-anchor.Worst>=-.005;
                        focusedMatched&=Match(x,y)&&Match(x,z)&&Match(y,z);
                        focusedDirectional&=Directional(x,z)&&Directional(y,z);
                        Row(new{kind="comparison",rep,index=i,fixtures[i].Id,aaExact,abExact,repeatCandidateExact=bbExact,unresolved=unknown,baselineByteDelta=(double)y.Bytes/x.Bytes-1,candidateByteDelta=(double)z.Bytes/x.Bytes-1,baselineMeanDelta=y.Mean-x.Mean,candidateMeanDelta=z.Mean-x.Mean,baselineWorstDelta=y.Worst-x.Worst,candidateWorstDelta=z.Worst-x.Worst});
                    }
                    double baseline=(a.Seconds+repeat.Seconds)/2;
                    double reduction=1-candidate.Seconds/baseline;reductions.Add(reduction);
                    if(exact)exactPairs++;
                    if(unresolved)unresolvedPairs++;
                    if(focusedMatched&&focusedDirectional&&!unresolved)eligible++;
                    Row(new{kind="pair",rep,mode="parallel-combined",exact,matched=focusedMatched,directional=focusedDirectional,unresolved,defaultSeconds=a.Seconds,repeatSeconds=repeat.Seconds,combinedSeconds=candidate.Seconds,reductionAgainstDefault=reduction,baselineSpread=Math.Abs(a.Seconds-repeat.Seconds)/baseline});
                    continue;
                }
                var s=observations["serial"];var b=observations["combined-pipeline"];
                bool exactSerial=s.Jobs.Select(x=>x.Sha).SequenceEqual(b.Jobs.Select(x=>x.Sha));
                Check(exactSerial,"Same-thread validation/scheduling changed output");
                bool matched=true,directional=true;
                for(int i=0;i<a.Jobs.Length;i++)
                {
                    var x=a.Jobs[i];var y=b.Jobs[i];double bytes=(double)y.Bytes/x.Bytes-1,mean=y.Mean-x.Mean,worst=y.Worst-x.Worst;
                    matched&=Math.Abs(bytes)<=.05&&Math.Abs(mean)<=.001&&Math.Abs(worst)<=.005;
                    directional&=bytes<=.05&&mean>=-.001&&worst>=-.005;
                    Row(new{kind="comparison",rep,index=i,fixtures[i].Id,byteDelta=bytes,meanDelta=mean,worstDelta=worst,exact=x.Sha==y.Sha});
                }
                double gain=1-b.Seconds/a.Seconds;reductions.Add(gain);if(directional)eligible++;
                Row(new{kind="pair",rep,matched,directional,exactSerial,defaultSeconds=a.Seconds,serialSeconds=s.Seconds,combinedSeconds=b.Seconds,reductionAgainstDefault=gain,reductionAgainstSerial=1-b.Seconds/s.Seconds});
            }
            var ordered=reductions.Order().ToArray();double median=(ordered[(ordered.Length-1)/2]+ordered[ordered.Length/2])/2;
            Row(new{kind="summary",mode=focused?"parallel-combined":"full-comparator",pairs=repeats,directionalEligible=eligible,median,min=reductions.Min(),max=reductions.Max(),exactPairs,unresolvedPairs,screeningGate=eligible==repeats&&median>=.15&&(!focused||exactPairs==repeats),matchedScreen=eligible==repeats&&median>=.15,scope="synthetic queue only; exact gate retained; no automatic promotion"});
            Check(!Directory.EnumerateFileSystemEntries(root,".vanta-*").Any(),"Temporary output leak");
        }
        finally{Directory.Delete(root,true);}
    }
}
