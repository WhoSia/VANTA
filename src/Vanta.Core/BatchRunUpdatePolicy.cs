namespace Vanta.Core;

// Projection rules for one admitted batch run, not for idle editing/retry.
// Progress can skip phases, but must not move backwards or undo cancellation.
// The returned terminal result is authoritative even if notifications were lost.
public static class BatchRunUpdatePolicy
{
    public static bool Accept(JobPhase current, BatchUpdate update, bool cancellationRequested,
        bool authoritativeTerminal = false)
    {
        var next = update.Phase;
        bool terminal = JobPhaseRules.IsSettled(next);
        if (terminal)
        {
            if ((next == JobPhase.Complete) != (update.Report is not null))
                return false;
            if (authoritativeTerminal)
                return JobPhaseRules.IsUnfinishedRun(current) || JobPhaseRules.IsSettled(current);
            return JobPhaseRules.IsUnfinishedRun(current) || current == next;
        }
        if (authoritativeTerminal || cancellationRequested || current == JobPhase.Canceling ||
            update.Report is not null)
            return false;
        int from = Rank(current);
        int to = Rank(next);
        return from >= 0 && to > 0 && to >= from;
    }

    // GPU qualification is optional; ordinary and accelerated verification
    // can omit the waiting stage. Repeated verification subphases are allowed.
    private static int Rank(JobPhase phase) => phase switch
    {
        JobPhase.Queued => 0,
        JobPhase.Preparing => 1,
        JobPhase.WaitingForEncoder => 2,
        JobPhase.QualifyingHardware => 3,
        JobPhase.CheckingGpuPath => 4,
        JobPhase.GpuResidentSelected or JobPhase.GpuEncoderSelected => 5,
        JobPhase.Encoding => 6,
        JobPhase.WaitingForValidation => 7,
        JobPhase.Validating => 8,
        _ => -1
    };
}
