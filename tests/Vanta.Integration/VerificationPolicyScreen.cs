using Vanta.Core;

internal static class VerificationPolicyScreen
{
    private static void Check(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
    internal static void Run()
    {
        // Independent specification of the metadata-dependent automatic policy.
        foreach(int tracks in new[]{0,1,2,31,32,33,64})
        foreach(bool extended in new[]{false,true})
        {
            var p=VerificationPolicy.Resolve(true,false,false,false,false,false,false,extended,tracks);
            bool combined=!extended&&tracks>0&&tracks<=32;
            Check(p.Route==(combined?VerificationRoute.Interleaved:VerificationRoute.SingleDecode)&&p.SingleDecode&&p.Interleaved==combined&&p.InterleavedFallback==combined&&p.ExtendedAudio==extended,"Automatic policy boundary");
        }
        var serial=VerificationPolicy.Resolve(false,false,false,false,false,true,false,false,1);
        Check(serial.Route==VerificationRoute.Serial&&serial.FusedAudio&&!serial.SingleDecode,"Serial fused policy");
        var parallel=VerificationPolicy.Resolve(false,false,true,false,false,false,false,false,1);
        Check(parallel.Route==VerificationRoute.Parallel&&parallel.ParallelDecode&&!parallel.SingleDecode,"Parallel policy");
        var single=VerificationPolicy.Resolve(false,true,false,false,false,false,false,true,1);
        Check(single.Route==VerificationRoute.SingleDecode&&single.ExtendedAudio&&!single.Interleaved,"Extended per-track policy");
        var explicitCombined=VerificationPolicy.Resolve(false,true,false,true,false,false,false,false,32);
        Check(explicitCombined.Route==VerificationRoute.Interleaved&&!explicitCombined.InterleavedFallback,"Explicit interleave without fallback");
        foreach(int tracks in new[]{0,33})
        {
            bool rejected=false;
            try{_=VerificationPolicy.Resolve(false,true,false,true,false,false,false,false,tracks);}
            catch(NotSupportedException){rejected=true;}
            Check(rejected,"Explicit invalid interleave track count");
        }
        Console.WriteLine("Verification policy: 14 automatic boundaries, 4 explicit routes, 2 invalid track counts passed.");
    }
}
