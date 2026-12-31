using Vanta.Core;
internal static class BoundedTextScreen
{
    private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    internal static async Task RunAsync()
    {
        using(var reader=new StringReader(new string('x',9000)))
        {
            var r=await BoundedProcessText.CaptureAsync(reader,4096);
            Check(r.Text.Length==4096&&r.Truncated&&reader.Peek()==-1,"Capture limit drains entire input");
        }
        using(var reader=new StringReader("0123456789"))
        {
            var r=await BoundedProcessText.CaptureAsync(reader,10);
            Check(r.Text=="0123456789"&&!r.Truncated,"Exact cap accepted");
        }
        using(var reader=new StringReader(""))
            Check(await BoundedProcessText.ReadDiagnosticAsync(reader)=="","Empty diagnostics remain empty");
        using(var reader=new StringReader(new string(' ',BoundedProcessText.DiagnosticLimit+1)))
        {
            string error=await BoundedProcessText.ReadDiagnosticAsync(reader);
            Check(error.EndsWith(BoundedProcessText.Truncation,StringComparison.Ordinal)&&!string.IsNullOrWhiteSpace(error)&&reader.Peek()==-1,"Truncated diagnostics cannot be silent success");
        }
        using(var reader=new StringReader(new string('x',BoundedProcessText.OutputLimit+1)))
        {
            bool rejected=false;try{await BoundedProcessText.ReadOutputAsync(reader);}catch(InvalidDataException){rejected=true;}
            Check(rejected&&reader.Peek()==-1,"Oversized stdout is rejected after drain");
        }
        await CheckLinesAsync();
        Console.WriteLine("Bounded process capture, drain, exact-cap and overflow controls passed.");
    }

