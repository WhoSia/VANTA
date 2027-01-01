using System.Globalization;
using System.Text.Json;
namespace Vanta.Core;

// Pure FFprobe keyframe reader and split-boundary policy. A keyframe is a
// boundary candidate, not proof of safe direct seeking (open-GOP I frames and
// recovery points included), so the encoder still validates decoded frames and
// timestamps after cutting. Short clips, missing keyframes and timestamps that
// do not fall on the frame grid are rejected rather than rounded.
public enum GopScanStatus{Valid,InvalidFps,MalformedJson,MissingKeyframes,InvalidTimestamp,UnalignedTimestamp,MissingLeadingKeyframe,TooManyKeyframes}
public sealed record GopScan(GopScanStatus Status,IReadOnlyList<long> Frames,string Detail)
{
    public bool Ok=>Status==GopScanStatus.Valid;
}
public enum GopSplitStatus{Valid,ScanRejected,TooShort,NotEnoughKeyframes,BoundaryOutsideClip,InfeasibleMinimum}
public sealed record GopSplit(GopSplitStatus Status,IReadOnlyList<long> Boundaries)
{
    public bool Ok=>Status==GopSplitStatus.Valid&&Boundaries.Count>1;
    public static GopSplit Rejected(GopSplitStatus status)=>new(status,Array.Empty<long>());
}
public static class GopKeyframeScanner
{
    // Same limits as SegmentPartition so a scan can flow straight into it.
    public const int MaxKeyframes=512;
    public const int MaxSegments=16;
    public const double MaxFps=120.0;
    // Half a 1 kHz timebase tick; tolerates decimal rounding in JSON, not a shifted cut.
    public const double FrameToleranceSeconds=0.0005;

    // Accepts `-show_frames` (pict_type/pict_type I or key_frame 1) and
    // `-show_packets` (flags containing K) JSON. Frame index = round(time × fps).
    public static GopScan Parse(string ffprobeJson,double fps)
    {
        if(!double.IsFinite(fps)||fps<1||fps>MaxFps)return new(GopScanStatus.InvalidFps,Array.Empty<long>(),"FPS must be finite 1–120.");
        JsonDocument document;
        try{document=JsonDocument.Parse(ffprobeJson??"");}
        catch(JsonException){return new(GopScanStatus.MalformedJson,Array.Empty<long>(),"Invalid JSON.");}
        using(document)
        {
            var root=document.RootElement;
            if(root.ValueKind!=JsonValueKind.Object)return new(GopScanStatus.MalformedJson,Array.Empty<long>(),"Expected an object.");
            if(!root.TryGetProperty("frames",out var list)&&!root.TryGetProperty("packets",out list))
                return new(GopScanStatus.MalformedJson,Array.Empty<long>(),"Missing frames or packets array.");
            if(list.ValueKind!=JsonValueKind.Array)return new(GopScanStatus.MalformedJson,Array.Empty<long>(),"Expected a frame or packet array.");
            var frames=new List<long>();
            foreach(var item in list.EnumerateArray())
            {
                if(item.ValueKind!=JsonValueKind.Object)return new(GopScanStatus.MalformedJson,Array.Empty<long>(),"Expected a record object.");
                bool? keyframe=KeyframeMarker(item);
                if(keyframe is null)return new(GopScanStatus.MalformedJson,Array.Empty<long>(),"Record has no keyframe marker.");
                if(keyframe==false)continue;
                if(!TryTimestamp(item,out double seconds))return new(GopScanStatus.InvalidTimestamp,Array.Empty<long>(),"Keyframe timestamp unavailable.");
                double exact=Math.Round(seconds*fps,MidpointRounding.AwayFromZero);
                if(Math.Abs(seconds-exact/fps)>FrameToleranceSeconds)
                    return new(GopScanStatus.UnalignedTimestamp,Array.Empty<long>(),"Keyframe timestamp is off the frame grid.");
                long index=(long)exact;
                if(frames.Count>0&&index<=frames[^1])return new(GopScanStatus.InvalidTimestamp,Array.Empty<long>(),"Keyframes are not strictly increasing.");
                if(frames.Count>=MaxKeyframes)return new(GopScanStatus.TooManyKeyframes,Array.Empty<long>(),$"More than {MaxKeyframes} keyframes.");
                frames.Add(index);
            }
            if(frames.Count==0)return new(GopScanStatus.MissingKeyframes,Array.Empty<long>(),"No keyframe records.");
            if(frames[0]!=0)return new(GopScanStatus.MissingLeadingKeyframe,frames.AsReadOnly(),"First keyframe is not frame 0.");
            return new(GopScanStatus.Valid,frames.AsReadOnly(),$"keyframes={frames.Count}");
        }
    }

