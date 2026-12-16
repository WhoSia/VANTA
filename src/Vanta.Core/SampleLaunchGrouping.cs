namespace Vanta.Core;

// Research-only model for sorted, distinct one-bin windows. A group is
// assumed to seek to its first window and decode through its last window.
// The cost of the actual runner, seek, buffering and contention is not inferred.
internal static class SampleLaunchGrouping
{
    internal readonly record struct Group(int First, int Count);
    internal sealed record Result(IReadOnlyList<Group> Groups, long SavedCostLower);

    internal static Result Choose(IReadOnlyList<int> starts, long savedLaunchCostLower,
        long extraBinDecodeCostUpper, int maximumSpan)
    {
        var windows = starts.ToArray();
        int n = windows.Length;
        if (n is < 1 or > SampleWindowSelection.MaxWindows ||
            maximumSpan is < 1 or > SampleWindowSelection.MaxBins ||
            savedLaunchCostLower < 0 || extraBinDecodeCostUpper <= 0 ||
            windows.Any(x => x < 0 || x >= SampleWindowSelection.MaxBins))
            throw new ArgumentException("Invalid bounded sample launch model.");
        for (int i = 1; i < n; i++)
            if (windows[i] <= windows[i - 1])
                throw new ArgumentException("Sample windows must be strictly ordered.");

        _ = checked(savedLaunchCostLower * n);
        _ = checked(extraBinDecodeCostUpper * SampleWindowSelection.MaxBins);
        var best = new long[n + 1];
        var first = new int[n + 1];
        // All singleton groups form a feasible zero-improvement baseline.
        // Prefer the singleton last group on ties, avoiding gratuitous merges.
        for (int end = 1; end <= n; end++)
        {
            first[end] = end - 1;
            best[end] = best[end - 1];
            for (int start = end - 2; start >= 0; start--)
            {
                int span = windows[end - 1] - windows[start] + 1;
                if (span > maximumSpan)
                    break;
                int count = end - start;
                long benefit = (count - 1) * savedLaunchCostLower -
                    (span - count) * extraBinDecodeCostUpper;
                if (benefit <= 0)
                    continue;
                long total = checked(best[start] + benefit);
                if (total > best[end])
                {
                    best[end] = total;
                    first[end] = start;
                }
            }
        }

        var groups = new List<Group>(n);
        for (int end = n; end > 0; end = first[end])
            groups.Add(new(first[end], end - first[end]));
        groups.Reverse();
        return new(groups.AsReadOnly(), best[n]);
    }
}
