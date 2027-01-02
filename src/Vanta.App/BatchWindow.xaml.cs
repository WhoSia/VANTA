using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using Microsoft.Win32;
using Vanta.Core;
namespace Vanta.App;
public partial class BatchWindow:Window
{
    private readonly ObservableCollection<BatchWorkspaceRow> rows=new();
    private readonly string[] initial;
    private CancellationTokenSource? current;
    private bool closeAfterCleanup;
    private Toolchain? tools;
    private bool initialized;
    private sealed record RunSummary(
        int Count, int Complete, int Failed, int Canceled, TimeSpan Elapsed,
        double InputBytes, double OutputBytes, TimeSpan JobTime);
    private RunSummary? lastRun;
    private readonly System.Diagnostics.Stopwatch batchClock=new();
    private readonly System.Windows.Threading.DispatcherTimer batchTimer=new(){Interval=TimeSpan.FromSeconds(1)};
    private BatchWorkspaceRow[]? activeRun;
    private readonly TimingHistory batchHistory;
    private int activeParallel;
    private bool activeHardware;
    private bool activeAcceleratedVerification;
    // Intake may append beside an active run. It owns only this flag and its own token,
    // so cancel, close and run state keep their meaning.
    private bool intakeActive;
    private CancellationTokenSource? intakeCts;
    private bool RunActive => activeRun is not null;
    private bool ExclusiveBusy => intakeActive || (current is not null && activeRun is null);
    private bool InActiveRun(BatchWorkspaceRow row) => activeRun?.Contains(row) == true;
    private bool RowFree(BatchWorkspaceRow row) =>
        BatchQueueRules.CanMutateRow(row.State, InActiveRun(row), ExclusiveBusy);
    // Saved defaults are kept whole; fields without a control here survive a save unchanged.
    private BatchPreferences savedPrefs = new();
    // Fast needs the ordinary route to opt in: the launch flag or the batch checkbox.
    private VerificationTier EffectiveTier() =>
        VerificationTierOptIn.Tier == VerificationTier.Fast || FastVerifyBox.IsChecked == true
            ? VerificationTier.Fast : VerificationTier.Full;
    private int? activeThreads;
    private string activeToolKey="";
    private string? destinationDirectory;
    private readonly bool automaticGpuCheck;
    private readonly bool primaryWorkspace;
    private readonly bool persistLanguage;
    internal bool IsPrimaryWorkspace=>primaryWorkspace;
    private readonly Func<Toolchain,IReadOnlyCollection<string>,CancellationToken,Task<IReadOnlyList<EncoderDiagnostic>>> gpuCheck;
    private WorkspaceStartSelection? displayedSelection;
    private string? gpuEvidenceKey;
    private EncoderDiagnostic[] gpuEvidence=[];
    private CancellationTokenSource? gpuCancellation;
    private Task? gpuTask;
    internal bool AutoGpuPending=>gpuCancellation is not null;
    internal Task AutoGpuCompletion=>gpuTask??Task.CompletedTask;
    private static string PreferencesPath=>System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VANTA","batch-defaults.json");
    private bool korean;
    internal bool IsKorean=>korean;
    private string T(string en,string ko)=>UiLanguage.Text(korean,en,ko);
    private sealed record ProfileChoice(string Key,string Label){public override string ToString()=>Label;}
    public BatchWindow(string[]? paths=null,bool korean=false,TimingHistory? sessionHistory=null,bool automaticGpuCheck=false,string? gpuEvidenceKey=null,IReadOnlyList<EncoderDiagnostic>? gpuEvidence=null,Func<Toolchain,IReadOnlyCollection<string>,CancellationToken,Task<IReadOnlyList<EncoderDiagnostic>>>? diagnostic=null,bool primaryWorkspace=false,bool persistLanguage=false)
    {
        initial=paths??[];this.korean=korean;batchHistory=sessionHistory??new TimingHistory();this.primaryWorkspace=primaryWorkspace;this.persistLanguage=persistLanguage;
        this.automaticGpuCheck=automaticGpuCheck;this.gpuEvidenceKey=gpuEvidenceKey;this.gpuEvidence=gpuEvidence?.ToArray()??[];
        gpuCheck=diagnostic??((t,c,ct)=>EncoderDiagnostics.CheckAsync(t,c,ct,quick:true));
        InitializeComponent();ApplyLanguageResources();
        if(primaryWorkspace)WindowStartupLocation=WindowStartupLocation.CenterScreen;
        batchTimer.Tick += (_, _) =>
        {
            RefreshBatchProgress();
            if (Queue.SelectedItem is BatchWorkspaceRow row && JobPhaseRules.IsRunning(row.Phase))
                RefreshSelectedDetails(row);
        };
        Queue.ItemsSource=rows;
        ProfileBox.ItemsSource=new[]{"Quality","Balanced","Compact"}.Select(p=>new ProfileChoice(p,UiLanguage.Tier(korean,p))).ToArray();
        ProfileBox.SelectedIndex=1;
        UiLanguage.SetPresets(SharedPresetBox,korean);SharedPresetBox.SelectedValue="medium";
        RecommendationBox.ItemsSource=RecommendationChoices.Create(korean:korean);RecommendationBox.SelectedIndex=0;
        ParallelBox.ItemsSource=new[]{1,2};ParallelBox.SelectedIndex=1;
        BatchHardwareBox.ItemsSource=EncoderDiagnostics.HardwareCandidates;
        ThreadsBox.ItemsSource=ThreadChoices.Create(korean);ThreadsBox.SelectedIndex=0;
        string? settingsError=null;
        try
        {
            var saved=BatchPreferences.Load(PreferencesPath);
            savedPrefs=saved;FastVerifyBox.IsChecked=saved.FastVerification;SmartResourcesBox.IsChecked=saved.SmartResources;
            ProfileBox.SelectedItem=ProfileBox.Items.Cast<ProfileChoice>().First(p=>p.Key==saved.Tier);
            // Bind to existing item instances rather than relying on record equality in WPF.
            RecommendationBox.SelectedItem=RecommendationBox.Items.Cast<RecommendationChoice>().First(c=>c.Codec==saved.Codec);
            SharedPresetBox.SelectedValue=saved.Preset;
            ParallelBox.SelectedItem=saved.ParallelJobs;
            var choice=ThreadsBox.Items.Cast<ThreadChoice>().FirstOrDefault(c=>c.Count==saved.EncoderThreads);
            ThreadsBox.SelectedItem=choice??ThreadsBox.Items.Cast<ThreadChoice>().First(c=>c.Count is null);
            if(choice is null)settingsError=T("Saved encoder thread budget is unavailable on this PC; using Auto.","저장된 스레드 예산을 사용할 수 없어 자동으로 설정했습니다.");
            OverlapBox.IsChecked=saved.VerifyOverlap;
            HardwareDefaultBox.IsChecked=saved.HardwareAcceleration;
            BatchHardwareOptions.IsExpanded=saved.HardwareAcceleration;
            if(saved.OutputFolderPolicy=="FixedFolder")
            {
                if(System.IO.Directory.Exists(saved.FixedOutputFolder))destinationDirectory=saved.FixedOutputFolder;
                else settingsError=T("The saved fixed folder is missing, so outputs go beside each source.","저장된 고정 폴더가 없어 결과는 각 원본 옆에 저장합니다.");
            }
        }
        catch(Exception ex){settingsError="Saved defaults could not be loaded: "+ex.Message;}
        LanguageBox.SelectedIndex=korean?1:0;initialized=true;UpdateSummary();RefreshFixedFolderText();
        if(settingsError is not null)Summary.Text=settingsError;
        Loaded+=async (_,_)=>{if(initial.Length>0)await AddAsync(initial);};
    }
    private void ApplyLanguageResources()
    {
        UiLanguage.Apply(this,korean);
        // DataGridColumn is not in the window's visual tree; assign translated headers explicitly.
        for(int i=0;i<Queue.Columns.Count;i++)Queue.Columns[i].Header=Resources[$"Ui{46+i:000}"];
        SettingsExpander.Header=T("Settings","설정");HardwareDefaultBox.Content=T("Open hardware options on start (GPU is never chosen automatically)","시작할 때 하드웨어 옵션 펼치기(GPU는 자동으로 고르지 않음)");FixedFolderButton.Content=T("Choose fixed folder…","고정 폴더 선택…");FixedFolderClearButton.Content=T("Use beside each source","원본 옆에 저장");RefreshFixedFolderText();
        FastVerifyBox.Content=T("Fast verification (experimental)","빠른 검증(실험)");SmartResourcesBox.Content=T("Smart resources","스마트 자원");OverlapBox.Content=T("Overlap validation (experimental, CPU)","검증 겹치기(실험, CPU)");
        FastVerifyBox.ToolTip=T("Ordinary CPU route only; research routes always use Full.","일반 CPU 경로에서만 사용합니다. 연구 경로는 항상 전체 검증을 사용합니다.");OverlapBox.ToolTip=T("Encodes the next video while the previous one validates. One encode and one validation at a time.","다음 영상을 인코딩하는 동안 이전 영상을 검증합니다. 인코딩과 검증은 각각 한 번에 하나만 실행됩니다.");
        if(primaryWorkspace){Title=T("VANTA · Video compression","VANTA · 영상 압축");WorkspaceHeading.Text=T("Video compression","영상 압축");}
    }
    private void OnLanguage(object sender,System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if(!initialized)return;
        korean=LanguageBox.SelectedIndex==1;
        var profile=((ProfileChoice)ProfileBox.SelectedItem).Key;
        var codec=(RecommendationBox.SelectedItem as RecommendationChoice)?.Codec;
        var threads=(ThreadsBox.SelectedItem as ThreadChoice)?.Count;
        initialized=false;
        try
        {
            ApplyLanguageResources();
            ProfileBox.ItemsSource=new[]{"Quality","Balanced","Compact"}.Select(p=>new ProfileChoice(p,UiLanguage.Tier(korean,p))).ToArray();
            ProfileBox.SelectedItem=ProfileBox.Items.Cast<ProfileChoice>().First(p=>p.Key==profile);
            RecommendationBox.ItemsSource=RecommendationChoices.Create(korean:korean);
            RecommendationBox.SelectedItem=RecommendationBox.Items.Cast<RecommendationChoice>().First(c=>c.Codec==codec);
            UiLanguage.SetPresets(SharedPresetBox,korean);
            ThreadsBox.ItemsSource=ThreadChoices.Create(korean);
            ThreadsBox.SelectedItem=ThreadsBox.Items.Cast<ThreadChoice>().First(c=>c.Count==threads);
            DestinationText.Text=destinationDirectory is null?T("Output: beside each source","저장 위치: 각 원본 옆"):T("Output: ","저장 위치: ")+destinationDirectory;
            foreach(var row in rows){row.Korean=korean;row.Refresh();}
        }
        finally{initialized=true;}
        UpdateSummary();RefreshBatchProgress();
        if(persistLanguage){try{UiLanguage.Save(korean);}catch(Exception ex){Summary.Text=T("Could not save language: ","언어 설정을 저장하지 못했습니다: ")+ex.Message;}}
    }
    private async void OnAdd(object sender,RoutedEventArgs e)
    {
        if(!BatchQueueRules.CanAddWhileRunning(intakeActive,ExclusiveBusy)){Summary.Text=T("Wait for the current analysis or intake to finish before adding videos.","현재 분석 또는 추가 작업이 끝난 후에 영상을 추가하세요.");return;}
        var d=new OpenFileDialog{Multiselect=true,Filter="Video files|*.mp4;*.mkv;*.mov;*.webm;*.avi|All files|*.*"};
        if(d.ShowDialog()==true)await AddAsync(d.FileNames);
    }
    private bool dropHover;
    private void RefreshFixedFolderText()
    {
        FixedFolderText.Text=destinationDirectory is null
            ? T("No fixed folder: outputs are saved beside each source.","고정 폴더 없음: 결과는 각 원본 옆에 저장됩니다.")
            : T("Fixed folder: ","고정 폴더: ")+destinationDirectory+T(". Save defaults stores this folder.",". '기본값 저장'을 누르면 이 폴더가 저장됩니다.");
        FixedFolderClearButton.IsEnabled=destinationDirectory is not null&&BatchQueueRules.CanEditGlobalSettings(RunActive,ExclusiveBusy);
    }
    // Three visual states: accepting, hovered by a drag, and closed while a run holds the queue.
    private void UpdateDropZone()
    {
        bool accepting=BatchQueueRules.CanAddWhileRunning(intakeActive,ExclusiveBusy);
        if(!accepting)
        {
            EmptyDropZone.Background=(System.Windows.Media.Brush)FindResource("SurfaceMuted");
            EmptyDropZone.BorderBrush=(System.Windows.Media.Brush)FindResource("ProgressTrack");
            EmptyDropZone.BorderThickness=new Thickness(1.5);
            EmptyDropText.Foreground=(System.Windows.Media.Brush)FindResource("TextMuted");
            EmptyDropText.Text=T("Videos can be added again when the current run finishes.","현재 작업이 끝나면 다시 영상을 추가할 수 있습니다.");
            return;
        }
        EmptyDropText.Foreground=(System.Windows.Media.Brush)FindResource("TextInfo");
        EmptyDropZone.Background=(System.Windows.Media.Brush)FindResource(dropHover?"Tint":"TintSoft");
        EmptyDropZone.BorderBrush=(System.Windows.Media.Brush)FindResource(dropHover?"Focus":"BorderStrong");
        EmptyDropZone.BorderThickness=new Thickness(dropHover?2:1.5);
    }
    private void OnDropHover(object sender,DragEventArgs e){if(e.Data.GetDataPresent(DataFormats.FileDrop)){dropHover=true;UpdateDropZone();}}
    private void OnDropLeave(object sender,DragEventArgs e){dropHover=false;UpdateDropZone();}
    private async void OnDrop(object sender,DragEventArgs e)
    {
        dropHover=false;UpdateDropZone();
        if(e.Data.GetData(DataFormats.FileDrop) is not string[] paths)return;
        if(!BatchQueueRules.CanAddWhileRunning(intakeActive,ExclusiveBusy)){Summary.Text=T("Wait for the current analysis or intake to finish before adding videos.","현재 분석 또는 추가 작업이 끝난 후에 영상을 추가하세요.");return;}
        await AddAsync(paths);
    }
    private void OnClosing(object? sender,CancelEventArgs e)
    {
        if(current is not null||intakeActive||AutoGpuPending)
        {
            e.Cancel=true;closeAfterCleanup=true;
            RequestCancellation();
            intakeCts?.Cancel();
            gpuCancellation?.Cancel();
            Summary.Text=T("Canceling. The window closes after cleanup completes.","취소 중입니다. 정리가 끝나면 창이 자동으로 닫힙니다.");
        }
    }
    // A close request during a job cancels it and closes once cleanup has finished.
    private void CloseAfterCleanup()
    {
        if(!closeAfterCleanup||current is not null||intakeActive||AutoGpuPending)return;
        closeAfterCleanup=false;
        Close();
    }
    private void OnClear(object sender,RoutedEventArgs e){if(!ExclusiveBusy&&!RunActive){rows.Clear();UpdateSummary();}}
    private void OnClearCompleted(object sender, RoutedEventArgs e)
    {
        if (ExclusiveBusy)
            return;
        var completed = rows.Where(row => BatchQueueRules.CanClearCompleted(row.State, InActiveRun(row), ExclusiveBusy)).ToArray();
        foreach (var row in completed)
            rows.Remove(row);
        if (Queue.SelectedItem is null)
            Queue.SelectedItem = rows.FirstOrDefault(row => row.State == "Ready") ?? rows.FirstOrDefault();
        UpdateSummary();
    }

