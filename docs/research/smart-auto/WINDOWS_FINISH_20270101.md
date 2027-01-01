# Smart Auto — status and Windows finish checklist (2027-01-01)

Base: `main` after the Smart Auto Core commits (`SmartAutoOrchestrator`, `ProbeCache`,
`GopKeyframeScanner`, extended `Vanta.Smoke`). Core is pure advice: no default encode
path, no WPF reference, every output still passes the ordinary validation gates.
The WPF button and the Windows measurements are **Pending Windows**; Linux cannot build
WPF and the sandbox numbers are not VANTA's Windows pipeline.

## Status

| Piece | Idea | Status | Evidence |
| --- | --- | --- | --- |
| `SmartResourcePlanner` (memory/core admission, lean warning) | A, D | Implemented | `src/Vanta.Core/SmartResourcePlanner.cs`; Smoke checks |
| `ThreePointProbe` (duration gate, spread gate) | B | Implemented | `src/Vanta.Core/ThreePointProbe.cs`; Smoke checks |
| `ProbeCache` (stamp key, probe version, corrupt-file safe) | C | Implemented | `src/Vanta.Core/ProbeCache.cs`; Smoke checks |
| `SmartAutoOrchestrator` `PlanJob` / `PlanBatch` | A–D wiring | Implemented | `src/Vanta.Core/SmartAutoOrchestrator.cs`, `SmartAutoPlan.cs`; Smoke checks |
| `GopKeyframeScanner` (FFprobe JSON → keyframes → safe split) | GOP split | Implemented | `src/Vanta.Core/GopKeyframeScanner.cs`; Smoke checks |
| Peak memory constants (`81 MiB + 157 B/px + 20 B/px·thread`) | D | Measured (Linux) | `BENCH_20270101.md` §1; `MemoryModel.MeasuredLinuxX264` |
| Two-job concurrency `S(N/2)·2 > S(N)` | A | Measured (Linux, 2 cores, n=1) | `BENCH_20270101.md` §2 |
| Probe ↔ full-encode ratio (stationary / mixed-detail) | B | Measured (Linux, synthetic, n=1) | `BENCH_20270101.md` §3 |
| Windows FFmpeg pipeline calibration | A, B, D | **Pending Windows Calibration** | Step 2 below |
| `MainWindow.xaml` "알잘딱" one-button UX | UX | **Pending Windows** (XAML, build-affecting) | Step 4 below |

## Flow (wired advice)

```mermaid
flowchart LR
    J[SmartAutoJobInput<br/>MediaInfo + SourceStamp] --> O[SmartAutoOrchestrator.PlanJob]
    C[ProbeCache.TryGet<br/>path hash · bytes · mtimeUtc · probe version] --> O
    O --> R[SmartResourcePlanner.Plan<br/>cores · memory · pending jobs]
    O --> B[BatchPlanSelection.Resolve<br/>tier plan]
    O --> P[ThreePointProbe.Estimate<br/>duration ≥ 180 s · spread ≤ 1.5]
    O --> H[HardwareEncoderPolicy.Validate<br/>explicit backend only]
    O --> A[SmartAutoJobPlan<br/>plan · threads · probe outcome · reason]
    A --> E[BatchEncoder.RunAsync<br/>parallelism · totalEncoderThreads]
```

Rules the orchestrator enforces (all covered by `Vanta.Smoke`):

- `already-lean` shortcut: known FPS and bits/pixel/frame below
  `SmartResourcePlanner.LeanBitsPerPixelPerFrame` (0.03) → no probe, tier plan kept.
  Unknown FPS never triggers it.
- Duration gate: `ThreePointProbe.WindowStarts(VideoDuration)` is empty below 180 s →
  `SkippedShort`, caller-supplied windows are ignored and nothing is cached.
- Confidence gate: spread ≤ 1.5 → median bits/s clamped to the supported 64 kbit/s–100 Mbit/s
  becomes the plan bitrate (`RateBasis = ProbeMedian`). Spread > 1.5 → planner plan kept
  (`RateBasis = PlannerPlan`), the unreliable estimate is still shown and cached.
- Cache: a reliable or unreliable measured window triple is stored under
  `SHA-256(normalized path) + bytes + mtimeUtc ticks + probe version`. Paths never persist.
