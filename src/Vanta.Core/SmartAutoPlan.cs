namespace Vanta.Core;

// Smart Auto contracts. Advice only: nothing here starts a process, touches the
// filesystem or overrides a validated plan. The caller still passes the chosen
// plan through PlanRules and the ordinary validation and publication gates.
public static class SmartAutoTiers
{
    public static IReadOnlyList<string> Names{get;}=Array.AsReadOnly(new[]{"Quality","Balanced","Compact"});
}

// Resource and recommendation context shared by every job in one batch.
// MemoryModel is the measured admission model; null uses the Linux fit until
// the owner's Windows pipeline is calibrated. HardwareBackend is an explicit
// device choice, never guessed; it keeps the existing hardware policy
// (matching codec family, medium placeholder, automatic encoder threads) and
// gives no silent CPU fallback.
public sealed record SmartAutoContext(int LogicalCores,long AvailableMemoryBytes,IReadOnlyCollection<string> AvailableCodecs,string Tier="Balanced",string? PreferredCodec=null,string SharedPreset="medium",string? HardwareBackend=null,int ProbeVersion=ProbeCache.CurrentProbeVersion,MemoryModel? MemoryModel=null);

// ProbeWindowBitsPerSecond is null until a caller has measured the three
// windows (or a stamped ProbeCache entry supplies them).
public sealed record SmartAutoJobInput(string Path,MediaInfo Media,SourceStamp Stamp,IReadOnlyList<double>? ProbeWindowBitsPerSecond=null);

public enum SmartAutoProbeOutcome{Required,Measured,Cached,SkippedShort,SkippedAlreadyOptimal,SkippedNoPlan}
public enum SmartAutoRateBasis{PlannerPlan,ProbeMedian}

public sealed record SmartAutoJobPlan(string Key,Plan? Plan,SmartResourcePlan Resources,SmartAutoProbeOutcome Probe,ProbeEstimate? Estimate,IReadOnlyList<double> ProbeWindowStarts,SmartAutoRateBasis? RateBasis,bool FromCache,bool AlreadyOptimal,int? EncoderThreads,string Detail)
{
    public bool Reliable=>Estimate?.Reliable==true;
}

public sealed record SmartAutoBatchRequest(SmartAutoContext Context,IReadOnlyList<SmartAutoJobInput> Jobs,ProbeCache? Cache=null);

// TotalEncoderThreads is the value handed to BatchEncoder.RunAsync together
// with Parallelism; it is null on the explicit hardware path, which requires
// automatic encoder threads.
public sealed record SmartAutoBatchPlan(IReadOnlyList<SmartAutoJobPlan> Jobs,int Parallelism,int? TotalEncoderThreads,string? HardwareBackend);
