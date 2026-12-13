namespace Vanta.Core;

/// <summary>
/// Semantic lifecycle phase shared by single and batch presentation.
/// Display text remains separate and may include localized or formatted details.
/// </summary>
public enum JobPhase
{
    Unknown,
    Analyzing,
    Diagnostics,
    Ready,
    Queued,
    Preparing,
    WaitingForEncoder,
    Encoding,
    WaitingForValidation,
    Validating,
    QualifyingHardware,
    CheckingGpuPath,
    GpuResidentSelected,
    GpuEncoderSelected,
    Complete,
    Failed,
    Canceling,
    Canceled,
    Skipped
}

/// <summary>
/// Interprets the existing progress/display protocol without making localized
/// labels or formatted percentages part of lifecycle decisions.
/// </summary>
public static class JobPhaseRules
{
    public static JobPhase FromStage(string? stage)
    {
        if (string.IsNullOrEmpty(stage))
            return JobPhase.Unknown;
        if (stage.StartsWith("Encoding", StringComparison.Ordinal))
            return JobPhase.Encoding;
        return stage switch
        {
            "Analyzing" => JobPhase.Analyzing,
            "Diagnostics" => JobPhase.Diagnostics,
            "Ready" => JobPhase.Ready,
            "Queued" => JobPhase.Queued,
            "Preparing" => JobPhase.Preparing,
            "Waiting for encoder" => JobPhase.WaitingForEncoder,
            "Waiting for validation" => JobPhase.WaitingForValidation,
            "Validating" => JobPhase.Validating,
            "Qualifying hardware" => JobPhase.QualifyingHardware,
            "Checking GPU path" => JobPhase.CheckingGpuPath,
            "GPU resident selected" => JobPhase.GpuResidentSelected,
            "GPU encoder selected" => JobPhase.GpuEncoderSelected,
            "Complete" => JobPhase.Complete,
            "Failed" => JobPhase.Failed,
            "Canceling" => JobPhase.Canceling,
            "Canceled" => JobPhase.Canceled,
            "Skipped" => JobPhase.Skipped,
            _ => JobPhase.Unknown
        };
    }

    public static bool IsEncoding(JobPhase phase) => phase == JobPhase.Encoding;

    public static bool IsRunning(JobPhase phase) => phase is
        JobPhase.Preparing or JobPhase.WaitingForEncoder or JobPhase.Encoding or
        JobPhase.WaitingForValidation or JobPhase.Validating or
        JobPhase.QualifyingHardware or JobPhase.CheckingGpuPath or
        JobPhase.GpuResidentSelected or JobPhase.GpuEncoderSelected or JobPhase.Canceling;

    public static bool IsSettled(JobPhase phase) =>
        phase is JobPhase.Complete or JobPhase.Failed or JobPhase.Canceled;

    public static bool IsUnfinishedRun(JobPhase phase) =>
        phase == JobPhase.Queued || IsRunning(phase);
}
