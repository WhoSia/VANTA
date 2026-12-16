using Vanta.Core;

internal static class TwoStageOrderCertificateScreen
{
    internal static void Run()
    {
        static (long Makespan, long Completion) Simulate(TwoStageOrder.Cost[] jobs, IReadOnlyList<int> order)
        {
            long e = 0, v = 0, previousV = 0, completion = 0;
            foreach (int i in order)
            {
                long nextE = Math.Max(e, previousV) + jobs[i].Encode;
                long nextV = Math.Max(nextE, v) + jobs[i].Verify;
                previousV = v;
                e = nextE;
                v = nextV;
                completion += v;
            }
            return (v, completion);
        }
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }

        int[][] orders = [[0,1,2],[0,2,1],[1,0,2],[1,2,0],[2,0,1],[2,1,0]];
        var baseline = orders[0];
        var rng = new Random(20261215);
        int cases = 0;
        for (int trial = 0; trial < 64; trial++)
        {
            var lo = Enumerable.Range(0,3)
                .Select(_ => new TwoStageOrder.Cost(rng.Next(1,20), rng.Next(1,20))).ToArray();
            var hi = lo.Select(x => new TwoStageOrder.Cost(x.Encode + rng.Next(3), x.Verify + rng.Next(3))).ToArray();
            var bounds = orders.Select(order => TwoStageOrderCertificate.LowerImprovement(lo, hi, baseline, order)).ToArray();
            var flowBounds = orders.Select(order => TwoStageOrderCertificate.LowerTotalCompletionImprovement(lo, hi, baseline, order)).ToArray();
            var chosen = TwoStageOrderRecommendation.Select(lo, hi, lo, baseline);
            Check(chosen.MakespanImprovementLower >= 0 && chosen.TotalCompletionImprovementLower >= 0 &&
                chosen.Order.Order().SequenceEqual(baseline), "Recommendation retains a valid permutation and nonnegative certificates");
            var actual = new TwoStageOrder.Cost[3];
            void Enumerate(int position)
            {
                if (position == actual.Length)
                {
                    var old = Simulate(actual, baseline);
                    for (int i = 0; i < orders.Length; i++)
                    {
                        var candidate = Simulate(actual, orders[i]);
                        Check(bounds[i] <= old.Makespan - candidate.Makespan, "Interval certificate exceeds independent recurrence");
                        Check(flowBounds[i] <= old.Completion - candidate.Completion, "Completion certificate exceeds independent recurrence");
                        cases++;
                    }
                    var recommendation = Simulate(actual, chosen.Order);
                    Check(chosen.MakespanImprovementLower <= old.Makespan - recommendation.Makespan &&
                        chosen.TotalCompletionImprovementLower <= old.Completion - recommendation.Completion,
                        "Dual recommendation violates interval");
                    return;
                }
                for (long e = lo[position].Encode; e <= hi[position].Encode; e++)
                for (long v = lo[position].Verify; v <= hi[position].Verify; v++)
                {
                    actual[position] = new(e, v);
                    Enumerate(position + 1);
                }
            }
            Enumerate(0);
            foreach (var order in orders)
            {
                var old = Simulate(lo, baseline);
                var candidate = Simulate(lo, order);
                Check(TwoStageOrderCertificate.LowerImprovement(lo, lo, baseline, order) ==
                    old.Makespan - candidate.Makespan, "Exact costs must give exact difference");
                Check(TwoStageOrderCertificate.LowerTotalCompletionImprovement(lo, lo, baseline, order) ==
                    old.Completion - candidate.Completion, "Exact costs must give exact completion difference");
            }
        }
        var costs = new TwoStageOrder.Cost[] { new(2, 20), new(20, 2), new(10, 10) };
        bool rejected = false;
        try { TwoStageOrderCertificate.LowerImprovement(costs, costs, baseline, [0,0,2]); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "Duplicate job rejected");
        rejected = false;
        try { TwoStageOrderCertificate.LowerImprovement(costs, [new(1,20),new(20,2),new(10,10)], baseline, baseline); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "Reversed interval rejected");
        var wide = new TwoStageOrder.Cost[] { new(1,1), new(1,1), new(1,1) };
        var upper = new TwoStageOrder.Cost[] { new(100,100), new(100,100), new(100,100) };
        var abstained = TwoStageOrderRecommendation.Select(wide, upper, costs, baseline);
        Check(abstained.Order.SequenceEqual(baseline) && abstained.MakespanImprovementLower == 0 &&
            abstained.TotalCompletionImprovementLower == 0, "Wide symmetric box must abstain");
        var actionable = new TwoStageOrder.Cost[] { new(20,2), new(2,20), new(10,10) };
        var improved = TwoStageOrderRecommendation.Select(actionable, actionable, actionable, baseline);
        Check(improved.MakespanImprovementLower > 0 && improved.TotalCompletionImprovementLower >= 0,
            "Exact asymmetric fixture must admit a dual improvement");
        rejected = false;
        try { TwoStageOrderRecommendation.Select(wide, upper, [new(101,1), new(1,1), new(1,1)], baseline); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "Out-of-interval estimate rejected");
        bool overflow = false;
        try
        {
            var large = new TwoStageOrder.Cost[] { new(long.MaxValue / 4, 1), new(1,1), new(1,1), new(1,1), new(1,1) };
            TwoStageOrderCertificate.LowerTotalCompletionImprovement(large, large, [0,1,2,3,4], [0,1,2,3,4]);
        }
        catch (OverflowException) { overflow = true; }
        Check(overflow, "Weighted completion overflow rejected");
        Console.WriteLine($"Two-stage certificates and dual recommendation: {cases} exhaustive discrete interval/order comparisons passed.");
    }
}