- Hardware backend is explicit only: matching codec family (`h264_*`→libx264,
  `hevc_*`→libx265), medium placeholder, automatic encoder threads (`EncoderThreads`
  and `TotalEncoderThreads` are null). No silent CPU fallback.
- Batch: `Parallelism` is the smallest per-job admission (one memory-limited job serializes
  the queue) and `TotalEncoderThreads` is the smallest per-job thread advice times
  `Parallelism`, checked with `ThreadBudget.PerJob`.
- `SmartAutoContext.MemoryModel` injects a calibrated model without touching policy code.

## Step 1 — build and run on the laptop (PowerShell, repo root)

```powershell
git pull --ff-only
dotnet --info
where.exe ffmpeg; where.exe ffprobe    # real FFmpeg; VANTA resolves it through Toolchain
dotnet build src/Vanta.App/Vanta.App.csproj -c Release
dotnet run --project tests/Vanta.Smoke/Vanta.Smoke.csproj -c Release
```

Expected: build 0 errors/warnings in the new Core files, `Smoke checks passed` plus the
three `GOP keyframe scanner` / `Probe cache` / `Smart Auto orchestrator` lines.

## Step 2 — Windows calibration (same protocol as `BENCH_20270101.md`, real ffmpeg.exe)

Run this once on the owner's Windows machine. It repeats the Linux protocol with
libx264 medium CRF 23 and 3 s clips so the numbers are comparable to the Linux fit.

```powershell
$ErrorActionPreference = 'Stop'
$ffmpeg = (Get-Command ffmpeg -ErrorAction Stop).Source
$out = Join-Path $env:TEMP 'vanta-smartauto-cal'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$cores = [Environment]::ProcessorCount
function Invoke-Encode([string]$src, [string]$dst, [int]$threads) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $args = '-hide_banner -loglevel error -y -i "' + $src + '" -c:v libx264 -preset medium -crf 23 -threads ' + $threads + ' -an "' + $dst + '"'
    $p = Start-Process -FilePath $ffmpeg -ArgumentList $args -PassThru -NoNewWindow
    $peak = [int64]0
    while (-not $p.HasExited) {
        try { $p.Refresh(); if ($p.PeakWorkingSet64 -gt $peak) { $peak = $p.PeakWorkingSet64 } } catch {}
        Start-Sleep -Milliseconds 50
    }
    $sw.Stop()
    [pscustomobject]@{ PeakMiB = [math]::Round($peak / 1MB, 1); WallS = [math]::Round($sw.Elapsed.TotalSeconds, 2) }
}
foreach ($size in '1280x720', '1920x1080', '3840x2160') {
    $src = Join-Path $out "src-$size.mkv"
    & $ffmpeg -hide_banner -loglevel error -y -f lavfi -i "testsrc2=size=${size}:rate=30" -t 3 -c:v ffv1 $src
    foreach ($t in 1, [Math]::Max(1, [int]($cores / 2)), $cores) {
        $r = Invoke-Encode $src (Join-Path $out "out-$size-$t.mp4") $t
        '{0,-10} threads={1,-2} peak={2,8} MiB wall={3,6} s' -f $size, $t, $r.PeakMiB, $r.WallS
    }
}
# Concurrency: one job at N/2 threads (twice) vs two jobs at N/2 threads each, 1080p 3 s.
$src1080 = Join-Path $out 'src-1920x1080.mkv'
$r = Invoke-Encode $src1080 (Join-Path $out 'conc-1.mp4') ([Math]::Max(1, [int]($cores / 2)))
'1 job x {0} threads: wall {1} s' -f [Math]::Max(1, [int]($cores / 2)), $r.WallS
$sw = [Diagnostics.Stopwatch]::StartNew()
$jobs = 1..2 | ForEach-Object { Start-Process -FilePath $ffmpeg -ArgumentList ('-hide_banner -loglevel error -y -i "' + $src1080 + '" -c:v libx264 -preset medium -crf 23 -threads ' + [Math]::Max(1, [int]($cores / 2)) + ' -an "' + (Join-Path $out "conc-$_.mp4") + '"') -PassThru -NoNewWindow }
$jobs | ForEach-Object { $_.WaitForExit() }
$sw.Stop()
'2 jobs x {0} threads: wall {1} s' -f [Math]::Max(1, [int]($cores / 2)), [math]::Round($sw.Elapsed.TotalSeconds, 2)
```

