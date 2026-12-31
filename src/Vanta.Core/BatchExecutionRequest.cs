namespace Vanta.Core;

// One validated batch execution route, translated once from legacy flags.
// Execution must not re-decide mutually exclusive options from booleans.
internal sealed class BatchExecutionRequest
{
    internal int Parallelism { get; }
    internal int? TotalEncoderThreads { get; }
    internal bool Adaptive { get; }
    internal bool SerializeValidation { get; }
    internal bool StagePipeline { get; }
    internal string? Backend { get; }
    internal bool Resident { get; }
    internal bool Fast { get; }
    internal bool AutoResident { get; }
    internal bool CombinedValidation { get; }
    internal bool HardwareCombinedVerification { get; }
    // Pipeline mode admits one encoder at a time, so it keeps the full request.
    internal int? JobThreads => ThreadBudget.PerJob(TotalEncoderThreads, StagePipeline ? 1 : Parallelism);

    private BatchExecutionRequest(int parallelism, int? totalEncoderThreads, bool adaptive,
        bool serializeValidation, bool stagePipeline, string? backend, bool resident, bool fast,
        bool autoResident, bool combinedValidation, bool hardwareCombinedVerification)
    {
        Parallelism = parallelism;
        TotalEncoderThreads = totalEncoderThreads;
        Adaptive = adaptive;
        SerializeValidation = serializeValidation;
        StagePipeline = stagePipeline;
        Backend = backend;
        Resident = resident;
        Fast = fast;
        AutoResident = autoResident;
        CombinedValidation = combinedValidation;
        HardwareCombinedVerification = hardwareCombinedVerification;
    }

    // Validate every option combination before a job is admitted or a callback
    // runs. Defaults match the existing CPU continuous batch entry point.
    internal static BatchExecutionRequest Create(int parallelism, int? totalEncoderThreads,
        bool adaptive = false, bool serializeValidation = false, bool stagePipeline = false,
        string? backend = null, bool resident = false, bool fast = false, bool autoResident = false,
        bool combinedValidation = false, bool hardwareCombinedVerification = false)
    {
        if (parallelism is < 1 or > 2)
            throw new ArgumentOutOfRangeException(nameof(parallelism));
        if (autoResident && resident)
            throw new ArgumentException("Choose automatic or required resident mode, not both.");
        if (combinedValidation && backend is not null)
            throw new ArgumentException("Combined pipeline factorial requires CPU encoding.");
        if (hardwareCombinedVerification && (backend is null || combinedValidation))
            throw new ArgumentException("Hardware combined verification requires an explicit GPU only.");
        if (backend is not null)
        {
            _ = HardwareEncoderPolicy.SoftwareFamily(backend);
            HardwareEncoderPolicy.ValidateFast(backend, fast);
            if (resident) HardwareEncoderPolicy.ValidateResident(backend);
            if (totalEncoderThreads.HasValue)
                throw new ArgumentException("Device trials require automatic threads.");
        }
        else if (resident || fast || autoResident)
            throw new ArgumentException("Device options require an explicit backend.");
        if (adaptive && (totalEncoderThreads is null || backend is not null))
            throw new ArgumentException("Adaptive thread allocation requires CPU encoding with an explicit total encoder thread budget.");
        // The pipeline keeps one full per-encoder budget, while adaptive admission
        // splits that budget across workers; together they admit nothing.
        if (adaptive && stagePipeline)
            throw new ArgumentException("Adaptive thread allocation and the encoder pipeline are mutually exclusive.");
        _ = ThreadBudget.PerJob(totalEncoderThreads, stagePipeline ? 1 : parallelism);
        return new(parallelism, totalEncoderThreads, adaptive, serializeValidation, stagePipeline,
            backend, resident, fast, autoResident, combinedValidation, hardwareCombinedVerification);
    }
}
