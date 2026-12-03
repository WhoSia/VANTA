namespace Vanta.App;

// No I/O or selection side effects. A tested unique device is supplied by
// the existing compatibility gate. No guessing between multiple devices.
internal sealed record WorkspaceRoute(string? Backend,bool Combined,bool Overlap)
{
    internal static WorkspaceRoute Select(bool primary,string? uniquelyTestedBackend,int readyCount)
        =>!primary?new(null,false,false):new(uniquelyTestedBackend,true,uniquelyTestedBackend is not null&&readyCount>=2);
}

// Equality covers the device, verification mode, overlap and displayed count.
internal sealed record WorkspaceStartSelection(WorkspaceRoute Route, int ReadyCount);