What to do with the numbers:

1. Compare each row with `MemoryModel.MeasuredLinuxX264`:
   `81 MiB + pixels × (157 + 20 × (threads − 1))` bytes. If every row is within about 20%
   and a 2-job split stays under `0.75 × available memory`, keep the existing model.
2. Otherwise fit two constants from the threads=1 rows and one from a threads=N row:
   `BytesPerPixel = (peak(4K,1) − peak(720p,1)) / (pixels(4K) − pixels(720p))`,
   `BaseBytes = peak(720p,1) − pixels(720p) × BytesPerPixel`,
   `BytesPerPixelPerExtraThread = (peak(1080p,N) − peak(1080p,1)) / (pixels(1080p) × (N − 1))`.
   Pass the fitted values through `SmartAutoContext.MemoryModel` (no policy edit needed);
   add a named `MemoryModel` record in `SmartResourcePlanner.cs` only once the fit is
   confirmed on VANTA's own pipeline (which also runs decode validation and staging).
3. Concurrency: two jobs at `N/2` should beat one job at `N` for total wall time. If it
   does not, the planner preference is falsified on this machine — record it in
   `BENCH_20270101.md` instead of enabling two-job admission by default.
4. Probe check: encode a 30 s 1080p testsrc2 clip at `-crf 23` and compare with the three
   3 s windows at 10/45/80% (same code as `measure.py`). Keep the 1.5 spread gate unless
   ≥10% of a ≥20-clip corpus with `Reliable = true` misses by more than 10%.

## Step 3 — nothing to enable yet

`SmartAutoOrchestrator` has no caller in the App until Step 4. Existing encoding routes
are unchanged; `BatchWindow` is untouched.

## Step 4 — `MainWindow.xaml` "알잘딱" one-button UX (XAML, Windows only)

1. `src/Vanta.App/UiLanguage.cs` — add two captions next to `Ui129`:

```csharp
("Ui130","Smart Auto","알잘딱 압축"),
("Ui131","Samples three short windows on long videos, picks the plan and thread budget from measured memory and cores, and keeps every validation gate.","충분히 긴 영상은 세 지점을 표본 측정해 용량과 스레드 예산을 정하고 기존 검증 관문은 그대로 유지합니다."),
```

2. `src/Vanta.App/MainWindow.xaml` — inside the bottom action `WrapPanel`, before
   `EncodeButton`:

```xml
<Button x:Name="SmartAutoButton" Content="{DynamicResource Ui130}" ToolTip="{DynamicResource Ui131}" IsEnabled="False" Click="OnSmartAuto" FontWeight="SemiBold" MinHeight="36" Background="#2563A6" Foreground="White" BorderBrush="#2563A6"/>
```

3. `src/Vanta.App/MainWindow.xaml.cs` — enable it wherever `ResetPlanButton` is refreshed
   (`media is not null && tools is not null && sourceStamp is not null && current is null && !encoding`)
   and add the handler. `OnSmartAuto` only selects a plan and thread choice; the user
   still presses Encode, so nothing is encoded or published by the button itself.

