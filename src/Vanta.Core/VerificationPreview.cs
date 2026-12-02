namespace Vanta.Core;

// Explicit opt-in, continuous verification preview. Existing EncodeAsync
// remains the baseline and no validation checks are skipped.
public static class VerificationPreview
{
    public static Task<EncodeReport> EncodeAsync(Toolchain tools,string input,string output,Plan plan,CancellationToken ct=default,IProgress<EncodeProgress>? progress=null,int? encoderThreads=null,SourceStamp? expectedSource=null)
        =>Encoder.EncodeResearchAsync(tools.Ffmpeg,tools.Ffprobe,input,output,plan,ct,progress,encoderThreads:encoderThreads,expectedSource:expectedSource,autoCombinedValidation:true);

    // Same mandatory device qualification and source guards as the ordinary hardware path.
    public static Task<EncodeReport> EncodeHardwareAsync(Toolchain tools,string input,string output,Plan plan,string backend,CancellationToken ct=default,IProgress<EncodeProgress>? progress=null,SourceStamp? expectedSource=null,bool gpuResident=false,bool fastHardware=false,bool autoResident=false)
        =>Encoder.EncodeHardwareTrialCoreAsync(tools,input,output,plan,backend,ct,progress,expectedSource,gpuResident,fastHardware,null,null,null,autoResident,acceleratedVerification:true);
}
