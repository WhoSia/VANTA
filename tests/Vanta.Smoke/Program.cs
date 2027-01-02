using Vanta.Core;
static void Check(bool condition,string name){if(!condition)throw new Exception(name);}
var source=new MediaInfo(2400000000,1800,1920,1080,59.94,"h264",1,128000);
var plans=Planner.Propose(source);
// Path-free allowlist, independent of WPF/FFmpeg and locale.
var evidencePlan=new Plan("PRIVATE-plan-name","libx264",720,2_000_000,0,"veryfast",false);
var evidenceReport=new EncodeReport(TimeSpan.FromSeconds(1),TimeSpan.FromSeconds(5),TimeSpan.FromSeconds(.5),TimeSpan.FromSeconds(1),TimeSpan.FromSeconds(.25),TimeSpan.FromSeconds(1),TimeSpan.FromSeconds(.25),TimeSpan.FromSeconds(9),100,200){AppliedPlan=evidencePlan,SingleDecodeValidation=true,RequestedEncoderThreads=4,ResidentQualification="PRIVATE-path"};
var evidence=CompletedRunEvidence.Json(source,evidenceReport,"9.1-test",false);
using(var parsed=System.Text.Json.JsonDocument.Parse(evidence))
{
    var root=parsed.RootElement;
    Check(root.GetProperty("schema").GetInt32()==1&&root.GetProperty("ffmpegVersion").GetString()=="9.1-test","Performance evidence schema/version");
    Check(root.GetProperty("seconds").GetProperty("total").GetDouble()==9&&root.GetProperty("seconds").GetProperty("validation").GetDouble()==2.75,"Performance evidence timing");
    Check(root.GetProperty("execution").GetProperty("singleDecodeValidation").GetBoolean()&&root.GetProperty("settings").GetProperty("requestedEncoderThreads").GetInt32()==4&&root.GetProperty("outputBytes").GetInt64()==100,"Performance evidence execution/size");
    Check(!evidence.Contains("PRIVATE-")&&!evidence.Contains("path",StringComparison.OrdinalIgnoreCase),"Performance evidence omits arbitrary plan name and diagnostic paths");
}

Check(plans.Count==3,"Three candidates");
Check(plans.All(p=>p.Savings(source)>0),"Positive savings");
var avcPlans=Planner.Propose(source,["libx264"]);
Check(avcPlans.Count==3&&avcPlans.All(p=>p.Codec=="libx264"&&p.Savings(source)>0),"Capability aware AVC planning");
Check(avcPlans[0].VideoBitsPerSecond>=plans[0].VideoBitsPerSecond,"Conservative AVC-only budget");
Check(Planner.Propose(source,["libx265"]).All(p=>p.Codec=="libx265"),"Capability aware HEVC planning");
Check(Planner.Propose(source,[]).Count==0&&Planner.Propose(source,["unsupported"]).Count==0,"No executable codec means no recommendation");
Check(Planner.Propose(source,["libx264","libx265"],"libx264").All(p=>p.Codec=="libx264")&&Planner.Propose(source,["libx264","libx265"],"libx264").Count==3,"Explicit AVC recommendation");
Check(Planner.Propose(source,["libx264"],"libx265").Count==0,"No fallback for unavailable preferred codec");
bool badPreference=false;try{Planner.Propose(source,null,"invalid");}catch(ArgumentException){badPreference=true;}
Check(badPreference,"Invalid recommendation preference rejected");
var manual=avcPlans[1] with {Name="Custom",Preset="veryfast",Height=720};
Check(PlanRules.Presets.Contains("superfast")&&!PlanRules.Presets.Contains("ultrafast"),"Explicit superfast option, ultrafast remains unavailable");
PlanRules.Validate(manual with {Preset="superfast"},source);
Check(BatchPlanSelection.Resolve(source,["libx264","libx265"],"Compact","libx265",manual)==manual,"Individual settings override shared policy");
Check(BatchPlanSelection.Resolve(source,["libx264","libx265"],"Quality","libx265",null)==plans[0],"Reset individual settings to shared policy");
Check(BatchPlanSelection.Resolve(source,["libx264","libx265"],"Quality","libx265",null,"veryfast")==plans[0] with {Preset="veryfast"},"Shared speed preset only changes preset");
Check(BatchPlanSelection.Resolve(source,["libx264","libx265"],"Compact","libx265",manual,"veryfast")==manual,"Individual preset overrides shared speed");
Check(BatchPlanSelection.Resolve(source,["libx264"],"Balanced","libx265",null) is null,"Unavailable shared tier stays unavailable");
bool overrideRejected=false;try{BatchPlanSelection.Resolve(source,["libx265"],"Quality",null,manual);}catch(ArgumentException){overrideRejected=true;}
Check(overrideRejected,"Unavailable manual codec rejected");
overrideRejected=false;try{BatchPlanSelection.Resolve(source,["libx264"],"Quality",null,manual with {Height=1081});}catch(ArgumentException){overrideRejected=true;}
Check(overrideRejected,"Invalid manual plan rejected");
Check(plans.Zip(plans.Skip(1)).All(x=>x.First.EstimateBytes(source)>x.Second.EstimateBytes(source)),"Ordered sizes");
Check(Decisions.Dominates([.8,.9],[.7,.9]),"Dominance");
Check(!Decisions.Dominates([.8,.7],[.7,.9]),"Trade-off");
Check(Math.Abs(Decisions.GeometricUtility([.25,1],[.5,.5])-.5)<1e-9,"Geometric utility");
Check(Decisions.GeometricUtility([0,1],[.5,.5])==0,"Zero score");
Check(plans.All(p=>!p.TwoPass && p.CopyAudio),"Executable pass and audio copy mode");
Check(plans.All(p=>p.EstimateBytes(source)>source.Seconds*source.AudioBitsPerSecond/8),"Audio budget included");
StreamTiming[] a=[new("video",0,10),new("audio",.2,9.8)];
Timeline.Validate(a,[new("video",1,10),new("audio",1.2,9.8)],30);
bool rejected=false;
try {Timeline.Validate(a,[new("video",0,10),new("audio",.4,9.6)],30);} catch(InvalidDataException){rejected=true;}
Check(rejected,"Relative start shift rejection");
rejected=false;
try {Timeline.Validate(a,[new("video",0,10),new("audio",.2,9.5)],30);} catch(InvalidDataException){rejected=true;}
Check(rejected,"Relative end drift rejection");
var target=900_000_000d;
var solved=plans[0] with {VideoBitsPerSecond=PlanRules.TargetRate(source,target)};
Check(solved.EstimateBytes(source)<=target && target-solved.EstimateBytes(source)<300,"Target size rounding");
foreach(var p in plans)PlanRules.Validate(p,source);
Check(Planner.Propose(source with {Codec="hevc"})[0].Savings(source)<plans[0].Savings(source),"Conservative efficient source");
Check(Planner.Propose(new MediaInfo(100_000,10,320,180,30,"hevc",1,70000)).Count==0,"Audio-dominated source shortage");
foreach(var bad in new[]{plans[0] with {Codec="invalid"},plans[0] with {Height=1081},plans[0] with {TwoPass=true},plans[0] with {Preset="invalid"}})
{
    rejected=false;try{PlanRules.Validate(bad,source);}catch(ArgumentException){rejected=true;}Check(rejected,"Unsupported plan rejected");
}
rejected=false;try{PlanRules.TargetRate(source,100);}catch(ArgumentException){rejected=true;}Check(rejected,"Impossible target rejected");
var offset=source with {Seconds=100,VideoDurationSeconds=90,AudioPayloadBytes=640000,VideoStreamRate=1_000_000};
var offsetPlan=plans[0] with {VideoBitsPerSecond=800000};
Check(Math.Abs(offsetPlan.EstimateBytes(offset)-(90*800000d/8+640000)*PlanRules.Overhead)<.001,"Per-stream size budget");
var offsetTarget=10_000_000d;
var offsetSolved=offsetPlan with {VideoBitsPerSecond=PlanRules.TargetRate(offset,offsetTarget)};
Check(offsetSolved.EstimateBytes(offset)<=offsetTarget && offsetTarget-offsetSolved.EstimateBytes(offset)<12,"Per-stream inverse budget");
Check(Planner.Propose(offset)[0].VideoBitsPerSecond==950000,"Measured source video rate used");
Check(Planner.Propose(source with {Fps=double.NaN})[0].VideoBitsPerSecond>=plans[0].VideoBitsPerSecond,"Unknown FPS is conservative");
var observed=new List<EncodeProgress>();
var parser=new ProgressParser(10,new ImmediateProgress(observed.Add));
foreach(var line in new[]{"out_time_us=N/A","out_time_us=-5","out_time_us=3000000","out_time_us=2000000","out_time_us=10000000"})parser.Read(line);
Check(observed.Count==2 && observed[0].Fraction==.3 && observed[1].Fraction==.999,"Monotonic encoding progress capped before validation");
Check(new EncodeProgress("Encoding",.999).DisplayPercent==99&&new EncodeProgress("Complete",1).DisplayPercent==100&&new EncodeProgress("Validating",null).DisplayPercent is null,"Progress display never rounds encoding to 100%");
var eta=new EncodingEta();
TimeSpan Sec(double n)=>TimeSpan.FromSeconds(n);
eta.Observe(new("Encoding",0),Sec(0));
eta.Observe(new("Encoding",.01),Sec(1));
Check(eta.Remaining(Sec(1)) is null,"ETA warmup");
eta.Observe(new("Encoding",.1),Sec(5));
Check(eta.Remaining(Sec(5)) is TimeSpan er&&Math.Abs(er.TotalSeconds-45)<.001,"ETA constant rate");
eta.Observe(new("Encoding",.2),Sec(10));
Check(eta.Remaining(Sec(10)) is TimeSpan er2&&Math.Abs(er2.TotalSeconds-40)<.001,"ETA updated");
eta.Observe(new("Encoding",.1),Sec(11));
Check(eta.Remaining(Sec(11)) is TimeSpan er3&&Math.Abs(er3.TotalSeconds-40)<.001,"ETA rejects regressive fraction");
Check(eta.Remaining(Sec(21)) is null,"ETA suppressed during stall");
eta.Observe(new("Validating",null),Sec(22));
Check(eta.Remaining(Sec(22)) is null,"ETA does not forecast verification");
eta.Observe(new("Encoding",double.NaN),Sec(23));
Check(eta.Remaining(Sec(23)) is null,"ETA invalid sample");
var longEta=new EncodingEta(7200);
for(int n=0;n<=6;n++)longEta.Observe(new("Encoding",n/7200d),Sec(n));
Check(longEta.Remaining(Sec(6)) is TimeSpan longRemaining&&Math.Abs(longRemaining.TotalSeconds-7194)<.001,"Long input ETA without two percent progress");
Check(longEta.RealtimeRate(Sec(6)) is double realtime&&Math.Abs(realtime-1)<1e-9,"Recent real-time rate on long video");
Check(longEta.Remaining(Sec(17)) is null&&longEta.RealtimeRate(Sec(17)) is null,"Long input stale ETA and rate withheld");
longEta.Observe(new("Encoding",7/7200d),Sec(18));
Check(longEta.Remaining(Sec(18)) is null,"Resuming after a stall resets throughput history");
longEta.Observe(new("Encoding",8/7200d),Sec(19));
Check(longEta.Remaining(Sec(19)) is null&&longEta.RealtimeRate(Sec(19)) is null,"Resume requires fresh warmup");
longEta.Observe(new("Encoding",11/7200d),Sec(22));
Check(longEta.Remaining(Sec(22)) is TimeSpan resumed&&Math.Abs(resumed.TotalSeconds-7189)<.001,"Resumed throughput uses only fresh data");
Check(longEta.RealtimeRate(Sec(22)) is double freshRate&&Math.Abs(freshRate-1)<1e-9,"Resumed rate uses only fresh data");
longEta.Observe(new("Validating",null),Sec(23));Check(longEta.RealtimeRate(Sec(23)) is null,"No encoding speed during verification");
Check(eta.RealtimeRate(Sec(23)) is null,"No speed without duration");
var sparseEta=new EncodingEta(7200);
sparseEta.Observe(new("Encoding",0),Sec(0));sparseEta.Observe(new("Encoding",.0001),Sec(5));
Check(sparseEta.Remaining(Sec(5)) is null,"Single advance does not establish speed");
var shortEta=new EncodingEta(12);
shortEta.Observe(new("Encoding",0),Sec(0));shortEta.Observe(new("Encoding",.005),Sec(2));shortEta.Observe(new("Encoding",.01),Sec(4));
Check(shortEta.Remaining(Sec(4)) is null,"Short input still requires original two percent");
Check(new EncodeProgress("Encoding",.000001).DisplayPercentText=="<0.01%"&&new EncodeProgress("Encoding",.00123).DisplayPercentText=="0.12%"&&new EncodeProgress("Encoding",0).DisplayPercentText=="0%"&&new EncodeProgress("Encoding",.999).DisplayPercentText=="99%"&&new EncodeProgress("Complete",1).DisplayPercentText=="100%"&&new EncodeProgress("Validating",null).DisplayPercentText is null,"Sub-percent progress and no premature 100%");

