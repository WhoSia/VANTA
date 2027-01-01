using System.Diagnostics;
namespace Vanta.Core;
internal enum MotionSearchMode { Default, Diamond, DiamondSubme1 }
public static class Encoder
{
    public static Task<EncodeReport> EncodeAsync(string ffmpeg,string ffprobe,string input,string output,Plan plan,CancellationToken ct=default,IProgress<EncodeProgress>? progress=null,bool experimentalSplit=false,int? encoderThreads=null,SourceStamp? expectedSource=null,VerificationTier verificationTier=VerificationTier.Full)
        =>EncodeResearchAsync(ffmpeg,ffprobe,input,output,plan,ct,progress,experimentalSplit,encoderThreads,expectedSource,verificationTier:verificationTier);
    // Explicit single-job device trial. No automatic backend selection or CPU fallback.
    // A successful tiny diagnostic is necessary, not sufficient; full validation still applies.
    public static Task<EncodeReport> EncodeHardwareTrialAsync(Toolchain tools,string input,string output,Plan plan,string backend,CancellationToken ct=default,IProgress<EncodeProgress>? progress=null,SourceStamp? expectedSource=null,bool gpuResident=false,bool fastHardware=false,int? qsvAsyncDepth=null,bool autoResident=false)
        =>EncodeHardwareTrialCoreAsync(tools,input,output,plan,backend,ct,progress,expectedSource,gpuResident,fastHardware,qsvAsyncDepth,null,null,autoResident);
    internal static async Task<EncodeReport> EncodeHardwareTrialCoreAsync(Toolchain tools,string input,string output,Plan plan,string backend,CancellationToken ct,IProgress<EncodeProgress>? progress,SourceStamp? expectedSource,bool gpuResident,bool fastHardware,int? qsvAsyncDepth,SemaphoreSlim? encoderGate,SemaphoreSlim? validationGate,bool autoResident=false,bool acceleratedVerification=false)
    {
        ct.ThrowIfCancellationRequested();
        progress = AdvisoryProgress<EncodeProgress>.Wrap(progress);
        if(autoResident&&(gpuResident||qsvAsyncDepth.HasValue))throw new ArgumentException("Automatic resident selection cannot be combined with an explicit resident path or async depth.");
        // Software presets do not map to hardware presets. Use backend defaults.
        var applied=plan with {Preset="medium"};
        HardwareEncoderPolicy.Validate(backend,applied,false,null,null);
        if(gpuResident)HardwareEncoderPolicy.ValidateResident(backend);
        HardwareEncoderPolicy.ValidateFast(backend,fastHardware);
        HardwareEncoderPolicy.ValidateAsyncDepth(backend,gpuResident,qsvAsyncDepth);
        input=Path.GetFullPath(input);output=Path.GetFullPath(output);
        if(string.Equals(input,output,StringComparison.OrdinalIgnoreCase)||OutputStaging.Occupied(output))
            throw new IOException("Output must be a new file");
        if(!string.Equals(Path.GetExtension(output),".mp4",StringComparison.OrdinalIgnoreCase)||!Directory.Exists(Path.GetDirectoryName(output)))
            throw new IOException("Choose a new MP4 in an existing folder.");
        var stamp=expectedSource??SourceStamp.Capture(input);
        stamp.RequireUnchanged(input);
        // Keep device qualification under the same exclusive admission as the encode.
        if(encoderGate is not null)progress?.Report(new("Waiting for encoder",null));
        using var encoderLease=await ValidationLease.EnterAsync(encoderGate,ct);
        var clock=Stopwatch.StartNew();
        progress?.Report(new("Qualifying hardware",null));
        var diagnostic=(await EncoderDiagnostics.CheckAsync(tools,[backend],ct)).Single();
        if(diagnostic.State!="Sample passed")
            throw new NotSupportedException(backend+" hardware qualification failed: "+diagnostic.State+" — "+diagnostic.Detail);
        stamp.RequireUnchanged(input);
        var qualification=clock.Elapsed;
        var report=await EncodeResearchAsync(tools.Ffmpeg,tools.Ffprobe,input,output,applied,ct,progress,
            expectedSource:stamp,researchHardwareEncoder:backend,gpuResident:gpuResident,fastHardware:fastHardware,qsvAsyncDepth:qsvAsyncDepth,validationGate:validationGate,encodeLease:encoderLease,autoResident:autoResident,qualifiedHardwareVerification:acceleratedVerification?VerificationRequest.Create(RequestedVerification.Automatic):null);
        return report with {HardwareQualification=qualification+report.HardwareQualification,Preparation=report.Preparation+qualification,Total=report.Total+qualification};
    }
    // Internal test entrypoint; public callers retain the existing two-part and serial-hash defaults.
    internal static async Task<EncodeReport> EncodeResearchAsync(string ffmpeg,string ffprobe,string input,string output,Plan plan,CancellationToken ct=default,IProgress<EncodeProgress>? progress=null,bool experimentalSplit=false,int? encoderThreads=null,SourceStamp? expectedSource=null,int splitSegments=2,int splitWorkers=2,bool parallelAudioHash=false,bool keyframeAligned=false,int? researchCrf=null,bool longestFirst=false,bool fusedAudioValidation=false,string? researchHardwareEncoder=null,bool parallelDecodeValidation=false,bool singleDecodeValidation=false,bool interleavedAudioValidation=false,SemaphoreSlim? validationGate=null,SourceClockSnapshot? sourceClockSnapshot=null,bool tenBitSdr=false,bool extendedAudioResearch=false,MotionSearchMode motionSearch=MotionSearchMode.Default,bool interleavedFallback=false,bool gpuResident=false,bool fastHardware=false,int? qsvAsyncDepth=null,ValidationLease? encodeLease=null,bool autoResident=false,bool autoCombinedValidation=false,VerificationRequest? qualifiedHardwareVerification=null,VerificationTier verificationTier=VerificationTier.Full)
    {
        var clock=Stopwatch.StartNew();
        ct.ThrowIfCancellationRequested();
        progress = AdvisoryProgress<EncodeProgress>.Wrap(progress);
        if(autoResident&&(researchHardwareEncoder is null||gpuResident||qsvAsyncDepth.HasValue))throw new ArgumentException("Automatic GPU path requires an explicit backend without a forced resident path or depth.");
        if(autoCombinedValidation&&(singleDecodeValidation||parallelDecodeValidation||fusedAudioValidation||parallelAudioHash||interleavedAudioValidation||interleavedFallback||experimentalSplit||researchHardwareEncoder is not null||tenBitSdr||extendedAudioResearch||motionSearch!=MotionSearchMode.Default))throw new ArgumentException("Automatic combined validation is isolated to ordinary CPU continuous research.");
        if(qualifiedHardwareVerification is not null&&(qualifiedHardwareVerification.Route!=RequestedVerification.Automatic||researchHardwareEncoder is null||experimentalSplit||researchCrf.HasValue||tenBitSdr||extendedAudioResearch||motionSearch!=MotionSearchMode.Default||autoCombinedValidation||singleDecodeValidation||parallelDecodeValidation||fusedAudioValidation||parallelAudioHash||interleavedAudioValidation||interleavedFallback||sourceClockSnapshot is not null))
            throw new ArgumentException("Qualified hardware verification requires continuous GPU ABR with automatic verification only.");
        if(!Enum.IsDefined(motionSearch))throw new ArgumentOutOfRangeException(nameof(motionSearch));
        if(motionSearch!=MotionSearchMode.Default&&(plan.Codec!="libx264"||plan.Preset!="veryfast"||experimentalSplit||researchCrf.HasValue||researchHardwareEncoder is not null||tenBitSdr||parallelDecodeValidation||singleDecodeValidation||fusedAudioValidation||parallelAudioHash||interleavedAudioValidation||extendedAudioResearch))
            throw new ArgumentException("Motion search research requires ordinary continuous H.264 veryfast ABR and baseline validation.");
        var verificationRequest=qualifiedHardwareVerification??VerificationRequest.FromLegacy(autoCombinedValidation,singleDecodeValidation,parallelDecodeValidation,interleavedAudioValidation,interleavedFallback,fusedAudioValidation,parallelAudioHash,experimentalSplit||researchHardwareEncoder is not null,sourceClockSnapshot is not null);
        verificationRequest=verificationRequest.WithTier(verificationTier);
        var executionRequest = EncodeExecutionRequest.FromLegacy(plan, split: experimentalSplit,
            threads: encoderThreads, crf: researchCrf, segments: splitSegments, workers: splitWorkers,
            keyframeAligned: keyframeAligned, longestFirst: longestFirst, motionSearch: motionSearch,
            backend: researchHardwareEncoder, resident: gpuResident, fast: fastHardware,
            asyncDepth: qsvAsyncDepth, autoResident: autoResident);
        return await EncodePreparedAsync(ffmpeg, ffprobe, input, output, plan, executionRequest,
            verificationRequest, expectedSource, sourceClockSnapshot, tenBitSdr, extendedAudioResearch,
            validationGate, encodeLease, progress, ct, clock);
    }

