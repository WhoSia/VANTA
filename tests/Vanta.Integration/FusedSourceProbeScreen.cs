using System.Globalization;
using System.Security.Cryptography;
using Vanta.Core;

// Differential research only. Bounded ProcessRunner capture is intentional:
// this small fixture screen is not a streaming verifier or publication gate.
internal static class FusedSourceProbeScreen
{
    private sealed record Observation(double[] Frames, Dictionary<int, AudioPacketJoin.Packet[]> Audio);
    private const string FrameFields = "frame=media_type,stream_index,best_effort_timestamp_time";
    private const string PacketFields = "packet=codec_type,stream_index,pts_time,data_hash";

    internal static async Task RunAsync(string ffprobe, string input, IReadOnlyList<int> audioIndices,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var lease = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read);
        var stamp = SourceStamp.Capture(input);
        byte[] before = await SHA256.HashDataAsync(lease, ct);

        async Task<string> ProbeAsync(params string[] args)
        {
            var result = await ProcessRunner.RunAsync(ffprobe,
                new[] { "-v", "error" }.Concat(args).Concat(new[] { "-of", "compact=p=1:nk=0", input }), ct);
            if (result.ExitCode != 0 || !string.IsNullOrWhiteSpace(result.Error))
                throw new InvalidDataException("Source observation probe failed");
            return result.Output;
        }

        string video = await ProbeAsync("-select_streams", "v:0", "-show_frames", "-show_entries", FrameFields);
        string audio = await ProbeAsync("-select_streams", "a", "-show_packets", "-show_entries", PacketFields,
            "-show_data_hash", "sha256");
        string combined = await ProbeAsync("-show_frames", "-show_packets", "-show_entries",
            FrameFields + ":" + PacketFields, "-show_data_hash", "sha256");

        var reference = Parse(video + "\n" + audio, audioIndices);
        var candidate = Parse(combined, audioIndices);
        RequireEqual(reference, candidate);
        stamp.RequireUnchanged(input);
        lease.Position = 0;
        byte[] after = await SHA256.HashDataAsync(lease, ct);
        if (!before.AsSpan().SequenceEqual(after))
            throw new IOException("Source changed during differential probe");

        // A changed clock, missing record, or changed payload must fail.
        var changedFrames = (double[])candidate.Frames.Clone();
        changedFrames[0] += .01;
        Reject(() => RequireEqual(reference, candidate with { Frames = changedFrames }));
        Reject(() => RequireEqual(reference, candidate with { Frames = candidate.Frames.Skip(1).ToArray() }));
        int track = audioIndices[0];
        var changedAudio = candidate.Audio.ToDictionary(x => x.Key, x => (AudioPacketJoin.Packet[])x.Value.Clone());
        changedAudio[track][0] = changedAudio[track][0] with { Hash = "SHA256:" + new string('0', 64) };
        Reject(() => RequireEqual(reference, candidate with { Audio = changedAudio }));
        Reject(() => Parse(combined + "\nframe|media_type=video|stream_index=0", audioIndices));
        Console.WriteLine($"Fused source probe matched {reference.Frames.Length} decoded frames and " +
            $"{reference.Audio.Values.Sum(x => x.Length)} audio packets against separate observations.");
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidDataException("Fused source probe negative control was accepted");
    }

    private static string Required(string[] fields, string key)
    {
        string prefix = key + "=";
        var matches = fields.Where(x => x.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        if (matches.Length != 1 || matches[0].Length == prefix.Length)
            throw new InvalidDataException("Missing or duplicated observation field: " + key);
        return matches[0][prefix.Length..];
    }

    private static Observation Parse(string text, IReadOnlyList<int> audioIndices)
    {
        // The integration fixtures have video stream 0 and one or two AAC tracks.
        var frames = new List<double>();
        var audio = audioIndices.ToDictionary(index => index, _ => new List<AudioPacketJoin.Packet>());
        using var reader = new StringReader(text);
        while (reader.ReadLine() is string line)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            string[] fields = line.Split('|');
            bool frame = fields[0] == "frame";
            if (!frame && fields[0] != "packet")
                throw new InvalidDataException("Unexpected observation section");
            string kind = Required(fields, frame ? "media_type" : "codec_type");
            if (!int.TryParse(Required(fields, "stream_index"), NumberStyles.None,
                CultureInfo.InvariantCulture, out int stream))
                throw new InvalidDataException("Invalid observation stream");
            if (kind == "video" && stream == 0)
            {
                if (frame)
                {
                    if (!double.TryParse(Required(fields, "best_effort_timestamp_time"), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double pts) || !double.IsFinite(pts))
                        throw new InvalidDataException("Invalid decoded video timestamp");
                    frames.Add(pts);
                }
            }
            else if (kind == "audio" && audio.TryGetValue(stream, out var packets))
            {
                if (!frame)
                    packets.Add(AudioPacketJoin.Parse(line));
            }
            else
                throw new InvalidDataException("Unexpected stream in fixture observation");
        }
        if (frames.Count == 0 || audio.Values.Any(x => x.Count == 0))
            throw new InvalidDataException("Missing source observations");
        return new(frames.ToArray(), audio.ToDictionary(x => x.Key, x => x.Value.ToArray()));
    }

    private static void RequireEqual(Observation reference, Observation candidate)
    {
        if (!reference.Frames.SequenceEqual(candidate.Frames) ||
            reference.Audio.Count != candidate.Audio.Count ||
            reference.Audio.Any(x => !candidate.Audio.TryGetValue(x.Key, out var observed) ||
                !x.Value.SequenceEqual(observed)))
            throw new InvalidDataException("Fused source observation differs from independent reference");
    }
}
