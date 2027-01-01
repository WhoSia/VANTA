using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace Vanta.Core;

// Idea C: reuse a three-point probe estimate while the source and probe
// version are unchanged. Only estimates are cached, never outputs; every
// output still passes the ordinary validation and publication gates. Persisted
// entries hold a SHA-256 of the normalized path, never a path or video name.
public sealed record ProbeCacheEntry(string Key,long Bytes,long LastWriteUtcTicks,string PathHash,int ProbeVersion,double[] WindowBitsPerSecond,double MedianBitsPerSecond,double SpreadRatio,bool Reliable,long RecordedUtcTicks)
{
    internal bool Valid()
    {
        if(Key!=ProbeCache.KeyCore(PathHash,Bytes,LastWriteUtcTicks,ProbeVersion))return false;
        if(ProbeVersion!=ProbeCache.CurrentProbeVersion||Bytes<=0||LastWriteUtcTicks<0||RecordedUtcTicks<0)return false;
        if(PathHash.Length!=64||!PathHash.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f'))return false;
        if(WindowBitsPerSecond is not { Length: 3 }||WindowBitsPerSecond.Any(v=>!double.IsFinite(v)||v<=0))return false;
        var expected=ThreePointProbe.Estimate(WindowBitsPerSecond);
        return MedianBitsPerSecond==expected.MedianBitsPerSecond&&SpreadRatio==expected.SpreadRatio&&Reliable==expected.Reliable;
    }
}
public sealed class ProbeCache
{
    public const int CurrentProbeVersion=1;
    public const int MaxEntries=256;
    public const long MaxFileBytes=262144;
    private const int Schema=1;
    private readonly List<ProbeCacheEntry> entries=new();
    private readonly object gate=new();
    public int Count{get{lock(gate)return entries.Count;}}

    public static string PathHash(string path)
    {
        if(string.IsNullOrWhiteSpace(path))throw new ArgumentException("Path is required.",nameof(path));
        string full=Path.GetFullPath(path);
        if(OperatingSystem.IsWindows())full=full.ToUpperInvariant();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full))).ToLowerInvariant();
    }
    internal static string KeyCore(string pathHash,long bytes,long lastWriteUtcTicks,int probeVersion)=>$"{probeVersion}:{bytes}:{lastWriteUtcTicks}:{pathHash}";
    public static string KeyFor(string path,SourceStamp stamp,int probeVersion=CurrentProbeVersion)
    {
        if(stamp is null)throw new ArgumentNullException(nameof(stamp));
        return KeyCore(PathHash(path),stamp.Bytes,stamp.LastWriteUtc.Ticks,probeVersion);
    }
    private static ProbeCacheEntry? Healthy(ProbeCacheEntry? entry)=>entry is not null&&entry.Valid()?entry:null;

    public bool TryGet(string path,SourceStamp stamp,out ProbeCacheEntry entry,int probeVersion=CurrentProbeVersion)
    {
        entry=null!;
        if(stamp is null)throw new ArgumentNullException(nameof(stamp));
        string key=KeyFor(path,stamp,probeVersion);
        lock(gate)
        {
            int index=entries.FindLastIndex(e=>e.Key==key);
            if(index<0)return false;
            var candidate=Healthy(entries[index]);
            if(candidate is null){entries.RemoveAt(index);return false;}
            entry=candidate;return true;
        }
    }
    // Caller-measured windows are validated here, before anything is stored.
    public void Put(string path,SourceStamp stamp,IReadOnlyList<double> windowBitsPerSecond,DateTime? recordedUtc=null,int probeVersion=CurrentProbeVersion)
    {
        if(stamp is null)throw new ArgumentNullException(nameof(stamp));
        if(probeVersion!=CurrentProbeVersion)throw new ArgumentOutOfRangeException(nameof(probeVersion),"Unknown probe version.");
        if(windowBitsPerSecond is null||windowBitsPerSecond.Count!=3||windowBitsPerSecond.Any(v=>!double.IsFinite(v)||v<=0))
            throw new ArgumentException("Expected three positive finite window rates.",nameof(windowBitsPerSecond));
        if(stamp.Bytes<=0)throw new ArgumentException("Source stamp has no size.",nameof(stamp));
        string key=KeyFor(path,stamp,probeVersion);
        var estimate=ThreePointProbe.Estimate(windowBitsPerSecond);
        var entry=new ProbeCacheEntry(key,stamp.Bytes,stamp.LastWriteUtc.Ticks,PathHash(path),probeVersion,[..windowBitsPerSecond],estimate.MedianBitsPerSecond,estimate.SpreadRatio,estimate.Reliable,(recordedUtc??DateTime.UtcNow).Ticks);
        lock(gate)
        {
            entries.RemoveAll(e=>e.Key==key);
            entries.Add(entry);
            while(entries.Count>MaxEntries)entries.RemoveAt(Oldest());
        }
    }
    private int Oldest()
    {
        int index=0;
        for(int i=1;i<entries.Count;i++)if(entries[i].RecordedUtcTicks<entries[index].RecordedUtcTicks)index=i;
        return index;
    }
    public bool Remove(string path,SourceStamp stamp,int probeVersion=CurrentProbeVersion)
    {
        string key=KeyFor(path,stamp,probeVersion);
        lock(gate)return entries.RemoveAll(e=>e.Key==key)>0;
    }
    public void Clear(){lock(gate)entries.Clear();}

    // Corrupt, oversized or foreign-schema files load as an empty cache: a
    // damaged cache must cost one fresh probe, never a failed analysis.
    public static ProbeCache Load(string path)
    {
        var cache=new ProbeCache();
        if(!File.Exists(path))return cache;
        try
        {
            using var stream=File.OpenRead(path);
            if(stream.Length>MaxFileBytes)return cache;
            var file=JsonSerializer.Deserialize<ProbeCacheFile>(stream);
            if(file is null||file.Schema!=Schema||file.Entries is null)return cache;
            foreach(var entry in file.Entries)
            {
                var healthy=Healthy(entry);
                if(healthy is not null&&!cache.entries.Any(e=>e.Key==healthy.Key))cache.entries.Add(healthy);
            }
            while(cache.entries.Count>MaxEntries)cache.entries.RemoveAt(cache.Oldest());
        }
        catch(Exception ex) when(ex is JsonException or InvalidDataException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return new ProbeCache();
        }
        return cache;
    }
    public void Save(string path)
    {
        path=Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        ProbeCacheFile file;
        lock(gate)file=new(Schema,[..entries]);
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                JsonSerializer.Serialize(stream,file);stream.Flush(true);
            }
            File.Move(temp,path,true);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    private sealed record ProbeCacheFile(int Schema,ProbeCacheEntry[]? Entries);
}