Check(CompletionReference.TotalRemaining(Sec(30),Sec(12))==Sec(42),"Whole-job reference adds previous validation tail");
Check(CompletionReference.TotalRemaining(Sec(30),null) is null,"No invented verification time");
Check(CompletionReference.TotalRemaining(TimeSpan.FromDays(30),Sec(1)) is null,"Bounded total ETA");
Check(CompletionReference.ValidationRemaining(Sec(12),Sec(5))==Sec(7),"Historical validation countdown");
Check(CompletionReference.ValidationRemaining(Sec(12),Sec(12)) is null&&CompletionReference.ValidationRemaining(Sec(12),Sec(13)) is null,"Overrun never reports zero or negative ETA");
Check(CompletionReference.ValidationRemaining(Sec(12),Sec(-1)) is null&&CompletionReference.ValidationRemaining(null,Sec(1)) is null,"Invalid or absent reference withheld");
Check(new EncodeProgress("Validating",null){Verification=VerificationPhase.FullDecode}.DisplayPercent is null,"Verification phase never claims percent");
DurationRange DR(double low,double high)=>new(Sec(low),Sec(high));
Check(QueueTiming.Estimate(1,[DR(3,4)],[DR(5,6),DR(7,8)])==DR(15,18),"Serial queue sums active and queued references");
Check(QueueTiming.Estimate(2,[DR(4,4),DR(8,8)],[])==DR(8,8),"Parallel active-only queue equals maximum");
Check(QueueTiming.Estimate(2,[DR(2,3)],[DR(6,8),DR(4,5)])==DR(6,12),"Parallel queue work-conserving scenario");
Check(QueueTiming.Estimate(2,[DR(1,1)],[null]) is null,"Queue with unknown job remains unknown");
Check(QueueTiming.Estimate(2,[DR(1,1),DR(1,1),DR(1,1)],[]) is null,"Queue rejects impossible active count");
Check(QueueTiming.Estimate(2,[],[]) is null&&QueueTiming.Estimate(0,[],[DR(1,1)]) is null,"Empty or invalid queue does not claim ETA");
Check(QueueTiming.Remaining(DR(10,20),Sec(12))==DR(0,8),"Active total reference subtracts elapsed");
Check(QueueTiming.Remaining(DR(10,20),Sec(20)) is null,"Overrun invalidates queue ETA");
var history=new TimingHistory();
var historyMedia=new MediaInfo(100_000_000,60,1920,1080,30,"h264",0,0,60,0,12_000_000);
var historyPlan=new Plan("Balanced","libx264",1080,8_000_000,0,"veryfast",false);
for(int i=0;i<2;i++)history.Record(new("sample"+i,historyMedia,historyPlan,4,"tools",Sec(20+i*5)));
Check(history.Estimate("query",historyMedia,historyPlan,4,"tools") is null,"Timing reference requires three distinct sources");
history.Record(new("sample2",historyMedia,historyPlan,4,"tools",Sec(30)));
var range=history.Estimate("query",historyMedia with{Seconds=90,VideoDurationSeconds=90},historyPlan,4,"tools");
Check(range is not null&&range.Sources==3&&range.Low==Sec(30)&&range.High==Sec(45),"Timing reference scales nearby durations");
Check(history.Estimate("sample0",historyMedia,historyPlan,4,"tools") is null,"Timing reference excludes queried source");
Check(history.Estimate("query",historyMedia,historyPlan with{Preset="slow"},4,"tools") is null,"Timing reference rejects other presets");
Check(history.Estimate("query",historyMedia with{Fps=60},historyPlan,4,"tools") is null,"Timing reference rejects other frame rates");
Check(history.Estimate("query",historyMedia,historyPlan,null,"tools") is null&&history.Estimate("query",historyMedia,historyPlan,4,"other") is null,"Timing reference isolates thread and tool settings");
history.Record(new("SAMPLE2",historyMedia,historyPlan with{Name="Custom"},4,"tools",Sec(25)));
Check(history.Count==3,"Timing reference deduplicates source and settings");
history.Record(new("bad",historyMedia with{Fps=double.NaN},historyPlan,4,"tools",Sec(10)));
Check(history.Count==3,"Timing reference rejects invalid frame rate");
history.Record(new("outlier",historyMedia,historyPlan,4,"tools",Sec(100)));
Check(history.Estimate("query",historyMedia,historyPlan,4,"tools") is null,"Timing reference refuses dispersed samples");

