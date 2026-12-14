namespace Vanta.Core;

internal enum HardwareInputPath { CpuDecode, RequiredResident, Automatic }

// One validated route crosses the transaction boundary. Legacy flags are
// translated once; execution does not select a route from independent booleans.
internal abstract class EncodeExecutionRequest
{
    private EncodeExecutionRequest(int? encoderThreads, int? researchCrf)
    {
        EncoderThreads = encoderThreads;
        ResearchCrf = researchCrf;
    }

    internal int? EncoderThreads { get; }
    internal int? ResearchCrf { get; }

    internal sealed class ContinuousCpu : EncodeExecutionRequest
    {
        internal ContinuousCpu(int? threads, int? crf, MotionSearchMode motionSearch)
            : base(threads, crf) => MotionSearch = motionSearch;

        internal MotionSearchMode MotionSearch { get; }

        internal ContinuousEncodeCommand Command(string input, Plan plan, int sourceHeight, bool tenBitSdr) =>
            ContinuousEncodeCommand.Software(input, plan, sourceHeight, EncoderThreads, ResearchCrf, MotionSearch, tenBitSdr);
    }

    internal sealed class SegmentedCpu : EncodeExecutionRequest
    {
        internal SegmentedCpu(int? threads, int? crf, int segments, int workers, bool keyframeAligned, bool longestFirst)
            : base(threads, crf)
        {
            Segments = segments;
            Workers = workers;
            KeyframeAligned = keyframeAligned;
            LongestFirst = longestFirst;
        }

        internal int Segments { get; }
        internal int Workers { get; }
        internal bool KeyframeAligned { get; }
        internal bool LongestFirst { get; }
    }

    internal sealed class Hardware : EncodeExecutionRequest
    {
        internal Hardware(string backend, HardwareInputPath inputPath, bool fast, int? asyncDepth)
            : base(null, null)
        {
            Backend = backend;
            InputPath = inputPath;
            Fast = fast;
            AsyncDepth = asyncDepth;
        }

        internal string Backend { get; }
        internal HardwareInputPath InputPath { get; }
        internal bool Fast { get; }
        internal int? AsyncDepth { get; }

        internal ContinuousEncodeCommand Command(string input, Plan plan, string sourceCodec, int sourceHeight, bool selectedResident)
        {
            if ((InputPath == HardwareInputPath.CpuDecode && selectedResident) ||
                (InputPath == HardwareInputPath.RequiredResident && !selectedResident))
                throw new InvalidOperationException("Resolved GPU path contradicts the execution request.");
            return ContinuousEncodeCommand.Hardware(input, plan, sourceCodec, sourceHeight, Backend, selectedResident, Fast, AsyncDepth);
        }
    }

    // Retain the old research API as an adapter. Non-default segment counts
    // remain ignored for continuous requests, as in the old API.
    internal static EncodeExecutionRequest FromLegacy(Plan plan, bool split = false,
        int? threads = null, int? crf = null, int segments = 2, int workers = 2,
        bool keyframeAligned = false, bool longestFirst = false,
        MotionSearchMode motionSearch = MotionSearchMode.Default,
        string? backend = null, bool resident = false, bool fast = false,
        int? asyncDepth = null, bool autoResident = false)
    {
        if (autoResident && (backend is null || resident || asyncDepth.HasValue))
            throw new ArgumentException("Automatic GPU path requires an explicit backend without a forced resident path or depth.");
        HardwareEncoderPolicy.ValidateAsyncDepth(backend, resident, asyncDepth);
        if (resident)
            HardwareEncoderPolicy.ValidateResident(backend ?? "");
        if (fast)
            HardwareEncoderPolicy.ValidateFast(backend ?? "", true);
        if (backend is not null)
            HardwareEncoderPolicy.Validate(backend, plan, split, crf, threads);
        ThreadBudget.ValidateEncoder(threads, split && segments == 2 && workers == 2);
        if (crf is int value && (value < 0 || value > 51 || plan.Codec != "libx264"))
            throw new ArgumentException("Research CRF requires H.264 and a value from 0 to 51.");
        if ((keyframeAligned || longestFirst) && !split)
            throw new ArgumentException("Research partition or scheduling requires segmented mode.");
        if (!Enum.IsDefined(motionSearch))
            throw new ArgumentOutOfRangeException(nameof(motionSearch));
        if (motionSearch != MotionSearchMode.Default &&
            (split || backend is not null || crf.HasValue || plan.Codec != "libx264" || plan.Preset != "veryfast"))
            throw new ArgumentException("Motion search requires continuous H.264 veryfast ABR.");

        if (backend is not null)
            return new Hardware(backend, autoResident ? HardwareInputPath.Automatic :
                resident ? HardwareInputPath.RequiredResident : HardwareInputPath.CpuDecode, fast, asyncDepth);

        if (!split)
            return new ContinuousCpu(threads, crf, motionSearch);

        // Reject invalid resource geometry before touching the source or scratch.
        if (segments is < 2 or > 16 || workers < 1 || workers > Math.Min(segments, 8) ||
            threads is int requested && requested < workers)
            throw new ArgumentException("Research split requires 2–16 segments, 1–8 workers, and at least one encoder thread per worker.");
        return new SegmentedCpu(threads, crf, segments, workers, keyframeAligned, longestFirst);
    }
}
