using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Vanta.Core;

internal static class KeyframePartitionScreen
{
    private static void Check(bool pass,string message){if(!pass)throw new Exception(message);}
    private static void CheckPlanner()
    {
        Check(SegmentPartition.Balanced(300,4,30,[0,60,120,180,240]) is long[] a&&a.Length==5&&a[0]==0&&a[^1]==300&&a.Zip(a.Skip(1),(x,y)=>y-x).Max()==120,"Minimax partition");
        Check(SegmentPartition.Balanced(300,4,75,[0,60,120,180,240]) is null,"Minimum interval infeasible");
        Check(SegmentPartition.Balanced(120,4,20,[0,30,60]) is null,"Too few boundaries");
        Check(SegmentPartition.Balanced(120,4,20,[0,30,60,90]) is long[] exact&&Enumerable.SequenceEqual(exact,new long[]{0,30,60,90,120}),"Equal feasible partition");
        bool rejected=false;
        try{SegmentPartition.Balanced(120,3,20,[0,60,30]);}catch(ArgumentException){rejected=true;}
        Check(rejected,"Unordered keyframe rejected");
        Check(Enumerable.SequenceEqual(SegmentPartition.LongestFirst([0L,30,90,120,200]),new[]{3,1,0,2}),"Longest-first schedule and deterministic ties");
        bool badSchedule=false;
        try{SegmentPartition.LongestFirst([0L,30,30,60]);}catch(ArgumentException){badSchedule=true;}
        Check(badSchedule,"Reject empty scheduling interval");
        // Exhaustively compare the DP with an independent three-interval search.
        for(int mask=0;mask<256;mask++)
        {
            var keys=Enumerable.Range(1,8).Where(i=>(mask&(1<<(i-1)))!=0).Select(i=>(long)i).ToArray();
            long best=long.MaxValue;
            foreach(long x in keys)
            foreach(long y in keys)
                if(x>=2&&y-x>=2&&10-y>=2)best=Math.Min(best,Math.Max(x,Math.Max(y-x,10-y)));
            var actual=SegmentPartition.Balanced(10,3,2,keys);
            Check(best==long.MaxValue?actual is null:actual is not null&&actual.Zip(actual.Skip(1),(x,y)=>y-x).Max()==best,"Partition oracle mismatch");
        }
        Console.WriteLine("Keyframe minimax partition exhaustive small oracle (256 cases) passed.");
        // Independently enumerate all two-cut partitions under mixed costs.
        for (int mask = 0; mask < 256; mask++)
        {
            var points = Enumerable.Range(0, 9).Select(i => (long)i).ToArray();
            var prefix = new long[points.Length];
            for (int i = 1; i < prefix.Length; i++)
                prefix[i] = prefix[i - 1] + ((mask & (1 << (i - 1))) == 0 ? 1 : 9);
            long best = long.MaxValue;
            for (int x = 2; x <= 4; x++)
            for (int y = x + 2; y <= 6; y++)
                best = Math.Min(best, Math.Max(prefix[x], Math.Max(prefix[y] - prefix[x], prefix[8] - prefix[y])));
            var result = SegmentPartition.Weighted(points, prefix, 3, 2);
            Check(result is { Length: 4 } && result[0] == 0 && result[^1] == 8
                && result.Zip(result.Skip(1), (a, b) => b - a).Min() >= 2
                && result.Zip(result.Skip(1), (a, b) => prefix[(int)b] - prefix[(int)a]).Max() == best,
                "Weighted partition oracle mismatch");
        }
        Check(SegmentPartition.Weighted([0L, 2, 4, 6], [0L, 1, 10, 11], 2, 4) is null,
            "Weighted infeasible minimum rejected");
        Check(SegmentPartition.Weighted([0L, 1, 2], [0L, long.MaxValue - 1, long.MaxValue], 2, 1)
            is long[] extreme && extreme[1] == 1, "Weighted extreme positive cost");
        bool invalidCost = false;
        try { SegmentPartition.Weighted([0L, 1, 2], [0L, 2, 2], 2, 1); }
        catch (ArgumentException) { invalidCost = true; }
        Check(invalidCost, "Weighted non-increasing cost rejected");
        Console.WriteLine("Weighted minimax partition exhaustive oracle (256 cases) passed.");
        var jointPoints = Enumerable.Range(0, 13).Select(i => (long)i).ToArray();
        long[] jointWeights = [5, 1, 1, 26, 4, 28, 22, 17, 24, 24, 16, 23];
        var jointPrefix = new long[13];
        for (int i = 0; i < jointWeights.Length; i++)
            jointPrefix[i + 1] = jointPrefix[i] + jointWeights[i];
        var joint = SegmentPartition.Joint(jointPoints, jointPrefix, 4, 2, 2);
        Check(joint is { Makespan: 96 } && joint.Boundaries.Length == 5 &&
            joint.Order.Order().SequenceEqual(Enumerable.Range(0, 4)), "Joint LPT counterexample");
        Check(SegmentPartition.Joint(jointPoints, jointPrefix, 4, 2, 2, 1) is null,
            "Joint budget exhaustion refuses partial optimum");
        Check(SegmentPartition.Joint(jointPoints, jointPrefix, 4, 4, 2) is null,
            "Joint infeasible cuts");
        // Independent enumeration of all worker assignments for the small two-worker cohort.
        for (int mask = 0; mask < 256; mask++)
        {
            var p = Enumerable.Range(0, 9).Select(i => (long)i).ToArray();
            var prefix = new long[9];
            for (int i = 0; i < 8; i++)
                prefix[i + 1] = prefix[i] + ((mask & (1 << i)) == 0 ? 1 : 9);
            // 4 nonempty chunks, minimum one frame; independent exact assignment oracle.
            long optimum = long.MaxValue;
            for (int x = 1; x < 6; x++)
            for (int y = x + 1; y < 7; y++)
            for (int z = y + 1; z < 8; z++)
            {
                long[] w = [prefix[x], prefix[y] - prefix[x], prefix[z] - prefix[y], prefix[8] - prefix[z]];
                for (int assignment = 0; assignment < 16; assignment++)
                {
                    long first = 0;
                    for (int k = 0; k < 4; k++)
                        if ((assignment & (1 << k)) != 0) first += w[k];
                    optimum = Math.Min(optimum, Math.Max(first, prefix[8] - first));
                }
            }
            var actual = SegmentPartition.Joint(p, prefix, 4, 1, 2);
            Check(actual is not null && actual.Makespan >= optimum &&
                actual.Makespan <= optimum + optimum / 6, "Joint LPT bound against independent exact oracle");
        }
        Console.WriteLine("Joint partition scheduling counterexample, budget and 256 exact assignment bounds passed.");
    }
    private static async Task CheckFrameIdentityAsync(Toolchain tools, string root, CancellationToken ct)
    {
        // An independent decoded-pixel oracle catches same-count substitutions and unsafe GOP splits.
        foreach (bool open in new[] { false, true })
        {
            string prefix = Path.Combine(root, open ? "identity-open" : "identity-closed");
            string source = prefix + ".mp4";
            var create = await ProcessRunner.RunAsync(tools.Ffmpeg,
                ["-v", "error", "-nostdin", "-n", "-f", "lavfi", "-i", "testsrc2=s=640x360:r=24:d=8",
                 "-c:v", "libx264", "-threads", "4", "-preset", "veryfast", "-g", "48",
                 "-keyint_min", "48", "-sc_threshold", "0", "-x264-params",
                 open ? "open-gop=1:bframes=3" : "open-gop=0:bframes=3", "-pix_fmt", "yuv420p", source], ct);
            Check(create.ExitCode == 0 && string.IsNullOrWhiteSpace(create.Error), "Identity fixture");
            var split = await ProcessRunner.RunAsync(tools.Ffmpeg,
                ["-v", "error", "-nostdin", "-n", "-i", source, "-map", "0:v:0", "-an", "-c", "copy",
                 "-f", "segment", "-segment_times", "2,4,6", "-reset_timestamps", "1", prefix + "-%02d.mp4"], ct);
            Check(split.ExitCode == 0 && string.IsNullOrWhiteSpace(split.Error), "Identity split fixture");
            var paths = Enumerable.Range(0, 4).Select(i => prefix + $"-{i:00}.mp4").ToArray();
            long[] counts = [48, 48, 48, 48];
            async Task<bool> Exact(string[] candidates)
            {
                try
                {
                    await ResearchFrameIdentity.RequireExactAsync(tools.Ffmpeg, source, candidates, counts, 640, 360, ct);
                    return true;
                }
                catch (InvalidDataException) { return false; }
                catch (InvalidOperationException ex) when (ex.InnerException is InvalidDataException) { return false; }
            }
            if (!open)
            {
                Check(await Exact(paths), "Closed GOP staged frames match source");
                Check(!await Exact([paths[1], paths[0], paths[2], paths[3]]), "Same-count swapped chunks rejected");
                Check(!await Exact([paths[0], paths[0], paths[2], paths[3]]), "Same-count duplicate chunks rejected");
            }
            else
            {
                // The local FFmpeg 7.1.5 fixture loses frames. Other versions may split
                // differently: do not make successful exact decoding itself a failure.
                Console.WriteLine("Open GOP staged frame identity: " + (await Exact(paths) ? "exact" : "rejected"));
            }
        }
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        bool observed = false;
        try { await ResearchFrameIdentity.RequireExactAsync(tools.Ffmpeg, "unused", ["a", "b"], [1L, 1L], 2, 2, canceled.Token); }
        catch (OperationCanceledException) { observed = true; }
        Check(observed, "Identity screen pre-cancel does not start decoder");
    }

