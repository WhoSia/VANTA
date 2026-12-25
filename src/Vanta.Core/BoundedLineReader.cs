using System.Text;

namespace Vanta.Core;

// Single-consumer, bounded machine-record reader. A malformed oversized
// record fails immediately; the owning verifier terminates its child process.
internal sealed class BoundedLineReader
{
    internal const int RecordLimit = 64 * 1024;
    private readonly TextReader reader;
    private readonly int limit;
    private readonly char[] buffer = new char[4096];
    private int start;
    private int end;
    private bool skipLf;
    private bool failed;

    internal BoundedLineReader(TextReader reader, int limit = RecordLimit)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (limit < 1 || limit > RecordLimit)
            throw new ArgumentOutOfRangeException(nameof(limit));
        this.reader = reader;
        this.limit = limit;
    }

    internal async ValueTask<string?> ReadLineAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (failed)
            throw new InvalidDataException("Cannot resume oversized machine record");
        StringBuilder? partial = null;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (start == end)
            {
                start = 0;
                end = await reader.ReadAsync(buffer.AsMemory(), ct);
                if (end == 0)
                    return partial?.ToString();
            }

            if (skipLf)
            {
                skipLf = false;
                if (buffer[start] == '\n')
                {
                    start++;
                    continue;
                }
            }

            int separator = buffer.AsSpan(start, end - start).IndexOfAny('\r', '\n');
            int length = separator < 0 ? end - start : separator;
            if (length > limit - (partial?.Length ?? 0))
            {
                failed = true;
                throw new InvalidDataException("Machine record exceeded line limit");
            }
            if (separator >= 0)
            {
                string line = partial is null
                    ? new string(buffer, start, length)
                    : partial.Append(buffer, start, length).ToString();
                start += length;
                skipLf = buffer[start++] == '\r';
                return line;
            }

            partial ??= new StringBuilder(Math.Min(limit, 4096));
            partial.Append(buffer, start, length);
            start = end;
        }
    }

    // Discard buffered and remaining input in fixed memory. Used after an
    // oversized record so the writing child is not blocked on a full pipe
    // and can still exit and be joined. A failed reader is not resumed.
    internal async Task DiscardToEndAsync(CancellationToken ct)
    {
        start = end = 0;
        skipLf = false;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (await reader.ReadAsync(buffer.AsMemory(), ct) == 0)
                return;
        }
    }
}