    private void OnRemove(object sender,RoutedEventArgs e){if(Queue.SelectedItem is BatchWorkspaceRow r&&RowFree(r)){rows.Remove(r);UpdateSummary();}}
    private void OnFolder(object sender,RoutedEventArgs e)
    {
        if(current is not null)return;
        var dialog=new OpenFolderDialog{Title="Choose output folder",Multiselect=false};
        if(dialog.ShowDialog(this)!=true)return;
        destinationDirectory=dialog.FolderName;DestinationText.Text=T("Output: ","저장 위치: ")+destinationDirectory;RefreshFixedFolderText();Replan();
    }
    private void OnSourceFolder(object sender,RoutedEventArgs e)
    {
        if(current is not null)return;
        destinationDirectory=null;DestinationText.Text=T("Output: beside each source","저장 위치: 각 원본 옆");RefreshFixedFolderText();Replan();
    }
    private void OnEditPlan(object sender,RoutedEventArgs e)
    {
        if(tools is null||Queue.SelectedItem is not BatchWorkspaceRow r||!RowFree(r)||r.Media is null||!BatchRecovery.CanEdit(r.State,true))
        {Summary.Text=T("Select an analyzed, unfinished video. Editing prepares it for the next run.","분석이 끝난 미완료 영상을 선택하세요. 수정한 설정은 다음 작업에 적용됩니다.");return;}
        try
        {
            if (!BatchWorkspacePlanning.RequireCurrentSource(r))
            {
                UpdateSummary();
                return;
            }
            var dialog=new BatchPlanDialog(r.Media,tools.Codecs,r.ManualPlan??r.Plan,korean){Owner=this};
            if(dialog.ShowDialog()!=true||dialog.Result is null)return;
            r.ManualPlan=dialog.Result;r.State="Analyzing";Replan();
        }
        catch(Exception ex){Summary.Text=ex.Message;}
    }
    private void OnResetPlan(object sender,RoutedEventArgs e)
    {
        if(Queue.SelectedItem is not BatchWorkspaceRow r||!RowFree(r)||!BatchRecovery.CanEdit(r.State,r.Media is not null))
        {Summary.Text=T("Select an analyzed, unfinished video. Reset prepares it for the next run.","분석이 끝난 미완료 영상을 선택하세요. 초기화한 설정은 다음 작업에 적용됩니다.");return;}
        r.ManualPlan=null;r.State="Analyzing";Replan();
    }
    private void OnRetry(object sender,RoutedEventArgs e)
    {
        if(current is not null||Queue.SelectedItem is not BatchWorkspaceRow r)return;
        if(r.State is not ("Failed" or "Canceled")){Summary.Text=T("Select a failed or canceled job.","실패하거나 취소된 작업을 선택하세요.");return;}
        if(r.Media is null){Summary.Text=T("Source analysis failed or was canceled. Use Reanalyze source.","원본 분석이 실패했거나 취소되었습니다. 원본 다시 분석을 사용하세요.");return;}
        r.State="Analyzing";Replan();
    }
    private static bool CanReanalyze(BatchWorkspaceRow row) =>
        row.State is "Ready" or "Failed" or "Canceled" or "Skipped";