    private static async Task CheckLinesAsync()
    {
        // Compare against the framework's line semantics across CR, LF,
        // CRLF, buffer boundaries, empty lines and an unterminated last line.
        string sample = new string('x', 4095) + "\r\n\n" +
            new string('y', 4096) + "\rZ\n" + new string('z', 8192);
        using var expected = new StringReader(sample);
        using var input = new StringReader(sample);
        var actual = new BoundedLineReader(input, 8192);
        while (true)
        {
            string? line = expected.ReadLine();
            Check(await actual.ReadLineAsync(default) == line, "Bounded line differs from framework");
            if (line is null) break;
        }
        Check(await actual.ReadLineAsync(default) is null, "Repeat EOF");
        var random = new Random(20261223);
        for (int i = 0; i < 64; i++)
        {
            string content = string.Concat(Enumerable.Range(0, random.Next(0, 12000))
                .Select(_ => "abcd\r\n"[random.Next(6)]));
            using var a = new StringReader(content);
            using var b = new StringReader(content);
            var bounded = new BoundedLineReader(b);
            while (true)
            {
                var next = a.ReadLine();
                Check(await bounded.ReadLineAsync(default) == next, "Random line mismatch");
                if (next is null) break;
            }
        }
        using var oversized = new StringReader(new string('x', 20000));
        var capped = new BoundedLineReader(oversized, 4096);
        for (int i = 0; i < 2; i++)
        {
            bool rejected = false;
            try { await capped.ReadLineAsync(default); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Oversized record and attempted resume must fail");
        }
        Check(oversized.Peek() != -1, "Oversized line refuses before consuming remainder");
        await capped.DiscardToEndAsync(default);
        Check(oversized.Peek() == -1, "Discard consumes the remainder after overflow");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        bool wasCanceled = false;
        try { await actual.ReadLineAsync(canceled.Token); }
        catch (OperationCanceledException) { wasCanceled = true; }
        Check(wasCanceled, "Buffered or EOF read honors cancellation");
        await CheckResumeAfterCancellationAsync();
    }

    private static async Task CheckResumeAfterCancellationAsync()
    {
        // A refill canceled mid-record must resume once, without replaying or
        // dropping the characters already buffered for that record.
        using var cancel = new CancellationTokenSource();
        using var source = new ChunkedCancelReader("abcdef\nghi", cancel);
        var reader = new BoundedLineReader(source, 4096);
        bool canceled = false;
        try { await reader.ReadLineAsync(cancel.Token); }
        catch (OperationCanceledException) { canceled = true; }
        Check(canceled, "Canceled refill surfaces to the caller");
        Check(await reader.ReadLineAsync(default) == "abcdef",
            "A canceled refill resumes without replaying buffered text");
        Check(await reader.ReadLineAsync(default) == "ghi", "Remaining records follow after a canceled refill");
        Check(await reader.ReadLineAsync(default) is null, "EOF after a resumed record");
    }

    private sealed class ChunkedCancelReader(string text, CancellationTokenSource cancel) : TextReader
    {
        private int offset;
        private int reads;
        public override int Peek() => offset < text.Length ? text[offset] : -1;
        public override int Read() => offset < text.Length ? text[offset++] : -1;
        public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++reads == 2)
            {
                cancel.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
            }
            int count = Math.Min(Math.Min(3, buffer.Length), text.Length - offset);
            text.AsMemory(offset, count).CopyTo(buffer);
            offset += count;
            return ValueTask.FromResult(count);
        }
    }

    internal static async Task CheckProgressRecordsAsync(CancellationToken ct)
    {
        string fake = Path.Combine(AppContext.BaseDirectory,
            "Vanta.Integration" + (OperatingSystem.IsWindows() ? ".exe" : ""));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var lines = new List<string>();
        var normal = await ProcessRunner.RunAsync(fake, ["--fake-progress", "lines"], timeout.Token, lines.Add);
        Check(normal.ExitCode == 0 && normal.Error == "" && lines.SequenceEqual(["frame=1", "out_time_us=1"]),
            "Bounded progress lines reach the observer");
        lines.Clear();
        bool rejected = false;
        try { await ProcessRunner.RunAsync(fake, ["--fake-progress", "overflow"], timeout.Token, lines.Add); }
        catch (InvalidDataException ex) when (ex.Message.Contains("line limit")) { rejected = true; }
        Check(rejected && lines.Count == 0, "Oversized progress record must fail after draining");
        bool observerFailureKept = false;
        try
        {
            await ProcessRunner.RunAsync(fake, ["--fake-progress", "observer-overflow"], timeout.Token,
                _ => throw new InvalidOperationException("observer stop"));
        }
        catch (InvalidOperationException ex) when (ex.Message == "Progress observer failed") { observerFailureKept = true; }
        catch (InvalidDataException) { }
        Check(observerFailureKept, "The first observer failure is not masked by a later oversized record");
        Console.WriteLine("Bounded progress record, overflow drain and observation stop passed.");
    }

    internal static async Task CheckProcessCancellationAsync(CancellationToken ct)
    {
        string fake = Path.Combine(AppContext.BaseDirectory,
            "Vanta.Integration" + (OperatingSystem.IsWindows() ? ".exe" : ""));
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        bool canceled = false;
        try { await ProcessRunner.RunAsync(fake, ["--fake-cancel-tree"], cancel.Token); }
        catch (OperationCanceledException) { canceled = true; }
        Check(canceled && clock.Elapsed < TimeSpan.FromSeconds(10),
            "Canceled process tree settles within the bounded join");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var echo = await ProcessRunner.RunAsync(fake, ["--fake-stdin"], timeout.Token);
        Check(echo.ExitCode == 0 && echo.Output == "EOF" && echo.Error == "",
            "Redirected stdin is closed so child readers see EOF");
        Console.WriteLine("Process cancellation join bound and closed child stdin passed.");
    }

    internal static async Task CheckLiveProbeAsync(string root, CancellationToken ct)
    {
        string dir = Path.Combine(root, "long-line");
        Directory.CreateDirectory(dir);
        string source = Path.Combine(dir, "source.mp4");
        string peer = Path.Combine(dir, "peer.mp4");
        File.WriteAllText(source + ".test-line-mode", "overflow");
        File.WriteAllText(peer + ".test-line-mode", "peer");
        string fakeProbe = Path.Combine(AppContext.BaseDirectory,
            "Vanta.Integration" + (OperatingSystem.IsWindows() ? ".exe" : ""));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            bool rejected = false;
            try { await PacketTimeline.ValidateAsync(fakeProbe, source, peer, 0, timeout.Token); }
            catch (InvalidDataException ex) when (ex.Message.Contains("line limit"))
            { rejected = true; }
            Check(rejected, "Actual timeline comparison must reject oversized unterminated record");
            foreach (string path in new[] { source, peer })
            {
                int pid = int.Parse(File.ReadAllText(path + ".test-line-pid"),
                    System.Globalization.CultureInfo.InvariantCulture);
                bool exited;
                try
                {
                    using var process = System.Diagnostics.Process.GetProcessById(pid);
                    exited = process.HasExited;
                }
                catch (ArgumentException) { exited = true; }
                Check(exited, "Oversized record must terminate and join both live probes");
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
