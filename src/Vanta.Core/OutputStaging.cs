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
        var directory=System.IO.Path.GetDirectoryName(this.destination)!;
        Path=System.IO.Path.Combine(directory,$".vanta-{Guid.NewGuid():N}.mp4");
    }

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
