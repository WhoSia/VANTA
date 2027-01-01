namespace Vanta.Core;

// Pure advice for batch admission. Inputs are measured by the caller. The
// planner never selects a GPU, starts a process, or overrides a validated plan;
// every existing gate still applies to the work it admits.
public sealed record SmartResourceInput(int LogicalCores,long AvailableMemoryBytes,int Width,int Height,int PendingJobs,double BitsPerPixelPerFrame);

// Peak encoder memory model: base + pixels × (per-pixel + per-extra-thread × (threads-1)).
// MeasuredLinuxX264 comes from docs/research/smart-auto/measure.py on Linux ffmpeg
// with libx264 (720p–4K, 1–2 threads). It is not calibrated for VANTA's Windows
// pipeline; recalibrate before relying on it for admission.
public sealed record MemoryModel(long BaseBytes,double BytesPerPixel,double BytesPerPixelPerExtraThread)
{
    public static MemoryModel MeasuredLinuxX264 { get; } = new(81L * 1024 * 1024, 157, 20);

    public long PeakBytes(int width,int height,int threads)
    {
        if(threads is < 1 or > ThreadBudget.Maximum)throw new ArgumentOutOfRangeException(nameof(threads));
        double pixels=(double)width*height;
        return BaseBytes+(long)Math.Ceiling(pixels*(BytesPerPixel+BytesPerPixelPerExtraThread*(threads-1)));
    }
}

public enum SmartResourceReason{TwoJobsFit,SingleJob,MemoryLimitedParallelism,MemoryLimitedThreads,InsufficientMemory}

public sealed record SmartResourcePlan(int ParallelJobs,int EncoderThreadsPerJob,long EstimatedPeakBytesPerJob,SmartResourceReason Reason,bool LowSavingsWarning);

public static class SmartResourcePlanner
{
    // Same 1–2 admission cap as BatchThreadAllocator.
    public const int MaxParallelJobs=2;
    // Uncalibrated heuristic: keep a quarter of available memory free.
    public const double MemoryHeadroom=0.75;
    // Uncalibrated heuristic: below this, the source is treated as already lean.
    public const double LeanBitsPerPixelPerFrame=0.03;

    public static SmartResourcePlan Plan(SmartResourceInput input,MemoryModel? model=null)
    {
        Validate(input);
        model??=MemoryModel.MeasuredLinuxX264;
        int cap=Math.Min(input.LogicalCores,ThreadBudget.Maximum);
        long budget=(long)(input.AvailableMemoryBytes*MemoryHeadroom);
        bool lean=input.BitsPerPixelPerFrame<LeanBitsPerPixelPerFrame;
        bool wantsParallel=input.PendingJobs>=MaxParallelJobs&&input.LogicalCores>=MaxParallelJobs;
        if(wantsParallel)
        {
            int perJob=cap/MaxParallelJobs;
            long peak=model.PeakBytes(input.Width,input.Height,perJob);
            if(MaxParallelJobs*peak<=budget)
                return new(MaxParallelJobs,perJob,peak,SmartResourceReason.TwoJobsFit,lean);
        }
        for(int threads=cap;threads>=1;threads--)
        {
            long peak=model.PeakBytes(input.Width,input.Height,threads);
            if(peak>budget)continue;
            var reason=threads<cap?SmartResourceReason.MemoryLimitedThreads
                :wantsParallel?SmartResourceReason.MemoryLimitedParallelism
                :SmartResourceReason.SingleJob;
            return new(1,threads,peak,reason,lean);
        }
        return new(1,1,model.PeakBytes(input.Width,input.Height,1),SmartResourceReason.InsufficientMemory,lean);
    }

    private static void Validate(SmartResourceInput input)
    {
        if(input.LogicalCores is < 1 or > 1024)throw new ArgumentOutOfRangeException(nameof(input),"Logical cores must be 1–1024.");
        if(input.AvailableMemoryBytes < 0)throw new ArgumentOutOfRangeException(nameof(input),"Available memory cannot be negative.");
        if(input.Width is < 2 or > 16384 || input.Height is < 2 or > 16384 || input.Width%2!=0 || input.Height%2!=0)
            throw new ArgumentOutOfRangeException(nameof(input),"Dimensions must be even values from 2 to 16384.");
        if(input.PendingJobs < 1)throw new ArgumentOutOfRangeException(nameof(input),"At least one pending job is required.");
        if(!double.IsFinite(input.BitsPerPixelPerFrame) || input.BitsPerPixelPerFrame < 0)
            throw new ArgumentOutOfRangeException(nameof(input),"Bits per pixel per frame must be finite and non-negative.");
    }
}