    private static void CheckTwoStageOrder()
    {
        static long Simulate(TwoStageOrder.Cost[] jobs, IReadOnlyList<int> order)
        {
            long encodeEnd = 0, verifyEnd = 0, previousVerifyEnd = 0;
            foreach (int i in order)
            {
                long nextEncode = Math.Max(encodeEnd, previousVerifyEnd) + jobs[i].Encode;
                long nextVerify = Math.Max(nextEncode, verifyEnd) + jobs[i].Verify;
                previousVerifyEnd = verifyEnd;
                encodeEnd = nextEncode;
                verifyEnd = nextVerify;
            }
            return verifyEnd;
        }

        static long Oracle(TwoStageOrder.Cost[] jobs)
        {
            long best = long.MaxValue;
            var order = Enumerable.Range(0, jobs.Length).ToArray();
            void Visit(int position)
            {
                if (position == order.Length)
                {
                    best = Math.Min(best, Simulate(jobs, order));
                    return;
                }
                for (int i = position; i < order.Length; i++)
                {
                    (order[position], order[i]) = (order[i], order[position]);
                    Visit(position + 1);
                    (order[position], order[i]) = (order[i], order[position]);
                }
            }
            Visit(0);
            return best;
        }

        TwoStageOrder.Cost[] counter = [new(7,20), new(21,36), new(9,20), new(49,32), new(3,46), new(5,20)];
        var optimized = TwoStageOrder.Optimize(counter);
        Check(optimized.Makespan == 180 &&
            Simulate(counter, [0,1,2,3,4,5]) == 211 &&
            Simulate(counter, [4,5,0,2,1,3]) == 191 &&
            Simulate(counter, optimized.Order) == 180, "Bounded pipeline Johnson counterexample");
        Check(TwoStageOrder.Optimize([new(3,4)]).Makespan == 7, "Single pipeline job");
        var max = TwoStageOrder.Optimize(Enumerable.Repeat(new TwoStageOrder.Cost(3, 5), TwoStageOrder.MaxJobs).ToArray());
        Check(max.Makespan == 63 && max.Order.Distinct().Count() == 12, "Bounded maximum queue");
        var extreme = TwoStageOrder.Optimize([new(long.MaxValue - 2, 1)]);
        Check(extreme.Makespan == long.MaxValue - 1, "Near-limit valid cost");
        bool rejected = false;
        try { TwoStageOrder.Optimize([new(long.MaxValue, 1)]); }
        catch (OverflowException) { rejected = true; }
        Check(rejected, "Cost overflow rejected");
        foreach (var invalid in new TwoStageOrder.Cost[][] { [], [new(0,1)], new TwoStageOrder.Cost[13] })
        {
            rejected = false;
            try { TwoStageOrder.Optimize(invalid); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "Invalid pipeline cost or size rejected");
        }
        var rng = new Random(20261207);
        for (int trial = 0; trial < 256; trial++)
        {
            var jobs = Enumerable.Range(0, 6).Select(_ => new TwoStageOrder.Cost(rng.Next(1,51), rng.Next(1,51))).ToArray();
            var actual = TwoStageOrder.Optimize(jobs);
            Check(actual.Order.Order().SequenceEqual(Enumerable.Range(0,6)) &&
                actual.Makespan == Simulate(jobs, actual.Order) && actual.Makespan == Oracle(jobs),
                "Two-stage optimizer differs from exhaustive recurrence");
        }
        Console.WriteLine("Two-stage bounded scheduling: 256 exhaustive permutation oracles passed.");
    }