    private static bool? KeyframeMarker(JsonElement item)
    {
        if(item.TryGetProperty("pict_type",out var pictured))
        {
            if(pictured.ValueKind!=JsonValueKind.String)return null;
            return pictured.GetString()=="I";
        }
        if(item.TryGetProperty("key_frame",out var flag))
        {
            if(flag.ValueKind!=JsonValueKind.Number||!flag.TryGetInt32(out int value)||value is not (0 or 1))return null;
            return value==1;
        }
        if(item.TryGetProperty("flags",out var flags))
            return flags.ValueKind==JsonValueKind.String&&flags.GetString()!.Contains('K');
        return null;
    }

    private static bool TryTimestamp(JsonElement item,out double seconds)
    {
        seconds=double.NaN;
        foreach(string name in new[]{"best_effort_timestamp_time","pts_time"})
        {
            if(!item.TryGetProperty(name,out var value))continue;
            string text=value.ValueKind switch{JsonValueKind.String=>value.GetString()!,JsonValueKind.Number=>value.GetRawText(),_=>""};
            return double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out seconds)&&double.IsFinite(seconds)&&seconds>=0;
        }
        return false;
    }

    // Frame distance between consecutive observed keyframes; empty for a rejected scan or a single keyframe.
    public static IReadOnlyList<long> Intervals(GopScan scan)
    {
        if(scan is null||!scan.Ok||scan.Frames.Count<2)return Array.Empty<long>();
        var intervals=new long[scan.Frames.Count-1];
        for(int i=1;i<scan.Frames.Count;i++)intervals[i-1]=scan.Frames[i]-scan.Frames[i-1];
        return Array.AsReadOnly(intervals);
    }

    // Minimax frame-count split whose interior cuts are observed keyframes.
    // Rejects a clip too short for the requested segments and a cut that a
    // keyframe list cannot support, instead of moving a boundary off a keyframe.
    public static GopSplit Split(long totalFrames,GopScan scan,int segments,long minimumFrames)
    {
        if(totalFrames<1)throw new ArgumentOutOfRangeException(nameof(totalFrames));
        if(segments<2||segments>MaxSegments)throw new ArgumentOutOfRangeException(nameof(segments));
        if(minimumFrames<1)throw new ArgumentOutOfRangeException(nameof(minimumFrames));
        if(scan is null||!scan.Ok)return GopSplit.Rejected(GopSplitStatus.ScanRejected);
        if(totalFrames<(long)segments*minimumFrames)return GopSplit.Rejected(GopSplitStatus.TooShort);
        int interior=0;
        foreach(long frame in scan.Frames)
        {
            if(frame>=totalFrames)return GopSplit.Rejected(GopSplitStatus.BoundaryOutsideClip);
            if(frame>0)interior++;
        }
        if(interior<segments-1)return GopSplit.Rejected(GopSplitStatus.NotEnoughKeyframes);
        long[]? boundaries=SegmentPartition.Balanced(totalFrames,segments,minimumFrames,scan.Frames);
        if(boundaries is null)return GopSplit.Rejected(GopSplitStatus.InfeasibleMinimum);
        for(int i=1;i<boundaries.Length-1;i++)
            if(!scan.Frames.Contains(boundaries[i]))throw new InvalidOperationException("Partition returned a boundary that is not a keyframe.");
        return new(GopSplitStatus.Valid,Array.AsReadOnly(boundaries));
    }
}
