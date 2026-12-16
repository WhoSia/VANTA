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

    internal static async Task RunAsync(string ffmpeg, string ffprobe, string input, IReadOnlyList<int> audioIndices,
        CancellationToken ct, bool fullDecode = false)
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
        var selective = await ReadSelectiveAsync(ffmpeg, input, audioIndices, ct, fullDecode);
        RequireEqual(reference, selective, timestampTolerance: .00000051);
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

    private static async Task<Observation> ReadSelectiveAsync(string ffmpeg, string input,
        IReadOnlyList<int> audioIndices, CancellationToken ct, bool fullDecode)
    {
        ct.ThrowIfCancellationRequested();
        // Local fixture-only scratch; not a production staging candidate.
        string scratch = Path.Combine(Path.GetDirectoryName(input)!, "probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        try
        {
            string audioPath = Path.Combine(scratch, "audio.framehash");
            var args = new List<string> { "-v","error","-xerror","-nostdin","-n","-copyts","-i",input,
                "-map","0:V:0" };
            if (fullDecode)
                args.AddRange(["-map","0:a?"]);
            else
                args.Add("-an");
            args.AddRange(["-fps_mode","passthrough",
                "-stats_enc_pre:v","pipe:1","-stats_enc_pre_fmt:v","{n} {ptsi} {tbi}",
                "-f","null","-",
                "-map","0:a","-c:a","copy","-avoid_negative_ts","disabled",
                "-f","framehash","-hash","sha256",audioPath]);
            var result = await ProcessRunner.RunAsync(ffmpeg, args, ct);
            if (result.ExitCode != 0 || !string.IsNullOrWhiteSpace(result.Error))
                throw new InvalidDataException("Selective observation failed");
            var frames = new List<double>();
            using (var reader = new StringReader(result.Output))
                while (reader.ReadLine() is string row)
                    frames.Add(PacketTimeline.ParseStrictFrame(row, frames.Count));

            // This is a small-fixture differential screen, not a general
            // framehash parser or a bounded streaming production protocol.
            if (new FileInfo(audioPath).Length > BoundedProcessText.OutputLimit)
                throw new InvalidDataException("Fixture audio evidence exceeded limit");
            string text = await File.ReadAllTextAsync(audioPath, ct);
            var audio = ParseFrameHash(text, audioIndices);
            if (frames.Count == 0)
                throw new InvalidDataException("No decoded video timestamps");
            Reject(() => ParseFrameHash(text.Replace("#hash: SHA256", "#hash: MD5"), audioIndices));
            Reject(() => ParseFrameHash(text + "\n0, 0, 0, 0, 0, invalid", audioIndices));
            return new(frames.ToArray(), audio);
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    private static Dictionary<int, AudioPacketJoin.Packet[]> ParseFrameHash(string text,
        IReadOnlyList<int> audioIndices)
    {
        var bases = new Dictionary<int, (int Num, int Den)>();
        var audio = audioIndices.ToDictionary(index => index, _ => new List<AudioPacketJoin.Packet>());
        bool sha = false;
        using var reader = new StringReader(text);
        while (reader.ReadLine() is string row)
        {
            if (string.IsNullOrWhiteSpace(row))
                continue;
            if (row.StartsWith("#hash:", StringComparison.Ordinal))
            {
                if (sha || row != "#hash: SHA256")
                    throw new InvalidDataException("Unexpected framehash algorithm");
                sha = true;
            }
            else if (row.StartsWith("#tb ", StringComparison.Ordinal))
            {
                string[] pair = row[4..].Split(':');
                string[] ratio = pair.Length == 2 ? pair[1].Trim().Split('/') : [];
                if (ratio.Length != 2 ||
                    !int.TryParse(pair[0], NumberStyles.None, CultureInfo.InvariantCulture, out int track) ||
                    track < 0 || track >= audioIndices.Count ||
                    !int.TryParse(ratio[0], NumberStyles.None, CultureInfo.InvariantCulture, out int num) || num <= 0 ||
                    !int.TryParse(ratio[1], NumberStyles.None, CultureInfo.InvariantCulture, out int den) || den <= 0 ||
                    !bases.TryAdd(track, (num, den)))
                    throw new InvalidDataException("Invalid or repeated audio time base");
            }
            else if (!row.StartsWith('#'))
            {
                // framehash can append side-data hashes. Only the packet
                // payload field corresponds to the existing packet oracle.
                string[] fields = row.Split(',').Select(x => x.Trim()).ToArray();
                if (!sha || fields.Length < 6 ||
                    !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out int track) ||
                    !bases.TryGetValue(track, out var tb) ||
                    !long.TryParse(fields[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long pts) ||
                    pts is long.MinValue or long.MaxValue ||
                    !long.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out long size) || size <= 0 ||
                    fields[5].Length != 64 || !fields[5].All(Uri.IsHexDigit))
                    throw new InvalidDataException("Invalid audio framehash row");
                double time = pts * (double)tb.Num / tb.Den;
                if (!double.IsFinite(time))
                    throw new InvalidDataException("Invalid audio framehash timestamp");
                int stream = audioIndices[track];
                audio[stream].Add(new(stream, time, "SHA256:" + fields[5].ToUpperInvariant()));
            }
        }
        if (!sha || bases.Count != audioIndices.Count || audio.Values.Any(x => x.Count == 0))
            throw new InvalidDataException("Incomplete audio framehash");
        return audio.ToDictionary(x => x.Key, x => x.Value.ToArray());
    }

    private static void RequireEqual(Observation reference, Observation candidate,
        double timestampTolerance = 0)
    {
        if (reference.Frames.Length != candidate.Frames.Length ||
            reference.Frames.Zip(candidate.Frames).Any(x => Math.Abs(x.First - x.Second) > timestampTolerance) ||
            reference.Audio.Count != candidate.Audio.Count ||
            reference.Audio.Any(x => !candidate.Audio.TryGetValue(x.Key, out var observed) ||
                x.Value.Length != observed.Length ||
                x.Value.Zip(observed).Any(pair => pair.First.Stream != pair.Second.Stream ||
                    pair.First.Hash != pair.Second.Hash ||
                    Math.Abs(pair.First.Pts - pair.Second.Pts) > timestampTolerance)))
            throw new InvalidDataException("Source observation differs from independent reference");
    }
}
