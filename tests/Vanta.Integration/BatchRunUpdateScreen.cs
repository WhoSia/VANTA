using Vanta.Core;

internal static class BatchRunUpdateScreen
{
    internal static void Run()
    {
        void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
        string[] ordered = ["Queued", "Preparing", "Waiting for encoder", "Qualifying hardware",
            "Checking GPU path", "GPU resident selected", "Encoding", "Waiting for validation", "Validating"];
        int cases = 0;
        for (int from = 0; from < ordered.Length; from++)
        for (int to = 0; to < ordered.Length; to++)
        {
            var current = JobPhaseRules.FromStage(ordered[from]);
            var update = new BatchUpdate(0, ordered[to], null);
            Check(BatchRunUpdatePolicy.Accept(current, update, false) == (to >= from && to > 0),
                $"Progress order {ordered[from]} -> {ordered[to]}");
            Check(!BatchRunUpdatePolicy.Accept(current, update, true), "Canceled run rejects progress");
            cases += 2;
        }
        var report = new EncodeReport(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero,
            TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, 10, 20);
        var complete = new BatchUpdate(0, "Complete", 1, Report: report);
        var failed = new BatchUpdate(0, "Failed", null, "synthetic error");
        var canceled = new BatchUpdate(0, "Canceled", null);
        foreach (var phase in new[] { JobPhase.Queued, JobPhase.Encoding, JobPhase.Validating, JobPhase.Canceling })
        {
            Check(BatchRunUpdatePolicy.Accept(phase, complete, true), "Published result wins cancellation race");
            Check(BatchRunUpdatePolicy.Accept(phase, failed, true), "Failure remains a terminal result");
            Check(BatchRunUpdatePolicy.Accept(phase, canceled, true), "Cancellation settles run");
            Check(BatchRunUpdatePolicy.Accept(phase, complete, true, authoritativeTerminal: true),
                "Missing progress notification cannot hide returned completion");
            Check(!BatchRunUpdatePolicy.Accept(phase, complete with { Report = null }, false),
                "Completion without a report rejected");
        }
        foreach (var phase in new[] { JobPhase.Complete, JobPhase.Canceled, JobPhase.Failed, JobPhase.Canceling })
            Check(!BatchRunUpdatePolicy.Accept(phase, new BatchUpdate(0, "Encoding", .5), false),
                "Late encoding cannot reopen settled or canceling row");
        Check(!BatchRunUpdatePolicy.Accept(JobPhase.Complete, canceled, false),
            "Late conflicting advisory terminal cannot replace completion");
        Check(BatchRunUpdatePolicy.Accept(JobPhase.Canceled, complete, true, authoritativeTerminal: true),
            "Returned outcome is authoritative");
        Check(!BatchRunUpdatePolicy.Accept(JobPhase.Encoding, failed with { Report = report }, false),
            "Failed result cannot carry a publication report");
        Check(!BatchRunUpdatePolicy.Accept(JobPhase.Encoding, new BatchUpdate(0, "Unknown stage", null), false),
            "Unknown notification cannot corrupt phase");
        Check(!BatchRunUpdatePolicy.Accept(JobPhase.Encoding, new BatchUpdate(0, "Encoding", .2), false,
            authoritativeTerminal: true), "Returned result must be terminal");
        Check(BatchRunUpdatePolicy.Accept(JobPhase.CheckingGpuPath, new BatchUpdate(0, "GPU encoder selected", null), false),
            "Nonresident GPU qualification route");
        Console.WriteLine($"Batch run update policy: {cases} progress/cancel combinations and terminal controls passed.");
    }
}
