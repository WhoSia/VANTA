namespace Vanta.Core;

// Research-only candidate selection. Every accepted move certifies both
// makespan improvement and nonnegative total completion improvement.
// No runtime duration inference or production queue mutation.
internal static class TwoStageOrderRecommendation
{
    internal sealed record Result(IReadOnlyList<int> Order, long MakespanImprovementLower,
        long TotalCompletionImprovementLower, int Moves, bool NominalCandidate);

    internal static Result Select(IReadOnlyList<TwoStageOrder.Cost> lower,
        IReadOnlyList<TwoStageOrder.Cost> upper, IReadOnlyList<TwoStageOrder.Cost> nominal,
        IReadOnlyList<int> baseline, int maxMoves = 6)
    {
        var lo = lower.ToArray();
        var hi = upper.ToArray();
        var estimate = nominal.ToArray();
        var original = baseline.ToArray();
        int n = lo.Length;
        if (maxMoves is < 0 or > TwoStageOrder.MaxJobs || estimate.Length != n)
            throw new ArgumentException("Invalid bounded recommendation request.");
        // Validate the intervals, permutation and weighted arithmetic before search.
        _ = TwoStageOrderCertificate.LowerTotalCompletionImprovement(lo, hi, original, original);
        for (int i = 0; i < n; i++)
        {
            if (estimate[i].Encode < lo[i].Encode || estimate[i].Encode > hi[i].Encode ||
                estimate[i].Verify < lo[i].Verify || estimate[i].Verify > hi[i].Verify)
                throw new ArgumentException("Nominal costs must be inside their intervals.");
        }

        var current = original;
        long totalMakespan = 0, totalCompletion = 0;
        int moves = 0;
        while (moves < maxMoves)
        {
            int[]? best = null;
            long bestMakespan = 0, bestCompletion = 0;
            for (int from = 0; from < n; from++)
            for (int to = 0; to < n; to++)
            {
                if (from == to)
                    continue;
                var candidate = Insert(current, from, to);
                long makespan = TwoStageOrderCertificate.LowerImprovement(lo, hi, current, candidate);
                if (makespan <= bestMakespan)
                    continue;
                long completion = TwoStageOrderCertificate.LowerTotalCompletionImprovement(lo, hi, current, candidate);
                if (completion < 0)
                    continue;
                best = candidate;
                bestMakespan = makespan;
                bestCompletion = completion;
            }
            if (best is null)
                break;
            current = best;
            totalMakespan += bestMakespan;
            totalCompletion += bestCompletion;
            moves++;
        }

        // Both direct and telescoped lower bounds are valid.
        totalMakespan = Math.Max(totalMakespan,
            TwoStageOrderCertificate.LowerImprovement(lo, hi, original, current));
        totalCompletion = Math.Max(totalCompletion,
            TwoStageOrderCertificate.LowerTotalCompletionImprovement(lo, hi, original, current));

        var global = TwoStageOrder.Optimize(estimate).Order.ToArray();
        long globalMakespan = TwoStageOrderCertificate.LowerImprovement(lo, hi, original, global);
        if (globalMakespan > totalMakespan)
        {
            long globalCompletion = TwoStageOrderCertificate.LowerTotalCompletionImprovement(lo, hi, original, global);
            if (globalCompletion >= 0)
                return new(Array.AsReadOnly(global), globalMakespan, globalCompletion, 0, true);
        }
        return new(Array.AsReadOnly(current), totalMakespan, totalCompletion, moves, false);
    }

    private static int[] Insert(int[] order, int from, int to)
    {
        var result = (int[])order.Clone();
        int value = result[from];
        if (from < to)
            Array.Copy(result, from + 1, result, from, to - from);
        else
            Array.Copy(result, to, result, to + 1, from - to);
        result[to] = value;
        return result;
    }
}
