// Local research utility; no network or telemetry. Node.js 22+.
import { readFileSync } from "node:fs";

function compareOwnerPairs(pairs) {
    const require=(ok,reason)=>{if(!ok)throw new Error(reason);};
    const validNumber=(n,positive=false)=>typeof n==="number"&&Number.isFinite(n)&&(positive?n>0:n>=0);
    const knownText=x=>typeof x==="string"&&x.length>0;
    const equalFields=(a,b,fields)=>fields.every(k=>Object.hasOwn(a,k)&&Object.hasOwn(b,k)&&a[k]===b[k]);
    require(Array.isArray(pairs)&&pairs.length>0&&pairs.length<=100,"Expected 1–100 explicit paired observations");
    const rows=pairs.map((pair,index)=>{
        require(pair&&pair.sameLocalSource===true&&pair.playbackChecked===true,`Pair ${index+1}: confirm same local source and playback for both outputs`);
        const a=pair.ordinary,b=pair.preview;
        for(const r of [a,b]){
            require(r&&r.schema===1&&r.source&&r.settings&&r.execution&&r.seconds,`Pair ${index+1}: invalid evidence schema`);
            require(knownText(r.build)&&knownText(r.ffmpegVersion)&&Number.isInteger(r.logicalProcessors)&&r.logicalProcessors>0,`Pair ${index+1}: missing environment`);
            require(knownText(r.source.Codec)&&["Width","Height","Fps","Seconds","bytes"].every(k=>validNumber(r.source[k],true))&&Number.isInteger(r.source.AudioTracks)&&r.source.AudioTracks>=0,`Pair ${index+1}: invalid source metadata`);
            require(knownText(r.settings.codec)&&knownText(r.settings.preset)&&validNumber(r.settings.height,true)&&validNumber(r.settings.videoBitsPerSecond,true)&&(r.settings.requestedEncoderThreads===null||Number.isInteger(r.settings.requestedEncoderThreads)&&r.settings.requestedEncoderThreads>0)&&r.settings.experimentalSplit===false,`Pair ${index+1}: require continuous CPU settings`);
            require(r.execution.hardwareEncoder===null&&r.execution.gpuResident===false&&typeof r.execution.singleDecodeValidation==="boolean"&&typeof r.execution.interleavedAudioFallbackUsed==="boolean",`Pair ${index+1}: require actual CPU route`);
            require(validNumber(r.outputBytes,true)&&validNumber(r.seconds.total,true)&&["preparation","encoding","validation","publication","validationAdmissionWait"].every(k=>validNumber(r.seconds[k])),`Pair ${index+1}: invalid measurement`);
            require(r.seconds.concurrentTimelineDecode===null&&r.seconds.hardwareQualification===0,`Pair ${index+1}: unexpected research or hardware timing`);
            const accounted=["preparation","encoding","validation","publication","validationAdmissionWait"].reduce((v,k)=>v+r.seconds[k],0);
            require(Math.abs(accounted-r.seconds.total)<=Math.max(.01,r.seconds.total*1e-5),`Pair ${index+1}: inconsistent stage accounting`);
        }
        require(a.execution.singleDecodeValidation===false&&b.execution.singleDecodeValidation===true,`Pair ${index+1}: ordinary/preview route mismatch`);
        require(equalFields(a,b,["build","ffmpegVersion","logicalProcessors"])&&equalFields(a.source,b.source,["Codec","Width","Height","Fps","Seconds","AudioTracks","bytes"])&&equalFields(a.settings,b.settings,["codec","height","videoBitsPerSecond","preset","requestedEncoderThreads","experimentalSplit"]),`Pair ${index+1}: settings or source metadata differ`);
        const byteDelta=b.outputBytes/a.outputBytes-1;
        return {pair:index+1,ordinarySeconds:a.seconds.total,previewSeconds:b.seconds.total,reduction:1-b.seconds.total/a.seconds.total,byteDelta,byteComparable:Math.abs(byteDelta)<=.05,previewFallback:b.execution.interleavedAudioFallbackUsed};
    });
    // Keep different source/settings groups separate; don't pool incompatible
    // videos or plans merely because each individual pair is comparable.
    const signature=r=>JSON.stringify([r.build,r.ffmpegVersion,r.logicalProcessors,...["Codec","Width","Height","Fps","Seconds","AudioTracks","bytes"].map(k=>r.source[k]),...["codec","height","videoBitsPerSecond","preset","requestedEncoderThreads","experimentalSplit"].map(k=>r.settings[k])]);
    const first=signature(pairs[0].ordinary);
    require(pairs.every(p=>signature(p.ordinary)===first),"Do not pool different source metadata, settings or environments");
    const values=rows.map(r=>r.reduction).sort((a,b)=>a-b);
    const middle=(values[Math.floor((values.length-1)/2)]+values[Math.floor(values.length/2)])/2;
    const sizeComparable=rows.every(r=>r.byteComparable);
    return {schema:1,scope:"Owner-attested same local source and playback; metadata/size/time screen only. No independent content identity, quality or hash proof.",pairs:rows.length,medianReduction:middle,minReduction:values[0],maxReduction:values[values.length-1],allSizeComparable:sizeComparable,previewFallbacks:rows.filter(r=>r.previewFallback).length,observationalScreen:rows.length>=3&&sizeComparable&&middle>=.15,releaseAuthorized:false,rows};
}

