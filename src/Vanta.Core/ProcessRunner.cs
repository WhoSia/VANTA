using System.Diagnostics;
namespace Vanta.Core;
public sealed record ProcessResult(int ExitCode,string Output,string Error);
public static class ProcessRunner
{
    public static async Task<ProcessResult> RunAsync(string executable, IEnumerable<string> args, CancellationToken ct=default, Action<string>? onOutputLine=null)
    {
        ct.ThrowIfCancellationRequested();
        var psi=new ProcessStartInfo(executable) { UseShellExecute=false, RedirectStandardOutput=true, RedirectStandardError=true, CreateNoWindow=true };
        foreach(var arg in args) psi.ArgumentList.Add(arg);
        using var p=Process.Start(psi) ?? throw new InvalidOperationException("Could not start process");
        await using var resource=ProcessResourceTrace.Track(p,Path.GetFileName(executable));
        var output=onOutputLine is null?BoundedProcessText.ReadOutputAsync(p.StandardOutput):DrainLinesAsync(p.StandardOutput,onOutputLine);
        var error=BoundedProcessText.ReadDiagnosticAsync(p.StandardError);
        try { await p.WaitForExitAsync(ct); }
        catch(OperationCanceledException)
        {
            try { if(!p.HasExited) p.Kill(entireProcessTree:true); } catch(InvalidOperationException) {}
            await p.WaitForExitAsync();
            // Join both drains; a capture failure must not turn a canceled job
            // into an unrelated output overflow or observer failure.
            try{await Task.WhenAll(output,error);}catch(Exception) when(ct.IsCancellationRequested){}
            throw;
        }
        await Task.WhenAll(output,error);
        return new(p.ExitCode,await output,await error);
    }
    private static async Task<string> DrainLinesAsync(StreamReader reader,Action<string> onLine)
    {
        // Bound progress records like verification records. After a failure
        // keep draining in fixed memory so the child can still exit and be
        // joined; surface the first failure only after EOF.
        var bounded=new BoundedLineReader(reader);
        Exception? failure=null;
        while(true)
        {
            string? line;
            try{line=await bounded.ReadLineAsync(CancellationToken.None);}
            catch(InvalidDataException ex){failure=ex;break;}
            if(line is null)break;
            if(failure is not null)continue;
            try{onLine(line);}
            catch(Exception ex){failure=new InvalidOperationException("Progress observer failed",ex);}
        }
        if(failure is not null)
        {
            await bounded.DiscardToEndAsync(CancellationToken.None);
            throw failure;
        }
        return "";
    }
}