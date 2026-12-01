namespace Vanta.Core;

// Explicit opt-in, CPU continuous verification preview. Existing EncodeAsync
// remains the baseline and no validation checks are skipped.
public static class VerificationPreview
{
    public static Task<EncodeReport> EncodeAsync(Toolchain tools,string input,string output,Plan plan,CancellationToken ct=default,IProgress<EncodeProgress>? progress=null,int? encoderThreads=null,SourceStamp? expectedSource=null)
        =>Encoder.EncodeResearchAsync(tools.Ffmpeg,tools.Ffprobe,input,output,plan,ct,progress,encoderThreads:encoderThreads,expectedSource:expectedSource,autoCombinedValidation:true);
}
