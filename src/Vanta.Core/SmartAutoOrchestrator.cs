namespace Vanta.Core;

// Single entry point that joins the Smart Auto pieces: measured memory and
// core admission (SmartResourcePlanner), the duration/confidence probe gate
// (ThreePointProbe), stamped probe reuse (ProbeCache), the existing tier
// planner and thread budget, and the explicit hardware policy. Pure advice:
// the caller measures memory and probe windows and runs the encode.
public static class SmartAutoOrchestrator
{
    public static SmartAutoJobPlan PlanJob(SmartAutoContext context,SmartAutoJobInput job,int pendingJobs,ProbeCache? cache=null)
    {
        Validate(context,job);
        string path=Path.GetFullPath(job.Path);
        var media=job.Media;
        double sourceRate=media.VideoStreamRate??(media.Bytes-media.CopiedAudioBytes)*8/media.VideoDuration;
        bool knownFps=double.IsFinite(media.Fps)&&media.Fps>0;
        double density=knownFps&&double.IsFinite(sourceRate)&&sourceRate>0?sourceRate/(media.Width*(double)media.Height*media.Fps):0;
        if(!double.IsFinite(density)||density<0)density=0;
        var resources=SmartResourcePlanner.Plan(new SmartResourceInput(context.LogicalCores,context.AvailableMemoryBytes,media.Width,media.Height,pendingJobs,density),context.MemoryModel);
        var basePlan=BatchPlanSelection.Resolve(media,context.AvailableCodecs,context.Tier,context.PreferredCodec,manual:null,sharedPreset:context.SharedPreset);
        if(context.HardwareBackend is not null&&basePlan is not null)
            HardwareEncoderPolicy.Validate(context.HardwareBackend,basePlan,split:false,crf:null,threads:null);
        int? encoderThreads=context.HardwareBackend is null?resources.EncoderThreadsPerJob:null;
        if(encoderThreads is int threads)ThreadBudget.ValidateEncoder(threads,split:false);
        string key=ProbeCache.KeyFor(path,job.Stamp,context.ProbeVersion);
        var starts=ThreePointProbe.WindowStarts(media.VideoDuration);
        bool alreadyOptimal=knownFps&&resources.LowSavingsWarning;
        if(basePlan is null)
            return new(key,null,resources,SmartAutoProbeOutcome.SkippedNoPlan,null,Array.Empty<double>(),null,false,alreadyOptimal,encoderThreads,"No executable plan for the available codecs.");
        if(alreadyOptimal)
            return new(key,basePlan,resources,SmartAutoProbeOutcome.SkippedAlreadyOptimal,null,starts,SmartAutoRateBasis.PlannerPlan,false,true,encoderThreads,"Source is already lean; probe skipped.");
        if(starts.Count==0)
            return new(key,basePlan,resources,SmartAutoProbeOutcome.SkippedShort,null,starts,SmartAutoRateBasis.PlannerPlan,false,false,encoderThreads,$"Video shorter than the {ThreePointProbe.MinDurationSeconds:0} s probe gate; planner plan kept.");
        IReadOnlyList<double>? windows=job.ProbeWindowBitsPerSecond;
        bool fromCache=false;
        if(windows is null&&cache is not null&&cache.TryGet(path,job.Stamp,out var entry,context.ProbeVersion))
        {
            windows=entry.WindowBitsPerSecond;fromCache=true;
        }
        if(windows is null)
            return new(key,basePlan,resources,SmartAutoProbeOutcome.Required,null,starts,SmartAutoRateBasis.PlannerPlan,false,false,encoderThreads,"Three-point probe required.");
        if(windows.Count!=3||windows.Any(v=>!double.IsFinite(v)||v<=0))
            throw new ArgumentException("Probe windows must be three positive finite rates.",nameof(job));
        var estimate=ThreePointProbe.Estimate(windows);
        if(cache is not null&&!fromCache)cache.Put(path,job.Stamp,windows,probeVersion:context.ProbeVersion);
        var outcome=fromCache?SmartAutoProbeOutcome.Cached:SmartAutoProbeOutcome.Measured;
        if(!estimate.Reliable)
        {
            string why=estimate.MedianBitsPerSecond<ThreePointProbe.MinReliableBitsPerSecond
                ?$"Probe median {estimate.MedianBitsPerSecond/1000:0} kbit/s is below the {ThreePointProbe.MinReliableBitsPerSecond/1000:0} kbit/s reliability floor"
                :$"Probe spread {estimate.SpreadRatio:0.00} exceeds {ThreePointProbe.MaxReliableSpread:0.0}";
            return new(key,basePlan,resources,outcome,estimate,starts,SmartAutoRateBasis.PlannerPlan,fromCache,false,encoderThreads,$"{why}; planner plan kept.");
        }
        long rate=Math.Clamp((long)Math.Round(estimate.MedianBitsPerSecond,MidpointRounding.AwayFromZero),PlanRules.MinimumVideoRate,PlanRules.MaximumVideoRate);
        var probed=basePlan with{VideoBitsPerSecond=rate};
        PlanRules.Validate(probed,media);
        return new(key,probed,resources,outcome,estimate,starts,SmartAutoRateBasis.ProbeMedian,fromCache,false,encoderThreads,"Probe median applied to the tier plan.");
    }

