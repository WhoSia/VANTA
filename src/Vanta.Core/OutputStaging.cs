namespace Vanta.Core;

// Owns one temporary sibling and its non-overwriting publication. A caller
// must complete output verification before invoking Publish. No encode,
// verification, or progress notification belongs to this lifetime object.
internal sealed class OutputStaging : IDisposable
{
    private readonly string destination;
    private bool published,disposed;
    internal string Path {get;}

    internal OutputStaging(string destination)
    {
        this.destination=System.IO.Path.GetFullPath(destination);
        var directory=System.IO.Path.GetDirectoryName(this.destination);
        // A drive or filesystem root cannot hold a staged sibling; fail before
        // any encode work starts instead of dereferencing a null directory.
        if(string.IsNullOrEmpty(directory))throw new ArgumentException("Output destination must be a file inside a directory, not a filesystem root.",nameof(destination));
        if(Occupied(this.destination))throw new IOException("Output must be a new file; an existing file, folder or link cannot be replaced.");
        Path=System.IO.Path.Combine(directory,$".vanta-{Guid.NewGuid():N}.mp4");
    }

    // A dangling link reports neither File.Exists nor Directory.Exists, yet a
    // move onto it would replace it.
    internal static bool Occupied(string path)=>File.Exists(path)||Directory.Exists(path)||new FileInfo(path).LinkTarget is not null;

    // The caller still holds its read-only source lease. Cancellation and
    // source stamp checks occur immediately before the non-overwriting move.
    internal long Publish(string source,SourceStamp stamp,CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        if(published)throw new InvalidOperationException("Output already published.");
        var bytes=new FileInfo(Path).Length;
        ct.ThrowIfCancellationRequested();
        stamp.RequireUnchanged(source);
        File.Move(Path,destination,false);
        published=true;
        return bytes;
    }

    public void Dispose()
    {
        if(disposed)return;
        // Keep retry possible if cleanup itself fails. After a successful
        // move, never delete a different file subsequently created at Path.
        if(!published&&File.Exists(Path))File.Delete(Path);
        disposed=true;
    }
}
