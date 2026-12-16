using Vanta.Core;

internal static class SampleLaunchGroupingScreen
{
    internal static void Run()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
        var dense = SampleLaunchGrouping.Choose([1,2,3], 20, 3, 12);
        Check(dense.Groups.SequenceEqual(new SampleLaunchGrouping.Group[] { new(0,3) }) &&
            dense.SavedCostLower == 40, "Adjacent samples share launch");
        var sparse = SampleLaunchGrouping.Choose([1,60,119], 20, 3, 120);
        Check(sparse.Groups.Count == 3 && sparse.SavedCostLower == 0, "Sparse samples stay separate");
        var hybrid = SampleLaunchGrouping.Choose([1,2,60], 20, 3, 120);
        Check(hybrid.Groups.SequenceEqual(new SampleLaunchGrouping.Group[] { new(0,2), new(2,1) }) &&
            hybrid.SavedCostLower == 20, "Dense group and separate sparse sample");
        Check(SampleLaunchGrouping.Choose([1,2,3], 20, 3, 1).Groups.Count == 3,
            "Hard span limit wins");
        var rng = new Random(20261216);
        for (int trial = 0; trial < 512; trial++)
        {
            int n = rng.Next(1, 9);
            var starts = new int[n];
            for (int i = 1; i < n; i++)
                starts[i] = starts[i - 1] + rng.Next(1, 25);
            long launch = rng.Next(0, 60), decode = rng.Next(1, 10);
            int limit = rng.Next(1, 80);
            long oracle = 0;
            for (int mask = 0; mask < (1 << (n - 1)); mask++)
            {
                long gain = 0;
                int first = 0;
                bool feasible = true;
                for (int i = 0; i < n; i++)
                {
                    if (i < n - 1 && (mask & (1 << i)) == 0)
                        continue;
                    int count = i - first + 1;
                    int span = starts[i] - starts[first] + 1;
                    if (span > limit)
                        feasible = false;
                    gain += (count - 1) * launch - (span - count) * decode;
                    first = i + 1;
                }
                if (feasible)
                    oracle = Math.Max(oracle, gain);
            }

            var result = SampleLaunchGrouping.Choose(starts, launch, decode, limit);
            Check(result.SavedCostLower == oracle, "Grouping must match exhaustive partition oracle");
            int next = 0;
            long recomputed = 0;
            foreach (var group in result.Groups)
            {
                Check(group.First == next && group.Count > 0 && group.Count <= n - next,
                    "No omitted or duplicated samples");
                int span = starts[next + group.Count - 1] - starts[next] + 1;
                Check(span <= limit, "Span bound");
                recomputed += (group.Count - 1) * launch - (span - group.Count) * decode;
                next += group.Count;
            }
            Check(next == n && recomputed == oracle, "Returned grouping realizes bound");
        }
        bool refused = false;
        try { SampleLaunchGrouping.Choose([1,1], 10, 1, 2); }
        catch (ArgumentException) { refused = true; }
        Check(refused, "Duplicate sample rejected");
        refused = false;
        try { SampleLaunchGrouping.Choose([1,2], long.MaxValue, 1, 2); }
        catch (OverflowException) { refused = true; }
        Check(refused, "Arithmetic overflow rejected");
        Console.WriteLine("Sample launch grouping: 512 exhaustive partition comparisons and boundary cases passed.");
    }
}
