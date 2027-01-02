using System.Text.Json;
namespace Vanta.Core;

// Explicitly saved defaults only. No media paths, history, or experimental switches.
// New fields are appended with defaults, so older saved JSON keeps loading unchanged.
// Defaults keep today's behavior: output beside the source, Full verification, no hardware, no Smart Auto.
public sealed record BatchPreferences(string Tier="Balanced",string? Codec=null,int ParallelJobs=2,int? EncoderThreads=null,string Preset="medium",
    string OutputFolderPolicy="SameAsSource",string? FixedOutputFolder=null,bool HardwareAcceleration=false,bool FastVerification=false,bool SmartResources=false,bool VerifyOverlap=false)
{
    public void Validate()
    {
        if(Tier is not ("Quality" or "Balanced" or "Compact")||
           (Codec is not null&&!PlanRules.Codecs.Contains(Codec))||!PlanRules.Presets.Contains(Preset))
            throw new ArgumentException("Invalid saved profile, codec or preset.");
        ThreadBudget.PerJob(EncoderThreads,ParallelJobs);
        if(OutputFolderPolicy is not ("SameAsSource" or "FixedFolder"))throw new ArgumentException("Invalid output folder policy.");
        if(OutputFolderPolicy=="FixedFolder")
        {
            if(string.IsNullOrWhiteSpace(FixedOutputFolder)||FixedOutputFolder.Length>260||!Path.IsPathFullyQualified(FixedOutputFolder))
                throw new ArgumentException("Fixed output folder must be an absolute path.");
        }
        else if(FixedOutputFolder is not null)throw new ArgumentException("Same-folder output must not name a folder.");
    }
    // Method, not property: a computed property would be written into the JSON file.
    public VerificationTier VerificationTierFor()=>FastVerification?VerificationTier.Fast:VerificationTier.Full;
    public static BatchPreferences Load(string path)
    {
        if(!File.Exists(path))return new();
        using var stream=File.OpenRead(path);
        if(stream.Length>16384)throw new InvalidDataException("Settings file is too large.");
        var value=JsonSerializer.Deserialize<BatchPreferences>(stream)??throw new InvalidDataException("Empty settings.");
        value.Validate();return value;
    }
    public void Save(string path)
    {
        Validate();path=Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                JsonSerializer.Serialize(stream,this);stream.Flush(true);
            }
            File.Move(temp,path,true);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}