using Vanta.Core;

internal static class BatchExecutionRequestScreen
{
    internal static void Run()
    {
        void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
        int rejected = 0;
        void Reject<T>(Action action, string message) where T : Exception
        {
            try { action(); }
            catch (T) { rejected++; return; }
            throw new InvalidDataException(message);
        }

        // Legacy entry-point projections become one typed, validated request.
        var serial = BatchExecutionRequest.Create(1, 4);
        Check(serial is { Parallelism: 1, TotalEncoderThreads: 4, Adaptive: false, SerializeValidation: false,
                StagePipeline: false, Backend: null, Resident: false, Fast: false, AutoResident: false,
                CombinedValidation: false, HardwareCombinedVerification: false } && serial.JobThreads == 4,
            "Serial CPU request keeps the full thread budget");
        Check(BatchExecutionRequest.Create(2, 5).JobThreads == 2, "Two-worker request shares the budget");
        var pipeline = BatchExecutionRequest.Create(2, 4, serializeValidation: true, stagePipeline: true);
        Check(pipeline is { JobThreads: 4, StagePipeline: true, SerializeValidation: true, CombinedValidation: false },
            "Pipeline request keeps the full per-encoder budget and serializes validation");
        Check(BatchExecutionRequest.Create(2, 1, stagePipeline: true).JobThreads == 1,
            "Pipeline mode allows one encoder thread across two workers");
        Check(BatchExecutionRequest.Create(2, 4, combinedValidation: true) is
            { CombinedValidation: true, SerializeValidation: false, Backend: null }, "Combined CPU verification request");
        var adaptive = BatchExecutionRequest.Create(2, 5, adaptive: true);
        Check(adaptive is { Adaptive: true, JobThreads: 2, Parallelism: 2 }, "Adaptive request exposes a validated total budget");
        Check(BatchExecutionRequest.Create(2, null, serializeValidation: true, stagePipeline: true, backend: "hevc_qsv", fast: true) is
            { Backend: "hevc_qsv", Fast: true, JobThreads: null, StagePipeline: true }, "Hardware pipeline request");
        Check(BatchExecutionRequest.Create(1, null, backend: "h264_nvenc", autoResident: true) is
            { AutoResident: true, Resident: false }, "Automatic resident request");
        Check(BatchExecutionRequest.Create(2, null, backend: "h264_nvenc", hardwareCombinedVerification: true) is
            { HardwareCombinedVerification: true, CombinedValidation: false }, "Hardware combined verification request");

        // Mutually exclusive or invalid options fail before any job is admitted.
        Reject<ArgumentOutOfRangeException>(() => BatchExecutionRequest.Create(0, null), "Zero parallelism");
        Reject<ArgumentOutOfRangeException>(() => BatchExecutionRequest.Create(3, null), "Parallelism above two");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(1, null, backend: "h264_qsv", resident: true, autoResident: true),
            "Resident and automatic paths cannot coexist");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(1, null, combinedValidation: true, backend: "h264_qsv"),
            "Combined validation requires CPU encoding");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(1, null, hardwareCombinedVerification: true),
            "Hardware combined verification requires an explicit backend");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(1, null, combinedValidation: true,
            hardwareCombinedVerification: true, backend: "h264_qsv"), "Hardware combined verification rejects CPU combined mode");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(1, null, backend: "hevc_av1"), "Unknown hardware backend");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(1, null, backend: "h264_amf", fast: true),
            "Fast hardware preset requires NVENC or QSV");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(1, 2, backend: "h264_qsv"),
            "Device trials require automatic threads");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(1, null, resident: true), "Resident requires a backend");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(1, null, fast: true), "Fast requires a backend");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(1, null, autoResident: true), "Automatic resident requires a backend");
        if (!OperatingSystem.IsWindows())
            Reject<NotSupportedException>(() => BatchExecutionRequest.Create(1, null, backend: "h264_amf", resident: true),
                "AMF resident requires Windows");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(1, null, adaptive: true),
            "Adaptive allocation requires an explicit total thread budget");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(2, 4, adaptive: true, backend: "h264_qsv"),
            "Adaptive allocation requires CPU encoding");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(2, 1), "Thread budget below worker count");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(2, 1, adaptive: true), "Adaptive budget below worker count");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(2, 4, adaptive: true, stagePipeline: true),
            "Adaptive allocation cannot share the pipeline's full per-encoder budget");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(2, 2, adaptive: true, stagePipeline: true, serializeValidation: true),
            "Adaptive allocation with serialized validation and pipeline is refused at creation");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(1, 65), "Thread budget above the maximum");
        Reject<ArgumentException>(() => BatchExecutionRequest.Create(1, 0), "Zero thread budget");
        Console.WriteLine($"Batch execution request: typed projections and {rejected} rejection controls passed.");
    }
}
