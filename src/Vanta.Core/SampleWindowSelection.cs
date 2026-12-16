namespace Vanta.Core;

// Research-only selection for complete, positive, equal-duration packet-byte
// bins. The caller must establish frame/timestamp coverage separately.
// This is a sampling heuristic, not a quality or output-size guarantee.
internal static class SampleWindowSelection
{
    internal readonly record struct Window(int Index, int Weight);
    internal const int MaxBins = 21600;
    internal const int MaxWindows = 8;

    internal static IReadOnlyList<Window> ByPacketLogGap(IReadOnlyList<long> packetBytes,
        int maxWindows = 3)
    {
        var bins = packetBytes.ToArray();
        if (bins.Length is < 1 or > MaxBins || maxWindows is < 1 or > MaxWindows ||
            bins.Any(bytes => bytes <= 0))
            throw new ArgumentException("Expected bounded positive packet-byte bins and window count.");

        var order = Enumerable.Range(0, bins.Length)
            .OrderBy(index => bins[index]).ThenBy(index => index).ToArray();
        // Split the sorted feature values at their largest positive log gaps.
        // Uniform input has no gap, so it needs only one representative.
        var cuts = Enumerable.Range(1, order.Length - 1)
            .Where(index => bins[order[index]] > bins[order[index - 1]])
            .Select(index => (Index: index,
                Gap: Math.Log(bins[order[index]]) - Math.Log(bins[order[index - 1]])))
            .OrderByDescending(item => item.Gap).ThenBy(item => item.Index)
            .Take(maxWindows - 1).Select(item => item.Index)
            .Append(0).Append(order.Length).Order().ToArray();
        var windows = new List<Window>(cuts.Length - 1);
        for (int group = 1; group < cuts.Length; group++)
        {
            int start = cuts[group - 1], end = cuts[group], count = end - start;
            // Median packet cost, with exact decimal arithmetic for long values.
            decimal median = ((decimal)bins[order[start + (count - 1) / 2]] +
                bins[order[start + count / 2]]) / 2;
            int best = order[start];
            decimal distance = Math.Abs(bins[best] - median);
            for (int i = start + 1; i < end; i++)
            {
                int index = order[i];
                decimal candidate = Math.Abs(bins[index] - median);
                if (candidate < distance || (candidate == distance && index < best))
                {
                    best = index;
                    distance = candidate;
                }
            }
            windows.Add(new(best, count));
        }
        return Array.AsReadOnly(windows.OrderBy(window => window.Index).ToArray());
    }
}