    // Every job is planned against the same queue depth and one shared cache,
    // so a repeated source in the queue hits the stamp entry instead of a second
    // probe. The batch runs at the most conservative admission any job reported:
    // one memory-limited job serializes the queue, and the shared encoder thread
    // request is the smallest per-job advice so every job's memory bound holds.
    public static SmartAutoBatchPlan PlanBatch(SmartAutoBatchRequest request)
    {
        if(request is null)throw new ArgumentNullException(nameof(request));
        if(request.Jobs is null||request.Jobs.Count==0)throw new ArgumentException("At least one job is required.",nameof(request));
        var jobs=request.Jobs.ToArray();
        var plans=new SmartAutoJobPlan[jobs.Length];
        for(int i=0;i<jobs.Length;i++)plans[i]=PlanJob(request.Context,jobs[i],jobs.Length,request.Cache);
        int parallelism=plans.Min(p=>p.Resources.ParallelJobs);
        int? totalThreads=null;
        if(request.Context.HardwareBackend is null)
        {
            int perJob=plans.Min(p=>p.EncoderThreads??0);
            if(perJob<1)throw new InvalidOperationException("A batch job has no encoder thread advice.");
            int total=perJob*parallelism;
            ThreadBudget.ValidateEncoder(total,split:false);
            if(ThreadBudget.PerJob(total,parallelism)!=perJob)throw new InvalidOperationException("Thread budget does not divide to the per-job advice.");
            totalThreads=total;
        }
        return new(Array.AsReadOnly(plans),parallelism,totalThreads,request.Context.HardwareBackend);
    }

    private static void Validate(SmartAutoContext context,SmartAutoJobInput job)
    {
        if(context is null)throw new ArgumentNullException(nameof(context));
        if(job is null)throw new ArgumentNullException(nameof(job));
        if(string.IsNullOrWhiteSpace(job.Path))throw new ArgumentException("Job path is required.",nameof(job));
        if(job.Media is null)throw new ArgumentException("Media info is required.",nameof(job));
        if(job.Stamp is null)throw new ArgumentException("Source stamp is required.",nameof(job));
        PlanRules.ValidateSource(job.Media);
        if(job.Stamp.Bytes!=job.Media.Bytes)throw new ArgumentException("Source stamp does not match the media size.",nameof(job));
        if(context.AvailableCodecs is null)throw new ArgumentException("Available codecs are required.",nameof(context));
        if(!SmartAutoTiers.Names.Contains(context.Tier))throw new ArgumentException("Tier must be Quality, Balanced or Compact.",nameof(context));
        if(!PlanRules.Presets.Contains(context.SharedPreset))throw new ArgumentException("Invalid shared preset.",nameof(context));
        if(context.PreferredCodec is not null&&!PlanRules.Codecs.Contains(context.PreferredCodec))throw new ArgumentException("Unsupported recommendation codec.",nameof(context));
        if(context.ProbeVersion!=ProbeCache.CurrentProbeVersion)throw new ArgumentOutOfRangeException(nameof(context),"Unknown probe version.");
        if(context.HardwareBackend is not null)_=HardwareEncoderPolicy.SoftwareFamily(context.HardwareBackend);
    }
}
