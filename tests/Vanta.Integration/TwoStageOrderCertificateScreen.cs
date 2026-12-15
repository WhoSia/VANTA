using Vanta.Core;

internal static class TwoStageOrderCertificateScreen
{
    internal static void Run()
    {
        static long Simulate(TwoStageOrder.Cost[] jobs, int[] order)
        {
            long e = 0, v = 0, previousV = 0;
            foreach (int i in order)
            {
                long nextE = Math.Max(e, previousV) + jobs[i].Encode;
                long nextV = Math.Max(nextE, v) + jobs[i].Verify;
                previousV = v;
                e = nextE;
                v = nextV;
            }
            return v;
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
            var actual = new TwoStageOrder.Cost[3];
            void Enumerate(int position)
            {
                if (position == actual.Length)
                {
                    long old = Simulate(actual, baseline);
                    for (int i = 0; i < orders.Length; i++)
                    {
                        Check(bounds[i] <= old - Simulate(actual, orders[i]), "Interval certificate exceeds independent recurrence");
                        cases++;
                    }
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
                Check(TwoStageOrderCertificate.LowerImprovement(lo, lo, baseline, order) ==
                    Simulate(lo, baseline) - Simulate(lo, order), "Exact costs must give exact difference");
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
        Console.WriteLine($"Two-stage certificate: {cases} exhaustive discrete interval/order comparisons passed.");
    }
}