var batchHistory=new TimingHistory();
var shortMedia=historyMedia with{Seconds=4,VideoDurationSeconds=4};
var shortStamp=new SourceStamp(shortMedia.Bytes,DateTime.UnixEpoch,DateTime.UnixEpoch);
batchHistory.Record(new("batch",shortMedia,historyPlan,4,"parallel=2|volume=C:",Sec(2.5),shortStamp));
Check(batchHistory.Previous("BATCH",shortStamp,shortMedia,historyPlan with{Name="Custom"},4,"parallel=2|volume=C:")==Sec(2.5),"Exact historical batch timing for short jobs");
Check(batchHistory.Previous("batch",shortStamp with{LastWriteUtc=DateTime.UnixEpoch.AddSeconds(1)},shortMedia,historyPlan,4,"parallel=2|volume=C:") is null,"Exact reference invalidated by source stamp");
Check(batchHistory.Previous("batch",shortStamp,shortMedia,historyPlan with{Preset="fast"},4,"parallel=2|volume=C:") is null,"Exact reference rejects changed settings");
Check(batchHistory.Previous("batch",shortStamp,shortMedia,historyPlan,4,"parallel=1|volume=C:") is null&&batchHistory.Previous("batch",shortStamp,shortMedia,historyPlan,4,"parallel=2|volume=D:") is null,"Exact reference isolates concurrency and destination volume");
Check(batchHistory.Estimate("other",shortMedia,historyPlan,4,"parallel=2|volume=C:") is null,"Short exact history never extrapolates");
batchHistory.Record(new("invalid",shortMedia,historyPlan,4,"parallel=2|volume=C:",Sec(1),shortStamp with{Bytes=1}));
Check(batchHistory.Count==1,"Mismatched source stamp not recorded");

