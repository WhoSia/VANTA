using System.IO;
using System.Text.Json;
using Vanta.Core;

namespace Vanta.App;

// Lightweight advisory identity, not executable authentication. Never launch
// a process or hash a large executable from a UI refresh.
internal static class GpuEvidenceIdentity
{
    internal static string? Capture(Toolchain tools)
    {
        try
        {
            return JsonSerializer.Serialize(new
            {
                tools.Version,
                encoder = FileIdentity(tools.Ffmpeg),
                probe = FileIdentity(tools.Ffprobe)
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    internal static bool Matches(string? captured, Toolchain tools) =>
        captured is not null && string.Equals(captured, Capture(tools), StringComparison.Ordinal);

    private static object FileIdentity(string path)
    {
        var file = new FileInfo(Path.GetFullPath(path));
        if (!file.Exists)
        {
            throw new FileNotFoundException("Tool is unavailable.", path);
        }

        return new { file.FullName, file.Length, file.LastWriteTimeUtc, file.CreationTimeUtc };
    }
}
