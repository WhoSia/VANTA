using Vanta.Core;

internal static class ExecutionRequestScreen
{
    internal static void Run()
    {
        var avc = new Plan("Request test", "libx264", 720, 2_000_000, 0, "veryfast", false);
        var hevc = avc with { Codec = "libx265", Preset = "medium" };
        void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
        void Reject(Action action)
        {
            try { action(); }
            catch (ArgumentException) { return; }
            throw new InvalidDataException("Contradictory execution request accepted.");
        }

        Check(EncodeExecutionRequest.FromLegacy(avc) is EncodeExecutionRequest.ContinuousCpu
            { EncoderThreads: null, ResearchCrf: null, MotionSearch: MotionSearchMode.Default }, "Default CPU route");
        Check(EncodeExecutionRequest.FromLegacy(avc, threads: 4, crf: 23) is EncodeExecutionRequest.ContinuousCpu
            { EncoderThreads: 4, ResearchCrf: 23 }, "CRF route");
        Check(EncodeExecutionRequest.FromLegacy(avc, split: true, threads: 4, crf: 23,
            segments: 8, workers: 4, keyframeAligned: true, longestFirst: true) is EncodeExecutionRequest.SegmentedCpu
            { EncoderThreads: 4, ResearchCrf: 23, Segments: 8, Workers: 4, KeyframeAligned: true, LongestFirst: true },
            "Segment settings retained");
        foreach (var path in Enum.GetValues<HardwareInputPath>())
        {
            var request = EncodeExecutionRequest.FromLegacy(hevc, backend: "hevc_qsv",
                resident: path == HardwareInputPath.RequiredResident, autoResident: path == HardwareInputPath.Automatic);
            Check(request is EncodeExecutionRequest.Hardware gpu && gpu.InputPath == path &&
                gpu.Backend == "hevc_qsv" && gpu.EncoderThreads is null && gpu.ResearchCrf is null, "Hardware path " + path);
        }

        int cases = 0;
        for (int segments = 1; segments <= 17; segments++)
        for (int workers = 0; workers <= 9; workers++)
        foreach (int? threads in new int?[] { null, 1, 2, 3, 4, 8, 64, 65 })
        {
            bool expected = segments >= 2 && segments <= 16 && workers >= 1 &&
                workers <= Math.Min(segments, 8) && (threads is null ||
                    (threads >= workers && threads <= 64 &&
                    (segments != 2 || workers != 2 || threads % 2 == 0)));
            bool actual;
            try
            {
                actual = EncodeExecutionRequest.FromLegacy(avc, split: true, threads: threads,
                    segments: segments, workers: workers) is EncodeExecutionRequest.SegmentedCpu;
            }
            catch (ArgumentException) { actual = false; }
            Check(actual == expected, $"Segment boundary {segments}/{workers}/{threads}");
            cases++;
        }
        Reject(() => EncodeExecutionRequest.FromLegacy(hevc, split: true, backend: "hevc_qsv"));
        Reject(() => EncodeExecutionRequest.FromLegacy(hevc, threads: 4, backend: "hevc_qsv"));
        Reject(() => EncodeExecutionRequest.FromLegacy(hevc, crf: 23, backend: "hevc_qsv"));
        Reject(() => EncodeExecutionRequest.FromLegacy(hevc, backend: "h264_qsv"));
        Reject(() => EncodeExecutionRequest.FromLegacy(hevc, backend: "hevc_qsv", resident: true, autoResident: true));
        Reject(() => EncodeExecutionRequest.FromLegacy(hevc, backend: "hevc_qsv", autoResident: true, asyncDepth: 8));
        Reject(() => EncodeExecutionRequest.FromLegacy(hevc, backend: "hevc_qsv", asyncDepth: 8));
        Reject(() => EncodeExecutionRequest.FromLegacy(avc, autoResident: true));
        Reject(() => EncodeExecutionRequest.FromLegacy(avc, fast: true));
        Reject(() => EncodeExecutionRequest.FromLegacy(avc, resident: true));
        Reject(() => EncodeExecutionRequest.FromLegacy(avc, keyframeAligned: true));
        Reject(() => EncodeExecutionRequest.FromLegacy(avc, longestFirst: true));
        Reject(() => EncodeExecutionRequest.FromLegacy(avc, crf: 52));
        Reject(() => EncodeExecutionRequest.FromLegacy(avc, split: true, motionSearch: MotionSearchMode.Diamond));
        var cpuDecode = (EncodeExecutionRequest.Hardware)EncodeExecutionRequest.FromLegacy(hevc, backend: "hevc_qsv");
        bool refused = false;
        try { cpuDecode.Command("source.mp4", hevc, "h264", 720, selectedResident: true); }
        catch (InvalidOperationException) { refused = true; }
        Check(refused, "Resolved hardware route may not contradict explicit CPU decode request");
        var automatic = (EncodeExecutionRequest.Hardware)EncodeExecutionRequest.FromLegacy(hevc,
            backend: "hevc_qsv", autoResident: true);
        Check(automatic.Command("source.mp4", hevc, "h264", 720, selectedResident: true)
            .ForStagingOutput("out.mp4").Contains("+qsv"), "Automatic resident selection");
        Check(automatic.Command("source.mp4", hevc, "h264", 720, selectedResident: false)
            .ForStagingOutput("out.mp4").Contains("yuv420p"), "Automatic nonresident selection");
        Console.WriteLine($"Execution request: {cases} split geometry cases, route projections and contradiction controls passed.");
    }
}
