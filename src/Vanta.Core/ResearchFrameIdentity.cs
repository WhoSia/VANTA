using System.Globalization;
using System.Security.Cryptography;

namespace Vanta.Core;

// Research-only admission screen for staged, silent, 8-bit 4:2:0 video chunks.
// This is not final lossy-output validation or a proof of source provenance.
internal static class ResearchFrameIdentity
{
    internal static async Task RequireExactAsync(
        string ffmpeg, string source, IReadOnlyList<string> chunks,
        IReadOnlyList<long> counts, int width, int height, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (chunks.Count is < 2 or > 16 || counts.Count != chunks.Count ||
            width < 2 || height < 2 || width % 2 != 0 || height % 2 != 0 ||
            counts.Any(n => n < 1 || n > 2_000_000) || counts.Sum() > 2_000_000)
            throw new ArgumentException("Invalid research identity grid.");
        string[] paths = chunks.ToArray();
        long[] expectedCounts = counts.ToArray();
        long expectedSize = checked((long)width * height * 3 / 2);
        using var sourceDigest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long sourceCount = await ReadAsync(ffmpeg, source, width, height, expectedSize,
            sourceDigest, expectedCounts.Sum(), ct);
        using var chunkDigest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long chunkCount = 0;
        for (int i = 0; i < paths.Length; i++)
        {
            chunkCount += await ReadAsync(ffmpeg, paths[i], width, height, expectedSize,
                chunkDigest, expectedCounts[i], ct);
        }
        ct.ThrowIfCancellationRequested();
        if (sourceCount != chunkCount ||
            !sourceDigest.GetHashAndReset().AsSpan().SequenceEqual(chunkDigest.GetHashAndReset()))
            throw new InvalidDataException("Decoded chunk sequence differs from the source.");
    }

    private static async Task<long> ReadAsync(
        string ffmpeg, string path, int width, int height, long expectedSize,
        IncrementalHash digest, long expectedCount, CancellationToken ct)
    {
        long count = 0;
        bool sha256 = false, dimensions = false;
        string expectedDimensions = FormattableString.Invariant($"#dimensions 0: {width}x{height}");
        var result = await ProcessRunner.RunAsync(ffmpeg,
            ["-hide_banner", "-nostdin", "-v", "error", "-xerror", "-i", path,
             "-map", "0:V:0", "-an", "-fps_mode", "passthrough",
             "-c:v", "rawvideo", "-pix_fmt", "yuv420p", "-threads:v", "1",
             "-f", "framehash", "-hash", "sha256", "-"], ct, line =>
            {
                if (line.StartsWith("#hash:", StringComparison.Ordinal))
                {
                    sha256 = line == "#hash: SHA256";
                    return;
                }
                if (line.StartsWith("#dimensions", StringComparison.Ordinal))
                {
                    dimensions = line == expectedDimensions;
                    return;
                }
                if (line.StartsWith('#') || string.IsNullOrWhiteSpace(line))
                    return;
                var fields = line.Split(',');
                if (!sha256 || !dimensions || fields.Length != 6 ||
                    fields[0].Trim() != "0" ||
                    !long.TryParse(fields[4].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long size) ||
                    size != expectedSize || fields[5].Trim().Length != 64 || count >= expectedCount)
                    throw new InvalidDataException("Invalid decoded frame hash record.");
                digest.AppendData(Convert.FromHexString(fields[5].Trim()));
                count++;
            });
        if (result.ExitCode != 0 || !string.IsNullOrWhiteSpace(result.Error) ||
            !sha256 || !dimensions || count != expectedCount)
            throw new InvalidDataException("Decoded frame count, format or diagnostics failed identity check.");
        return count;
    }
}
