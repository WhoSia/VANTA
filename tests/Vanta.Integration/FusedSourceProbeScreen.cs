using System.Globalization;
using System.Security.Cryptography;
using System.Text;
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
            var args = SelectiveArgs(input, audioPath, fullDecode, paced: false);
            var audio = audioIndices.ToDictionary(index => index, _ => new List<AudioPacketJoin.Packet>());
            var spool = new FrameHashSpoolReader(audioIndices.Count);
            InvalidDataException? spoolFailure = null;
            int spoolReads = 0, liveChunks = 0;
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);

            bool TryFeed(byte[] buffer, int count)
            {
                try
                {
                    spool.Feed(Encoding.UTF8.GetString(buffer, 0, count), (track, seconds, hash) =>
                    {
                        int stream = audioIndices[track];
                        audio[stream].Add(new(stream, seconds, hash));
                    });
                    return true;
                }
                catch (InvalidDataException ex)
                {
                    spoolFailure = ex;
                    return false;
                }
            }

            // The spool file is appended while FFmpeg still decodes. Read only
            // newly available text; a cap overflow fails closed and cancels the
            // producing process, whose cleanup stays with ProcessRunner.
            async Task WatchSpoolAsync(Task<ProcessResult> processTask)
            {
                byte[] buffer = new byte[8192];
                FileStream? stream = null;
                try
                {
                    while (true)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (stream is null && File.Exists(audioPath))
                            stream = new FileStream(audioPath, FileMode.Open, FileAccess.Read,
                                FileShare.ReadWrite | FileShare.Delete, 4096,
                                FileOptions.Asynchronous | FileOptions.SequentialScan);
                        if (stream is not null)
                        {
                            while (true)
                            {
                                int count = await stream.ReadAsync(buffer, ct);
                                if (count == 0) break;
                                spoolReads++;
                                if (!processTask.IsCompleted) liveChunks++;
                                if (!TryFeed(buffer, count)) { linked.Cancel(); return; }
                            }
                        }
                        if (processTask.IsCompleted)
                        {
                            if (stream is not null)
                            {
                                while (true)
                                {
                                    int count = await stream.ReadAsync(buffer, ct);
                                    if (count == 0) break;
                                    spoolReads++;
                                    if (!TryFeed(buffer, count)) return;
                                }
                            }
                            try { spool.Finish(); }
                            catch (InvalidDataException ex) { spoolFailure = ex; }
                            return;
                        }
                        await Task.Delay(10, ct);
                    }
                }
                finally
                {
                    if (stream is not null) await stream.DisposeAsync();
                }
            }

            ProcessResult result;
            var processTask = ProcessRunner.RunAsync(ffmpeg, args, linked.Token);
            var watchTask = WatchSpoolAsync(processTask);
            try
            {
                result = await processTask;
                await watchTask;
            }
            catch (OperationCanceledException) when (spoolFailure is not null)
            {
                try { await watchTask; } catch (OperationCanceledException) { }
                throw spoolFailure!;
            }
            catch
            {
                try { await watchTask; } catch (OperationCanceledException) { }
                throw;
            }
            if (spoolFailure is not null)
                throw spoolFailure;
            if (result.ExitCode != 0 || !string.IsNullOrWhiteSpace(result.Error))
                throw new InvalidDataException("Selective observation failed");
            var frames = new List<double>();
            using (var reader = new StringReader(result.Output))
                while (reader.ReadLine() is string row)
                    frames.Add(PacketTimeline.ParseStrictFrame(row, frames.Count));
            if (frames.Count == 0)
                throw new InvalidDataException("No decoded video timestamps");

            // Streaming-reader negatives: wrong algorithm, malformed row,
            // oversized unterminated record, unterminated tail, repeated header,
            // total character bound, record-count bound and record-length bound.
            string text = File.ReadAllText(audioPath);
            Reject(() => ParseSpool(text.Replace("#hash: SHA256", "#hash: MD5"), audioIndices));
            Reject(() => ParseSpool(text + "0, 0, 0, 0, 0, invalid\n", audioIndices));
            Reject(() => ParseSpool(text + new string('x', 5000) + "\n", audioIndices));
            Reject(() => ParseSpool(text + "x", audioIndices));
            Reject(() => ParseSpool(text + text, audioIndices));
            Reject(() => ParseSpool(text, audioIndices, maxChars: text.Length - 1));
            Reject(() => ParseSpool(text, audioIndices, maxRecords: audio.Values.Sum(x => x.Count) - 1));
            Reject(() => ParseSpool(text, audioIndices, maxRecordChars: 32));
            await CheckCanceledSpoolAsync(ffmpeg, input, audioIndices, fullDecode, scratch, ct);
            Console.WriteLine($"Selective spool stream: records={spool.RecordsSeen} reads={spoolReads} live_chunks={liveChunks} max_record_chars={spool.MaxRecordCharsSeen}");
            return new(frames.ToArray(), audio.ToDictionary(x => x.Key, x => x.Value.ToArray()));
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    private static List<string> SelectiveArgs(string input, string audioPath, bool fullDecode, bool paced)
    {
        var args = new List<string> { "-v", "error", "-xerror", "-nostdin", "-n", "-copyts" };
        if (paced)
            args.Add("-re");
        args.AddRange(["-i", input, "-map", "0:V:0"]);
        if (fullDecode)
            args.AddRange(["-map", "0:a?"]);
        else
            args.Add("-an");
        args.AddRange(["-fps_mode", "passthrough",
            "-stats_enc_pre:v", "pipe:1", "-stats_enc_pre_fmt:v", "{n} {ptsi} {tbi}",
            "-f", "null", "-",
            "-map", "0:a", "-c:a", "copy", "-avoid_negative_ts", "disabled",
            "-flush_packets", "1",
            "-f", "framehash", "-hash", "sha256", audioPath]);
        return args;
    }

    private static async Task CheckCanceledSpoolAsync(string ffmpeg, string input,
        IReadOnlyList<int> audioIndices, bool fullDecode, string scratch, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string cancelDir = Path.Combine(scratch, "cancel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cancelDir);
        string audioPath = Path.Combine(cancelDir, "audio.framehash");
        var args = SelectiveArgs(input, audioPath, fullDecode, paced: true);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(200));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        bool canceled = false;
        try { await ProcessRunner.RunAsync(ffmpeg, args, timeout.Token); }
        catch (OperationCanceledException) { canceled = true; }
        watch.Stop();
        long spoolBytes = File.Exists(audioPath) ? new FileInfo(audioPath).Length : 0;
        Directory.Delete(cancelDir, recursive: true);
        if (!canceled)
            throw new InvalidDataException("Paced selective observation was not canceled");
        if (Directory.Exists(cancelDir) || File.Exists(audioPath))
            throw new InvalidDataException("Cancellation left spool scratch");
        Console.WriteLine($"Selective spool cancellation cleanup: cancel_wait_ms={watch.ElapsedMilliseconds} spool_bytes_at_cancel={spoolBytes} scratch_removed=true");
    }

    private static Dictionary<int, AudioPacketJoin.Packet[]> ParseSpool(string text,
        IReadOnlyList<int> audioIndices,
        int maxRecordChars = FrameHashSpoolReader.DefaultMaxRecordChars,
        long maxChars = FrameHashSpoolReader.DefaultMaxChars,
        int maxRecords = FrameHashSpoolReader.DefaultMaxRecords)
    {
        var reader = new FrameHashSpoolReader(audioIndices.Count, maxRecordChars, maxChars, maxRecords);
        var audio = audioIndices.ToDictionary(index => index, _ => new List<AudioPacketJoin.Packet>());
        reader.Feed(text, (track, seconds, hash) =>
        {
            int stream = audioIndices[track];
            audio[stream].Add(new(stream, seconds, hash));
        });
        reader.Finish();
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
