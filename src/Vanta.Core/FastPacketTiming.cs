using System.Globalization;
namespace Vanta.Core;

// Packet-header timing comparison for the Fast tier. No frame is decoded here.
internal static partial class FastVerification
{
    // Packet rows are exactly `columns` fields. ffprobe also prints wider side-data
    // rows (e.g. audio skip samples) that are not packets; those are skipped.
    // Short rows and N/A values are hard failures.
    internal static IReadOnlyList<string[]> ParseRows(string text,int columns)
    {
        var rows=new List<string[]>();
        foreach(var line in text.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            var fields=line.Split(',');
            if(fields.Length>columns)continue;
            if(fields.Length!=columns||fields.Any(f=>f.Length==0||f=="N/A"))throw new InvalidDataException("Packet timing unavailable");
            rows.Add(fields);
        }
        return rows;
    }

    internal static double[] Column(IReadOnlyList<string[]> rows,int index)
    {
        var values=new double[rows.Count];
        for(int i=0;i<rows.Count;i++)
        {
            if(!double.TryParse(rows[i][index],NumberStyles.Float,CultureInfo.InvariantCulture,out var value)||!double.IsFinite(value))
                throw new InvalidDataException("Packet timing unavailable");
            values[i]=value;
        }
        return values;
    }

    // Equal count and one constant origin offset within tolerance. Packets are
    // sorted first: decode order depends on each encode's B-frame structure.
    internal static void ComparePackets(string label,IReadOnlyList<double> source,IReadOnlyList<double> output)
    {
        if(source.Count==0||source.Count!=output.Count)throw new InvalidDataException($"Packet count mismatch: {label} {source.Count} vs {output.Count}");
        var s=source.Order().ToArray();var o=output.Order().ToArray();
        double origin=o[0]-s[0];
        for(int i=0;i<s.Length;i++)
            if(Math.Abs((o[i]-s[i])-origin)>Tolerance)throw new InvalidDataException($"Timestamp drift in {label} at {i}");
    }

    private static void CompareAudio(IReadOnlyList<string[]> source,IReadOnlyList<string[]> output,int tracks)
    {
        var a=Group(source);var b=Group(output);
        if(a.Count!=tracks||b.Count!=tracks)throw new InvalidDataException("Audio track count mismatch");
        var keysA=a.Keys.Order().ToArray();var keysB=b.Keys.Order().ToArray();
        for(int i=0;i<tracks;i++)ComparePackets($"audio {i+1}",a[keysA[i]],b[keysB[i]]);
    }

    private static Dictionary<int,double[]> Group(IReadOnlyList<string[]> rows)
    {
        var map=new Dictionary<int,List<double>>();
        foreach(var row in rows)
        {
            if(!int.TryParse(row[0],NumberStyles.None,CultureInfo.InvariantCulture,out int stream)
               ||!double.TryParse(row[1],NumberStyles.Float,CultureInfo.InvariantCulture,out var pts)||!double.IsFinite(pts))
                throw new InvalidDataException("Packet timing unavailable");
            if(!map.TryGetValue(stream,out var list))map[stream]=list=[];
            list.Add(pts);
        }
        return map.ToDictionary(kv=>kv.Key,kv=>kv.Value.ToArray());
    }

    private static async Task<IReadOnlyList<string[]>> PacketRows(string ffprobe,string path,string select,string entries,CancellationToken ct)
    {
        var r=await ProcessRunner.RunAsync(ffprobe,["-v","error","-select_streams",select,"-show_packets","-show_entries",entries,"-of","csv=p=0",path],ct);
        if(r.ExitCode!=0||!string.IsNullOrWhiteSpace(r.Error))throw new InvalidDataException("Fast packet timing probe failed");
        return ParseRows(r.Output,entries.Count(c=>c==',')+1);
    }
}