var namingRoot=Path.Combine(Path.GetTempPath(),"VANTA-names-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(namingRoot);
try
{
    var first=Path.Combine(namingRoot,"clip.mp4");
    var other=Path.Combine(namingRoot,"clip.mov");
    var reserved=new HashSet<string>(StringComparer.OrdinalIgnoreCase){first,other};
    var one=OutputNames.Suggest(first,reserved);
    var two=OutputNames.Suggest(other,reserved);
    Check(Path.GetFileName(one)=="clip_vanta.mp4"&&Path.GetFileName(two)=="clip_vanta_2.mp4","Batch unique names");
    var shared=Path.Combine(namingRoot,"shared");Directory.CreateDirectory(shared);
    var destReserved=new HashSet<string>(StringComparer.OrdinalIgnoreCase){Path.Combine(shared,"clip_vanta.mp4")};
    var sharedName=OutputNames.Suggest(first,destReserved,shared);
    Check(sharedName==Path.Combine(shared,"clip_vanta_2.mp4"),"Shared destination reservation");
    var settings=Path.Combine(namingRoot,"prefs.json");
    Check(BatchPreferences.Load(settings)==new BatchPreferences(),"Missing preferences default");
    var prefs=new BatchPreferences("Compact","libx264",1,2,"veryfast");prefs.Save(settings);
    Check(BatchPreferences.Load(settings)==prefs,"Preferences roundtrip");
    File.WriteAllText(settings,"{\"Tier\":\"Balanced\",\"ParallelJobs\":2}");
    Check(BatchPreferences.Load(settings).Preset=="medium","Older saved defaults preserve medium preset");
    new BatchPreferences().Save(settings);Check(BatchPreferences.Load(settings)==new BatchPreferences(),"Preferences atomic replacement");
    rejected=false;try{new BatchPreferences("invalid").Save(settings);}catch(ArgumentException){rejected=true;}
    Check(rejected&&BatchPreferences.Load(settings)==new BatchPreferences(),"Invalid settings do not overwrite defaults");
    File.WriteAllText(settings,"{broken");
    rejected=false;try{BatchPreferences.Load(settings);}catch(System.Text.Json.JsonException){rejected=true;}
    Check(rejected,"Corrupt settings detected");
    Check(!Directory.EnumerateFiles(namingRoot,"*.tmp").Any(),"Settings temporary cleanup");
    File.WriteAllText(one,"existing");
    var stamp=SourceStamp.Capture(one);stamp.RequireUnchanged(one);
    File.AppendAllText(one," changed");
    rejected=false;try{stamp.RequireUnchanged(one);}catch(IOException){rejected=true;}
    Check(rejected,"Stale source stamp rejected");
    Check(OutputNames.Suggest(first).EndsWith("clip_vanta_2.mp4"),"Existing file naming");
}
finally{Directory.Delete(namingRoot,true);}
Check(ThreadBudget.PerJob(null,2) is null,"Auto leaves encoder settings unchanged");
Check(ThreadBudget.PerJob(8,2)==4&&ThreadBudget.PerJob(5,2)==2&&ThreadBudget.PerJob(1,1)==1,"Shared thread allocation");
Check(ThreadBudget.Choices(1).SequenceEqual(new[]{1})&&ThreadBudget.Choices(9).Last()==9&&ThreadBudget.Choices(128).Last()==64,"Bounded thread choices");
ThreadBudget.ValidateEncoder(1,false);ThreadBudget.ValidateEncoder(4,true);
foreach(int badThreads in new[]{0,1,3,65})
{
    rejected=false;try{ThreadBudget.ValidateEncoder(badThreads,true);}catch(ArgumentException){rejected=true;}
    Check(rejected,"Invalid split thread budget");
}
rejected=false;try{ThreadBudget.PerJob(1,2);}catch(ArgumentException){rejected=true;}
Check(rejected,"Insufficient batch thread budget");
Console.WriteLine("Thread budget allocation passed.");
Check(BatchRecovery.CanEdit("Failed",true)&&BatchRecovery.CanEdit("Canceled",true)&&!BatchRecovery.CanEdit("Complete",true)&&!BatchRecovery.CanEdit("Failed",false),"Batch edit recovery policy");
var zero=TimeSpan.Zero;
var reports=new[]{new EncodeReport(zero,zero,zero,zero,zero,zero,zero,TimeSpan.FromSeconds(2),50,100),new EncodeReport(zero,zero,zero,zero,zero,zero,zero,TimeSpan.FromSeconds(3),300,200)};
var totals=BatchTotals.From(reports);
Check(totals.Completed==2&&totals.InputBytes==300&&totals.OutputBytes==350&&Math.Abs(totals.Savings!.Value+1d/6)<1e-12&&totals.JobTime.TotalSeconds==5,"Actual weighted batch savings including growth");
Check(BatchTotals.From([]).Savings is null,"Empty result is not zero percent");
var visual=new VisualMetadata(16d/9,"tv","bt709","bt709","bt709",false);
visual.ValidateOutput(visual);
foreach(var changedVisual in new[]{visual with {DisplayRatio=4d/3},visual with {Range="pc"},visual with {Primaries=""},visual with {HasTransform=true}})
{
    rejected=false;try{visual.ValidateOutput(changedVisual);}catch(InvalidDataException){rejected=true;}
    Check(rejected,"Visual metadata mismatch rejected");
}
Check(PlanRules.ParseVideoKbps("64")==64000&&PlanRules.ParseVideoKbps("64.001")==64001&&PlanRules.ParseVideoKbps("100000")==100000000,"Exact bitrate parsing");
foreach(var invalidRate in new[]{"63.999","100000.001","64.0001","NaN","1,000","1e3",""})
{
    rejected=false;try{PlanRules.ParseVideoKbps(invalidRate);}catch(ArgumentException){rejected=true;}
    Check(rejected,"Invalid or fractional-bit rate rejected");
}
var quickHeights=QuickSettings.Heights(source);
Check(quickHeights[0]==1080&&quickHeights.Contains(720)&&!quickHeights.Contains(2160)&&quickHeights.All(h=>h%2==0),"Source-bounded quick heights");
var quickRates=QuickSettings.Rates(source);
Check(quickRates.Count>0&&quickRates.Distinct().Count()==quickRates.Count&&quickRates.All(r=>r>=PlanRules.MinimumVideoRate&&r<=PlanRules.MaximumVideoRate),"Bounded quick rates");
var more=QuickSettings.MoreCompression(plans[0],source)!;
Check(more.VideoBitsPerSecond<plans[0].VideoBitsPerSecond&&more.Height==plans[0].Height&&more.Codec==plans[0].Codec&&more.EstimateBytes(source)<plans[0].EstimateBytes(source),"More compression reduces video budget only");
Check(QuickSettings.MoreCompression(plans[0] with {VideoBitsPerSecond=64001},source)!.VideoBitsPerSecond==64000&&QuickSettings.MoreCompression(plans[0] with {VideoBitsPerSecond=64000},source) is null,"More compression stops at bitrate floor");
bool boundaryRejected=false;
foreach(var invalidSource in new[]{source with{Bytes=0},source with{Width=1919},source with{Height=0},source with{AudioTracks=1,AudioBitsPerSecond=0},source with{AudioTracks=0,AudioBitsPerSecond=128000},source with{VideoDurationSeconds=0},source with{VideoStreamRate=-1}})
{
    boundaryRejected=false;try{PlanRules.ValidateSource(invalidSource);}catch(ArgumentException){boundaryRejected=true;}
    Check(boundaryRejected,"Invalid source metadata rejected at the boundary");
}
boundaryRejected=false;try{PlanRules.TargetRate(source,double.NaN);}catch(ArgumentException){boundaryRejected=true;}
Check(boundaryRejected,"Nonfinite target rejected");
boundaryRejected=false;try{Planner.Propose(source,["libx264"]," ");}catch(ArgumentException){boundaryRejected=true;}
Check(boundaryRejected,"Blank recommendation codec rejected");
boundaryRejected=false;try{Decisions.Dominates([.8],[.7,.9]);}catch(ArgumentException){boundaryRejected=true;}
Check(boundaryRejected,"Dominance requires equal dimensions");
foreach(var invalidWeights in new[]{new[]{.5,.6},new[]{-.5,1.5},new[]{double.NaN,.5}})
{
    boundaryRejected=false;try{Decisions.GeometricUtility([.5,.5],invalidWeights);}catch(ArgumentException){boundaryRejected=true;}
    Check(boundaryRejected,"Invalid utility weights rejected");
}
boundaryRejected=false;try{Decisions.GeometricUtility([1.2,.5],[.5,.5]);}catch(ArgumentException){boundaryRejected=true;}
Check(boundaryRejected,"Out-of-range utility score rejected");
boundaryRejected=false;try{ThreadBudget.PerJob(65,1);}catch(ArgumentException){boundaryRejected=true;}
Check(boundaryRejected,"Thread budget above 64 rejected");
boundaryRejected=false;try{ThreadBudget.ValidateEncoder(0,false);}catch(ArgumentException){boundaryRejected=true;}
Check(boundaryRejected,"Zero encoder thread request rejected");
Check(ThreadBudget.Choices(0).SequenceEqual(new[]{1})&&ThreadBudget.Choices(-5).SequenceEqual(new[]{1}),"Nonpositive processor count clamps to one thread choice");
foreach(double invalidDuration in new[]{0d,-1d,double.NaN,double.PositiveInfinity})
{
    boundaryRejected=false;try{_=new EncodingEta(invalidDuration);}catch(ArgumentException){boundaryRejected=true;}
    Check(boundaryRejected,"Invalid ETA media duration rejected");
}
var boundedEta=new EncodingEta(60);
boundedEta.Observe(new("Encoding",.1),Sec(5));boundedEta.Observe(new("Encoding",.2),Sec(-1));boundedEta.Observe(new("Encoding",.2),Sec(4));
Check(boundedEta.Remaining(Sec(4)) is null,"Negative or backward elapsed time cannot advance ETA history");
var prefsRoot=Path.Combine(Path.GetTempPath(),"VANTA-prefs-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(prefsRoot);
try
{
    var prefsPath=Path.Combine(prefsRoot,"prefs.json");
    File.WriteAllText(prefsPath,"{}");
    Check(BatchPreferences.Load(prefsPath)==new BatchPreferences(),"Empty JSON object keeps saved defaults");
    File.WriteAllText(prefsPath,"null");
    boundaryRejected=false;try{BatchPreferences.Load(prefsPath);}catch(InvalidDataException){boundaryRejected=true;}
    Check(boundaryRejected,"Null saved settings rejected");
    File.WriteAllText(prefsPath,new string(' ',16385));
    boundaryRejected=false;try{BatchPreferences.Load(prefsPath);}catch(InvalidDataException){boundaryRejected=true;}
    Check(boundaryRejected,"Oversized saved settings rejected before parsing");
    boundaryRejected=false;try{BatchPreferences.Load(prefsPath+".missing");}catch(Exception){boundaryRejected=true;}
    Check(!boundaryRejected&&BatchPreferences.Load(prefsPath+".missing")==new BatchPreferences(),"Missing saved settings use defaults");
}
finally{Directory.Delete(prefsRoot,true);}
const long Gib=1L<<30;
static bool Rejects(Action action){try{action();return false;}catch(ArgumentException){return true;}}
var fullHost=new SmartResourceInput(8,32*Gib,1920,1080,5,0.1);
var fullPlan=SmartResourcePlanner.Plan(fullHost);
Check(fullPlan.ParallelJobs==2&&fullPlan.EncoderThreadsPerJob==4&&fullPlan.Reason==SmartResourceReason.TwoJobsFit&&!fullPlan.LowSavingsWarning,"Smart planner admits two jobs when memory fits");
var oneJob=SmartResourcePlanner.Plan(fullHost with {PendingJobs=1});
Check(oneJob.ParallelJobs==1&&oneJob.EncoderThreadsPerJob==8&&oneJob.Reason==SmartResourceReason.SingleJob,"Smart planner uses all cores for one pending job");
var tight=SmartResourcePlanner.Plan(new(2,2*Gib,3840,2160,3,0.1));
Check(tight.ParallelJobs==1&&tight.EncoderThreadsPerJob==2&&tight.Reason==SmartResourceReason.MemoryLimitedParallelism,"Smart planner falls back to one job under memory pressure");
var short4k=SmartResourcePlanner.Plan(new(4,Gib,3840,2160,3,0.1));
Check(short4k.EncoderThreadsPerJob==1&&short4k.Reason==SmartResourceReason.InsufficientMemory&&short4k.EstimatedPeakBytesPerJob>SmartResourcePlanner.MemoryHeadroom*Gib,"Insufficient memory is reported, not hidden");
Check(SmartResourcePlanner.Plan(fullHost with {BitsPerPixelPerFrame=0.01}).LowSavingsWarning&&!SmartResourcePlanner.Plan(fullHost with {BitsPerPixelPerFrame=0.03}).LowSavingsWarning,"Lean-source warning uses strict threshold");
var manyCores=SmartResourcePlanner.Plan(new(200,64*Gib,1280,720,1,0.1));
Check(manyCores.EncoderThreadsPerJob==ThreadBudget.Maximum&&manyCores.ParallelJobs==1,"Smart planner caps encoder threads at 64");
Check(Rejects(()=>SmartResourcePlanner.Plan(fullHost with {LogicalCores=0}))&&Rejects(()=>SmartResourcePlanner.Plan(fullHost with {AvailableMemoryBytes=-1}))&&Rejects(()=>SmartResourcePlanner.Plan(fullHost with {Width=1921}))&&Rejects(()=>SmartResourcePlanner.Plan(fullHost with {PendingJobs=0}))&&Rejects(()=>SmartResourcePlanner.Plan(fullHost with {BitsPerPixelPerFrame=double.NaN})),"Smart planner rejects invalid inputs before advice");
Check(Rejects(()=>MemoryModel.MeasuredLinuxX264.PeakBytes(1920,1080,0)),"Memory model rejects zero threads");
Check(ThreePointProbe.WindowStarts(179.9).Count==0&&ThreePointProbe.WindowStarts(180).SequenceEqual(new[]{18.0,81.0,144.0}),"Three-point probe starts at 10/45/80% above the duration threshold");
Check(ThreePointProbe.WindowStarts(200).Last()==160&&ThreePointProbe.WindowStarts(200).All(s=>s>=0&&s+ThreePointProbe.SampleSeconds<=200),"Three-point probe windows stay inside the file");
Check(Rejects(()=>ThreePointProbe.WindowStarts(0))&&Rejects(()=>ThreePointProbe.WindowStarts(double.NaN))&&Rejects(()=>ThreePointProbe.WindowStarts(-1)),"Three-point probe rejects invalid durations");
var stationary=ThreePointProbe.Estimate(new[]{3.0e6,3.1e6,3.05e6});
Check(stationary.Reliable&&stationary.MedianBitsPerSecond==3.05e6&&stationary.SpreadRatio<1.05,"Stationary windows give a reliable median");
var mixed=ThreePointProbe.Estimate(new[]{6.0e6,5.8e6,11.9e6});
Check(!mixed.Reliable&&mixed.SpreadRatio>ThreePointProbe.MaxReliableSpread,"Mixed-detail windows are flagged unreliable, not silently averaged");
Check(ThreePointProbe.Estimate(new[]{2.0e6,3.0e6,2.0e6}) is {Reliable:true,SpreadRatio:1.5},"Spread exactly at the limit is reliable");
Check(ThreePointProbe.Estimate(new[]{200_000.0,200_000.0,200_000.0}).Reliable&&!ThreePointProbe.Estimate(new[]{199_999.0,199_999.0,199_999.0}).Reliable,"Low-rate floor is inclusive at 200 kbit/s");
Check(!ThreePointProbe.Estimate(new[]{13017.0,17048.0,17048.0}).Reliable,"Flat low-rate windows are not reliable despite tight spread");
Check(Rejects(()=>ThreePointProbe.Estimate(new[]{1.0,2.0}))&&Rejects(()=>ThreePointProbe.Estimate(new[]{1.0,0.0,2.0}))&&Rejects(()=>ThreePointProbe.Estimate(new[]{1.0,double.NaN,2.0})),"Three-point estimate rejects malformed windows");

// Smart Auto: GOP keyframe scanner
string GopJson(params double[] seconds)=>$"{{\"frames\":[{string.Join(",",seconds.Select(t=>$"{{\"best_effort_timestamp_time\":\"{t.ToString("0.000000",System.Globalization.CultureInfo.InvariantCulture)}\",\"pict_type\":\"I\"}}"))}]}}";
var frameGop=GopKeyframeScanner.Parse("""{"frames":[{"best_effort_timestamp_time":"0.000000","pict_type":"I"},{"best_effort_timestamp_time":"0.500000","pict_type":"P"},{"best_effort_timestamp_time":"1.000000","pict_type":"I"}]}""",30);
Check(frameGop.Ok&&frameGop.Frames.SequenceEqual(new long[]{0,30}),"GOP scanner reads pict_type I frames");
Check(GopKeyframeScanner.Parse("""{"packets":[{"pts_time":"0.000000","flags":"K_"},{"pts_time":"0.500000","flags":"__"},{"pts_time":"1.000000","flags":"K_"}]}""",30).Frames.SequenceEqual(new long[]{0,30}),"GOP scanner reads packet flags K");
Check(GopKeyframeScanner.Parse("""{"frames":[{"best_effort_timestamp_time":"0.000000","key_frame":1},{"best_effort_timestamp_time":"1.000000","key_frame":1}]}""",30).Frames.SequenceEqual(new long[]{0,30}),"GOP scanner reads key_frame flags");
Check(GopKeyframeScanner.Parse(GopJson(0.51,1.0),30).Status==GopScanStatus.UnalignedTimestamp,"GOP scanner rejects off-grid timestamps");
Check(GopKeyframeScanner.Parse(GopJson(1.0),30).Status==GopScanStatus.MissingLeadingKeyframe,"GOP scanner rejects a missing leading keyframe");
Check(GopKeyframeScanner.Parse("""{"frames":[{"best_effort_timestamp_time":"0.000000","pict_type":"P"}]}""",30).Status==GopScanStatus.MissingKeyframes,"GOP scanner rejects absent keyframes");
Check(GopKeyframeScanner.Parse("{broken",30).Status==GopScanStatus.MalformedJson&&GopKeyframeScanner.Parse("""{"frames":{}}""",30).Status==GopScanStatus.MalformedJson,"GOP scanner rejects malformed JSON");
Check(GopKeyframeScanner.Parse("""{"frames":[{"best_effort_timestamp_time":"N/A","pict_type":"I"}]}""",30).Status==GopScanStatus.InvalidTimestamp,"GOP scanner rejects missing keyframe timestamps");
Check(GopKeyframeScanner.Parse(GopJson(0),0).Status==GopScanStatus.InvalidFps&&GopKeyframeScanner.Parse(GopJson(0),double.NaN).Status==GopScanStatus.InvalidFps&&GopKeyframeScanner.Parse(GopJson(0),121).Status==GopScanStatus.InvalidFps,"GOP scanner rejects invalid frame rates");
var tooManyGop=GopKeyframeScanner.Parse("{\"frames\":["+string.Join(",",Enumerable.Range(0,513).Select(i=>$"{{\"best_effort_timestamp_time\":\"{(i/30.0).ToString("0.000000",System.Globalization.CultureInfo.InvariantCulture)}\",\"pict_type\":\"I\"}}"))+"]}",30);
Check(tooManyGop.Status==GopScanStatus.TooManyKeyframes,"GOP scanner enforces the keyframe bound");
var gopKeys=GopKeyframeScanner.Parse(GopJson(0,2,4,6,8),30);
Check(GopKeyframeScanner.Intervals(gopKeys).SequenceEqual(new long[]{60,60,60,60})&&GopKeyframeScanner.Intervals(tooManyGop).Count==0,"GOP intervals report keyframe spacing only for a valid scan");
var gopSplit=GopKeyframeScanner.Split(300,gopKeys,4,30);
Check(gopSplit.Ok&&gopSplit.Boundaries.Count==5&&gopSplit.Boundaries[0]==0&&gopSplit.Boundaries[^1]==300&&gopSplit.Boundaries.Zip(gopSplit.Boundaries.Skip(1),(a,b)=>b-a).Max()==120,"GOP split uses keyframe boundaries with minimax lengths");
Check(gopSplit.Boundaries.Skip(1).SkipLast(1).All(f=>gopKeys.Frames.Contains(f)),"GOP split interior cuts are checked keyframes");
Check(GopKeyframeScanner.Split(60,gopKeys,4,30).Status==GopSplitStatus.TooShort,"GOP split rejects a short clip");
Check(GopKeyframeScanner.Split(300,GopKeyframeScanner.Parse(GopJson(0),30),2,30).Status==GopSplitStatus.NotEnoughKeyframes,"GOP split rejects a single-GOP clip");
Check(GopKeyframeScanner.Split(300,gopKeys,4,75).Status==GopSplitStatus.InfeasibleMinimum,"GOP split rejects an infeasible minimum");
Check(GopKeyframeScanner.Split(100,gopKeys,2,30).Status==GopSplitStatus.BoundaryOutsideClip,"GOP split rejects keyframes beyond the clip");
Check(GopKeyframeScanner.Split(300,GopKeyframeScanner.Parse(GopJson(1,2,4),30),2,30).Status==GopSplitStatus.ScanRejected,"GOP split refuses a rejected scan");
Check(Rejects(()=>GopKeyframeScanner.Split(300,gopKeys,1,30))&&Rejects(()=>GopKeyframeScanner.Split(0,gopKeys,2,30))&&Rejects(()=>GopKeyframeScanner.Split(300,gopKeys,17,30))&&Rejects(()=>GopKeyframeScanner.Split(300,gopKeys,2,0)),"GOP split rejects invalid request parameters");
Console.WriteLine("GOP keyframe scanner checks passed.");

