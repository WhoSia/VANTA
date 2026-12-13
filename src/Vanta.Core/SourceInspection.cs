namespace Vanta.Core;

/// <summary>
/// Media metadata and the lightweight source identity captured before probing.
/// This is an admission snapshot, not a read lease or cryptographic identity.
/// </summary>
public sealed record SourceInspection(MediaDetails Details, SourceStamp Stamp);

/// <summary>
/// Shared source-inspection boundary for single and batch workspaces.
/// Captures identity before FFprobe and refuses to return stale metadata.
/// </summary>
public static class SourceInspector
{
    public static async Task<SourceInspection> InspectAsync(
        string ffprobe, string path, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var stamp = SourceStamp.Capture(path);
        var details = await Probe.InspectAsync(ffprobe, path, ct);
        ct.ThrowIfCancellationRequested();
        stamp.RequireUnchanged(path);
        return new SourceInspection(details, stamp);
    }
}