```csharp
private async void OnSmartAuto(object sender,RoutedEventArgs e)
{
    if(media is not MediaInfo m||tools is not Toolchain t||sourcePath is not string input||sourceStamp is not SourceStamp stamp||activePlan is null)return;
    try
    {
        var windows=await MeasureProbeWindowsAsync(t,input,m);
        var cachePath=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VANTA","probe-cache.json");
        var cache=ProbeCache.Load(cachePath);
        var context=new SmartAutoContext(Environment.ProcessorCount,AvailablePhysicalMemoryBytes(),t.Codecs,Tier:selectedTier());
        var advice=SmartAutoOrchestrator.PlanJob(context,new SmartAutoJobInput(input,m,stamp,windows),1,cache);
        cache.Save(cachePath);
        SetStatus(advice.Detail,advice.Detail);
        if(advice.Plan is null)return;
        Apply(advice.Plan);
        if(advice.EncoderThreads is int threads&&ThreadsBox is not null)
            ThreadsBox.SelectedItem=ThreadsBox.Items.Cast<ThreadChoice>().FirstOrDefault(c=>c.Count==threads)??ThreadsBox.SelectedItem;
    }
    catch(Exception ex){SetStatus(ex.Message);}
}

// Three 3 s constant-quality windows, the same protocol as measure.py.
private static async Task<IReadOnlyList<double>?> MeasureProbeWindowsAsync(Toolchain t,string input,MediaInfo m)
{
    var starts=ThreePointProbe.WindowStarts(m.VideoDuration);
    if(starts.Count!=3)return null;
    var rates=new List<double>();
    var scratch=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"VANTA-probe-"+Guid.NewGuid().ToString("N")+".mp4");
    var inv=System.Globalization.CultureInfo.InvariantCulture;
    try
    {
        foreach(double start in starts)
        {
            var psi=new System.Diagnostics.ProcessStartInfo(t.Ffmpeg){UseShellExecute=false,RedirectStandardError=true,CreateNoWindow=true};
            foreach(string a in new[]{"-hide_banner","-nostdin","-n","-loglevel","error","-ss",start.ToString("0.000",inv),"-t",ThreePointProbe.SampleSeconds.ToString("0.000",inv),"-i",input,"-map","0:V:0","-an","-c:v","libx264","-preset","medium","-crf","23","-pix_fmt","yuv420p",scratch})
                psi.ArgumentList.Add(a);
            using var process=System.Diagnostics.Process.Start(psi)!;
            string error=await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            if(process.ExitCode!=0||!File.Exists(scratch))throw new InvalidOperationException("Probe window rejected: "+error);
            rates.Add(new FileInfo(scratch).Length*8.0/ThreePointProbe.SampleSeconds);
            File.Delete(scratch);
        }
        return rates;
    }
    finally{if(File.Exists(scratch))File.Delete(scratch);}
}

// Available physical memory for the admission headroom (examples: GlobalMemoryStatusEx or the performance counter).
private static long AvailablePhysicalMemoryBytes()=>/* see snippet below */0;
```

`Tier:selectedTier()` maps the current profile box to `Quality` / `Balanced` / `Compact`;
the existing helpers (`Apply`, `SetStatus`, `ThreadsBox`, `ThreadChoice`, `Toolchain`)
already exist in the file. For `AvailablePhysicalMemoryBytes`, a minimal P/Invoke:

```csharp
[System.Runtime.InteropServices.DllImport("kernel32.dll",SetLastError=true)]
[return:System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
private struct MemoryStatusEx{public uint Length;public uint MemoryLoad;public ulong TotalPhys;public ulong AvailPhys;public ulong TotalPageFile;public ulong AvailPageFile;public ulong TotalVirtual;public ulong AvailVirtual;public ulong AvailExtendedVirtual;}
private static long AvailablePhysicalMemoryBytes()
{
    var s=new MemoryStatusEx{Length=(uint)System.Runtime.InteropServices.Marshal.SizeOf<MemoryStatusEx>()};
    return GlobalMemoryStatusEx(ref s)?(long)s.AvailPhys:0;
}
```

4. Verify: `dotnet build src/Vanta.App/Vanta.App.csproj -c Release` (0 errors),
   `dotnet run --project tests/Vanta.DesktopSmoke/Vanta.DesktopSmoke.csproj -c Release`,
   then in the app: open a ≥180 s clip → 알잘딱 → plan and thread choice update and the
   status shows the reason → open the same file again → second press is instant
   (`Cached`, no probe wait) → Encode → ordinary validation still publishes.

## Done checklist

- [ ] Step 1 build + Smoke pass on Windows (0 warnings in the new Core files)
- [ ] Step 2 numbers recorded in `BENCH_20270101.md` as **Measured (Windows)** with scope/limits
- [ ] Memory model either confirmed within 20% or replaced by a fitted `MemoryModel`
- [ ] Step 4 button builds, DesktopSmoke passes, owner sees plan + reason and a cached second press
- [ ] `docs/research/smart-auto/IDEAS_20270101.md` status lines updated after acceptance
