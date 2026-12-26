using System.Globalization;
using System.Text;

namespace Vanta.Core;

// Research-only bounded streaming spool candidate for the selective output
// observation lane. FFmpeg appends copied-audio framehash records to a scratch
// file while the same process strict-decodes the output; this reader consumes
// the growing text incrementally under a per-record character cap, a total
// character cap and a record-count cap. It never retains the raw spool text.
// Overflow, malformed records and incomplete headers fail closed. Process
// cleanup and scratch deletion remain with the caller. No production verifier
// uses this type.
internal sealed class FrameHashSpoolReader
{
    internal const int DefaultMaxRecordChars = 4096;
    internal const long DefaultMaxChars = 8 * 1024 * 1024;
    internal const int DefaultMaxRecords = 500_000;

    private readonly int trackCount;
    private readonly int maxRecordChars;
    private readonly long maxChars;
    private readonly int maxRecords;
    private readonly StringBuilder line = new();
    private readonly Dictionary<int, (int Num, int Den)> bases = new();
    private readonly Dictionary<int, int> counts = new();
    private bool shaSeen;
    private long charsSeen;
    private int records;

    internal FrameHashSpoolReader(int trackCount, int maxRecordChars = DefaultMaxRecordChars,
        long maxChars = DefaultMaxChars, int maxRecords = DefaultMaxRecords)
    {
        if (trackCount < 1) throw new ArgumentOutOfRangeException(nameof(trackCount));
        if (maxRecordChars < 1) throw new ArgumentOutOfRangeException(nameof(maxRecordChars));
        if (maxChars < 1) throw new ArgumentOutOfRangeException(nameof(maxChars));
        if (maxRecords < 1) throw new ArgumentOutOfRangeException(nameof(maxRecords));
        this.trackCount = trackCount;
        this.maxRecordChars = maxRecordChars;
        this.maxChars = maxChars;
        this.maxRecords = maxRecords;
    }

    internal int MaxRecordCharsSeen { get; private set; }

    internal int RecordsSeen => records;

    /// <summary>
    /// Consumes the next text chunk. A record may span chunks; every complete
    /// record is delivered to <paramref name="onRecord"/> with a zero-based
    /// audio track index, seconds and the SHA-256 payload hash.
    /// Throws <see cref="InvalidDataException"/> on overflow or a malformed record.
    /// </summary>
    internal void Feed(ReadOnlySpan<char> chunk, Action<int, double, string> onRecord)
    {
        ArgumentNullException.ThrowIfNull(onRecord);
        int start = 0;
        while (start < chunk.Length)
        {
            int newline = chunk[start..].IndexOf('\n');
            if (newline < 0)
            {
                Append(chunk[start..], false);
                return;
            }

            Append(chunk.Slice(start, newline), true);
            CompleteLine(onRecord);
            start += newline + 1;
        }
    }

    /// <summary>
    /// Requires the spool to end on a record boundary with the SHA-256 header
    /// and at least one record on every audio track.
    /// Throws <see cref="InvalidDataException"/> otherwise.
    /// </summary>
    internal void Finish()
    {
        if (line.Length > 0)
            throw new InvalidDataException("Unterminated framehash record");
        if (!shaSeen || bases.Count != trackCount || counts.Count != trackCount ||
            counts.Values.Any(count => count == 0))
            throw new InvalidDataException("Incomplete audio framehash");
    }

    private void Append(ReadOnlySpan<char> segment, bool terminated)
    {
        charsSeen += segment.Length + (terminated ? 1 : 0);
        if (charsSeen > maxChars)
            throw new InvalidDataException("Framehash spool exceeded character limit");
        if (line.Length + segment.Length > maxRecordChars)
            throw new InvalidDataException("Framehash record exceeded line limit");
        line.Append(segment);
        MaxRecordCharsSeen = Math.Max(MaxRecordCharsSeen, line.Length);
    }

    private void CompleteLine(Action<int, double, string> onRecord)
    {
        string row = line.ToString().TrimEnd('\r');
        line.Clear();
        if (row.Length == 0)
            return;
        if (row.StartsWith("#hash:", StringComparison.Ordinal))
        {
            if (shaSeen || row != "#hash: SHA256")
                throw new InvalidDataException("Unexpected framehash algorithm");
            shaSeen = true;
            return;
        }

        if (row.StartsWith("#tb ", StringComparison.Ordinal))
        {
            string[] pair = row[4..].Split(':');
            string[] ratio = pair.Length == 2 ? pair[1].Trim().Split('/') : [];
            if (ratio.Length != 2 ||
                !int.TryParse(pair[0], NumberStyles.None, CultureInfo.InvariantCulture, out int track) ||
                track < 0 || track >= trackCount ||
                !int.TryParse(ratio[0], NumberStyles.None, CultureInfo.InvariantCulture, out int num) || num <= 0 ||
                !int.TryParse(ratio[1], NumberStyles.None, CultureInfo.InvariantCulture, out int den) || den <= 0 ||
                !bases.TryAdd(track, (num, den)))
                throw new InvalidDataException("Invalid or repeated audio time base");
            return;
        }

        if (row.StartsWith('#'))
            return;
        string[] fields = row.Split(',').Select(x => x.Trim()).ToArray();
        if (!shaSeen || fields.Length < 6 ||
            !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out int rowTrack) ||
            !bases.TryGetValue(rowTrack, out var tb) ||
            !long.TryParse(fields[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long pts) ||
            pts is long.MinValue or long.MaxValue ||
            !long.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out long size) || size <= 0 ||
            fields[5].Length != 64 || !fields[5].All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid audio framehash row");
        double seconds = pts * (double)tb.Num / tb.Den;
        if (!double.IsFinite(seconds))
            throw new InvalidDataException("Invalid audio framehash timestamp");
        if (++records > maxRecords)
            throw new InvalidDataException("Framehash record count exceeded limit");
        counts[rowTrack] = counts.GetValueOrDefault(rowTrack) + 1;
        onRecord(rowTrack, seconds, "SHA256:" + fields[5].ToUpperInvariant());
    }
}
