using Vanta.Core;

internal static class OutputStagingScreen
{
    private static void Check(bool ok,string reason){if(!ok)throw new InvalidDataException(reason);}
    private static void Reject<T>(Action action) where T:Exception
    {
        try{action();}catch(T){return;}
        throw new InvalidDataException("Expected "+typeof(T).Name);
    }
    internal static void Run(string root)
    {
        string dir=Path.Combine(root,"staging-lifetime");Directory.CreateDirectory(dir);
        string source=Path.Combine(dir,"source.mp4"),destination=Path.Combine(dir,"output.mp4");
        File.WriteAllText(source,"original");
        var stamp=SourceStamp.Capture(source);
        string staged;
        using(var output=new OutputStaging(destination))
        {
            staged=output.Path;
            Check(Path.GetDirectoryName(staged)==dir&&staged!=destination,"Sibling staging");
            File.WriteAllText(staged,"candidate");
            Check(!File.Exists(destination),"No premature publication");
        }
        Check(!File.Exists(staged)&&!File.Exists(destination),"Abandoned staging cleanup");
        using(var output=new OutputStaging(destination))
        {
            staged=output.Path;File.WriteAllText(staged,"candidate");
            Reject<OperationCanceledException>(()=>output.Publish(source,stamp,new CancellationToken(true)));
            Check(!File.Exists(destination),"Canceled publication");
        }
        Check(!File.Exists(staged),"Canceled staging cleanup");
        using(var output=new OutputStaging(destination))
        {
            staged=output.Path;File.WriteAllText(staged,"candidate");
            File.WriteAllText(destination,"racing owner");
            Reject<IOException>(()=>output.Publish(source,stamp,CancellationToken.None));
            Check(File.ReadAllText(destination)=="racing owner","Late collision cannot overwrite");
        }
        Check(!File.Exists(staged),"Collision staging cleanup");File.Delete(destination);
        using(var output=new OutputStaging(destination))
        {
            staged=output.Path;File.WriteAllText(staged,"candidate");
            Reject<IOException>(()=>output.Publish(source,stamp with {Bytes=stamp.Bytes+1},CancellationToken.None));
            Check(!File.Exists(destination),"Stale source cannot publish");
        }
        Check(!File.Exists(staged),"Stale staging cleanup");
        var success=new OutputStaging(destination);
        try
        {
            staged=success.Path;File.WriteAllText(staged,"candidate");
            Check(success.Publish(source,stamp,CancellationToken.None)==9&&File.ReadAllText(destination)=="candidate"&&!File.Exists(staged),"Successful publication");
            Reject<InvalidOperationException>(()=>success.Publish(source,stamp,CancellationToken.None));
            File.WriteAllText(staged,"different owner");
            success.Dispose();success.Dispose();
            Check(File.ReadAllText(staged)=="different owner"&&File.ReadAllText(destination)=="candidate","Published lifetime no longer owns staging path");
            Reject<ObjectDisposedException>(()=>success.Publish(source,stamp,CancellationToken.None));
        }
        finally{success.Dispose();}
        Check(File.ReadAllText(source)=="original","Original preserved");
        // An unusable destination is refused before an encode starts, not at publication.
        Reject<ArgumentException>(()=>new OutputStaging(Path.GetPathRoot(dir)!));
        string occupiedFolder=Path.Combine(dir,"occupied.folder");Directory.CreateDirectory(occupiedFolder);
        Reject<IOException>(()=>new OutputStaging(occupiedFolder));
        string occupiedFile=Path.Combine(dir,"occupied.mp4");File.WriteAllText(occupiedFile,"keep");
        Reject<IOException>(()=>new OutputStaging(occupiedFile));
        Check(File.ReadAllText(occupiedFile)=="keep"&&Directory.Exists(occupiedFolder),"Occupied destinations untouched");
        string dangling=Path.Combine(dir,"dangling.mp4");
        try
        {
            File.CreateSymbolicLink(dangling,Path.Combine(dir,"absent-target.mp4"));
            Reject<IOException>(()=>new OutputStaging(dangling));
            Check(new FileInfo(dangling).LinkTarget is not null,"Dangling destination link retained");
            File.Delete(dangling);
        }
        catch(UnauthorizedAccessException){}
        catch(IOException){}
        Directory.Delete(dir,true);
        Console.WriteLine("Output staging: abandon, cancellation, late collision, stale source, commit, repeat/disposed guards and ownership passed.");
    }
}