// Smart Auto: probe cache
var probeRoot=Path.Combine(Path.GetTempPath(),"VANTA-probecache-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(probeRoot);
try
{
    var privateClip=Path.Combine(probeRoot,"private-name.mp4");File.WriteAllBytes(privateClip,new byte[64]);
    var clipStamp=SourceStamp.Capture(privateClip);
    var probeCache=new ProbeCache();
    Check(!probeCache.TryGet(privateClip,clipStamp,out _)&&probeCache.Count==0,"Probe cache misses before any measurement");
    probeCache.Put(privateClip,clipStamp,new[]{3.0e6,3.1e6,3.05e6});
    Check(probeCache.TryGet(privateClip,clipStamp,out var probeHit)&&probeHit.Reliable&&probeHit.MedianBitsPerSecond==3.05e6&&probeHit.WindowBitsPerSecond.Length==3,"Probe cache stores the three window rates");
    Check(!probeCache.TryGet(privateClip,clipStamp with{LastWriteUtc=clipStamp.LastWriteUtc.AddSeconds(1)},out _),"Probe cache invalidated by source timestamp");
    Check(!probeCache.TryGet(privateClip,clipStamp with{Bytes=clipStamp.Bytes+1},out _),"Probe cache invalidated by source size");
    Check(!probeCache.TryGet(privateClip,clipStamp,out _,ProbeCache.CurrentProbeVersion+1),"Probe cache isolates the probe version");
    var probeFile=Path.Combine(probeRoot,"cache","probes.json");probeCache.Save(probeFile);
    var savedProbeText=File.ReadAllText(probeFile);
    Check(!savedProbeText.Contains("private-name")&&!savedProbeText.Contains(probeRoot),"Persisted probe cache omits paths and video names");
    var reloadedCache=ProbeCache.Load(probeFile);
    Check(reloadedCache.Count==1&&reloadedCache.TryGet(privateClip,clipStamp,out var reloadedHit)&&reloadedHit.MedianBitsPerSecond==3.05e6,"Probe cache roundtrip after reload");
    Check(!Directory.EnumerateFiles(Path.GetDirectoryName(probeFile)!,"*.tmp").Any(),"Probe cache atomic save cleanup");
    File.WriteAllText(probeFile,"{broken");Check(ProbeCache.Load(probeFile).Count==0,"Corrupt probe cache loads empty");
    File.WriteAllText(probeFile,new string(' ',int.Parse((ProbeCache.MaxFileBytes+1).ToString())));Check(ProbeCache.Load(probeFile).Count==0,"Oversized probe cache loads empty");
    File.WriteAllText(probeFile,"{\"Schema\":1,\"Entries\":[{\"Key\":\"bad\"},{}]}");Check(ProbeCache.Load(probeFile).Count==0,"Corrupt probe cache entries are skipped");
    Check(Rejects(()=>probeCache.Put(privateClip,clipStamp,new[]{1.0,2.0}))&&Rejects(()=>probeCache.Put(privateClip,clipStamp,new[]{1.0,0.0,2.0})),"Probe cache rejects malformed windows");
    probeCache.Remove(privateClip,clipStamp);Check(probeCache.Count==0,"Probe cache explicit invalidation");
    var boundedCache=new ProbeCache();
    for(int i=0;i<ProbeCache.MaxEntries+5;i++)boundedCache.Put(privateClip,clipStamp with{LastWriteUtc=clipStamp.LastWriteUtc.AddSeconds(i)},new[]{1e6+i,1e6+i+1,1e6+i+2},new DateTime(2027,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(i));
    Check(boundedCache.Count==ProbeCache.MaxEntries&&!boundedCache.TryGet(privateClip,clipStamp,out _)&&boundedCache.TryGet(privateClip,clipStamp with{LastWriteUtc=clipStamp.LastWriteUtc.AddSeconds(ProbeCache.MaxEntries+4)},out _),"Probe cache evicts oldest entries beyond the bound");
}
finally{Directory.Delete(probeRoot,true);}
Console.WriteLine("Probe cache checks passed.");

// Smart Auto: orchestrator
var hostStamp=new SourceStamp(500_000_000,new DateTime(2027,1,1,0,0,0,DateTimeKind.Utc),DateTime.UnixEpoch);
var hostMedia=new MediaInfo(500_000_000,600,1920,1080,30,"h264",1,128000,600,null,6_220_800);
var hostContext=new SmartAutoContext(8,32*Gib,new[]{"libx264","libx265"});
var hostPath=Path.Combine(Path.GetTempPath(),"vanta-smart-auto-host.mp4");
var hostJob=new SmartAutoJobInput(hostPath,hostMedia,hostStamp);
var hostTierPlan=BatchPlanSelection.Resolve(hostMedia,hostContext.AvailableCodecs,"Balanced",null,null);
var hostPlan=SmartAutoOrchestrator.PlanJob(hostContext,hostJob,5);
Check(hostPlan.Resources.ParallelJobs==2&&hostPlan.Resources.EncoderThreadsPerJob==4&&hostPlan.Probe==SmartAutoProbeOutcome.Required&&hostPlan.Plan==hostTierPlan&&hostPlan.RateBasis==SmartAutoRateBasis.PlannerPlan&&hostPlan.EncoderThreads==4&&hostPlan.ProbeWindowStarts.SequenceEqual(new[]{60.0,270.0,480.0}),"Smart Auto requires a probe and keeps the tier plan");
Check(!hostPlan.Key.Contains("vanta-smart-auto-host")&&hostPlan.Key==ProbeCache.KeyFor(hostPath,hostStamp),"Smart Auto key is the hashed stamp key");
var hostCache=new ProbeCache();
var measuredPlan=SmartAutoOrchestrator.PlanJob(hostContext,hostJob with{ProbeWindowBitsPerSecond=new[]{3.0e6,3.1e6,3.05e6}},5,hostCache);
Check(measuredPlan.Probe==SmartAutoProbeOutcome.Measured&&measuredPlan.Reliable&&measuredPlan.RateBasis==SmartAutoRateBasis.ProbeMedian&&measuredPlan.Plan!.VideoBitsPerSecond==3_050_000&&measuredPlan.Plan.Height==hostTierPlan!.Height&&hostCache.Count==1,"Reliable probe median replaces the tier bitrate");
PlanRules.Validate(measuredPlan.Plan!,hostMedia);Check(measuredPlan.Plan!.Savings(hostMedia)>0,"Probed plan stays valid");
var cachedPlan=SmartAutoOrchestrator.PlanJob(hostContext,hostJob,5,hostCache);
Check(cachedPlan.Probe==SmartAutoProbeOutcome.Cached&&cachedPlan.FromCache&&cachedPlan.Plan==measuredPlan.Plan&&cachedPlan.Reliable,"Stamped cache removes the duplicate probe in a retry");
var restampedPlan=SmartAutoOrchestrator.PlanJob(hostContext,hostJob with{Stamp=hostStamp with{LastWriteUtc=hostStamp.LastWriteUtc.AddMinutes(1)}},5,hostCache);
Check(restampedPlan.Probe==SmartAutoProbeOutcome.Required&&!restampedPlan.FromCache&&restampedPlan.Plan==hostTierPlan,"Changed source invalidates the cached probe");
var mixedCache=new ProbeCache();
var mixedPlan=SmartAutoOrchestrator.PlanJob(hostContext,hostJob with{ProbeWindowBitsPerSecond=new[]{6.0e6,5.8e6,11.9e6}},5,mixedCache);
Check(mixedPlan.Probe==SmartAutoProbeOutcome.Measured&&!mixedPlan.Reliable&&mixedPlan.RateBasis==SmartAutoRateBasis.PlannerPlan&&mixedPlan.Plan==hostTierPlan&&mixedPlan.Estimate!.SpreadRatio>ThreePointProbe.MaxReliableSpread,"Spread above the limit falls back to the planner plan");
var mixedCached=SmartAutoOrchestrator.PlanJob(hostContext,hostJob,5,mixedCache);
Check(mixedCached.Probe==SmartAutoProbeOutcome.Cached&&!mixedCached.Reliable&&mixedCached.Plan==hostTierPlan,"Unreliable probe result is reused without changing the fallback");
var clipShortMedia=hostMedia with{Seconds=179.9,VideoDurationSeconds=179.9};
var shortCache=new ProbeCache();
var shortPlan=SmartAutoOrchestrator.PlanJob(hostContext,new(hostPath,clipShortMedia,new SourceStamp(clipShortMedia.Bytes,hostStamp.LastWriteUtc,DateTime.UnixEpoch),new[]{3.0e6,3.1e6,3.05e6}),5,shortCache);
Check(shortPlan.Probe==SmartAutoProbeOutcome.SkippedShort&&shortPlan.ProbeWindowStarts.Count==0&&shortPlan.Plan==BatchPlanSelection.Resolve(clipShortMedia,hostContext.AvailableCodecs,"Balanced",null,null)&&shortCache.Count==0,"Short clip skips probing and keeps the planner plan");
var leanMedia=new MediaInfo(90_000_000,600,1920,1080,30,"h264",1,128000,600,null,1_000_000);
var leanCache=new ProbeCache();
var leanPlan=SmartAutoOrchestrator.PlanJob(hostContext,new(hostPath,leanMedia,new SourceStamp(90_000_000,hostStamp.LastWriteUtc,DateTime.UnixEpoch),new[]{3.0e6,3.1e6,3.05e6}),5,leanCache);
Check(leanPlan.AlreadyOptimal&&leanPlan.Probe==SmartAutoProbeOutcome.SkippedAlreadyOptimal&&leanPlan.Resources.LowSavingsWarning&&leanPlan.RateBasis==SmartAutoRateBasis.PlannerPlan&&leanPlan.Plan is not null&&leanCache.Count==0,"Already-lean source takes the shortcut and skips probing");
var unknownFpsPlan=SmartAutoOrchestrator.PlanJob(hostContext,hostJob with{Media=hostMedia with{Fps=double.NaN}},5);
Check(!unknownFpsPlan.AlreadyOptimal&&unknownFpsPlan.Probe==SmartAutoProbeOutcome.Required,"Unknown frame rate never triggers the already-optimal shortcut");
var noPlan=SmartAutoOrchestrator.PlanJob(hostContext with{AvailableCodecs=Array.Empty<string>()},hostJob,5);
Check(noPlan.Probe==SmartAutoProbeOutcome.SkippedNoPlan&&noPlan.Plan is null&&noPlan.RateBasis is null&&noPlan.Resources.ParallelJobs==2,"Unavailable codec yields no plan instead of a probe");
var hevcContext=hostContext with{HardwareBackend="hevc_nvenc"};
var hevcPlan=SmartAutoOrchestrator.PlanJob(hevcContext,hostJob,5);
Check(hevcPlan.Plan!.Codec=="libx265"&&hevcPlan.EncoderThreads is null&&hevcPlan.Resources.ParallelJobs==2,"Hardware path keeps the matching codec family and automatic threads");
Check(Rejects(()=>SmartAutoOrchestrator.PlanJob(hostContext with{HardwareBackend="h264_nvenc"},hostJob,5))&&Rejects(()=>SmartAutoOrchestrator.PlanJob(hostContext with{HardwareBackend="bogus"},hostJob,5))&&Rejects(()=>SmartAutoOrchestrator.PlanJob(hostContext with{HardwareBackend="hevc_nvenc",SharedPreset="veryfast"},hostJob,5)),"Hardware policy rejects mismatched family, unknown backend and non-medium preset");
Check(Rejects(()=>SmartAutoOrchestrator.PlanJob(hostContext,hostJob with{Path=" "},5))&&Rejects(()=>SmartAutoOrchestrator.PlanJob(hostContext,hostJob with{Stamp=hostStamp with{Bytes=1}},5))&&Rejects(()=>SmartAutoOrchestrator.PlanJob(hostContext with{Tier="Turbo"},hostJob,5))&&Rejects(()=>SmartAutoOrchestrator.PlanJob(hostContext with{SharedPreset="ultrafast"},hostJob,5))&&Rejects(()=>SmartAutoOrchestrator.PlanJob(hostContext with{PreferredCodec="libvpx"},hostJob,5))&&Rejects(()=>SmartAutoOrchestrator.PlanJob(hostContext with{ProbeVersion=99},hostJob,5)),"Smart Auto rejects invalid requests at the boundary");
Check(Rejects(()=>SmartAutoOrchestrator.PlanJob(hostContext,hostJob with{ProbeWindowBitsPerSecond=new[]{1.0,2.0}},5))&&Rejects(()=>SmartAutoOrchestrator.PlanJob(hostContext,hostJob with{ProbeWindowBitsPerSecond=new[]{1.0,0.0,2.0}},5))&&Rejects(()=>SmartAutoOrchestrator.PlanJob(hostContext,hostJob,0)),"Smart Auto rejects malformed probe windows and zero pending jobs");
Check(SmartAutoOrchestrator.PlanJob(hostContext,hostJob with{ProbeWindowBitsPerSecond=new[]{100.0,101.0,102.0}},5) is {Reliable:false,RateBasis:SmartAutoRateBasis.PlannerPlan} lowFloor&&lowFloor.Estimate!.MedianBitsPerSecond==101.0,"Low-rate probe is not trusted and keeps the planner plan");
Check(SmartAutoOrchestrator.PlanJob(hostContext,hostJob with{ProbeWindowBitsPerSecond=new[]{5e9,5.1e9,5.2e9}},5).Plan!.VideoBitsPerSecond==PlanRules.MaximumVideoRate,"Probe bitrate clamps to the supported maximum");
var calibratedPlan=SmartAutoOrchestrator.PlanJob(hostContext with{AvailableMemoryBytes=2*Gib,MemoryModel=new MemoryModel(81L*1024*1024,400,50)},hostJob,5);
Check(calibratedPlan.Resources.ParallelJobs==1&&calibratedPlan.Resources.EncoderThreadsPerJob==7&&calibratedPlan.Resources.Reason==SmartResourceReason.MemoryLimitedThreads&&calibratedPlan.EncoderThreads==7,"Calibrated memory model is injected into admission");
var batchCache=new ProbeCache();
var otherPath=Path.Combine(Path.GetTempPath(),"vanta-smart-batch-other.mp4");
var hostBatch=SmartAutoOrchestrator.PlanBatch(new(hostContext,[hostJob with{ProbeWindowBitsPerSecond=new[]{3.0e6,3.1e6,3.05e6}},hostJob,new(otherPath,hostMedia,hostStamp)],batchCache));
Check(hostBatch.Parallelism==2&&hostBatch.TotalEncoderThreads==8&&ThreadBudget.PerJob(hostBatch.TotalEncoderThreads!.Value,hostBatch.Parallelism)==4&&hostBatch.HardwareBackend is null,"Batch carries parallelism and a shared thread budget");
Check(hostBatch.Jobs[0].Probe==SmartAutoProbeOutcome.Measured&&hostBatch.Jobs[1].Probe==SmartAutoProbeOutcome.Cached&&hostBatch.Jobs[2].Probe==SmartAutoProbeOutcome.Required,"Batch reuses the probe only for a repeated source");
var limitedContext=new SmartAutoContext(8,2*Gib,new[]{"libx264","libx265"});
var big4k=new MediaInfo(2_000_000_000,600,3840,2160,30,"h264",1,128000,600,null,24_883_200);
var mixedBatch=SmartAutoOrchestrator.PlanBatch(new(limitedContext,[hostJob,new(otherPath,big4k,new SourceStamp(big4k.Bytes,hostStamp.LastWriteUtc,DateTime.UnixEpoch))]));
Check(mixedBatch.Parallelism==1&&mixedBatch.Jobs[0].Resources.ParallelJobs==2&&mixedBatch.Jobs[1].Resources.ParallelJobs==1&&mixedBatch.TotalEncoderThreads==mixedBatch.Jobs.Min(j=>j.EncoderThreads)&&ThreadBudget.PerJob(mixedBatch.TotalEncoderThreads!.Value,mixedBatch.Parallelism)==mixedBatch.Jobs.Min(j=>j.EncoderThreads)!.Value,"Memory-limited job serializes the batch and keeps the smallest thread advice");
var hardwareBatch=SmartAutoOrchestrator.PlanBatch(new(hevcContext,[hostJob],new ProbeCache()));
Check(hardwareBatch.TotalEncoderThreads is null&&hardwareBatch.Jobs[0].EncoderThreads is null&&hardwareBatch.Parallelism==1,"Hardware batch leaves encoder threads automatic");
Check(Rejects(()=>SmartAutoOrchestrator.PlanBatch(new(hostContext,Array.Empty<SmartAutoJobInput>()))),"Empty Smart Auto batch rejected");
Console.WriteLine("Smart Auto orchestrator checks passed.");
// Settings compatibility: older five-field JSON keeps today's defaults.
{
    string legacy=Path.Combine(Path.GetTempPath(),"vanta-legacy-prefs-"+Guid.NewGuid().ToString("N")+".json");
    File.WriteAllText(legacy,"{\"Tier\":\"Compact\",\"Codec\":\"libx264\",\"ParallelJobs\":1,\"EncoderThreads\":2,\"Preset\":\"veryfast\"}");
    var old=BatchPreferences.Load(legacy);
    Check(old.OutputFolderPolicy=="SameAsSource"&&old.FixedOutputFolder is null&&!old.HardwareAcceleration&&!old.FastVerification&&!old.SmartResources&&!old.VerifyOverlap,"Legacy settings keep defaults");
    Check(old.VerificationTierFor()==VerificationTier.Full,"Legacy settings keep Full verification");
    File.Delete(legacy);
    string fixedPath=Path.Combine(Path.GetTempPath(),"vanta-out");
    var fixedPrefs=new BatchPreferences(OutputFolderPolicy:"FixedFolder",FixedOutputFolder:fixedPath,FastVerification:true,HardwareAcceleration:true,SmartResources:true,VerifyOverlap:true);
    string saved=Path.Combine(Path.GetTempPath(),"vanta-prefs-"+Guid.NewGuid().ToString("N")+".json");
    fixedPrefs.Save(saved);
    var loaded=BatchPreferences.Load(saved);
    Check(loaded==fixedPrefs&&loaded.VerificationTierFor()==VerificationTier.Fast&&loaded.VerifyOverlap&&loaded.HardwareAcceleration,"New settings round-trip");
    File.Delete(saved);
    bool refused=false;try{new BatchPreferences(OutputFolderPolicy:"FixedFolder").Validate();}catch(ArgumentException){refused=true;}
    Check(refused,"Fixed folder without a path is refused");
    refused=false;try{new BatchPreferences(OutputFolderPolicy:"FixedFolder",FixedOutputFolder:"relative\\dir").Validate();}catch(ArgumentException){refused=true;}
    Check(refused,"Relative fixed folder is refused");
    refused=false;try{new BatchPreferences(OutputFolderPolicy:"SameAsSource",FixedOutputFolder:fixedPath).Validate();}catch(ArgumentException){refused=true;}
    Check(refused,"Same-folder output refuses a folder");
    refused=false;try{new BatchPreferences(OutputFolderPolicy:"Elsewhere").Validate();}catch(ArgumentException){refused=true;}
    Check(refused,"Unknown output policy is refused");
}
// Beginner quick start: maps to planner candidates, never to ad hoc settings.
{
    var clip=new MediaInfo(2400000000,1800,1920,1080,59.94,"h264",1,128000);
    var balanced=QuickStart.Resolve(clip,"Balanced",["libx264"]);
    Check(balanced is not null&&balanced.Plan.Name=="Balanced"&&balanced.Plan.Codec=="libx264"&&balanced.Summary.Contains("libx264"),"Quick start maps to planner candidate");
    Check(balanced!.EstimatedBytes>0&&balanced.Plan.Savings(clip)>0,"Quick start estimate is positive");
    bool unknownTier=false;try{QuickStart.Resolve(clip,"Turbo");}catch(ArgumentException){unknownTier=true;}
    Check(unknownTier,"Unknown quick tier is refused");
    Check(QuickStart.Resolve(clip,"Balanced",[])is null,"No codec means no quick plan");
}
// Dynamic queue: intake may append during a run only when no other intake or analysis is active.
Check(BatchQueueRules.CanAddWhileRunning(false,false)&&!BatchQueueRules.CanAddWhileRunning(true,false)&&!BatchQueueRules.CanAddWhileRunning(false,true),"Intake during a run excludes a second intake or analysis");
// Waiting rows reorder, remove and retry freely; rows owned by the active run stay locked.
Check(BatchQueueRules.CanMutateRow("Ready",false,false)&&BatchQueueRules.CanMutateRow("Failed",false,false)&&!BatchQueueRules.CanMutateRow("Ready",true,false)&&!BatchQueueRules.CanMutateRow("Encoding",false,false)&&!BatchQueueRules.CanMutateRow("Ready",false,true),"Waiting rows are editable; active-run rows are locked");
Check(BatchQueueRules.CanEditGlobalSettings(false,false)&&!BatchQueueRules.CanEditGlobalSettings(true,false)&&!BatchQueueRules.CanEditGlobalSettings(false,true),"Global settings lock while running or analyzing");
Check(BatchQueueRules.CanClearCompleted("Complete",false,false)&&!BatchQueueRules.CanClearCompleted("Complete",true,false)&&!BatchQueueRules.CanClearCompleted("Ready",false,false),"Completed rows of the active run are kept until the run settles");
Console.WriteLine("Smoke checks passed");
sealed class ImmediateProgress(Action<EncodeProgress> report):IProgress<EncodeProgress>{public void Report(EncodeProgress value)=>report(value);}