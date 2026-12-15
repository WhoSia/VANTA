using System.ComponentModel;
using Vanta.Core;

namespace Vanta.App;

internal sealed class BatchWorkspaceRow(string input,bool korean):INotifyPropertyChanged
{
    public string Input {get;}=input;
    public string Output {get;set;}="";
    public string InputName=>System.IO.Path.GetFileName(Input);
    public string OutputName=>System.IO.Path.GetFileName(Output);
    public string Paths=>UiLanguage.Text(Korean,$"Source: {Input}\nOutput: {Output}",$"원본: {Input}\n출력: {Output}");
    public bool Korean {get;set;}=korean;
    public string Budget=>Plan is Plan p&&Media is MediaInfo m?$"{UiLanguage.Tier(Korean,p.Name)} · {(p.Codec=="libx265"?"HEVC":"H.264")} · {p.Height}p · {(Report is EncodeReport measured&&measured.HardwareEncoder is not null?UiLanguage.DeviceName(measured.HardwareEncoder):DeviceRequest??UiLanguage.Preset(Korean,p.Preset))} · {p.VideoBitsPerSecond/1000d:F0} kbps · {p.EstimateBytes(m)/1e6:F2} MB":"";
    public string? DeviceRequest {get;set;}
    public EncodingEta? Eta {get;set;}
    public TimeSpan? Remaining {get;set;}
    public double? Rate {get;set;}
    public VerificationPhase? Verification {get;set;}
    public long? VideoFramesCompared {get;set;}
    public TimeSpan? VerificationStartedAt {get;set;}
    public TimeSpan VerificationElapsed {get;set;}
    public string? PerformanceEvidence {get;set;}
    public TimeSpan? AdmittedAt {get;set;}
    public CancellationTokenSource? JobCancellation {get;private set;}
    public string DisplayDetail=>Phase == JobPhase.Encoding?(Remaining is TimeSpan remain?UiLanguage.Text(Korean,"Encoding ETA ≈ ","압축 예상 잔여 ≈ ")+UiLanguage.Duration(remain):UiLanguage.Text(Korean,"Estimating encoding time","압축 예상 시간 계산 중"))+(Rate is double speed?" · "+UiLanguage.Rate(Korean,speed):""):Phase == JobPhase.Validating?UiLanguage.Verification(Korean,Verification)+UiLanguage.ComparedFrames(Korean,VideoFramesCompared)+UiLanguage.Text(Korean," · checking "," · 검증 경과 ")+UiLanguage.Duration(VerificationElapsed)+UiLanguage.Text(Korean," · ETA unknown"," · 잔여 미정"):State=="Ready"?UiLanguage.Text(Korean,ManualPlan is null?"Shared profile; size not guaranteed.":"Individual override; size not guaranteed.",ManualPlan is null?"공통 플랜 · 용량 보장 없음":"개별 설정 · 용량 보장 없음"):State=="Complete"&&Report is EncodeReport r?UiLanguage.Text(Korean,Detail,$"{r.OutputBytes/1e6:F2} MB · 실제 절감률 {1-r.OutputBytes/(double)r.InputBytes:P1} · {r.Total.TotalSeconds:F1}초 (인코딩 {r.Encoding.TotalSeconds:F1}초, 검증 {r.Validation.TotalSeconds:F1}초)")+(r.HardwareEncoder is null?"":" · "+UiLanguage.HardwarePath(Korean,r))+(r.SingleDecodeValidation?UiLanguage.Text(Korean," · combined verification preview"," · 통합 검증 미리보기"):""):Detail;
    public string RowTooltip=>Paths+"\n"+Budget+"\n"+DisplayState+" · "+DisplayDetail;
    public string State {get;set;}="Analyzing";
    public JobPhase Phase => JobPhaseRules.FromStage(State);
    public string DisplayState=>UiLanguage.Stage(Korean,State);
    public string Detail {get;set;}="";
    public MediaInfo? Media {get;set;}
    public SourceStamp? Stamp {get;set;}
    public Plan? Plan {get;set;}
    public Plan? ManualPlan {get;set;}
    public EncodeReport? Report {get;set;}
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Refresh()=>PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(string.Empty));
    // These methods are called on the workspace dispatcher. The model owns
    // row-scoped cancellation lifetime; the window owns the batch token.
    internal void ResetForAnalysis()
    {
        if (JobCancellation is not null || Phase == JobPhase.Complete)
            throw new InvalidOperationException("Cannot replace an admitted or completed source.");
        Media = null;
        Stamp = null;
        ManualPlan = null;
        Plan = null;
        Output = "";
        DeviceRequest = null;
        Report = null;
        PerformanceEvidence = null;
        ClearTransientProgress();
        State = "Analyzing";
        Detail = "";
        Refresh();
    }

    internal bool CanBeginRun => Phase == JobPhase.Ready && Plan is not null && Media is not null &&
        Stamp is not null && !string.IsNullOrWhiteSpace(Output) && JobCancellation is null;

    internal BatchJob BeginRun(string? requestedDevice)
    {
        if (!CanBeginRun || Plan is not Plan plan || Media is not MediaInfo media || Stamp is not SourceStamp stamp)
            throw new InvalidOperationException("Only a fully prepared row can enter a new run.");
        JobCancellation = new CancellationTokenSource();
        ClearTransientProgress();
        DeviceRequest = requestedDevice;
        State = "Queued";
        Detail = "";
        Report = null;
        PerformanceEvidence = null;
        Eta = new EncodingEta(media.Seconds);
        Refresh();
        return new BatchJob(Input, Output, plan, stamp, JobCancellation.Token);
    }

    // Applies the Core event protocol on the owning dispatcher, without knowing
    // about controls, timing history, or performance export.
    internal bool ApplyRunUpdate(BatchUpdate update, TimeSpan elapsed, bool batchCanceled,
        bool authoritativeTerminal = false)
    {
        if (JobCancellation is null ||
            !BatchRunUpdatePolicy.Accept(Phase, update,
                batchCanceled || JobCancellation.IsCancellationRequested, authoritativeTerminal))
            return false;

        var phase = update.Phase;
        if (phase == JobPhase.Preparing)
            AdmittedAt ??= elapsed;
        if (phase == JobPhase.Validating)
        {
            VerificationStartedAt ??= elapsed;
            VerificationElapsed = elapsed - VerificationStartedAt.Value;
        }

        var progress = new EncodeProgress(update.Stage, update.Fraction);
        var state = phase == JobPhase.Encoding && progress.DisplayPercentText is string percent
            ? $"Encoding {percent}" : update.Stage;
        Eta?.Observe(progress, elapsed);
        var remaining = Eta?.Remaining(elapsed);
        var rate = batchCanceled || JobCancellation.IsCancellationRequested
            ? null : Eta?.RealtimeRate(elapsed);
        if (JobPhaseRules.IsSettled(phase))
        {
            Eta = null;
            remaining = null;
            rate = null;
        }
        if (phase != JobPhase.Complete || Report != update.Report)
            PerformanceEvidence = null;
        if (State == state && Detail == (update.Detail ?? "") && Report == update.Report &&
            Remaining == remaining && Rate == rate && Verification == update.Verification &&
            VideoFramesCompared == update.VideoFramesCompared)
            return true;

        State = state;
        Detail = update.Detail ?? "";
        Report = update.Report;
        Remaining = remaining;
        Rate = rate;
        Verification = update.Verification;
        VideoFramesCompared = update.VideoFramesCompared;
        Refresh();
        return true;
    }

    internal void EndRun(bool batchCanceled)
    {
        if (JobCancellation is null)
            return;
        if (JobPhaseRules.IsUnfinishedRun(Phase))
            State = batchCanceled || JobCancellation?.IsCancellationRequested == true ? "Canceled" : "Failed";
        JobCancellation?.Dispose();
        JobCancellation = null;
        ClearTransientProgress();
        Refresh();
    }

    private void ClearTransientProgress()
    {
        Eta = null;
        Remaining = null;
        Rate = null;
        Verification = null;
        VideoFramesCompared = null;
        VerificationStartedAt = null;
        VerificationElapsed = TimeSpan.Zero;
        AdmittedAt = null;
    }
}
