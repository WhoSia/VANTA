namespace Vanta.App;

// Compatibility classifier while the legacy progress protocol uses strings.
// Keep lifecycle predicates together; display localization does not decide state.
internal static class BatchStage
{
    internal static bool IsEncoding(string stage) =>
        stage.StartsWith("Encoding", StringComparison.Ordinal);

    internal static bool IsRunning(string stage) =>
        IsEncoding(stage) || stage is "Preparing" or "Validating"
            or "Waiting for encoder" or "Waiting for validation"
            or "Qualifying hardware" or "Checking GPU path"
            or "GPU resident selected" or "GPU encoder selected";

    internal static bool IsSettled(string stage) =>
        stage is "Complete" or "Failed" or "Canceled";

    internal static bool IsUnfinishedRun(string stage) =>
        stage == "Queued" || IsRunning(stage);
}
