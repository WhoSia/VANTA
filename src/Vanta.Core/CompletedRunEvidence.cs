using System.Reflection;
using System.Text.Json;
namespace Vanta.Core;

// Explicit, local, path-free performance evidence. No filesystem access,
// hashes, host identifiers, source names, upload, or automatic telemetry.
// Serialize an allowlist rather than the full report/plan/toolchain objects.
public static class CompletedRunEvidence
{
    public static string Json(MediaInfo source,EncodeReport report,string? toolVersion,bool experimentalSplit)
    {
        var plan=report.AppliedPlan;
        string? build=typeof(EncodeReport).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var payload=new
        {
            schema=1,
            scope="single completed compression; source identity and playback must be confirmed separately",
            build,
            ffmpegVersion=toolVersion,
            logicalProcessors=Environment.ProcessorCount,
            source=new {source.Codec,source.Width,source.Height,source.Fps,source.Seconds,source.AudioTracks,bytes=report.InputBytes},
            settings=new {codec=plan?.Codec,height=plan?.Height,videoBitsPerSecond=plan?.VideoBitsPerSecond,preset=plan?.Preset,requestedEncoderThreads=report.RequestedEncoderThreads,experimentalSplit},
            execution=new {hardwareEncoder=report.HardwareEncoder,gpuResident=report.GpuResident,hardwarePreset=report.HardwarePreset,qsvAsyncDepth=report.QsvAsyncDepth,singleDecodeValidation=report.SingleDecodeValidation,interleavedAudioPeakPending=report.InterleavedAudioPeakPending,interleavedAudioFallbackUsed=report.InterleavedAudioFallbackUsed},
            seconds=new {preparation=report.Preparation.TotalSeconds,encoding=report.Encoding.TotalSeconds,validation=report.Validation.TotalSeconds,publication=report.Publication.TotalSeconds,total=report.Total.TotalSeconds,hardwareQualification=report.HardwareQualification.TotalSeconds,validationAdmissionWait=report.ValidationAdmissionWait.TotalSeconds,outputProbe=report.OutputProbe.TotalSeconds,timeline=report.TimelineCheck.TotalSeconds,audioHash=report.AudioHashCheck.TotalSeconds,fullDecode=report.FullDecode.TotalSeconds,concurrentTimelineDecode=report.ConcurrentTimelineDecode?.TotalSeconds},
            outputBytes=report.OutputBytes
        };
        return JsonSerializer.Serialize(payload,new JsonSerializerOptions{WriteIndented=true});
    }
}
