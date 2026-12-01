namespace Vanta.Core;

// A resolved policy has one video verification route. Audio options belong to
// that route, not to the UI, queue, or file publication transaction.
internal enum VerificationRoute { Serial, Parallel, SingleDecode, Interleaved }
internal sealed record VerificationPolicy(VerificationRoute Route,bool FusedAudio,bool ParallelAudioHash,bool InterleavedFallback,bool ExtendedAudio)
{
    internal bool SingleDecode=>Route is VerificationRoute.SingleDecode or VerificationRoute.Interleaved;
    internal bool Interleaved=>Route==VerificationRoute.Interleaved;
    internal bool ParallelDecode=>Route==VerificationRoute.Parallel;

    // Resolve after authoritative probe. Legacy research-call validation still
    // runs before opening the source; this function owns metadata-dependent selection.
    internal static VerificationPolicy Resolve(bool automatic,bool singleDecode,bool parallelDecode,bool interleaved,bool fallback,bool fusedAudio,bool parallelAudioHash,bool extendedAudio,int audioTracks)
    {
        if(automatic)
        {
            singleDecode=true;
            interleaved=!extendedAudio&&audioTracks is >=1 and <=32;
            fallback=interleaved;
        }
        if(interleaved&&(audioTracks is <1 or >32))throw new NotSupportedException("Combined packet research requires 1–32 audio tracks.");
        var route=interleaved?VerificationRoute.Interleaved:singleDecode?VerificationRoute.SingleDecode:parallelDecode?VerificationRoute.Parallel:VerificationRoute.Serial;
        return new(route,fusedAudio,parallelAudioHash,fallback,extendedAudio);
    }
}
