namespace Vanta.Core;

public static class OutputNames
{
    public static string Suggest(string input,ISet<string>? reserved=null,string? destinationDirectory=null)
    {
        input=Path.GetFullPath(input);
        var dir=destinationDirectory is null?Path.GetDirectoryName(input)!:Path.GetFullPath(destinationDirectory);
        if(!Directory.Exists(dir))throw new DirectoryNotFoundException(dir);
        var stem=Path.GetFileNameWithoutExtension(input)+"_vanta";
        for(int i=1;i<=10000;i++)
        {
            var path=Path.Combine(dir,stem+(i==1?"":$"_{i}")+".mp4");
            if(!File.Exists(path)&&!Directory.Exists(path)&&(reserved is null||!reserved.Contains(path))&&!string.Equals(path,input,StringComparison.OrdinalIgnoreCase))
            {
                reserved?.Add(path);
                return path;
            }
        }
        throw new IOException("No available output filename.");
    }
}
public sealed record BatchJob(string Input,string Output,Plan Plan,SourceStamp? ExpectedSource=null,CancellationToken JobCancellation=default);
public sealed record BatchUpdate(int Index,string Stage,double? Fraction,string? Detail=null,EncodeReport? Report=null)
{
    public JobPhase Phase => JobPhaseRules.FromStage(Stage);
    public VerificationPhase? Verification {get;init;}
    public long? VideoFramesCompared {get;init;}
}
public static class BatchEncoder
{
    public static Task<IReadOnlyList<BatchUpdate>> RunAsync(Toolchain tools,IReadOnlyList<BatchJob> jobs,int parallelism,IProgress<BatchUpdate> progress,CancellationToken ct=default,int? totalEncoderThreads=null)
        =>RunCoreAsync(tools,jobs,parallelism,progress,ct,totalEncoderThreads,false);
    // Explicit opt-in preview, never selected by ordinary RunAsync. Keeps all
    // publication/source guards and strict full decoded timestamp checks.
    public static Task<IReadOnlyList<BatchUpdate>> RunAcceleratedVerificationPreviewAsync(Toolchain tools,IReadOnlyList<BatchJob> jobs,int parallelism,IProgress<BatchUpdate> progress,CancellationToken ct=default,int? totalEncoderThreads=null)
        =>RunCoreAsync(tools,jobs,parallelism,progress,ct,totalEncoderThreads,false,combinedValidation:true);
    // Same admission and thread requests as the production two-worker policy;
    // only the verifier changes. Research-only until paired evidence supports it.
    internal static Task<IReadOnlyList<BatchUpdate>> RunParallelCombinedResearchAsync(Toolchain tools,IReadOnlyList<BatchJob> jobs,IProgress<BatchUpdate> progress,CancellationToken ct,int totalEncoderThreads)
        =>RunCoreAsync(tools,jobs,2,progress,ct,totalEncoderThreads,false,combinedValidation:true);
    internal static Task<IReadOnlyList<BatchUpdate>> RunAdaptiveResearchAsync(Toolchain tools,IReadOnlyList<BatchJob> jobs,int parallelism,IProgress<BatchUpdate> progress,int totalEncoderThreads,CancellationToken ct)
        =>RunCoreAsync(tools,jobs,parallelism,progress,ct,totalEncoderThreads,true);
    internal static Task<IReadOnlyList<BatchUpdate>> RunGatedResearchAsync(Toolchain tools,IReadOnlyList<BatchJob> jobs,IProgress<BatchUpdate> progress,int totalEncoderThreads,CancellationToken ct)
        =>RunCoreAsync(tools,jobs,2,progress,ct,totalEncoderThreads,false,true);
    // Explicit device trial only: preserve each job's codec family, height and rate.
    // Reject mixed families up front, rather than partially publishing a mismatched queue.
    public static Task<IReadOnlyList<BatchUpdate>> RunHardwareTrialAsync(Toolchain tools,IReadOnlyList<BatchJob> jobs,string backend,IProgress<BatchUpdate> progress,CancellationToken ct=default,bool overlap=false,bool resident=false,bool fast=false,bool autoResident=false)
    {
        // The family gate and queue execution must see the same job set.
        jobs = jobs.ToArray();
        string family=HardwareEncoderPolicy.SoftwareFamily(backend);
        if(jobs.Any(j=>j.Plan.Codec!=family))throw new ArgumentException("All ready jobs must match the selected hardware codec.");
        return RunPipelineResearchAsync(tools,jobs,progress,ct,overlap,backend:backend,resident:resident,fast:fast,autoResident:autoResident);
    }
    // Explicit combined verification for the same qualified device path. The
    // queue retains the existing admission limits and no CPU fallback contract.
    public static Task<IReadOnlyList<BatchUpdate>> RunHardwareVerificationPreviewAsync(Toolchain tools,IReadOnlyList<BatchJob> jobs,string backend,IProgress<BatchUpdate> progress,CancellationToken ct=default,bool overlap=false,bool resident=false,bool fast=false,bool autoResident=false)
    {
        // The family gate and queue execution must see the same job set.
        jobs = jobs.ToArray();
        string family=HardwareEncoderPolicy.SoftwareFamily(backend);
        if(jobs.Any(j=>j.Plan.Codec!=family))throw new ArgumentException("All ready jobs must match the selected hardware codec.");
        return RunPipelineResearchAsync(tools,jobs,progress,ct,overlap,backend:backend,resident:resident,fast:fast,autoResident:autoResident,hardwareCombinedVerification:true);
    }
    // Explicit research only. At most two in-flight jobs, one encoder (including
    // device qualification) and one verifier. No automatic backend fallback.
    internal static Task<IReadOnlyList<BatchUpdate>> RunPipelineResearchAsync(Toolchain tools,IReadOnlyList<BatchJob> jobs,IProgress<BatchUpdate> progress,CancellationToken ct,bool overlap,int? threads=null,string? backend=null,bool resident=false,bool fast=false,bool autoResident=false,bool combinedValidation=false,bool hardwareCombinedVerification=false)
    {
        if(autoResident&&resident)throw new ArgumentException("Choose automatic or required resident mode, not both.");
        if(combinedValidation&&backend is not null)throw new ArgumentException("Combined pipeline factorial requires CPU encoding.");
        if(hardwareCombinedVerification&&(backend is null||combinedValidation))throw new ArgumentException("Hardware combined verification requires an explicit GPU only.");
        if(backend is not null)
        {
            _=HardwareEncoderPolicy.SoftwareFamily(backend);
            HardwareEncoderPolicy.ValidateFast(backend,fast);
            if(resident)HardwareEncoderPolicy.ValidateResident(backend);
            if(threads.HasValue)throw new ArgumentException("Device trials require automatic threads.");
        }
        else if(resident||fast||autoResident)throw new ArgumentException("Device options require an explicit backend.");
        return RunCoreAsync(tools,jobs,overlap?2:1,progress,ct,threads,false,overlap,overlap,backend,resident,fast,autoResident,combinedValidation,hardwareCombinedVerification);
    }
    private static async Task<IReadOnlyList<BatchUpdate>> RunCoreAsync(Toolchain tools,IReadOnlyList<BatchJob> jobs,int parallelism,IProgress<BatchUpdate> progress,CancellationToken ct,int? totalEncoderThreads,bool adaptive,bool serializeValidation=false,bool stagePipeline=false,string? backend=null,bool resident=false,bool fast=false,bool autoResident=false,bool combinedValidation=false,bool hardwareCombinedVerification=false)
    {
        if(parallelism is <1 or >2)throw new ArgumentOutOfRangeException(nameof(parallelism));
        // IReadOnlyList does not guarantee that its backing collection is immutable.
        // Freeze the queue before admission, collision checks, or any callback.
        jobs = jobs.ToArray();
        var jobThreads=ThreadBudget.PerJob(totalEncoderThreads,stagePipeline?1:parallelism);
        using var encoderGate=stagePipeline?new SemaphoreSlim(1,1):null;
        using var validationGate=serializeValidation?new SemaphoreSlim(1,1):null;
        var allocator=adaptive?new BatchThreadAllocator(totalEncoderThreads!.Value,parallelism,jobs.Count):null;
        var inputs=jobs.Select(j=>Path.GetFullPath(j.Input)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var outputs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var j in jobs)
        {
            var path=Path.GetFullPath(j.Output);
            if(inputs.Contains(path)||!outputs.Add(path))throw new ArgumentException("Batch output overlaps an input or another output.");
        }
        var terminal=new BatchUpdate?[jobs.Count];
        var observer = AdvisoryProgress<BatchUpdate>.Wrap(progress);
        void Notify(BatchUpdate update) => observer?.Report(update);
        void Finish(BatchUpdate update)
        {
            terminal[update.Index]=update;
            Notify(update);
        }
        try
        {
            await Parallel.ForEachAsync(Enumerable.Range(0,jobs.Count),new ParallelOptions{MaxDegreeOfParallelism=parallelism,CancellationToken=ct},async (i,token)=>
            {
                var j=jobs[i];
                using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,j.JobCancellation);
                var jobToken=linked.Token;
                EncodeReport report;
                try
                {
                    jobToken.ThrowIfCancellationRequested();
                    using var lease=allocator?.Acquire();
                    Notify(new(i,"Preparing",null));
                    var forwarded=new InlineProgress(x=>
                    {
                        if(x.Stage!="Complete")Notify(new BatchUpdate(i,x.Stage,x.Fraction){Verification=x.Verification,VideoFramesCompared=x.VideoFramesCompared});
                    });
                    if(backend is not null)
                        report=await Encoder.EncodeHardwareTrialCoreAsync(tools,j.Input,j.Output,j.Plan,backend,jobToken,forwarded,j.ExpectedSource,resident,fast,null,encoderGate,validationGate,autoResident,acceleratedVerification:hardwareCombinedVerification);
                    else
                    {
                        if(encoderGate is not null)Notify(new(i,"Waiting for encoder",null));
                        using var encodeLease=await ValidationLease.EnterAsync(encoderGate,jobToken);
                        report=await Encoder.EncodeResearchAsync(tools.Ffmpeg,tools.Ffprobe,j.Input,j.Output,j.Plan,jobToken,forwarded,encoderThreads:lease?.Count??jobThreads,expectedSource:j.ExpectedSource,validationGate:validationGate,encodeLease:encodeLease,autoCombinedValidation:combinedValidation);
                    }
                }
                catch(OperationCanceledException) when(jobToken.IsCancellationRequested){Finish(new(i,"Canceled",null));return;}
                catch(Exception ex){Finish(new(i,"Failed",null,ex.Message));return;}
                Finish(new(i,"Complete",1,$"{report.OutputBytes/1e6:F2} MB · {1-report.OutputBytes/(double)report.InputBytes:P1} actual savings · {report.Total.TotalSeconds:F1}s (encoding {report.Encoding.TotalSeconds:F1}s, validation {report.Validation.TotalSeconds:F1}s)",report));
            });
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){}
        // All workers have joined. Jobs never started due to cancellation still get one terminal result.
        for(int i=0;i<terminal.Length;i++)
            if(terminal[i] is null)Finish(new(i,"Canceled",null));
        return Array.AsReadOnly(terminal.Select(x=>x!).ToArray());
    }
    private sealed class InlineProgress(Action<EncodeProgress> report):IProgress<EncodeProgress>
    {
        public void Report(EncodeProgress value)=>report(value);
    }
}