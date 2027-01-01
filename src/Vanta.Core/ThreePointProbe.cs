namespace Vanta.Core;

// Pure sampling policy. Window starts depend only on the duration; the caller
// measures each window (packet bytes or a constant-quality encode) and passes
// bits per second. Spread gates confidence, not bias: on synthetic flat clips
// the three windows agreed with each other yet sat about 31% above the full
// encode (docs/research/smart-auto), so a reliable estimate is not an exact one.
public sealed record ProbeEstimate(double MedianBitsPerSecond,double SpreadRatio,bool Reliable);

public static class ThreePointProbe
{
    public const double SampleSeconds=3.0;
    // Uncalibrated: from three synthetic clips (spread 1.03 stationary, 2.03 mixed detail).
    public const double MaxReliableSpread=1.5;
    // Low-rate floor from docs/research/smart-auto/results-rate-*.json (n=1 per cell, 720p30 and
    // 1080p30, flat/gradient/testsrc/mandelbrot at CRF 23–45). Every median below 200 kbit/s
    // was 9% or more above the full encode; every median at or above it, with spread within
    // the gate, was within 6.3%. Falsifier: a corpus cell below 200 kbit/s within 10%, or above
    // it beyond 10%.
    public const double MinReliableBitsPerSecond=200_000.0;
    // Derived: probing spends 9 s of source, about 30% of a 30 s encode (measured) and
    // 9/duration in general; 180 s keeps the probe near 5% of the full encode.
    public const double MinDurationSeconds=180.0;

    private static readonly double[] Fractions={0.10,0.45,0.80};

    public static IReadOnlyList<double> WindowStarts(double durationSeconds)
    {
        if(!double.IsFinite(durationSeconds)||durationSeconds<=0)throw new ArgumentOutOfRangeException(nameof(durationSeconds));
        if(durationSeconds<MinDurationSeconds)return [];
        return Array.AsReadOnly(Fractions.Select(f=>Math.Min(f*durationSeconds,durationSeconds-SampleSeconds)).ToArray());
    }

    public static ProbeEstimate Estimate(IReadOnlyList<double> windowBitsPerSecond)
    {
        if(windowBitsPerSecond.Count!=Fractions.Length||windowBitsPerSecond.Any(v=>!double.IsFinite(v)||v<=0))
            throw new ArgumentException("Expected three positive finite window rates.");
        var sorted=windowBitsPerSecond.OrderBy(v=>v).ToArray();
        double spread=sorted[^1]/sorted[0];
        double median=sorted[1];
        return new(median,spread,spread<=MaxReliableSpread&&median>=MinReliableBitsPerSecond);
    }
}
