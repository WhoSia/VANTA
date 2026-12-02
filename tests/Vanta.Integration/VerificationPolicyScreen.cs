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
            var p=VerificationPolicy.Resolve(VerificationRequest.Create(RequestedVerification.Automatic),extended,tracks);
            bool combined=!extended&&tracks>0&&tracks<=32;
            Check(p.Route==(combined?VerificationRoute.Interleaved:VerificationRoute.SingleDecode)&&p.SingleDecode&&p.Interleaved==combined&&p.InterleavedFallback==combined&&p.ExtendedAudio==extended,"Automatic policy boundary");
        }
        var serial=VerificationPolicy.Resolve(VerificationRequest.Create(RequestedVerification.Serial,SerialAudioHash.Fused),false,1);
        Check(serial.Route==VerificationRoute.Serial&&serial.FusedAudio&&!serial.SingleDecode,"Serial fused policy");
        var parallel=VerificationPolicy.Resolve(VerificationRequest.Create(RequestedVerification.Parallel),false,1);
        Check(parallel.Route==VerificationRoute.Parallel&&parallel.ParallelDecode&&!parallel.SingleDecode,"Parallel policy");
        var single=VerificationPolicy.Resolve(VerificationRequest.Create(RequestedVerification.SingleDecode),true,1);
        Check(single.Route==VerificationRoute.SingleDecode&&single.ExtendedAudio&&!single.Interleaved,"Extended per-track policy");
        var explicitCombined=VerificationPolicy.Resolve(VerificationRequest.Create(RequestedVerification.Interleaved),false,32);
        Check(explicitCombined.Route==VerificationRoute.Interleaved&&!explicitCombined.InterleavedFallback,"Explicit interleave without fallback");
        foreach(int tracks in new[]{0,33})
        {
            bool rejected=false;
            try{_=VerificationPolicy.Resolve(VerificationRequest.Create(RequestedVerification.Interleaved),false,tracks);}
            catch(NotSupportedException){rejected=true;}
            Check(rejected,"Explicit invalid interleave track count");
        }
        // Exhaustive compatibility oracle for all nine binary legacy inputs.
        // The allowed set is specified by exclusive route families, not by
        // copying the adapter's ordered rejection predicates.
        int accepted=0,rejectedCount=0;
        for(int mask=0;mask<512;mask++)
        {
            bool Bit(int bit)=>(mask&(1<<bit))!=0;
            bool automatic=Bit(0),singleDecode=Bit(1),parallelDecode=Bit(2),interleaved=Bit(3),fallback=Bit(4),fused=Bit(5),parallelHash=Bit(6),nonContinuous=Bit(7),sourceClock=Bit(8);
            bool serialRoute=!automatic&&!singleDecode&&!parallelDecode&&!interleaved&&!fallback&&!sourceClock&&!(fused&&parallelHash);
            bool parallelRoute=!automatic&&!singleDecode&&parallelDecode&&!interleaved&&!fallback&&!fused&&!parallelHash&&!nonContinuous&&!sourceClock;
            bool singleRoute=!automatic&&singleDecode&&!parallelDecode&&!fused&&!parallelHash&&!nonContinuous&&(!fallback||interleaved);
            bool automaticRoute=automatic&&!singleDecode&&!parallelDecode&&!interleaved&&!fallback&&!fused&&!parallelHash&&!nonContinuous&&!sourceClock;
            bool expected=serialRoute||parallelRoute||singleRoute||automaticRoute;
            VerificationRequest? request=null;
            try{request=VerificationRequest.FromLegacy(automatic,singleDecode,parallelDecode,interleaved,fallback,fused,parallelHash,nonContinuous,sourceClock);}
            catch(ArgumentException){}
            Check((request is not null)==expected,"Legacy compatibility mask "+mask);
            if(request is null){rejectedCount++;continue;}
            accepted++;
            var expectedRoute=automatic?RequestedVerification.Automatic:interleaved?RequestedVerification.Interleaved:singleDecode?RequestedVerification.SingleDecode:parallelDecode?RequestedVerification.Parallel:RequestedVerification.Serial;
            Check(request.Route==expectedRoute&&request.AllowInterleavedFallback==fallback&&request.AudioHash==(fused?SerialAudioHash.Fused:parallelHash?SerialAudioHash.Parallel:SerialAudioHash.Independent),"Legacy route mask "+mask);
        }
        void Reject(Action action)
        {
            bool rejected=false;
            try{action();}catch(ArgumentException){rejected=true;}
            Check(rejected,"Invalid typed request");
        }
        Reject(()=>VerificationRequest.Create((RequestedVerification)99));
        Reject(()=>VerificationRequest.Create(RequestedVerification.Serial,(SerialAudioHash)99));
        Reject(()=>VerificationRequest.Create(RequestedVerification.SingleDecode,SerialAudioHash.Fused));
        Reject(()=>VerificationRequest.Create(RequestedVerification.Serial,allowInterleavedFallback:true));
        Check(accepted+rejectedCount==512,"Compatibility test completeness");
        Console.WriteLine($"Verification request policy: 512 legacy combinations ({accepted} accepted, {rejectedCount} rejected), 4 invalid typed requests, 20 metadata/route checks passed.");
    }
}
