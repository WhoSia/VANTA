namespace Vanta.Core;

internal enum RequestedVerification { Serial, Parallel, SingleDecode, Interleaved, Automatic }
internal enum SerialAudioHash { Independent, Fused, Parallel }

// Validated, immutable request before source metadata is available. Unlike
// legacy flag combinations, the route and serial audio strategy are exclusive.
internal sealed class VerificationRequest
{
    internal RequestedVerification Route {get;}
    internal SerialAudioHash AudioHash {get;}
    internal bool AllowInterleavedFallback {get;}
    internal VerificationTier Tier {get;}

    private VerificationRequest(RequestedVerification route,SerialAudioHash audioHash,bool allowInterleavedFallback,VerificationTier tier)
    {Route=route;AudioHash=audioHash;AllowInterleavedFallback=allowInterleavedFallback;Tier=tier;}

    // Fast is an ordinary-CPU tier only: research routes keep the Full contract.
    internal VerificationRequest WithTier(VerificationTier tier)
    {
        if(!Enum.IsDefined(tier))throw new ArgumentOutOfRangeException(nameof(tier));
        if(tier==VerificationTier.Fast&&(Route!=RequestedVerification.Serial||AudioHash!=SerialAudioHash.Independent||AllowInterleavedFallback))
            throw new ArgumentException("Fast verification excludes research validation routes; use Full.");
        return new(Route,AudioHash,AllowInterleavedFallback,tier);
    }

    internal static VerificationRequest Create(RequestedVerification route,SerialAudioHash audioHash=SerialAudioHash.Independent,bool allowInterleavedFallback=false)
    {
        if(!Enum.IsDefined(route))throw new ArgumentOutOfRangeException(nameof(route));
        if(!Enum.IsDefined(audioHash))throw new ArgumentOutOfRangeException(nameof(audioHash));
        if(route!=RequestedVerification.Serial&&audioHash!=SerialAudioHash.Independent)throw new ArgumentException("Serial audio policy requires serial verification.");
        if(allowInterleavedFallback&&route!=RequestedVerification.Interleaved)throw new ArgumentException("Explicit fallback requires interleaved verification.");
        return new(route,audioHash,allowInterleavedFallback,VerificationTier.Full);
    }

    // Keep legacy research call sites compatible. All contradictory verification
    // combinations fail before source opens; execution receives one typed request.
    // Cross-domain restrictions for automatic preview vs codec/research flags
    // remain at Encoder's public/research boundary.
    internal static VerificationRequest FromLegacy(bool automatic,bool singleDecode,bool parallelDecode,bool interleaved,bool fallback,bool fusedAudio,bool parallelAudioHash,bool nonContinuousCpu=false,bool hasSourceClock=false)
    {
        if(automatic&&(singleDecode||parallelDecode||interleaved||fallback||fusedAudio||parallelAudioHash||nonContinuousCpu))throw new ArgumentException("Automatic combined validation is isolated to ordinary CPU continuous research.");
        if(hasSourceClock&&!singleDecode)throw new ArgumentException("Source clock research requires single-decode validation.");
        if(fallback&&!interleaved)throw new ArgumentException("Interleaved fallback requires interleaved validation.");
        if(interleaved&&!singleDecode)throw new ArgumentException("Interleaved audio research requires single-decode validation.");
        if(singleDecode&&(parallelDecode||fusedAudio||parallelAudioHash||nonContinuousCpu))throw new ArgumentException("Single-decode research requires the independent continuous CPU validation baseline.");
        if(fusedAudio&&parallelAudioHash)throw new ArgumentException("Choose one research audio validation path.");
        if(parallelDecode&&(fusedAudio||parallelAudioHash||nonContinuousCpu))throw new ArgumentException("Parallel decode research requires the independent continuous CPU validation baseline.");
        var route=automatic?RequestedVerification.Automatic:interleaved?RequestedVerification.Interleaved:singleDecode?RequestedVerification.SingleDecode:parallelDecode?RequestedVerification.Parallel:RequestedVerification.Serial;
        return Create(route,fusedAudio?SerialAudioHash.Fused:parallelAudioHash?SerialAudioHash.Parallel:SerialAudioHash.Independent,fallback);
    }
}
