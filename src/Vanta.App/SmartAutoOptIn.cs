using System.IO;
using System.Runtime.InteropServices;
using Vanta.Core;

namespace Vanta.App;

// Explicit opt-in (--smart-resources). Only resource advice reaches the encoder:
// parallelism and encoder-thread totals from SmartAutoOrchestrator.PlanBatch.
// Probe rates are not applied: their quality reference is not validated on the
// owner's Windows pipeline, so they stay advisory. Default startup never reads
// memory or calls the advisor.
internal static class SmartAutoOptIn
{
    internal const string Flag = "--smart-resources";

    internal static bool Enabled { get; set; }

    internal static SmartAutoBatchPlan Advise(Toolchain tools, IReadOnlyList<BatchWorkspaceRow> ready)
    {
        ArgumentNullException.ThrowIfNull(tools);
        if (ready.Count == 0) throw new ArgumentException("No ready rows to advise.", nameof(ready));
        long availableMemory = AvailablePhysicalMemory();
        var context = new SmartAutoContext(Environment.ProcessorCount, availableMemory, tools.Codecs);
        var jobs = ready.Select(row => new SmartAutoJobInput(
            Path.GetFullPath(row.Input),
            row.Media ?? throw new InvalidOperationException("Ready row has no media snapshot."),
            row.Stamp ?? throw new InvalidOperationException("Ready row has no source stamp."))).ToArray();
        return SmartAutoOrchestrator.PlanBatch(new SmartAutoBatchRequest(context, jobs));
    }

    // Free physical memory on Windows, the budget SmartResourcePlanner compares against.
    // Only the Windows app calls this; the P/Invoke is not executed on other platforms.
    internal static long AvailablePhysicalMemory()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status))
            throw new InvalidOperationException("Free memory is unavailable; Smart Auto advice cannot be computed.");
        return (long)status.AvailPhys;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
