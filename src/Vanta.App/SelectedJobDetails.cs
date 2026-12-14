using Vanta.Core;

namespace Vanta.App;

// A presentation snapshot, not a source probe or validation authority.
// No WPF controls, file access, process launch, or queue mutation.
internal sealed record SelectedJobDetails(string Size, string Description)
{
    internal static SelectedJobDetails Create(bool korean, JobPhase phase, MediaInfo? media,
        Plan? plan, EncodeReport? report, string? requestedDevice, string? status)
    {
        string T(string en, string ko) => UiLanguage.Text(korean, en, ko);
        var lines = new List<string>();
        string size = "";
        if (media is not null)
        {
            string fps = double.IsFinite(media.Fps) && media.Fps > 0
                ? T($"{media.Fps:0.###} fps (reported)", $"{media.Fps:0.###} fps (보고값)")
                : T("frame rate unknown", "프레임률 미정");
            lines.Add(T(
                $"Source: {media.Width} × {media.Height} · {media.Codec} · {UiLanguage.Duration(TimeSpan.FromSeconds(media.Seconds))} · {fps} · audio tracks {media.AudioTracks}",
                $"원본: {media.Width} × {media.Height} · {media.Codec} · {UiLanguage.Duration(TimeSpan.FromSeconds(media.Seconds))} · {fps} · 오디오 {media.AudioTracks}개"));
            size = T($"Source {media.Bytes / 1e6:F2} MB", $"원본 {media.Bytes / 1e6:F2} MB");
        }

        bool completed = phase == JobPhase.Complete && report is not null;
        bool hasPlan = phase is not (JobPhase.Failed or JobPhase.Canceled or JobPhase.Skipped or
            JobPhase.Canceling or JobPhase.Unknown or JobPhase.Analyzing or JobPhase.Complete);
        if (completed && report is EncodeReport result)
        {
            size = T($"Source {result.InputBytes / 1e6:F2} MB → actual {result.OutputBytes / 1e6:F2} MB",
                $"원본 {result.InputBytes / 1e6:F2} MB → 실제 {result.OutputBytes / 1e6:F2} MB") +
                UiLanguage.SizeExpansion(korean, result.InputBytes, result.OutputBytes, estimated: false);
            if (result.AppliedPlan is Plan applied)
                lines.Add(DescribePlan(korean, applied, result.HardwareEncoder is null,
                    T("Applied settings", "적용 설정")));
            lines.Add(T("Actual route: ", "실제 실행 경로: ") +
                (result.HardwareEncoder is null ? "CPU" : UiLanguage.HardwarePath(korean, result)));
            lines.Add(T(
                $"Verified and saved · {result.Total.TotalSeconds:F1}s total · {result.Encoding.TotalSeconds:F1}s encoding · {result.Validation.TotalSeconds:F1}s verification",
                $"검증 및 저장 완료 · 전체 {result.Total.TotalSeconds:F1}초 · 압축 {result.Encoding.TotalSeconds:F1}초 · 검증 {result.Validation.TotalSeconds:F1}초"));
            if (result.SingleDecodeValidation)
                lines.Add(T("Combined verification route", "통합 검증 경로"));
            if (result.InterleavedAudioFallbackUsed)
                lines.Add(T("Audio verification completed using per-track retry", "트랙별 재검사로 오디오 검증 완료"));
        }
        else if (hasPlan && plan is not null && media is not null)
        {
            double budget = plan.EstimateBytes(media);
            size += T($" → budget {budget / 1e6:F2} MB (not guaranteed)",
                $" → 용량 예산 {budget / 1e6:F2} MB (보장 없음)") +
                UiLanguage.SizeExpansion(korean, media.Bytes, budget, estimated: true);
            lines.Add(DescribePlan(korean, plan, requestedDevice is null, T("Planned settings", "예정 설정")));
            if (requestedDevice is not null)
                lines.Add(T("Requested device: ", "요청 장치: ") + requestedDevice);
        }
        if (!completed && !string.IsNullOrWhiteSpace(status))
            lines.Add(T("Status: ", "상태: ") + status);
        return new(size, string.Join("\n", lines));
    }

    private static string DescribePlan(bool korean, Plan plan, bool software, string label)
    {
        string codec = plan.Codec == "libx265" ? "HEVC" : "H.264";
        string preset = software ? " · " + UiLanguage.Preset(korean, plan.Preset) : "";
        return $"{label}: {codec} · {plan.Height}p · {plan.VideoBitsPerSecond / 1000d:F0} kbps{preset}" +
            UiLanguage.Text(korean, " · audio copy", " · 오디오 복사");
    }
}