    public static async Task RunAsync(Toolchain tools,string root,CancellationToken ct)
    {
        CheckPlanner();
        CheckTwoStageOrder();
        await CheckFrameIdentityAsync(tools, root, ct);
        var source=Path.Combine(root,"keyframe high resolution.mp4");
        var fixture=await ProcessRunner.RunAsync(tools.Ffmpeg,["-v","error","-nostdin","-n","-f","lavfi","-i","testsrc2=s=1920x1080:r=30:d=12","-f","lavfi","-i","sine=frequency=660:sample_rate=48000:duration=12","-c:v","libx264","-preset","ultrafast","-crf","18","-g","75","-keyint_min","75","-sc_threshold","0","-threads","2","-pix_fmt","yuv420p","-c:a","aac",source],ct);
        Check(fixture.ExitCode==0&&string.IsNullOrWhiteSpace(fixture.Error),"1080p fixture: "+fixture.Error);
        var plan=new Plan("Research","libx264",1080,2_000_000,0,"medium",false);
        var modes=new[]{"continuous","equal","aligned","aligned-long-first"};
        for(int rep=0;rep<2;rep++)
        foreach(string mode in rep==0?modes:modes.Reverse().ToArray())
        {
            var path=Path.Combine(root,$"keyframe-{rep}-{mode}.mp4");
            var watch=Stopwatch.StartNew();
            var report=await Encoder.EncodeResearchAsync(tools.Ffmpeg,tools.Ffprobe,source,path,plan,ct,experimentalSplit:mode!="continuous",encoderThreads:4,splitSegments:4,splitWorkers:2,keyframeAligned:mode.StartsWith("aligned",StringComparison.Ordinal),researchCrf:23,longestFirst:mode=="aligned-long-first");
            watch.Stop();
            var quality=await ProcessRunner.RunAsync(tools.Ffmpeg,["-hide_banner","-nostdin","-i",source,"-i",path,"-filter_complex","[0:v][1:v]ssim","-an","-f","null","-"],ct);
            var match=Regex.Match(quality.Error,@"All:([0-9.]+)");
            Check(quality.ExitCode==0&&match.Success&&report.OutputBytes==new FileInfo(path).Length,"1080p SSIM measurement");
            Console.WriteLine(FormattableString.Invariant($"KEYFRAME_SCREEN rep={rep} mode={mode} seconds={watch.Elapsed.TotalSeconds:F6} encode={report.Encoding.TotalSeconds:F6} bytes={report.OutputBytes} ssim={match.Groups[1].Value}"));
            File.Delete(path);
        }
        Console.WriteLine("1080p CRF research screen passed with existing publication checks.");
    }
}
