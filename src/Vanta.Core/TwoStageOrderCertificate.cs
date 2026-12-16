namespace Vanta.Core;

// Research only. A deterministic interval certificate for the existing
// two-inflight model, not a statistical confidence bound or measured speedup.
internal static class TwoStageOrderCertificate
{
    internal static long LowerImprovement(
        IReadOnlyList<TwoStageOrder.Cost> lower, IReadOnlyList<TwoStageOrder.Cost> upper,
        IReadOnlyList<int> baseline, IReadOnlyList<int> candidate)
    {
        var (lo, hi, old, next, _) = Snapshot(lower, upper, baseline, candidate);
        // Two valid lower bounds: match terms by their encoder, or by verifier.
        // Take the tighter one. Shared edges and endpoints cancel exactly.
        return Math.Max(Bound(lo, hi, old, next, byEncoder: true),
            Bound(lo, hi, old, next, byEncoder: false));
    }

    // Sum of completion times = sum(V_i) + sum weighted max(E_i, V_predecessor).
    // The first job has predecessor cost zero; its weight is n.
    // Sum(V_i) cancels for permutations. The remaining per-encoder differences
    // are piecewise linear with at most two interior breakpoints.
    internal static long LowerTotalCompletionImprovement(
        IReadOnlyList<TwoStageOrder.Cost> lower, IReadOnlyList<TwoStageOrder.Cost> upper,
        IReadOnlyList<int> baseline, IReadOnlyList<int> candidate)
    {
        var (lo, hi, old, next, sum) = Snapshot(lower, upper, baseline, candidate);
        int n = lo.Length;
        // All possible completion sums are bounded by n * total upper cost.
        _ = checked(sum * n);

        (int[] Neighbors, int[] Weights) Describe(int[] order)
        {
            var neighbors = Enumerable.Repeat(-1, n).ToArray();
            var weights = new int[n];
            for (int i = 0; i < n; i++)
            {
                weights[order[i]] = n - i;
                if (i > 0)
                    neighbors[order[i]] = order[i - 1];
            }
            return (neighbors, weights);
        }

        var (a, wa) = Describe(old);
        var (b, wb) = Describe(next);
        long bound = 0;
        for (int i = 0; i < n; i++)
        {
            if (a[i] == b[i])
            {
                int weight = wa[i] - wb[i];
                var endpoint = weight >= 0 ? lo : hi;
                long predecessor = a[i] < 0 ? 0 : endpoint[a[i]].Verify;
                bound += weight * Math.Max(endpoint[i].Encode, predecessor);
                continue;
            }

            long x = a[i] < 0 ? 0 : lo[a[i]].Verify;
            long y = b[i] < 0 ? 0 : hi[b[i]].Verify;
            long low = lo[i].Encode;
            long high = hi[i].Encode;
            long Difference(long value) => wa[i] * Math.Max(value, x) - wb[i] * Math.Max(value, y);
            bound += Math.Min(
                Math.Min(Difference(low), Difference(high)),
                Math.Min(Difference(Math.Clamp(x, low, high)), Difference(Math.Clamp(y, low, high))));
        }
        return bound;
    }

    private static (TwoStageOrder.Cost[] Lower, TwoStageOrder.Cost[] Upper,
        int[] Baseline, int[] Candidate, long TotalUpper) Snapshot(
        IReadOnlyList<TwoStageOrder.Cost> lower, IReadOnlyList<TwoStageOrder.Cost> upper,
        IReadOnlyList<int> baseline, IReadOnlyList<int> candidate)
    {
        var lo = lower.ToArray();
        var hi = upper.ToArray();
        var old = baseline.ToArray();
        var next = candidate.ToArray();
        int n = lo.Length;
        if (n is < 1 or > TwoStageOrder.MaxJobs || hi.Length != n ||
            !Permutation(old, n) || !Permutation(next, n))
            throw new ArgumentException("Expected matching bounded costs and permutations.");

        long sum = 0;
        for (int i = 0; i < n; i++)
        {
            if (lo[i].Encode <= 0 || lo[i].Verify <= 0 ||
                hi[i].Encode < lo[i].Encode || hi[i].Verify < lo[i].Verify)
                throw new ArgumentException("Invalid positive stage-cost interval.");
            sum = checked(sum + hi[i].Encode + hi[i].Verify);
        }
        return (lo, hi, old, next, sum);
    }

    private static bool Permutation(int[] order, int n) =>
        order.Length == n && order.All(i => i >= 0 && i < n) && order.Distinct().Count() == n;

    private static long Stage(TwoStageOrder.Cost cost, bool encode) =>
        encode ? cost.Encode : cost.Verify;

    private static long Bound(TwoStageOrder.Cost[] lo, TwoStageOrder.Cost[] hi,
        int[] baseline, int[] candidate, bool byEncoder)
    {
        int n = lo.Length;
        int[] Neighbors(int[] order)
        {
            var result = Enumerable.Repeat(-1, n).ToArray();
            for (int i = 1; i < n; i++)
            {
                if (byEncoder)
                    result[order[i]] = order[i - 1];
                else
                    result[order[i - 1]] = order[i];
            }
            return result;
        }

        var a = Neighbors(baseline);
        var b = Neighbors(candidate);
        long bound = 0;
        for (int i = 0; i < n; i++)
        {
            if (a[i] == b[i])
                continue;
            long x = a[i] < 0 ? 0 : Stage(lo[a[i]], !byEncoder);
            long y = b[i] < 0 ? 0 : Stage(hi[b[i]], !byEncoder);
            long Difference(long value) => Math.Max(value, x) - Math.Max(value, y);
            // Difference is monotone in the common variable: its minimum
            // lies at one endpoint. Summing individual minima is conservative
            // even where the actual variables are shared between terms.
            bound += Math.Min(Difference(Stage(lo[i], byEncoder)), Difference(Stage(hi[i], byEncoder)));
        }
        int oldEnd = byEncoder ? baseline[^1] : baseline[0];
        int newEnd = byEncoder ? candidate[^1] : candidate[0];
        if (oldEnd != newEnd)
            bound += Stage(lo[oldEnd], !byEncoder) - Stage(hi[newEnd], !byEncoder);
        return bound;
    }
}
