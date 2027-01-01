namespace Vanta.Core;

// Queue policy while a batch runs. Waiting rows stay editable; rows owned by the
// active run and global settings stay locked until the run settles.
public static class BatchQueueRules
{
    public static bool CanAddWhileRunning(bool intakeActive, bool exclusiveActive) =>
        !intakeActive && !exclusiveActive;

    public static bool CanMutateRow(string state, bool inActiveRun, bool exclusiveActive) =>
        !inActiveRun && !exclusiveActive &&
        (state is "Ready" or "Complete" or "Failed" or "Canceled" or "Skipped");

    public static bool CanEditGlobalSettings(bool running, bool exclusiveActive) =>
        !running && !exclusiveActive;

    // A completed row of the active run is kept until the run settles, so run totals stay exact.
    public static bool CanClearCompleted(string state, bool inActiveRun, bool exclusiveActive) =>
        state == "Complete" && CanMutateRow(state, inActiveRun, exclusiveActive);
}
