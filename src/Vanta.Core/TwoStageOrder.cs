namespace Vanta.Core;

// Research model: one encoder, one verifier, FIFO at each stage, at most two
// admitted jobs. Exact only for independent, deterministic stage durations.
// No assumption that real FFmpeg jobs have these durations under contention.
internal static class TwoStageOrder
{
    internal readonly record struct Cost(long Encode, long Verify);
    internal sealed record Result(IReadOnlyList<int> Order, long Makespan);
    internal const int MaxJobs = 12;

    internal static Result Optimize(IReadOnlyList<Cost> costs)
    {
        var jobs = costs.ToArray();
        int n = jobs.Length;
        if (n is < 1 or > MaxJobs)
            throw new ArgumentOutOfRangeException(nameof(costs));
        // Bound every possible partial/complete cost without a sentinel overflow.
        long sum = 0;
        foreach (var job in jobs)
        {
            if (job.Encode <= 0 || job.Verify <= 0)
                throw new ArgumentException("Stage costs must be positive.", nameof(costs));
            sum = checked(sum + job.Encode + job.Verify);
        }
        if (sum == long.MaxValue)
            throw new ArgumentException("Cost equals reserved sentinel.", nameof(costs));

        int states = 1 << n;
        var dp = new long[states, n];
        var previous = new int[states, n];
        for (int mask = 0; mask < states; mask++)
        for (int last = 0; last < n; last++)
        {
            dp[mask, last] = long.MaxValue;
            previous[mask, last] = -1;
        }
        for (int i = 0; i < n; i++)
            dp[1 << i, i] = jobs[i].Encode;

        for (int mask = 1; mask < states; mask++)
        for (int last = 0; last < n; last++)
        {
            if (dp[mask, last] == long.MaxValue)
                continue;
            for (int next = 0; next < n; next++)
            {
                if ((mask & (1 << next)) != 0)
                    continue;
                int nextMask = mask | (1 << next);
                long candidate = dp[mask, last] + Math.Max(jobs[last].Verify, jobs[next].Encode);
                if (candidate < dp[nextMask, next])
                {
                    dp[nextMask, next] = candidate;
                    previous[nextMask, next] = last;
                }
            }
        }

        int full = states - 1;
        int end = 0;
        for (int i = 1; i < n; i++)
            if (dp[full, i] + jobs[i].Verify < dp[full, end] + jobs[end].Verify)
                end = i;
        long makespan = dp[full, end] + jobs[end].Verify;
        var order = new int[n];
        for (int position = n - 1; position >= 0; position--)
        {
            order[position] = end;
            int predecessor = previous[full, end];
            full ^= 1 << end;
            end = predecessor;
        }
        return new Result(Array.AsReadOnly(order), makespan);
    }
}
