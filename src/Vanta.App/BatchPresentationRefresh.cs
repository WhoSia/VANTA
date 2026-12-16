using Vanta.Core;

namespace Vanta.App;

// Only presentation scheduling. All progress events still reach the row model;
// terminal results and phase changes are never deferred by this policy.
internal static class BatchPresentationRefresh
{
    internal static bool RequiresImmediate(JobPhase previous, VerificationPhase? verification, BatchUpdate update) =>
        update.Phase != previous || update.Verification != verification ||
        JobPhaseRules.IsSettled(update.Phase);
}
