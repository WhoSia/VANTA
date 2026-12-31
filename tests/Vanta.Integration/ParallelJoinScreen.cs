using Vanta.Core;

// The joined checks cancel each other on failure. These controls pin which
// exception reaches the caller, without FFmpeg or real media.
internal static class ParallelJoinScreen
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    internal static async Task RunAsync()
    {
        // A failing decoder must not be reported as its sibling's cancellation.
        bool root = false;
        try
        {
            await OutputVerifier.JoinTimedAsync(
                async token => await Task.Delay(Timeout.Infinite, token),
                _ => throw new InvalidDataException("decode failed"),
                CancellationToken.None);
        }
        catch (InvalidDataException ex) when (ex.Message == "decode failed")
        {
            root = true;
        }
        Check(root, "Parallel join surfaces the non-cancellation failure");

        // Order of the failing side must not matter.
        root = false;
        try
        {
            await OutputVerifier.JoinTimedAsync(
                _ => throw new InvalidOperationException("timeline failed"),
                async token => await Task.Delay(Timeout.Infinite, token),
                CancellationToken.None);
        }
        catch (InvalidOperationException ex) when (ex.Message == "timeline failed")
        {
            root = true;
        }
        Check(root, "Parallel join keeps the root cause in either order");

        // A user cancellation stays a cancellation.
        using (var canceled = new CancellationTokenSource())
        {
            canceled.Cancel();
            bool canceledOut = false;
            try
            {
                await OutputVerifier.JoinTimedAsync(
                    async token => await Task.Delay(Timeout.Infinite, token),
                    async token => await Task.Delay(Timeout.Infinite, token),
                    canceled.Token);
            }
            catch (OperationCanceledException)
            {
                canceledOut = true;
            }
            Check(canceledOut, "Caller cancellation keeps its own contract");
        }

        // Success returns both measured durations.
        var durations = await OutputVerifier.JoinTimedAsync(
            _ => Task.CompletedTask,
            async _ => await Task.Delay(1),
            CancellationToken.None);
        Check(durations.Length == 2 && durations.All(d => d >= TimeSpan.Zero),
            "Parallel join returns each phase duration");

        // The bounded worker fan-out reports its first real failure too.
        bool workers = false;
        try
        {
            await OutputVerifier.JoinAllAsync(new Func<CancellationToken, Task>[]
            {
                async token => await Task.Delay(Timeout.Infinite, token),
                _ => throw new InvalidOperationException("segment failed"),
                async token => await Task.Delay(Timeout.Infinite, token)
            }, CancellationToken.None);
        }
        catch (InvalidOperationException ex) when (ex.Message == "segment failed")
        {
            workers = true;
        }
        Check(workers, "Worker fan-out surfaces the first real failure");
        Console.WriteLine("Parallel join root-cause, cancellation and duration controls passed.");
    }
}