    private async void OnReanalyze(object sender, RoutedEventArgs e) =>
        await ReanalyzeSelectedAsync();

    // Explicitly accept the current source as a new analysis, not a silent retry
    // of the old plan. Retain its queue position but discard source-specific settings.
    internal async Task ReanalyzeSelectedAsync()
    {
        if (current is not null || Queue.SelectedItem is not BatchWorkspaceRow row || !CanReanalyze(row))
            return;
        using var cts = new CancellationTokenSource();
        current = cts;
        row.ResetForAnalysis();
        SetBusy(true);
        try
        {
            await StopAutoGpuAsync();
            cts.Token.ThrowIfCancellationRequested();
            tools = await Toolchain.DiscoverAsync(cts.Token);
            await AnalyzeRowAsync(row, tools, cts.Token);
        }
        catch (OperationCanceledException)
        {
            row.State = "Canceled";
            row.Detail = T("Source analysis canceled.", "원본 분석이 취소되었습니다.");
        }
        catch (Exception ex)
        {
            row.State = "Failed";
            row.Detail = ex.Message;
        }
        finally
        {
            current = null;
            row.Refresh();
            Replan();
            SetBusy(false);
        }
        if (!cts.IsCancellationRequested && tools is Toolchain resolved && rows.Any(r => r.State == "Ready"))
            BeginAutoGpu(resolved);
    }

    private static bool CanPrepareRetry(BatchWorkspaceRow row) =>
        row.Stamp is not null && BatchRecovery.CanRetry(row.State, row.Media is not null);

    private void OnRetryAll(object sender, RoutedEventArgs e)
    {
        if (current is not null || tools is null)
            return;
        var candidates = rows.Where(CanPrepareRetry).ToArray();
        if (candidates.Length == 0)
            return;
        foreach (var row in candidates)
            row.State = "Analyzing";
        // Replan checks the captured source stamp and allocates collision-safe
        // output names. It does not start any encoder.
        Replan();
        int prepared = candidates.Count(row => row.State == "Ready");
        if (Queue.SelectedItem is null)
            Queue.SelectedItem = candidates.FirstOrDefault(row => row.State == "Ready") ?? candidates[0];
        Summary.Text = T(
            $"Prepared {prepared}/{candidates.Length} jobs for retry. Nothing started. | ",
            $"재시도 준비 {prepared}/{candidates.Length}개. 압축은 시작하지 않았습니다. | ") + Summary.Text;
    }

