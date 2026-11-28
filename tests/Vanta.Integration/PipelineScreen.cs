using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Vanta.Core;

internal static class PipelineScreen
{
    private static string Hash(string path){using var f=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(f));}
    private static void Check(bool condition,string message){if(!condition)throw new InvalidDataException(message);}
    private sealed class Progress(Action<BatchUpdate> callback):IProgress<BatchUpdate>{public void Report(BatchUpdate value)=>callback(value);}
    internal static async Task RunAsync(string reportPath,CancellationToken ct)
    {
        var tools=await Toolchain.DiscoverAsync(ct);
        string root=Path.Combine(Path.GetTempPath(),"VANTA-pipeline-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var stream=new FileStream(reportPath,FileMode.CreateNew,FileAccess.Write);
            using var writer=new StreamWriter(stream){AutoFlush=true};
            void Row(object row){string json=JsonSerializer.Serialize(row);writer.WriteLine(json);Console.WriteLine("PIPELINE "+json);}
            string[] sources=[Path.Combine(root,"mixed.mp4"),Path.Combine(root,"motion.mp4")];
            for(int i=0;i<sources.Length;i++)
            {
                var args=new List<string>{"-v","error","-xerror","-nostdin","-n","-f","lavfi","-i","testsrc2=s=1440x810:r=30:d=6","-f","lavfi","-i","sine=frequency=440:sample_rate=48000:duration=6","-map","0:v","-map","1:a"};
                if(i==0)args.AddRange(["-vf","drawbox=x=0:y=0:w=iw:h=ih:color=gray:t=fill:enable=between(t\\,2\\,4)"]);
                args.AddRange(["-c:v","libx264","-preset","veryfast","-b:v","2238750","-threads","4","-pix_fmt","yuv420p","-c:a","aac","-b:a","128k",sources[i]]);
                var made=await ProcessRunner.RunAsync(tools.Ffmpeg,args,ct);
                Check(made.ExitCode==0&&string.IsNullOrWhiteSpace(made.Error),"Fixture failed: "+made.Error);
            }
            var before=sources.Select(Hash).ToArray();var stamps=sources.Select(SourceStamp.Capture).ToArray();
            var version=(await ProcessRunner.RunAsync(tools.Ffmpeg,["-version"],ct)).Output.Split('\n')[0];
            Row(new{kind="environment",version,logicalProcessors=Environment.ProcessorCount,sourceSha=before,threads=4,frames=180});
            var plan=new Plan("Pipeline screen","libx264",810,1791000,0,"veryfast",false);
            BatchJob[] Jobs(string tag)=>sources.Select((src,i)=>new BatchJob(src,Path.Combine(root,tag+"-"+i+".mp4"),plan,stamps[i])).ToArray();
            var all=new List<(int Rep,bool Overlap,bool Combined,double Seconds)>();
            for(int rep=0;rep<4;rep++)
            {
                var observations=new Dictionary<(bool Overlap,bool Combined),(double Seconds,string[] Hashes)>();
                (bool Overlap,bool Combined)[] cells=[(false,false),(true,false),(true,true),(false,true)];
                // Balanced rotation: each cell occurs once in every order position.
                foreach(var cell in cells.Skip(rep).Concat(cells.Take(rep)))
                {
                    bool overlap=cell.Overlap,combined=cell.Combined;
                    var jobs=Jobs(rep+"-"+overlap+"-"+combined);
                    var sw=Stopwatch.StartNew();
                    var events=new System.Collections.Concurrent.ConcurrentQueue<(int Index,string Stage,double Seconds)>();
                    var result=await BatchEncoder.RunPipelineResearchAsync(tools,jobs,new Progress(x=>events.Enqueue((x.Index,x.Stage,sw.Elapsed.TotalSeconds))),ct,overlap,4,combinedValidation:combined);
                    double seconds=sw.Elapsed.TotalSeconds;
                    Check(result.Count==jobs.Length&&result.All(x=>x.Stage=="Complete"&&x.Report?.RequestedEncoderThreads==4&&x.Report.SingleDecodeValidation==combined),"Factorial completion and equal encoder request");
                    var hashes=jobs.Select(x=>Hash(x.Output)).ToArray();
                    for(int k=0;k<jobs.Length;k++)
                    {
                        await SingleDecodeScreen.ReferenceAsync(tools,jobs[k].Input,jobs[k].Output,1,ct);
                        await Encoder.ValidateAudioAsync(tools.Ffmpeg,jobs[k].Input,jobs[k].Output,ct);
                        Row(new{kind="job",rep,overlap,combined,index=k,sha=hashes[k],report=result[k].Report});
                        File.Delete(jobs[k].Output);
                    }
                    Check(sources.Select(Hash).SequenceEqual(before),"Source changed");
                    observations.Add(cell,(seconds,hashes));all.Add((rep,overlap,combined,seconds));
                    Row(new{kind="trial",rep,overlap,combined,seconds,events=events.Select(x=>new{x.Index,x.Stage,x.Seconds})});
                }
                var a=observations[(false,false)];
                Check(observations.Values.All(v=>v.Hashes.SequenceEqual(a.Hashes)),"Factorial changed output bytes");
                foreach(bool combined in new[]{false,true})
                {
                    var serial=observations[(false,combined)];var parallel=observations[(true,combined)];
                    Row(new{kind="pair",rep,combined,exact=true,reduction=1-parallel.Seconds/serial.Seconds});
                }
                var b=observations[(true,false)].Seconds;var c=observations[(false,true)].Seconds;var e=observations[(true,true)].Seconds;
                Row(new{kind="factorial",rep,exact=true,baseline=a.Seconds,overlap=b,combined=c,both=e,overlapReduction=1-b/a.Seconds,combinedReduction=1-c/a.Seconds,bothReduction=1-e/a.Seconds,interactionSeconds=e-b-c+a.Seconds});
            }
            foreach(var cell in all.GroupBy(x=>(x.Overlap,x.Combined)))
            {
                var reductions=cell.Select(x=>1-x.Seconds/all.Single(a=>a.Rep==x.Rep&&!a.Overlap&&!a.Combined).Seconds).Order().ToArray();
                double median=(reductions[1]+reductions[2])/2;
                Row(new{kind="factorial-summary",overlap=cell.Key.Overlap,combined=cell.Key.Combined,pairs=reductions.Length,median,min=reductions[0],max=reductions[^1],screeningGate=median>=.15});
            }
            // Pre-cancel and per-item failure return all permits and terminal results.
            using(var stopped=new CancellationTokenSource())
            {
                stopped.Cancel();var jobs=Jobs("pre-cancel");
                var rows=await BatchEncoder.RunPipelineResearchAsync(tools,jobs,new Progress(_=>{}),stopped.Token,true,4);
                Check(rows.All(x=>x.Stage=="Canceled")&&jobs.All(x=>!File.Exists(x.Output)),"Pre-cancel");
            }
            var invalid=Jobs("failure");invalid[0]=invalid[0] with{Plan=plan with{Height=809}};
            var failed=await BatchEncoder.RunPipelineResearchAsync(tools,invalid,new Progress(_=>{}),ct,true,4);
            Check(failed[0].Stage=="Failed"&&!File.Exists(invalid[0].Output)&&failed[1].Stage=="Complete","Failed encoder releases lease");
            File.Delete(invalid[1].Output);
            using(var cancel=CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                var jobs=Jobs("active-cancel");
                var rows=await BatchEncoder.RunPipelineResearchAsync(tools,jobs,new Progress(x=>{if(x.Stage=="Waiting for validation")cancel.Cancel();}),cancel.Token,true,4);
                Check(rows.All(x=>x.Stage=="Canceled")&&jobs.All(x=>!File.Exists(x.Output)),"Cancel before verification publication");
            }
            var mismatch=Jobs("device-mismatch");
            var refused=await BatchEncoder.RunPipelineResearchAsync(tools,mismatch,new Progress(_=>{}),ct,true,backend:"hevc_qsv",resident:true,fast:true);
            Check(refused.All(x=>x.Stage=="Failed")&&mismatch.All(x=>!File.Exists(x.Output)),"Device family mismatch refuses without fallback");
            bool rejectedQueue=false;
            try{await BatchEncoder.RunHardwareTrialAsync(tools,mismatch,"hevc_qsv",new Progress(_=>{}),ct,overlap:true,resident:true,fast:true);}catch(ArgumentException){rejectedQueue=true;}
            Check(rejectedQueue&&mismatch.All(x=>!File.Exists(x.Output)),"Public GPU trial rejects entire mismatched queue before admission");
            bool autoRejected=false;
            try{await BatchEncoder.RunHardwareTrialAsync(tools,mismatch,"hevc_qsv",new Progress(_=>{}),ct,autoResident:true);}catch(ArgumentException){autoRejected=true;}
            Check(autoRejected&&mismatch.All(x=>!File.Exists(x.Output)),"Automatic GPU path cannot bypass mismatched codec gate");
            bool conflict=false;
            try{await BatchEncoder.RunPipelineResearchAsync(tools,Jobs("conflict"),new Progress(_=>{}),ct,false,backend:"h264_qsv",resident:true,autoResident:true);}catch(ArgumentException){conflict=true;}
            Check(conflict,"Explicit and automatic resident paths cannot coexist");
            Check(sources.Select(Hash).SequenceEqual(before)&&!Directory.EnumerateFileSystemEntries(root,".vanta-*").Any(),"Source identity and staging cleanup");
            Row(new{kind="controls",preCancel=true,activeCancel=true,failureRecovery=true,deviceMismatch=true,sourceUnchanged=true});
        }
        finally{Directory.Delete(root,true);}
    }
}
