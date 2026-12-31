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
        var names = new OutputNames.Allocator(snapshot.Select(row => row.Input)
            .Concat(snapshot.Where(row => row.Phase == JobPhase.Complete).Select(row => row.Output)),
            destinationDirectory);

        foreach (var row in snapshot)
        {
            if (row.Media is not MediaInfo media || row.JobCancellation is not null ||
                row.Phase is not (JobPhase.Ready or JobPhase.Skipped or JobPhase.Analyzing))
                continue;

            row.Plan = null;
            row.Output = "";
            row.DeviceRequest = null;
            if (!RequireCurrentSource(row))
                continue;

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
                    string output;
                    try { output = names.Suggest(row.Input); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // A destination folder that is removed, renamed or briefly
                        // unreachable is recoverable: park the row so the next
                        // planning pass retries it once the folder is back.
                        row.State = "Skipped";
                        row.Detail = ex.Message;
                        row.Refresh();
                        continue;
                    }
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

    // Shared by replan and the edit-dialog admission. Stale metadata must
    // not remain eligible even when no plan dialog is opened.
    internal static bool RequireCurrentSource(BatchWorkspaceRow row)
    {
        try
        {
            if (row.Stamp is not SourceStamp stamp)
                throw new IOException("Source analysis snapshot unavailable. Reanalyze source.");
            stamp.RequireUnchanged(row.Input);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            row.ResetForAnalysis();
            row.State = "Failed";
            row.Detail = ex.Message;
            row.Refresh();
            return false;
        }
    }
}
