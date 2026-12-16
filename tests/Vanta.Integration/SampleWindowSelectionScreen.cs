using Vanta.Core;

internal static class SampleWindowSelectionScreen
{
    internal static void Run()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
        var bins = new long[] { 1104, 418, 507955, 506036, 418, 418, 418, 418, 418,
            40769, 42353, 42757, 48066, 42233, 41644, 45592, 418, 418, 418, 418, 418, 418, 418, 418 };
        var rare = SampleWindowSelection.ByPacketLogGap(bins);
        Check(rare.SequenceEqual(new SampleWindowSelection.Window[] { new(1,15), new(2,2), new(10,7) }),
            "Rare high-cost group must be represented with its actual duration weight");
        Check(SampleWindowSelection.ByPacketLogGap([8,8,8,8]).SequenceEqual(
            new SampleWindowSelection.Window[] { new(0,4) }), "Constant source uses one representative");
        Check(SampleWindowSelection.ByPacketLogGap([1,long.MaxValue], 2).SequenceEqual(
            new SampleWindowSelection.Window[] { new(0,1), new(1,1) }), "Large bins avoid median overflow");
        var random = new Random(20261216);
        for (int trial = 0; trial < 512; trial++)
        {
            int count = random.Next(1, 257);
            int limit = random.Next(1, 9);
            var sample = Enumerable.Range(0, count).Select(_ => (long)random.Next(1, 100)).ToArray();
            var original = sample.ToArray();
            var result = SampleWindowSelection.ByPacketLogGap(sample, limit);
            Check(result.Count >= 1 && result.Count <= Math.Min(count, limit) &&
                result.Sum(w => w.Weight) == count &&
                result.All(w => w.Index >= 0 && w.Index < count && w.Weight > 0) &&
                result.Select(w => w.Index).Distinct().Count() == result.Count &&
                result.SequenceEqual(SampleWindowSelection.ByPacketLogGap(sample, limit)) &&
                sample.SequenceEqual(original), "Bounded deterministic weighted coverage");
        }
        foreach (var invalid in new long[][] { [], [1,0], [1,-1], new long[SampleWindowSelection.MaxBins + 1] })
        {
            bool refused = false;
            try { SampleWindowSelection.ByPacketLogGap(invalid); }
            catch (ArgumentException) { refused = true; }
            Check(refused, "Invalid packet profile refused");
        }
        Console.WriteLine("Sample window selection: rare burst, uniform source, integer boundary and 512 deterministic cases passed.");
    }
}