function testOwnerCompare() {
    const clone=x=>JSON.parse(JSON.stringify(x));
    const check=(ok,msg)=>{if(!ok)throw new Error(msg);};
    const make=(preview=false,total=10)=>({schema:1,build:"0.4.0+test",ffmpegVersion:"9.1",logicalProcessors:4,source:{Codec:"h264",Width:1280,Height:720,Fps:30,Seconds:8,AudioTracks:1,bytes:1000},settings:{codec:"libx264",height:720,videoBitsPerSecond:1000000,preset:"veryfast",requestedEncoderThreads:null,experimentalSplit:false},execution:{hardwareEncoder:null,gpuResident:false,singleDecodeValidation:preview,interleavedAudioFallbackUsed:false},seconds:{preparation:1,encoding:total-3,validation:1.5,publication:.5,validationAdmissionWait:0,total,concurrentTimelineDecode:null,hardwareQualification:0},outputBytes:700});
    const pair=()=>({sameLocalSource:true,playbackChecked:true,ordinary:make(),preview:make(true,8)});
    const valid=[pair(),pair(),pair()];
    let out=compareOwnerPairs(valid);
    check(out.observationalScreen&&Math.abs(out.medianReduction-.2)<1e-10&&!out.releaseAuthorized,"Valid screen");
    check(!compareOwnerPairs([pair()]).observationalScreen,"Too few pairs");
    const slow=pair();slow.preview.seconds.encoding=6.5;slow.preview.seconds.total=9.5;
    check(!compareOwnerPairs([slow,clone(slow),clone(slow)]).observationalScreen,"Below speed gate");
    const large=pair();large.preview.outputBytes=800;
    check(!compareOwnerPairs([large,pair(),pair()]).observationalScreen,"Size mismatch");
    const fallback=pair();fallback.preview.execution.interleavedAudioFallbackUsed=true;
    check(compareOwnerPairs([fallback]).previewFallbacks===1,"Fallback recorded");
    const invalid=[
        ["no same source confirmation",p=>p[0].sameLocalSource=false],
        ["no playback confirmation",p=>p[0].playbackChecked=false],
        ["wrong preview route",p=>p[0].preview.execution.singleDecodeValidation=false],
        ["GPU route",p=>p[0].preview.execution.hardwareEncoder="h264_qsv"],
        ["different bitrate",p=>p[0].preview.settings.videoBitsPerSecond++],
        ["different source duration",p=>p[0].preview.source.Seconds++],
        ["different FFmpeg",p=>p[0].preview.ffmpegVersion="other"],
        ["invalid stage accounting",p=>p[0].preview.seconds.total++],
        ["unknown thread field",p=>delete p[0].preview.settings.requestedEncoderThreads],
        ["mixed groups",p=>{p[1].ordinary.source.bytes++;p[1].preview.source.bytes++;}],
    ];
    for(const [name,mutate] of invalid){
        const p=clone(valid);mutate(p);let rejected=false;
        try{compareOwnerPairs(p);}catch{rejected=true;}
        check(rejected,"Expected refusal: "+name);
    }
    return {positiveAndScreenControls:5,invalidControls:invalid.length,scope:"synthetic records only"};
}

try {
    const args=process.argv.slice(2);
    if(args.length===1&&args[0]==="--self-test")console.log(JSON.stringify(testOwnerCompare(),null,2));
    else if(args.length===1)console.log(JSON.stringify(compareOwnerPairs(JSON.parse(readFileSync(args[0],"utf8"))),null,2));
    else throw new Error("Usage: node owner-preview-compare.mjs pairs.json | --self-test");
} catch(error) { console.error(error.message);process.exitCode=1; }