    private void OnPlayResult(object sender,RoutedEventArgs e)
    {
        if(Queue.SelectedItem is not BatchWorkspaceRow r||r.State!="Complete"||!System.IO.File.Exists(r.Output))
        {UpdateSelection();Summary.Text=T("Select an existing completed output.","완료된 출력 파일을 선택하세요.");return;}
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(r.Output){UseShellExecute=true});}
        catch(Exception ex){Summary.Text=T("Could not open the video: "+ex.Message,"영상을 열지 못했습니다: "+ex.Message);}
    }
    private void OnOpenResult(object sender,RoutedEventArgs e)
    {
        if(Queue.SelectedItem is not BatchWorkspaceRow r||r.State!="Complete"||!System.IO.File.Exists(r.Output)){Summary.Text=T("Select an existing completed output.","완료된 출력 파일을 선택하세요.");return;}
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.GetDirectoryName(r.Output)!){UseShellExecute=true});}
        catch(Exception ex){Summary.Text=ex.Message;}
    }
    private void OnCopy(object sender,RoutedEventArgs e)
    {
        if(Queue.SelectedItem is not BatchWorkspaceRow r)return;
        try{Clipboard.SetText($"{r.Paths}\n{r.DisplayState}\n{r.DisplayDetail}");Summary.Text=T("Selected job details copied.","선택한 작업의 상세 정보를 복사했습니다.");}
        catch(Exception ex){Summary.Text=ex.Message;}
    }
    private void OnCopyPerformance(object sender,RoutedEventArgs e)
    {
        if(Queue.SelectedItem is not BatchWorkspaceRow {State:"Complete",PerformanceEvidence:string evidence})return;
        try{Clipboard.SetText(evidence);Summary.Text=T("Path-free performance details copied. Review before sharing.","파일 경로 없는 성능 기록을 복사했습니다. 공유 전 확인하세요.");}
        catch(Exception ex){Summary.Text=ex.Message;}
    }
    private void OnSaveDefaults(object sender,RoutedEventArgs e)
    {
        if(current is not null)return;
        try
        {
            var next=savedPrefs with{Tier=((ProfileChoice)ProfileBox.SelectedItem).Key,Codec=(RecommendationBox.SelectedItem as RecommendationChoice)?.Codec,ParallelJobs=(int)ParallelBox.SelectedItem,EncoderThreads=(ThreadsBox.SelectedItem as ThreadChoice)?.Count,Preset=(string)SharedPresetBox.SelectedValue,FastVerification=FastVerifyBox.IsChecked==true,SmartResources=SmartResourcesBox.IsChecked==true,VerifyOverlap=OverlapBox.IsChecked==true,HardwareAcceleration=HardwareDefaultBox.IsChecked==true,OutputFolderPolicy=destinationDirectory is null?"SameAsSource":"FixedFolder",FixedOutputFolder=destinationDirectory};
            next.Save(PreferencesPath);savedPrefs=next;
            Summary.Text=T("Batch defaults saved locally. No video paths or individual overrides were stored.","공통 기본값을 저장했습니다. 영상 경로와 개별 설정은 저장하지 않았습니다.");
        }
        catch(Exception ex){Summary.Text="Could not save defaults: "+ex.Message;}
    }
    private void OnResetDefaults(object sender,RoutedEventArgs e)
    {
        if(current is not null)return;
        try
        {
            savedPrefs=new BatchPreferences();savedPrefs.Save(PreferencesPath);FastVerifyBox.IsChecked=false;SmartResourcesBox.IsChecked=false;OverlapBox.IsChecked=false;HardwareDefaultBox.IsChecked=false;BatchHardwareOptions.IsExpanded=false;destinationDirectory=null;DestinationText.Text=T("Output: beside each source","저장 위치: 각 원본 옆");RefreshFixedFolderText();
            initialized=false;
            try{ProfileBox.SelectedIndex=1;RecommendationBox.SelectedIndex=0;ParallelBox.SelectedItem=2;ThreadsBox.SelectedIndex=0;SharedPresetBox.SelectedValue="medium";}
            finally{initialized=true;}
            Replan();Summary.Text+=" | Defaults reset.";
        }
        catch(Exception ex){Summary.Text="Could not reset defaults: "+ex.Message;}
    }
    private void OnBatchSpeed(object sender,RoutedEventArgs e)=>ApplySharedFast("libx264");
    private void OnBatchHevc(object sender,RoutedEventArgs e)=>ApplySharedFast("libx265");
    private void ApplySharedFast(string codec)
    {
        if(current is not null||tools is null||!tools.Codecs.Contains(codec)||!rows.Any(r=>r.Media is not null&&r.State is "Ready" or "Skipped"))return;
        var choice=RecommendationBox.Items.Cast<RecommendationChoice>().FirstOrDefault(c=>c.Codec==codec);
        if(choice is null)return;
        initialized=false;
        try{RecommendationBox.SelectedItem=choice;SharedPresetBox.SelectedValue="veryfast";}
        finally{initialized=true;}
        Replan();
        Summary.Text+=T(" | Shared codec and preset changed; budget recalculated, individual overrides retained."," | 공통 코덱·프리셋 변경, 용량 예산 재계산, 개별 설정 유지.");
    }
    private void OnProfile(object sender,System.Windows.Controls.SelectionChangedEventArgs e){if(initialized&&current is null)Replan();}
    private void OnResourceSettings(object sender,System.Windows.Controls.SelectionChangedEventArgs e){if(initialized&&current is null)UpdateSummary();}
    private void OnHardwareSettings(object sender,System.Windows.Controls.SelectionChangedEventArgs e){if(initialized)UpdateSelection();}
    private void OnHardwareToggle(object sender,RoutedEventArgs e){if(initialized)UpdateSelection();}
    private static bool FastDevice(string? backend)=>backend is not null&&(backend.EndsWith("_nvenc",StringComparison.Ordinal)||backend.EndsWith("_qsv",StringComparison.Ordinal));
    private string? HardwareProblem(string? backend,bool resident,bool fast,BatchWorkspaceRow[] ready)
    {
        if(backend is null||!EncoderDiagnostics.HardwareCandidates.Contains(backend))return T("Select an explicit GPU backend.","GPU 장치를 직접 선택하세요.");
        if((ThreadsBox.SelectedItem as ThreadChoice)?.Count is not null)return T("Open resource settings and set threads to Auto.","자원 설정을 열고 스레드를 자동으로 바꾸세요.");
        if(ready.Length==0)return T("Add ready videos first.","준비된 영상을 먼저 추가하세요.");
        string family=backend.StartsWith("hevc_",StringComparison.Ordinal)?"libx265":"libx264";
        if(ready.Any(r=>r.Plan?.Codec!=family))return T("Choose a GPU with the same codec as all ready videos, or edit the individual settings.","준비된 영상과 코덱이 같은 GPU를 선택하거나 영상별 설정을 수정하세요.");
        if(fast&&!FastDevice(backend))return T("Fast preset is available for NVENC/QSV only.","속도 우선 프리셋은 NVENC/QSV만 지원합니다.");
        if(resident&&ready.Any(r=>r.Media?.Codec is not ("h264" or "hevc")||(backend.EndsWith("_amf",StringComparison.Ordinal)&&r.Plan?.Height!=r.Media?.Height)))return T("Resident trials require AVC/HEVC input; AMD preserves original height.","연속 처리 시험은 AVC/HEVC 입력이 필요하며 AMD는 원본 해상도를 유지해야 합니다.");
        return null;
    }
    private void BeginAutoGpu(Toolchain resolved)
    {
        if(!automaticGpuCheck||AutoGpuPending||GpuEvidenceIdentity.Matches(gpuEvidenceKey,resolved))return;
        var cts=new CancellationTokenSource();gpuCancellation=cts;
        gpuTask=RunAutoGpuAsync(resolved,cts);
        UpdateSelection();
    }
    private async Task RunAutoGpuAsync(Toolchain resolved,CancellationTokenSource cts)
    {
        string? identity = GpuEvidenceIdentity.Capture(resolved);
        try
        {
            var codecs=rows.Where(r=>r.State=="Ready").Select(r=>r.Plan?.Codec).Distinct().ToArray();
            string? family=codecs.Length==1?codecs[0]=="libx264"?"h264_":codecs[0]=="libx265"?"hevc_":null:null;
            var ordered=EncoderDiagnostics.HardwareCandidates.OrderByDescending(c=>family is not null&&c.StartsWith(family,StringComparison.Ordinal)).ToArray();
            var results=await gpuCheck(resolved,ordered,cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            if (ReferenceEquals(gpuCancellation,cts) && ReferenceEquals(tools,resolved) && current is null && GpuEvidenceIdentity.Matches(identity,resolved))
            {
                gpuEvidenceKey = identity;
                gpuEvidence = results.ToArray();
            }
        }
        catch(OperationCanceledException){}
        catch(Exception){/* advisory only: manual device selection remains available */}
        finally
        {
            if(ReferenceEquals(gpuCancellation,cts)){gpuCancellation=null;cts.Dispose();UpdateSelection();}
            CloseAfterCleanup();
        }
    }
    internal async Task StopAutoGpuAsync()
    {
        gpuCancellation?.Cancel();
        await AutoGpuCompletion;
    }
    internal string? GuidedBackend()
    {
        if(current is not null||tools is null||!GpuEvidenceIdentity.Matches(gpuEvidenceKey,tools))return null;
        var ready=rows.Where(r=>r.State=="Ready"&&r.Plan is not null).ToArray();
        var choices=gpuEvidence.Where(r=>r.State=="Sample passed"&&HardwareProblem(r.Encoder,false,false,ready) is null).Select(r=>r.Encoder).Distinct().ToArray();
        return choices.Length==1?choices[0]:null;
    }
    private async void OnGuidedGpu(object sender,RoutedEventArgs e)
    {
        if(GuidedBackend() is string backend)await StartAsync(backend,autoResident:true);
    }
    private void RefreshHardwareControls(bool idle)
    {
        string? backend=BatchHardwareBox.SelectedItem as string;
        BatchHardwareBox.IsEnabled=idle;
        BatchResidentBox.IsEnabled=BatchOverlapBox.IsEnabled=idle&&backend is not null;
        BatchHardwareFastBox.IsEnabled=idle&&FastDevice(backend);
        if(idle&&!FastDevice(backend))BatchHardwareFastBox.IsChecked=false;
        var ready=rows.Where(r=>r.State=="Ready"&&r.Plan is not null).ToArray();
        string? problem=HardwareProblem(backend,BatchResidentBox.IsChecked==true,BatchHardwareFastBox.IsChecked==true,ready);
        BatchHardwareStartButton.IsEnabled=idle&&tools is not null&&problem is null;
        BatchGpuVerificationPreviewButton.IsEnabled=BatchHardwareStartButton.IsEnabled;
        string? guided=GuidedBackend();
        BatchGuidedGpuButton.IsEnabled=guided is not null&&!primaryWorkspace;
        BatchGuidedGpuButton.Visibility=guided is null||primaryWorkspace?Visibility.Collapsed:Visibility.Visible;
        BatchGuidedGpuButton.Content=guided is null?"":T($"Compress {ready.Length} with {UiLanguage.DeviceName(guided)}",$"{UiLanguage.DeviceName(guided)}로 영상 {ready.Length}개 압축");
        BatchGuidedGpuButton.ToolTip=T("Passed short check; actual speed and size unknown. Full GPU path checked per video.","짧은 검사 통과 · 실제 속도와 용량 미측정 · 영상별 GPU 연속 처리 확인");
        BatchHardwareStatus.Text = !idle
            ? T("Settings locked during processing.", "작업 중 설정 변경 불가.")
            : primaryWorkspace
                ? T("Bottom action uses the displayed automatic route. Choose a device here for the explicit GPU actions. No CPU-only retry after GPU failure.", "하단 버튼은 표시된 자동 경로를 사용합니다. 장치를 직접 선택하려면 이 영역의 GPU 압축 버튼을 사용하세요. GPU 실패 후 CPU 전용 재시도는 하지 않습니다.")
                    + (AutoGpuPending ? T(" Checking GPUs.", " GPU 검사 중.") : "")
                    + (problem is null || backend is null ? "" : " " + problem)
                : AutoGpuPending && backend is null
                    ? T("Checking GPU availability; CPU batch is available now.", "GPU 사용 가능 여부 확인 중 · CPU 일괄 압축은 시작할 수 있습니다.")
                    : problem ?? T("GPU batch chooses a compatible path per video before encoding. Same selected GPU; the bottom start button uses CPU. No CPU-only fallback or CPU time estimate.", "GPU 일괄 압축은 영상마다 호환되는 경로를 먼저 확인합니다. 선택한 GPU는 유지되며 하단 시작 버튼은 CPU를 사용합니다. CPU 전용 자동 전환 및 CPU 예상 시간 적용은 하지 않습니다.");
    }
    private void SetBusy(bool busy)
    {
        // Run and intake state decide the locks. Waiting rows keep their own controls
        // (see UpdateSelection); global settings stay locked for the whole run.
        bool settingsLocked=!BatchQueueRules.CanEditGlobalSettings(RunActive,ExclusiveBusy);
        AddButton.IsEnabled=BatchQueueRules.CanAddWhileRunning(intakeActive,ExclusiveBusy);
        ClearButton.IsEnabled=ProfileBox.IsEnabled=SharedPresetBox.IsEnabled=ParallelBox.IsEnabled=ThreadsBox.IsEnabled=RecommendationBox.IsEnabled=!settingsLocked;
        FolderButton.IsEnabled=SourceFolderButton.IsEnabled=SaveDefaultsButton.IsEnabled=ResetDefaultsButton.IsEnabled=!settingsLocked;
        FixedFolderButton.IsEnabled=FixedFolderClearButton.IsEnabled=FastVerifyBox.IsEnabled=SmartResourcesBox.IsEnabled=OverlapBox.IsEnabled=HardwareDefaultBox.IsEnabled=!settingsLocked;
        FixedFolderClearButton.IsEnabled=!settingsLocked&&destinationDirectory is not null;
        UpdateSummary();
    }
    private void OnQueueSelection(object sender,System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if(initialized)UpdateSelection();
    }
    private void OnQueueFirst(object sender,RoutedEventArgs e)=>MoveReady(-2);
    private void OnQueueUp(object sender,RoutedEventArgs e)=>MoveReady(-1);
    private void OnQueueDown(object sender,RoutedEventArgs e)=>MoveReady(1);
    private void MoveReady(int direction)
    {
        if(Queue.SelectedItem is not BatchWorkspaceRow row||row.State!="Ready"||!RowFree(row))return;
        var ready=rows.Where(r=>r.State=="Ready").ToArray();
        int index=Array.IndexOf(ready,row),target=direction==-2?0:index+direction;
        if(index<0||target<0||target>=ready.Length||target==index)return;
        // Move only the selected ready job; do not recompute settings or output names.
        rows.Move(rows.IndexOf(row),rows.IndexOf(ready[target]));
        Queue.SelectedItem=row;
        UpdateSummary();
    }
    private void UpdateSelection()
    {
        var row=Queue.SelectedItem as BatchWorkspaceRow;
        bool idle=!ExclusiveBusy&&!RunActive;
        bool rowFree=row is not null&&RowFree(row);
        EmptyDropZone.Visibility=rows.Count==0?Visibility.Visible:Visibility.Collapsed;
        EmptyDropText.Text=T("Drop video files here, or use Add videos.","여기에 영상 파일을 끌어다 놓거나 '영상 추가'를 누르세요.");
        UpdateDropZone();
        RefreshCancelAction();
        ClearCompletedButton.IsEnabled=!ExclusiveBusy&&rows.Any(r=>BatchQueueRules.CanClearCompleted(r.State,InActiveRun(r),ExclusiveBusy));
        RetryAllButton.IsEnabled = idle && tools is not null && rows.Any(CanPrepareRetry);
        RefreshHardwareControls(idle);
        bool canFast=idle&&tools is not null&&rows.Any(r=>r.Media is not null&&(r.State is "Ready" or "Skipped"));
        BatchSpeedButton.IsEnabled=canFast&&tools?.Codecs.Contains("libx264")==true;
        BatchHevcButton.IsEnabled=canFast&&tools?.Codecs.Contains("libx265")==true;
        int readyIndex=-1,readyCount=0;
        foreach(var readyRow in rows.Where(r=>r.State=="Ready"))
        {
            if(ReferenceEquals(row,readyRow))readyIndex=readyCount;
            readyCount++;
        }
        BatchVerificationPreviewButton.IsEnabled=idle&&tools is not null&&readyCount>0;
        StandardCpuButton.Visibility=primaryWorkspace?Visibility.Visible:Visibility.Collapsed;
        StandardCpuButton.IsEnabled=primaryWorkspace&&BatchVerificationPreviewButton.IsEnabled;
        RefreshPrimaryAction(readyCount);
        QueueFirstButton.IsEnabled=QueueUpButton.IsEnabled=rowFree&&readyIndex>0;
        QueueDownButton.IsEnabled=rowFree&&readyIndex>=0&&readyIndex<readyCount-1;
        RefreshSelectedDetails(row);
        EditPlanButton.IsEnabled=rowFree&&tools is not null&&BatchRecovery.CanEdit(row!.State,row.Media is not null);
        ResetPlanButton.IsEnabled=EditPlanButton.IsEnabled&&row?.ManualPlan is not null;
        RetryButton.IsEnabled=idle&&tools is not null&&row is not null&&CanPrepareRetry(row);
        ReanalyzeButton.IsEnabled = idle && row is not null && CanReanalyze(row);
        RemoveButton.IsEnabled=rowFree;
        PlayResultButton.IsEnabled=OpenResultButton.IsEnabled=row is not null&&row.State=="Complete"&&System.IO.File.Exists(row.Output);
        CopyButton.IsEnabled=row is not null;
        CancelSelectedButton.IsEnabled=current is not null&&!current.IsCancellationRequested&&row is not null&&activeRun?.Contains(row)==true&&row.JobCancellation is {IsCancellationRequested:false}&&!JobPhaseRules.IsSettled(row.Phase);
        CopyPerformanceButton.IsEnabled=row?.State=="Complete"&&row.PerformanceEvidence is not null;
    }
    // Sampled text presentation is separate from queue-wide command eligibility.
    private void RefreshSelectedDetails(BatchWorkspaceRow? row)
    {
        SelectedVideoText.Text=row is null?T("No video selected","선택된 영상 없음"):$"{row.InputName} — {row.DisplayState}";
        var details = SelectedJobDetails.Create(korean, row?.Phase ?? JobPhase.Unknown,
            row?.Media, row?.Plan, row?.Report, row?.DeviceRequest, row?.DisplayDetail);
        SelectedSizeText.Text = details.Size;
        SelectedSizeText.Visibility = string.IsNullOrEmpty(details.Size)
            ? Visibility.Collapsed : Visibility.Visible;
        SelectedDetailsText.Text = details.Description;
        SelectedDetailsExpander.Visibility = string.IsNullOrEmpty(details.Description)
            ? Visibility.Collapsed : Visibility.Visible;
    }

    private string ToolScope(int parallel)=>tools!.Ffmpeg+"|"+tools.Ffprobe+"|parallel="+parallel;
    private static string OutputScope(BatchWorkspaceRow row,string toolScope)=>toolScope+"|volume="+(System.IO.Path.GetPathRoot(row.Output)??"").ToUpperInvariant();
    private DurationRange? Reference(BatchWorkspaceRow row,int? threads,string toolScope)
    {
        if(row.Media is not MediaInfo m||row.Plan is not Plan p||row.Stamp is not SourceStamp stamp||string.IsNullOrWhiteSpace(row.Output))return null;
        string key=OutputScope(row,toolScope);
        if(batchHistory.Previous(row.Input,stamp,m,p,threads,key) is TimeSpan previous)
        {
            return new(TimeSpan.FromSeconds(Math.Floor(previous.TotalSeconds)),TimeSpan.FromSeconds(Math.Max(1,Math.Ceiling(previous.TotalSeconds))));
        }
        return batchHistory.Estimate(row.Input,m,p,threads,key) is TimingRange observed?new(observed.Low,observed.High):null;
    }
    private string QueueReferenceText(DurationRange? estimate,int known,int needed,bool beforeStart)=>estimate is DurationRange range
        ?(beforeStart?T("Before start ≈ ","시작 전 예상 ≈ "):T("Queue scenario ≈ ","전체 예상 범위 ≈ "))+UiLanguage.Duration(range.Low)+"–"+UiLanguage.Duration(range.High)+T(" · prior jobs, not guaranteed"," · 이전 작업 참고, 보장 없음")
        :(beforeStart?T("Before start: time unknown","시작 전 예상 시간 미정"):T("Queue ETA unknown","전체 ETA 미정"))+T($" · references {known}/{needed}",$" · 시간 참고값 {known}/{needed}");
    private void UpdateSummary()
    {
        UpdateSelection();
        int ready=rows.Count(r=>r.State=="Ready");
        var pending=rows.Where(r=>r.State=="Ready"&&r.Plan is not null&&r.Media is not null).ToArray();
        double inputBytes=pending.Sum(r=>(double)r.Media!.Bytes), budget=pending.Sum(r=>r.Plan!.EstimateBytes(r.Media!));
        int running=rows.Count(r=>JobPhaseRules.IsRunning(r.Phase)), queued=rows.Count(r=>r.Phase==JobPhase.Queued), analyzing=rows.Count(r=>r.Phase==JobPhase.Analyzing);
        int complete=rows.Count(r=>r.State=="Complete"), failed=rows.Count(r=>r.State=="Failed"), canceled=rows.Count(r=>r.State=="Canceled"), skipped=rows.Count(r=>r.State=="Skipped");
        Summary.Text=T($"{rows.Count} videos · {ready} ready · {complete} complete · {running} running · {queued} queued · {analyzing} analyzing · {failed} failed · {canceled} canceled · {skipped} skipped",$"영상 {rows.Count}개 · 준비 {ready} · 완료 {complete} · 진행 {running} · 대기 {queued} · 분석 {analyzing} · 실패 {failed} · 취소 {canceled} · 건너뜀 {skipped}");
        if(current?.IsCancellationRequested==true)
            Summary.Text=T("Canceling · waiting for cleanup. Completed outputs are kept. | ","취소 중 · 정리 완료 대기. 완료된 출력은 유지됩니다. | ")+Summary.Text;
        if(pending.Length>0)Summary.Text+=T($" | Ready: {inputBytes/1e6:F1} MB → {budget/1e6:F1} MB bitrate budget (not guaranteed)",$" | 대기: {inputBytes/1e6:F1} MB → {budget/1e6:F1} MB 용량 예산 (보장 없음)");
        var totals=BatchTotals.From(rows.Where(r=>r.State=="Complete"&&r.Report is not null).Select(r=>r.Report!));
        if (lastRun is RunSummary last)
        {
            int other = last.Count - last.Complete - last.Failed - last.Canceled;
            Summary.Text += T(
                $" | Last run: {last.Complete}/{last.Count} complete · {last.Failed} failed · {last.Canceled} canceled · {other} other · Last run elapsed {last.Elapsed.TotalSeconds:F1}s",
                $" | 최근 실행: 완료 {last.Complete}/{last.Count} · 실패 {last.Failed} · 취소 {last.Canceled} · 기타 {other} · 최근 실행 경과 시간 {last.Elapsed.TotalSeconds:F1}초");
            if (last.Complete > 0 && last.InputBytes > 0)
            {
                double savings = 1 - last.OutputBytes / last.InputBytes;
                Summary.Text += T(
                    $"; last run verified {last.InputBytes / 1e6:F2} → {last.OutputBytes / 1e6:F2} MB ({savings:P1}); {last.JobTime.TotalSeconds:F1}s summed job time",
                    $"; 최근 실행 검증 결과 {last.InputBytes / 1e6:F2} → {last.OutputBytes / 1e6:F2} MB ({savings:P1}); 작업 시간 합계 {last.JobTime.TotalSeconds:F1}초");
            }
        }
        if(totals.Completed>0)Summary.Text+=T($" | Completed rows: {totals.InputBytes/1e6:F2} → {totals.OutputBytes/1e6:F2} MB ({totals.Savings:P1} actual savings); {totals.JobTime.TotalSeconds:F1}s summed job time",$" | 목록 내 완료: {totals.InputBytes/1e6:F2} → {totals.OutputBytes/1e6:F2} MB (실제 절감률 {totals.Savings:P1}); 작업 시간 합계 {totals.JobTime.TotalSeconds:F1}초");
        BatchPreflightText.Text="";BatchPreflightText.Visibility=Visibility.Collapsed;
        if(current is null&&ParallelBox.SelectedItem is int parallel)
        {
            try
            {
                var count=ThreadBudget.PerJob((ThreadsBox.SelectedItem as ThreadChoice)?.Count,parallel);
                if(pending.Length>0&&tools is not null)
                {
                    BatchPreflightText.Visibility=Visibility.Visible;
                    if(pending.Length>100)BatchPreflightText.Text=T("Before start: time unknown · large queue","시작 전 예상 시간 미정 · 대규모 대기열");
                    else
                    {
                        var refs=pending.Select(r=>Reference(r,count,ToolScope(parallel))).ToArray();
                        BatchPreflightText.Text=(primaryWorkspace?T("Ordinary CPU reference · not the combined route: ","일반 CPU 참고값 · 통합 검증 경로와 다름: "):"")+QueueReferenceText(QueueTiming.Estimate(parallel,[],refs),refs.Count(r=>r is not null),refs.Length,true);
                    }
                }
                Summary.Text+=count is int n?T($" | {n} requested encoder threads/job (not a CPU cap)",$" | 작업당 인코더 스레드 {n}개 요청 (CPU 상한 아님)"):T(" | Automatic encoder threads"," | 자동 인코더 스레드");
            }
            catch(ArgumentException ex){Summary.Text+=" | "+ex.Message;StartButton.IsEnabled=BatchVerificationPreviewButton.IsEnabled=StandardCpuButton.IsEnabled=false;}
        }
    }
    private void RefreshBatchProgress()
    {
        if(activeRun is not BatchWorkspaceRow[] run)return;
        foreach(var row in run)
        {
            if(row.Phase==JobPhase.Validating&&row.VerificationStartedAt is TimeSpan started)
            {row.VerificationElapsed=batchClock.Elapsed-started;row.Refresh();}
            if(row.Eta is not EncodingEta estimator)continue;
            var remaining=estimator.Remaining(batchClock.Elapsed);
            var rate=current?.IsCancellationRequested==true?null:estimator.RealtimeRate(batchClock.Elapsed);
            if(row.Remaining!=remaining||row.Rate!=rate){row.Remaining=remaining;row.Rate=rate;row.Refresh();}
        }
        int settled=run.Count(r=>JobPhaseRules.IsSettled(r.Phase));
        int complete=run.Count(r=>r.Phase==JobPhase.Complete);
        BatchProgressBar.Maximum=run.Length;BatchProgressBar.Value=settled;
        BatchProgressText.Text=T($"Settled {settled}/{run.Length} · verified {complete}",$"처리 종료 {settled}/{run.Length} · 검증 완료 {complete}");
        BatchElapsedText.Text=T("Elapsed: ","경과: ")+UiLanguage.Duration(batchClock.Elapsed);
        if(current?.IsCancellationRequested==true){BatchEtaText.Text=T("Canceling…","취소 중…");return;}
        if(activeHardware){BatchEtaText.Text=T("GPU queue ETA unknown · CPU references excluded","GPU 전체 ETA 미정 · CPU 시간 참고값 미적용");return;}
        if(activeAcceleratedVerification){BatchEtaText.Text=T("Preview queue ETA unknown · standard references excluded","가속 검증 전체 ETA 미정 · 일반 압축 참고값 미적용");return;}
        if(run.Length>100){BatchEtaText.Text=T("Queue ETA unknown · large queue","전체 ETA 미정 · 대규모 대기열");return;}
        var active=new List<DurationRange?>();var queued=new List<DurationRange?>();
        // Cancellation cleanup may still occupy a worker or encoder/validator
        // permit. Do not predict the queue as if that resource were already free.
        if(run.Any(r=>r.Phase==JobPhase.Canceling))
        {BatchEtaText.Text=T("Selected-job cleanup · queue ETA unknown","선택 영상 정리 중 · 전체 ETA 미정");return;}
        foreach(var r in run.Where(r=>!JobPhaseRules.IsSettled(r.Phase)))
        {
            DurationRange? reference=Reference(r,activeThreads,activeToolKey);
            if(r.AdmittedAt is TimeSpan start)active.Add(QueueTiming.Remaining(reference,batchClock.Elapsed-start));
            else queued.Add(reference);
        }
        var queueRange=QueueTiming.Estimate(activeParallel,active,queued);
        int known=active.Concat(queued).Count(r=>r is not null),needed=active.Count+queued.Count;
        BatchEtaText.Text=QueueReferenceText(queueRange,known,needed,false);
    }
    private void Replan()
    {
        if (tools is not null)
        {
            BatchWorkspacePlanning.Replan(rows, tools.Codecs,
                ((ProfileChoice)ProfileBox.SelectedItem).Key,
                (RecommendationBox.SelectedItem as RecommendationChoice)?.Codec,
                (string)SharedPresetBox.SelectedValue, destinationDirectory);
        }
        UpdateSummary();
    }
    private static async Task AnalyzeRowAsync(BatchWorkspaceRow row, Toolchain toolchain, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var inspection = await SourceInspector.InspectAsync(toolchain.Ffprobe, row.Input, ct);
        if (!inspection.Details.Supported)
        {
            row.State = "Skipped";
            row.Detail = inspection.Details.Reason;
            return;
        }
        row.Media = inspection.Details.Info;
        row.Stamp = inspection.Stamp;
    }

    internal async Task AddAsync(string[] paths)
    {
        if(!BatchQueueRules.CanAddWhileRunning(intakeActive,ExclusiveBusy))return;
        int rejected=0;
        using var cts=new CancellationTokenSource();intakeCts=cts;intakeActive=true;SetBusy(true);
        try
        {
            // A run already owns the toolchain; rediscover only when the queue is idle.
            if(!RunActive)
            {
                await StopAutoGpuAsync();cts.Token.ThrowIfCancellationRequested();
                tools=await Toolchain.DiscoverAsync(cts.Token);
            }
            // Intake owns the queue until finally releases current; all other
            // mutations are disabled. Reuse one membership index for this pass.
            var knownPaths = rows.Select(row => row.Input).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var raw in paths)
            {
                cts.Token.ThrowIfCancellationRequested();
                // An option is not a file; only an unknown one reaches here.
                if(raw.StartsWith("--",StringComparison.Ordinal))continue;
                string path;
                // One unusable entry must not discard the rest of the intake.
                try{path=System.IO.Path.GetFullPath(raw);}
                catch(Exception ex) when(ex is ArgumentException or NotSupportedException or System.IO.PathTooLongException or System.Security.SecurityException){rejected++;continue;}
                if (!knownPaths.Add(path)) continue;
                var row=new BatchWorkspaceRow(path,korean);rows.Add(row);
                try
                {
                    await AnalyzeRowAsync(row, tools, cts.Token);
                }
                catch(OperationCanceledException){row.State="Canceled";row.Refresh();throw;}
                catch(Exception ex){row.State="Failed";row.Detail=ex.Message;}
                row.Refresh();
            }
        }
        catch(OperationCanceledException){}
        catch(Exception ex){MessageBox.Show(this,ex.Message,"VANTA");}
        finally
        {
            intakeActive=false;intakeCts=null;
            Replan();
            if(Queue.SelectedItem is null)
                Queue.SelectedItem=rows.FirstOrDefault(r=>r.State=="Ready")??rows.FirstOrDefault();
            SetBusy(false);
            CloseAfterCleanup();
        }
        if(rejected>0)Summary.Text=T($"{rejected} path(s) could not be read and were skipped. | ",$"{rejected}개 항목은 경로를 읽을 수 없어 제외했습니다. | ")+Summary.Text;
        if(!cts.IsCancellationRequested&&tools is Toolchain resolved&&!RunActive&&rows.Any(r=>r.State=="Ready"))BeginAutoGpu(resolved);
    }
    private void RefreshCancelAction()
    {
        bool canceling=current?.IsCancellationRequested==true;
        CancelButton.Content=canceling?T("Canceling…","취소 중…"):T("Cancel work","작업 취소");
        CancelButton.IsEnabled=current is not null&&!canceling;
        CancelButton.ToolTip=T("Cancel all unfinished jobs. Already completed outputs are kept.",
            "미완료 작업을 모두 취소합니다. 이미 완료된 출력은 유지됩니다.");
    }

    private void OnCancel(object sender,RoutedEventArgs e)=>RequestCancellation();

    private void OnCancelSelected(object sender,RoutedEventArgs e)
    {
        if(current is null||current.IsCancellationRequested||Queue.SelectedItem is not BatchWorkspaceRow row||
            activeRun?.Contains(row)!=true||row.JobCancellation is not {IsCancellationRequested:false}||
            JobPhaseRules.IsSettled(row.Phase))
            return;
        row.JobCancellation.Cancel();
        row.Eta=null;row.Remaining=null;row.Rate=null;
        row.State="Canceling";
        row.Detail=T("Canceling this video. Other jobs continue.","선택한 영상만 취소 중입니다. 다른 작업은 계속됩니다.");
        row.Refresh();
        UpdateSummary();
        RefreshBatchProgress();
    }

    private void RequestCancellation()
    {
        if(current is not CancellationTokenSource cts||cts.IsCancellationRequested)
            return;
        cts.Cancel();
        UpdateSummary();
        RefreshBatchProgress();
    }
    // The caption and click use the same decision; no device switch after failure.
    private WorkspaceRoute PrimaryRoute(int readyCount)=>WorkspaceRoute.Select(primaryWorkspace,GuidedBackend(),readyCount);
    private void RefreshPrimaryAction(int readyCount)
    {
        StartButton.IsEnabled=!RunActive&&!ExclusiveBusy&&tools is not null&&readyCount>0;
        if(StartButton.IsEnabled)
        {
            try{_=ThreadBudget.PerJob((ThreadsBox.SelectedItem as ThreadChoice)?.Count,(int)ParallelBox.SelectedItem);}
            catch(ArgumentException){StartButton.IsEnabled=false;}
        }
        var route=PrimaryRoute(readyCount);
        displayedSelection = new WorkspaceStartSelection(route, readyCount);
        StartButton.Content=RunActive||ExclusiveBusy?T("Processing…","작업 중…"):!primaryWorkspace
            ?readyCount>0?T($"Start CPU compression · {readyCount} video(s)",$"CPU로 영상 {readyCount}개 압축 시작"):T("Start CPU batch compression","CPU 일괄 압축 시작")
            :readyCount==0?T("Add videos to start","영상을 추가하세요")
            :route.Backend is string backend?T($"{UiLanguage.DeviceName(backend)} + combined verification · {readyCount}",$"{UiLanguage.DeviceName(backend)} + 통합 검증 · {readyCount}개")
            :T($"CPU + combined verification · {readyCount}",$"CPU + 통합 검증 · {readyCount}개");
        StartButton.ToolTip=!primaryWorkspace?null:route.Backend is not null
            ?T("Unique compatible GPU passed the short check. Combined verification; next encode may overlap verification. No CPU-only retry.","호환 GPU 한 개가 짧은 검사에 통과했습니다. 통합 검증을 사용하며 다음 압축과 검증을 중첩할 수 있습니다. CPU 전용 재시도는 하지 않습니다.")
            :T("CPU selected now; GPU checking may still be running or no unique matching device was found. Combined verification; ordinary CPU is in resource settings.","현재 CPU를 선택했습니다. GPU 검사 중이거나 호환 GPU를 하나로 확정하지 못했습니다. 통합 검증을 사용하며 일반 CPU 압축은 자원 설정에 있습니다.");
    }
    internal Task StartPrimaryAsync()
    {
        if(!StartButton.IsEnabled||RunActive||ExclusiveBusy)return Task.CompletedTask;
        int readyCount = rows.Count(r => r.State == "Ready");
        var route = PrimaryRoute(readyCount);
        if (displayedSelection != new WorkspaceStartSelection(route, readyCount))
        {
            RefreshPrimaryAction(readyCount);
            Summary.Text = T("The available route changed. Review the start button and click again.",
                "사용 가능한 실행 경로가 변경되었습니다. 시작 버튼을 확인한 후 다시 누르세요.");
            return Task.CompletedTask;
        }

        return StartAsync(route.Backend, overlap: route.Overlap, autoResident: route.Backend is not null,
            acceleratedVerification: route.Combined);
    }
    private async void OnStart(object sender,RoutedEventArgs e)=>await StartPrimaryAsync();
    private async void OnStandardCpu(object sender,RoutedEventArgs e)=>await StartAsync();
    private async void OnVerificationPreview(object sender,RoutedEventArgs e)=>await StartAsync(acceleratedVerification:true);
    private async void OnHardwareStart(object sender,RoutedEventArgs e)
    {
        if(BatchHardwareBox.SelectedItem is string backend)await StartAsync(backend,BatchResidentBox.IsChecked==true,BatchHardwareFastBox.IsChecked==true,BatchOverlapBox.IsChecked==true,autoResident:BatchResidentBox.IsChecked!=true);
    }
    private async void OnGpuVerificationPreview(object sender,RoutedEventArgs e)
    {
        if(BatchHardwareBox.SelectedItem is string backend)await StartAsync(backend,BatchResidentBox.IsChecked==true,BatchHardwareFastBox.IsChecked==true,BatchOverlapBox.IsChecked==true,autoResident:BatchResidentBox.IsChecked!=true,acceleratedVerification:true);
    }
    internal async Task StartAsync(string? backend=null,bool resident=false,bool fast=false,bool overlap=false,bool autoResident=false,bool acceleratedVerification=false)
    {
        if(acceleratedVerification&&backend is null&&(resident||fast||overlap||autoResident))throw new ArgumentException("CPU verification preview cannot use device options.");
        if(current is not null||intakeActive||tools is null)return;
        // A destination that vanished after planning is refused here, before any
        // job is admitted, instead of failing every row at publication time.
        if(destinationDirectory is string destination&&!System.IO.Directory.Exists(destination))
        {
            Summary.Text=T("The chosen output folder is unavailable. Restore it or choose another folder.","선택한 저장 폴더를 사용할 수 없습니다. 폴더를 복구하거나 다시 선택하세요.");
            return;
        }
        var ready=rows.Where(r=>r.State=="Ready"&&r.Plan is not null).ToArray();
        if(ready.Length==0)return;
        if(ready.Any(r=>!r.CanBeginRun))
        {
            Summary.Text=T("A ready row is missing its source or plan snapshot. Reanalyze before starting.",
                "준비된 영상의 원본 또는 계획 정보가 없습니다. 다시 분석한 후 시작하세요.");
            return;
        }
        if(backend is not null&&HardwareProblem(backend,resident,fast,ready) is string problem){BatchHardwareStatus.Text=problem;return;}
        int parallel=backend is null?(int)ParallelBox.SelectedItem:overlap?2:1;
        bool overlapCpu=OverlapBox.IsChecked==true&&backend is null&&!acceleratedVerification;
        var totalThreads=(ThreadsBox.SelectedItem as ThreadChoice)?.Count;
        if((SmartAutoOptIn.Enabled||SmartResourcesBox.IsChecked==true)&&backend is null&&!acceleratedVerification)
        {
            try
            {
                var advice=SmartAutoOptIn.Advise(tools,ready);
                parallel=advice.Parallelism;totalThreads=advice.TotalEncoderThreads;
                Summary.Text=T($"Smart Auto resources (advisory): {parallel} parallel, {totalThreads} encoder threads.",
                    $"Smart Auto 자원 권고: 동시 {parallel}개, 인코더 스레드 {totalThreads}개.");
            }
            catch(Exception ex) when(ex is ArgumentException or InvalidOperationException)
            {
                Summary.Text=ex.Message;
                return;
            }
        }
        int? effectiveThreads;
        try{effectiveThreads=ThreadBudget.PerJob(totalThreads,parallel);}catch(ArgumentException ex){Summary.Text=ex.Message;return;}
        using var cts=new CancellationTokenSource();current=cts;
        string? requestedDevice=backend is null?null:backend+(resident?" · resident":autoResident?" · auto path":"")+(fast?(backend.EndsWith("_qsv",StringComparison.Ordinal)?" · veryfast":" · p1"):" · default");
        lastRun = null;
        batchClock.Restart();
        try
        {
            var jobs=ready.Select(r=>r.BeginRun(requestedDevice)).ToArray();
            activeRun=ready;activeParallel=parallel;activeThreads=effectiveThreads;activeHardware=backend is not null;activeAcceleratedVerification=acceleratedVerification;
            activeToolKey=ToolScope(parallel);
            BatchProgressCard.Visibility=Visibility.Visible;batchTimer.Start();
            SetBusy(true);RefreshBatchProgress();
            await StopAutoGpuAsync();
            // RunAsync handles pre-cancel and returns terminal results for every queued row.
            // Synchronous dispatch preserves order and prevents stale callbacks after completion.
            bool ApplyUpdate(BatchUpdate update, bool authoritativeTerminal = false)
            {
                var row = ready[update.Index];
                bool refresh = BatchPresentationRefresh.RequiresImmediate(row.Phase, row.Verification, update);
                if (!row.ApplyRunUpdate(update, batchClock.Elapsed, cts.IsCancellationRequested,
                    authoritativeTerminal))
                    return false;

                // Evidence and timing references are advisory; only the returned
                // terminal result is used for these observations, after row state.
                if (!authoritativeTerminal || update.Phase != JobPhase.Complete ||
                    update.Report is not EncodeReport report || row.Media is not MediaInfo media)
                    return refresh;
                try
                {
                    row.PerformanceEvidence = CompletedRunEvidence.Json(media, report, tools?.Version, false);
                }
                catch (Exception)
                {
                    row.PerformanceEvidence = null;
                }
                if (!activeHardware && !activeAcceleratedVerification &&
                    row.Plan is Plan plan && row.Stamp is SourceStamp stamp)
                {
                    try
                    {
                        batchHistory.Record(new(row.Input, media, plan, activeThreads,
                            OutputScope(row, activeToolKey), report.Total, stamp));
                    }
                    catch (Exception)
                    {
                        System.Diagnostics.Debug.WriteLine("VANTA timing reference unavailable.");
                    }
                }
                return refresh;
            }
            // Every event still updates the row/ETA in order. Only a semantic
            // boundary refreshes the full queue immediately; the existing
            // one-second timer samples aggregate and selected detail progress.
            var progress = new UiProgress(update => Dispatcher.Invoke(() =>
            {
                if (ApplyUpdate(update))
                {
                    UpdateSummary();
                    RefreshBatchProgress();
                }
            }));
            var terminal=acceleratedVerification
                ?backend is null?await BatchEncoder.RunAcceleratedVerificationPreviewAsync(tools,jobs,parallel,progress,cts.Token,totalThreads)
                :await BatchEncoder.RunHardwareVerificationPreviewAsync(tools,jobs,backend,progress,cts.Token,overlap,resident,fast,autoResident)
                :backend is null?(overlapCpu?await BatchEncoder.RunOverlappedAsync(tools,jobs,progress,cts.Token,totalEncoderThreads:totalThreads,verificationTier:EffectiveTier()):await BatchEncoder.RunAsync(tools,jobs,parallel,progress,cts.Token,totalEncoderThreads:totalThreads,verificationTier:EffectiveTier()))
                :await BatchEncoder.RunHardwareTrialAsync(tools,jobs,backend,progress,cts.Token,overlap,resident,fast,autoResident);
            foreach(var result in terminal)ApplyUpdate(result, authoritativeTerminal: true);
        }
        catch(OperationCanceledException){}
        catch(Exception ex){MessageBox.Show(this,ex.Message,"VANTA");}
        finally
        {
            foreach(var r in ready)
                r.EndRun(cts.IsCancellationRequested);
            batchTimer.Stop();
            batchClock.Stop();
            var runTotals = BatchTotals.From(ready.Where(r => r.State == "Complete" && r.Report is not null).Select(r => r.Report!));
            lastRun = new RunSummary(
                ready.Length, ready.Count(r => r.State == "Complete"),
                ready.Count(r => r.State == "Failed"), ready.Count(r => r.State == "Canceled"),
                batchClock.Elapsed, runTotals.InputBytes, runTotals.OutputBytes, runTotals.JobTime);
            activeRun = null;
            activeHardware = false;
            activeAcceleratedVerification = false;
            BatchProgressCard.Visibility=Visibility.Collapsed;BatchProgressText.Text=BatchElapsedText.Text=BatchEtaText.Text="";
            current=null;SetBusy(false);
            CloseAfterCleanup();
        }
    }
    private sealed class UiProgress(Action<BatchUpdate> report):IProgress<BatchUpdate>{public void Report(BatchUpdate value)=>report(value);}
}