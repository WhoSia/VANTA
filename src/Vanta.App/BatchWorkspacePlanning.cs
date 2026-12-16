using System.IO;
using Vanta.Core;

namespace Vanta.App;

// Dispatcher-owned planning use case. No WPF controls, encoder starts, or
// final publication. Settings are captured once by the calling workspace.
internal static class BatchWorkspacePlanning
{
    internal static void Replan(IEnumerable<BatchWorkspaceRow> rows,
        IReadOnlyCollection<string> codecs, string tier, string? preferredCodec,
        string sharedPreset, string? destinationDirectory)
    {
        var snapshot = rows.ToArray();
        var reserved = snapshot.Select(row => row.Input).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var row in snapshot.Where(row => row.Phase == JobPhase.Complete))
            reserved.Add(row.Output);

        foreach (var row in snapshot)
        {
            if (row.Media is not MediaInfo media || row.JobCancellation is not null ||
                row.Phase is not (JobPhase.Ready or JobPhase.Skipped or JobPhase.Analyzing))
                continue;

            row.Plan = null;
            row.Output = "";
            row.DeviceRequest = null;
            try
            {
                if (row.Stamp is not SourceStamp stamp)
                    throw new IOException("Source analysis snapshot unavailable. Reanalyze source.");
                stamp.RequireUnchanged(row.Input);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A stale or inaccessible source must be explicitly reanalyzed.
                // Retrying its old settings or displaying old metadata is misleading.
                row.ResetForAnalysis();
                row.State = "Failed";
                row.Detail = ex.Message;
                row.Refresh();
                continue;
            }

            try
            {
                var plan = BatchPlanSelection.Resolve(media, codecs, tier,
                    preferredCodec, row.ManualPlan, sharedPreset);
                if (plan is null)
                {
                    row.State = "Skipped";
                    row.Detail = UiLanguage.Text(row.Korean,
                        "Selected codec or budget tier unavailable; choose another or use single-file settings.",
                        "선택한 코덱 또는 플랜을 사용할 수 없습니다. 다른 플랜을 선택하거나 개별 설정을 수정하세요.");
                }
                else
                {
                    // Resolve both before applying either. A naming failure must
                    // not leave a partially prepared plan on a failed row.
                    string output = OutputNames.Suggest(row.Input, reserved, destinationDirectory);
                    row.Plan = plan;
                    row.Output = output;
                    row.State = "Ready";
                    row.Detail = UiLanguage.Text(row.Korean,
                        row.ManualPlan is null ? "Shared profile; size not guaranteed." : "Individual override; size not guaranteed.",
                        row.ManualPlan is null ? "공통 플랜 · 용량 보장 없음" : "개별 설정 · 용량 보장 없음");
                }
            }
            catch (Exception ex)
            {
                row.State = "Failed";
                row.Detail = ex.Message;
            }
            row.Refresh();
        }
    }
}
