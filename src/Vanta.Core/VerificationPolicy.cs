namespace Vanta.Core;

internal enum VerificationRoute { Serial, Parallel, SingleDecode, Interleaved }

// A resolved policy cannot be fabricated by callers or mutated with 'with'.
// Metadata-dependent choices live here; execution receives one route.
internal sealed class VerificationPolicy
{
    internal VerificationRoute Route {get;}
    internal bool FusedAudio=>AudioHash==SerialAudioHash.Fused;
    internal bool ParallelAudioHash=>AudioHash==SerialAudioHash.Parallel;
    internal bool InterleavedFallback {get;}
    internal bool ExtendedAudio {get;}
    private SerialAudioHash AudioHash {get;}
    internal bool SingleDecode=>Route is VerificationRoute.SingleDecode or VerificationRoute.Interleaved;
    internal bool Interleaved=>Route==VerificationRoute.Interleaved;
    internal bool ParallelDecode=>Route==VerificationRoute.Parallel;

    internal VerificationTier Tier {get;}

    private VerificationPolicy(VerificationRoute route,SerialAudioHash audioHash,bool fallback,bool extendedAudio,VerificationTier tier)
    {Route=route;AudioHash=audioHash;InterleavedFallback=fallback;ExtendedAudio=extendedAudio;Tier=tier;}

    internal static VerificationPolicy Resolve(VerificationRequest request,bool extendedAudio,int audioTracks)
    {
        bool autoInterleaved=request.Route==RequestedVerification.Automatic&&!extendedAudio&&audioTracks is >=1 and <=32;
        var route=request.Route switch
        {
            RequestedVerification.Serial=>VerificationRoute.Serial,
            RequestedVerification.Parallel=>VerificationRoute.Parallel,
            RequestedVerification.SingleDecode=>VerificationRoute.SingleDecode,
            RequestedVerification.Interleaved=>VerificationRoute.Interleaved,
            RequestedVerification.Automatic=>autoInterleaved?VerificationRoute.Interleaved:VerificationRoute.SingleDecode,
            _=>throw new ArgumentOutOfRangeException(nameof(request))
        };
        if(route==VerificationRoute.Interleaved&&(audioTracks is <1 or >32))throw new NotSupportedException("Combined packet research requires 1–32 audio tracks.");
        return new(route,request.AudioHash,autoInterleaved||request.AllowInterleavedFallback,extendedAudio,request.Tier);
    }
}
