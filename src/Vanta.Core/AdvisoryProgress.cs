namespace Vanta.Core;

// Only for advisory notifications, never for a parser that provides evidence.
// Synchronous observer failures do not own the transaction. Cancellation is
// communicated through the job token, not an exception from the observer.
internal sealed class AdvisoryProgress<T>(IProgress<T> observer) : IProgress<T>
{
    internal static IProgress<T>? Wrap(IProgress<T>? observer) =>
        observer is null or AdvisoryProgress<T> ? observer : new AdvisoryProgress<T>(observer);

    public void Report(T value)
    {
        try
        {
            observer.Report(value);
        }
        catch (Exception)
        {
            // No retained diagnostics or retry queue. Later events may recover.
        }
    }
}