    private static async Task<EncodeReport> EncodePreparedAsync(string ffmpeg, string ffprobe,
        string input, string output, Plan plan, EncodeExecutionRequest request, VerificationRequest verificationRequest,
        SourceStamp? expectedSource, SourceClockSnapshot? sourceClockSnapshot, bool tenBitSdr,
        bool extendedAudioResearch, SemaphoreSlim? validationGate, ValidationLease? encodeLease,
        IProgress<EncodeProgress>? progress, CancellationToken ct, Stopwatch clock)
    {
        var mark = TimeSpan.Zero;
        TimeSpan Lap()
        {
            var now = clock.Elapsed;
            var elapsed = now - mark;
            mark = now;
            return elapsed;
        }
        ct.ThrowIfCancellationRequested();
        var hardware = request as EncodeExecutionRequest.Hardware;
        bool experimentalSplit = request is EncodeExecutionRequest.SegmentedCpu;
        bool gpuResident = hardware?.InputPath == HardwareInputPath.RequiredResident;
        input=Path.GetFullPath(input); output=Path.GetFullPath(output);
        // Reject every occupied destination before probing or encoding: an existing
        // folder or a dangling link would otherwise surface only at publication.
        if(string.Equals(input,output,StringComparison.OrdinalIgnoreCase)||OutputStaging.Occupied(output)) throw new IOException("Output must be a new file");
        if(!string.Equals(Path.GetExtension(output),".mp4",StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Only MP4 is supported in this prototype");
        // Hold a read-only handle across probing, encoding and validation.
        // FileShare.Read denies ordinary write/delete opens on Windows.
        using var sourceLease=new FileStream(input,FileMode.Open,FileAccess.Read,FileShare.Read);
        var stamp=SourceStamp.Capture(input);
        expectedSource?.RequireUnchanged(input);
        sourceClockSnapshot?.RequireMetadata(ffprobe,sourceLease);
        var details=await Probe.InspectResearchAsync(ffprobe,input,ct,tenBitSdr,extendedAudioResearch);
        stamp.RequireUnchanged(input);
        if(!details.Supported) throw new NotSupportedException(details.Reason);
        var source=details.Info;
        if(gpuResident&&(source.Codec is not ("h264" or "hevc")||details.PixelFormat!="yuv420p"))throw new NotSupportedException("Resident trial requires 8-bit 4:2:0 AVC/HEVC input.");
        if(tenBitSdr&&(details.PixelFormat!="yuv420p10le"||plan.Codec!="libx265"||experimentalSplit||hardware is not null||plan.Height!=source.Height))
            throw new NotSupportedException("10-bit SDR research requires full-resolution continuous software HEVC.");
        bool extendedAudio=details.Audio.Any(a=>a.Codec!="aac");
        if(extendedAudio&&experimentalSplit)throw new NotSupportedException("Extended audio copy requires continuous encoding.");
        var verification=VerificationPolicy.Resolve(verificationRequest,extendedAudio,source.AudioTracks);
        PlanRules.Validate(plan,source);
        string? residentCheck=null;TimeSpan residentQualification=TimeSpan.Zero;
        if(hardware?.InputPath == HardwareInputPath.Automatic)
        {
            var probeClock=Stopwatch.StartNew();
            progress?.Report(new("Checking GPU path",null));
            // The source is already inspected and leased. Reuse the exact metadata,
            // rather than starting another probe and reopening the source.
            residentCheck=await ResidentQualification.CheckPreparedAsync(ffmpeg,ffprobe,input,details,plan,hardware.Backend,stamp,hardware.Fast,ct);
            ct.ThrowIfCancellationRequested();stamp.RequireUnchanged(input);
            gpuResident=residentCheck=="Sample passed";
            residentQualification=probeClock.Elapsed;
            progress?.Report(new(gpuResident?"GPU resident selected":"GPU encoder selected",null));
        }
        var dir=Path.GetDirectoryName(output)!;
        // ABR estimate only; CRF research has no bitrate-derived size contract.
        using var reservation=request.ResearchCrf.HasValue?null:ScratchBudget.Shared.Reserve(dir,plan.EstimateBytes(source),experimentalSplit);
        using var staging=new OutputStaging(output);
        var temp=staging.Path;
        IEncodeExecution execution = request switch
        {
            EncodeExecutionRequest.ContinuousCpu cpu => new ContinuousExecution(ffmpeg,
                cpu.Command(input, plan, source.Height, tenBitSdr), source.Seconds),
            EncodeExecutionRequest.SegmentedCpu split => new SegmentedExecution(ffmpeg, ffprobe, input,
                details, plan, split.EncoderThreads, split.Segments, split.Workers, split.KeyframeAligned,
                split.ResearchCrf, split.LongestFirst),
            EncodeExecutionRequest.Hardware device => new ContinuousExecution(ffmpeg,
                device.Command(input, plan, source.Codec, source.Height, gpuResident), source.Seconds),
            _ => throw new InvalidOperationException("Unknown execution request.")
        };
        var preparation=Lap();
        {
            // x265 stats paths use encoder-specific escaping; keep two-pass disabled until tested.
            if(plan.TwoPass) throw new NotSupportedException("Two-pass encoding is pending Windows path and timing validation");
            await execution.ExecuteAsync(temp,progress,ct);
            var encoding=Lap();
            TimeSpan admissionWait=TimeSpan.Zero;
            if(validationGate is not null)progress?.Report(new("Waiting for validation",null));
            // The child has exited and its staging output is closed. Release only
            // encoder admission, retaining the source lease and scratch reservation.
            encodeLease?.Dispose();
            using var validationLease=await ValidationLease.EnterAsync(validationGate,ct);
            if(validationGate is not null)admissionWait=Lap();
            void VerifyPhase(VerificationPhase phase)=>progress?.Report(new EncodeProgress("Validating",null){Verification=phase});
            var measured=await OutputVerifier.VerifyAsync(ffmpeg,ffprobe,input,temp,plan,details,verification,tenBitSdr,extendedAudioResearch,sourceClockSnapshot,VerifyPhase,Lap,ct,
                progress is null ? null : (phase,count) => progress.Report(new EncodeProgress("Validating",null){Verification=phase,VideoFramesCompared=count}));
            VerifyPhase(VerificationPhase.Publishing);
            var bytes=staging.Publish(input,stamp,ct);
            var publication=Lap();
            var report=new EncodeReport(preparation,encoding,measured.OutputProbe,measured.Timeline,measured.AudioHash,measured.Decode,publication,mark,bytes,source.Bytes){ConcurrentTimelineDecode=measured.Overlap,SingleDecodeValidation=verification.SingleDecode,RequestedEncoderThreads=request.EncoderThreads,InterleavedAudioPeakPending=measured.AudioPending,InterleavedAudioFallbackUsed=verification.InterleavedFallback&&measured.AudioPending is null,ValidationAdmissionWait=admissionWait,AppliedPlan=plan,HardwareEncoder=hardware?.Backend,GpuResident=gpuResident,HardwarePreset=hardware is not null?HardwareEncoderPolicy.FastPreset(hardware.Backend,hardware.Fast):null,QsvAsyncDepth=hardware?.AsyncDepth,ResidentQualification=residentCheck,HardwareQualification=residentQualification};
            // Publication is the commit point. A completion observer cannot turn
            // an already-published verified output into a failed encode.
            progress?.Report(new("Complete",1));
            return report;
        }
    }
    // Compatibility entrypoint for existing independent research callers.
    internal static Task ValidateAudioAsync(string exe,string source,string output,CancellationToken ct,bool parallel=false)
        =>OutputVerifier.ValidateAudioAsync(exe,source,output,ct,parallel);
}
