using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.IO;
using Vanta.App;
using Vanta.Core;

    static class DesktopSmoke
{
        static string ButtonLabel(Button b)=>b.Content is string text?text:(b.Content as StackPanel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text??"";
    private static void CheckBatchPresentationRefresh()
    {
        Check(BatchPresentationRefresh.RequiresImmediate(JobPhase.Queued, null,
            new BatchUpdate(0, "Preparing", null)), "Admission refreshes aggregate immediately");
        Check(!BatchPresentationRefresh.RequiresImmediate(JobPhase.Encoding, null,
            new BatchUpdate(0, "Encoding", .5)), "Same-phase sample is timer-driven");
        Check(BatchPresentationRefresh.RequiresImmediate(JobPhase.Encoding, null,
            new BatchUpdate(0, "Validating", null) { Verification = VerificationPhase.Timeline }),
            "Validation entry refreshes aggregate immediately");
        Check(BatchPresentationRefresh.RequiresImmediate(JobPhase.Validating, VerificationPhase.Timeline,
            new BatchUpdate(0, "Validating", null) { Verification = VerificationPhase.AudioIdentity }),
            "Verification subphase refreshes immediately");
        Check(!BatchPresentationRefresh.RequiresImmediate(JobPhase.Validating, VerificationPhase.Timeline,
            new BatchUpdate(0, "Validating", null)
            { Verification = VerificationPhase.Timeline, VideoFramesCompared = 256 }),
            "Frame count samples need no full queue scan");
        Check(BatchPresentationRefresh.RequiresImmediate(JobPhase.Canceling, null,
            new BatchUpdate(0, "Canceled", null)), "Cancellation settlement refreshes immediately");
        Check(BatchPresentationRefresh.RequiresImmediate(JobPhase.Complete, null,
            new BatchUpdate(0, "Complete", 1)), "Terminal reconciliation always refreshes");
    }

    private static void CheckWorkspacePlanning()
    {
        string root = Path.Combine(Path.GetTempPath(), "vanta-planning-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string input = Path.Combine(root, "clip.mp4");
            string reserved = Path.Combine(root, "clip_vanta.mp4");
            File.WriteAllBytes(input, [1, 2, 3]);
            File.WriteAllBytes(reserved, [4]);
            var media = new MediaInfo(1000, 2, 640, 360, 24, "h264", 0, 0);
            var plan = new Plan("Custom", "libx264", 360, 128000, 0, "veryfast", false);
            var row = new BatchWorkspaceRow(input, false)
            {
                Media = media, Stamp = SourceStamp.Capture(input), ManualPlan = plan
            };
            var completed = new BatchWorkspaceRow("prior.mp4", false)
            {
                State = "Complete", Output = reserved
            };
            void Replan(string? destination = null) =>
                BatchWorkspacePlanning.Replan([row, completed], ["libx264"],
                    "Balanced", null, "medium", destination);
            Replan();
            Check(row.CanBeginRun && row.Plan == plan &&
                row.Output == Path.Combine(root, "clip_vanta_2.mp4"),
                "Planning preserves explicit settings and occupied names");
            Replan(Path.Combine(root, "missing"));
            Check(row.Phase == JobPhase.Skipped && row.Plan is null && row.Output == "" &&
                row.Media == media && row.ManualPlan == plan && row.Stamp is not null,
                "An unavailable destination parks the row instead of failing it");
            // Restoring the folder returns the row to Ready without a reanalysis.
            Replan();
            Check(row.CanBeginRun && row.Output == Path.Combine(root, "clip_vanta_2.mp4"),
                "Restored destination returns the same row to ready");
            File.AppendAllText(input, "changed");
            Replan();
            Check(row.Phase == JobPhase.Failed && row.Media is null && row.Stamp is null &&
                row.Plan is null && row.ManualPlan is null && row.Output == "" &&
                completed.Phase == JobPhase.Complete && completed.Output == reserved &&
                File.ReadAllBytes(reserved).SequenceEqual(new byte[] {4}),
                "Changed source invalidates snapshot, not published sibling");
        }
        finally { Directory.Delete(root, true); }
    }

    private static void CheckWorkspaceRow()
    {
        var row = new BatchWorkspaceRow("source.mp4", false);
        bool rejected = false;
        try { row.BeginRun(null); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected && row.JobCancellation is null && row.Phase == JobPhase.Analyzing,
            "Incomplete row cannot allocate an admitted job token");
        var file = Path.GetTempFileName();
        try
        {
            var media = new MediaInfo(1000, 2, 640, 360, 24, "h264", 0, 0);
            var plan = new Plan("Custom", "libx264", 360, 128000, 0, "veryfast", false);
            var stamp = SourceStamp.Capture(file);
            row.Media = media;
            row.Stamp = stamp;
            row.Plan = row.ManualPlan = plan;
            row.Output = "destination.mp4";
            row.State = "Ready";
            row.PerformanceEvidence = "old";
            var job = row.BeginRun(null);
            Check(job.Input == row.Input && job.Output == row.Output && job.Plan == plan &&
                job.ExpectedSource == stamp && row.Phase == JobPhase.Queued &&
                row.PerformanceEvidence is null && job.JobCancellation.CanBeCanceled,
                "Admission freezes plan and source identity and clears old evidence");
            rejected = false;
            try { row.ResetForAnalysis(); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected && row.Phase == JobPhase.Queued && row.Media == media,
                "Active row cannot replace source metadata");
            row.JobCancellation!.Cancel();
            row.EndRun(batchCanceled: false);
            Check(row.Phase == JobPhase.Canceled && row.JobCancellation is null &&
                row.Eta is null && row.Media == media && row.ManualPlan == plan,
                "Row cancellation settles only this row and preserves retry inputs");
            row.State = "Ready";
            var retry = row.BeginRun(null);
            Check(!retry.JobCancellation.IsCancellationRequested && retry.JobCancellation != job.JobCancellation,
                "Retry creates a fresh cancellation lifetime");
            var report = new EncodeReport(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero,
                TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, 500, 1000);
            Check(row.ApplyRunUpdate(new BatchUpdate(0, "Preparing", null), TimeSpan.FromSeconds(1), false) &&
                row.AdmittedAt == TimeSpan.FromSeconds(1), "Row records admission");
            Check(row.ApplyRunUpdate(new BatchUpdate(0, "Encoding", .2), TimeSpan.FromSeconds(2), false) &&
                row.Phase == JobPhase.Encoding, "Row projects encoding progress");
            Check(row.ApplyRunUpdate(new BatchUpdate(0, "Validating", null), TimeSpan.FromSeconds(3), false) &&
                row.VerificationStartedAt == TimeSpan.FromSeconds(3), "Row records validation start");
            Check(!row.ApplyRunUpdate(new BatchUpdate(0, "Encoding", .8), TimeSpan.FromSeconds(4), false) &&
                row.Phase == JobPhase.Validating, "Late encoding cannot overwrite validation");
            row.JobCancellation!.Cancel();
            Check(!row.ApplyRunUpdate(new BatchUpdate(0, "Validating", null), TimeSpan.FromSeconds(5), false),
                "Cancellation suppresses advisory progress");
            Check(row.ApplyRunUpdate(new BatchUpdate(0, "Complete", 1, Report: report),
                TimeSpan.FromSeconds(6), true, authoritativeTerminal: true) && row.Report == report &&
                row.Eta is null && row.Remaining is null && row.Rate is null,
                "Authoritative completion wins cancellation and clears advisory ETA");
            Check(!row.ApplyRunUpdate(new BatchUpdate(0, "Canceled", null), TimeSpan.FromSeconds(7), true),
                "Late conflicting notification cannot replace completed report");
            row.EndRun(batchCanceled: true);
            Check(!row.ApplyRunUpdate(new BatchUpdate(0, "Failed", null), TimeSpan.FromSeconds(8), true,
                authoritativeTerminal: true), "Released run ignores further events");
            Check(row.Phase == JobPhase.Complete && row.Report == report && row.Output == "destination.mp4",
                "Late batch cancellation preserves a completed report");
            rejected = false;
            try { row.ResetForAnalysis(); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected && row.Report == report, "Completed row rejects direct reanalysis");
            var failed = new BatchWorkspaceRow("other.mp4", false)
            {
                Media = media, Stamp = stamp, Plan = plan, ManualPlan = plan,
                Output = "other output.mp4", State = "Ready"
            };
            failed.BeginRun(null);
            failed.EndRun(batchCanceled: false);
            Check(failed.Phase == JobPhase.Failed && failed.JobCancellation is null,
                "Missing terminal result is reconciled to failure");
            failed.ResetForAnalysis();
            Check(failed.Phase == JobPhase.Analyzing && failed.Media is null && failed.Stamp is null &&
                failed.Plan is null && failed.ManualPlan is null && failed.Output == "" &&
                failed.Report is null && failed.PerformanceEvidence is null,
                "Reanalysis discards previous source-specific state");
        }
        finally { File.Delete(file); }
    }

    [STAThread]
    public static void Main(string[] args)
    {
        // No Show/ShowDialog, clipboard, real user settings writes or external UI automation.
        // Construct real WPF controls and exercise routed events on an STA thread.
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        if(args.Contains("--media")){RunMediaWorkflow(app);return;}
        var identityRoot = Path.Combine(Path.GetTempPath(), "vanta-gpu-key-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(identityRoot);
        try
        {
            var encoderPath = Path.Combine(identityRoot, "ffmpeg.exe");
            var probePath = Path.Combine(identityRoot, "ffprobe.exe");
            File.WriteAllText(encoderPath, "encoder");
            File.WriteAllText(probePath, "probe");
            var identityTools = new Toolchain(encoderPath, probePath, ["libx264"]) { Version = "test" };
            var captured = GpuEvidenceIdentity.Capture(identityTools);
            Check(captured is not null && GpuEvidenceIdentity.Matches(captured, identityTools), "Stable GPU tool identity");
            Check(!GpuEvidenceIdentity.Matches(captured, identityTools with { Version = "different" }), "Version changes invalidate evidence");
            File.AppendAllText(encoderPath, "replacement");
            Check(!GpuEvidenceIdentity.Matches(captured, identityTools), "Same-path encoder replacement invalidates evidence");
            captured = GpuEvidenceIdentity.Capture(identityTools);
            File.SetLastWriteTimeUtc(probePath, File.GetLastWriteTimeUtc(probePath).AddMinutes(-5));
            Check(!GpuEvidenceIdentity.Matches(captured, identityTools), "Same-size probe timestamp change invalidates evidence");
            File.Delete(probePath);
            Check(GpuEvidenceIdentity.Capture(identityTools) is null && !GpuEvidenceIdentity.Matches(null, identityTools), "Missing tools cannot match absent evidence");
        }
        finally
        {
            Directory.Delete(identityRoot, true);
        }
        CheckWorkspaceRow();
        CheckWorkspacePlanning();
        CheckBatchPresentationRefresh();
        Check(UiLanguage.DevelopmentVersion == typeof(Plan).Assembly.GetName().Version?.ToString(3),
            "App and Core development version metadata agree");
        var workspace=Vanta.App.App.CreateWorkspace([],true,persistLanguage:false);
        Check(workspace is BatchWindow {IsPrimaryWorkspace:true}&&workspace.WindowStartupLocation==WindowStartupLocation.CenterScreen&&workspace.Title=="VANTA · 영상 압축","Normal startup uses one list workspace");
        Check(WorkspaceRoute.Select(true,"hevc_qsv",2)==new WorkspaceRoute("hevc_qsv",true,true)&&WorkspaceRoute.Select(true,"hevc_qsv",1)==new WorkspaceRoute("hevc_qsv",true,false)&&WorkspaceRoute.Select(true,null,3)==new WorkspaceRoute(null,true,false)&&WorkspaceRoute.Select(false,"hevc_qsv",3)==new WorkspaceRoute(null,false,false),"Primary route selection and bounded overlap");
        Check((string)Get<Button>(workspace,"StartButton").Content=="영상을 추가하세요"&&!Get<Button>(workspace,"StartButton").IsEnabled,"Primary workspace starts empty and explains next action");
        CheckLayout(workspace,"Summary","StartButton",720,580);
        CheckLayout(workspace,"Summary","AddButton",720,580);
        Check(Get<TextBlock>(workspace,"BatchHardwareStatus").Text.Contains("표시된 자동 경로"), "Unified GPU help matches primary action");
        foreach (string stage in new[] { "Preparing", "Encoding", "Encoding 12%", "Validating", "Waiting for encoder", "Waiting for validation", "Qualifying hardware", "Checking GPU path", "GPU resident selected", "GPU encoder selected", "Canceling" })
        {
            var phase = JobPhaseRules.FromStage(stage);
            Check(JobPhaseRules.IsRunning(phase) && JobPhaseRules.IsUnfinishedRun(phase) && !JobPhaseRules.IsSettled(phase),
                "Running phase classification: " + stage);
        }
        foreach (string stage in new[] { "Complete", "Failed", "Canceled" })
        {
            var phase = JobPhaseRules.FromStage(stage);
            Check(JobPhaseRules.IsSettled(phase) && !JobPhaseRules.IsRunning(phase) && !JobPhaseRules.IsUnfinishedRun(phase),
                "Terminal phase classification: " + stage);
        }
        Check(JobPhaseRules.IsUnfinishedRun(JobPhaseRules.FromStage("Queued")) &&
            !JobPhaseRules.IsRunning(JobPhaseRules.FromStage("Queued")) &&
            !JobPhaseRules.IsSettled(JobPhaseRules.FromStage("Queued")), "Queued is unfinished, not active");
        foreach (string stage in new[] { "Ready", "Analyzing", "Skipped" })
        {
            var phase = JobPhaseRules.FromStage(stage);
            Check(!JobPhaseRules.IsUnfinishedRun(phase) && !JobPhaseRules.IsSettled(phase),
                "Non-admitted phase classification: " + stage);
        }
        Check(new EncodeProgress("Encoding 12%", 0.12).Phase == JobPhase.Encoding &&
            new EncodeProgress("Complete", 1).DisplayPercent == 100 &&
            new BatchUpdate(0, "Validating", null).Phase == JobPhase.Validating &&
            JobPhaseRules.FromStage("압축 중") == JobPhase.Unknown &&
            JobPhaseRules.FromStage(null) == JobPhase.Unknown,
            "Typed progress phases are independent of localized display strings");
        Check(!Get<Button>(workspace,"CopyPerformanceButton").IsEnabled,"Empty workspace has no performance evidence");
        Check(!Get<Button>(workspace,"CancelSelectedButton").IsEnabled,"No per-job cancel before a run");
        var legacy=Vanta.App.App.CreateWorkspace(["--single"],false,persistLanguage:false);
        Check(legacy is MainWindow,"Explicit legacy single compatibility path");
        // An unknown option is never handed to intake as a file path.
        var optionOnly=Vanta.App.App.CreateWorkspace(["--unknown","--help"],false,persistLanguage:false);
        var optionPaths=typeof(BatchWindow).GetField("initial",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(optionOnly) as string[];
        Check(optionOnly is BatchWindow&&optionPaths is {Length:0},"Unknown options are not queued as paths");
        var suggestionRoot = Path.Combine(Path.GetTempPath(), "vanta-suggest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(suggestionRoot);
        try
        {
            var suggestionInput = Path.Combine(suggestionRoot, "clip.mp4");
            Check(MainWindow.SuggestedOutputFileName(suggestionInput) == "clip_vanta.mp4",
                "Normal save suggestion keeps the collision-safe output name");
            Check(MainWindow.SuggestedOutputFileName(Path.Combine(suggestionRoot, "missing", "clip.mp4")) == "clip.mp4",
                "A failed suggestion still opens the save dialog with the source name");
        }
        finally { Directory.Delete(suggestionRoot, true); }
        workspace.Close();legacy.Close();optionOnly!.Close();
        var main=new MainWindow(false);
        Check(!Get<Button>(main,"EncodeButton").IsEnabled,"No encode before source");
        Check(Get<Button>(main,"GuidedGpuButton").Visibility==Visibility.Collapsed&&main.GuidedBackend() is null,"No untested shortcut");
        var mockReport=new EncodeReport(TimeSpan.Zero,TimeSpan.Zero,TimeSpan.Zero,TimeSpan.Zero,TimeSpan.Zero,TimeSpan.Zero,TimeSpan.Zero,TimeSpan.Zero,1,2){HardwareEncoder="h264_qsv",ResidentQualification="Timed out",HardwareQualification=TimeSpan.FromSeconds(5)};
        Check(UiLanguage.HardwarePath(false,mockReport).Contains("CPU decode + GPU encode")&&UiLanguage.HardwarePath(true,mockReport).Contains("시간 초과"),"Actual GPU route and reason are localized");
        Check(UiLanguage.HardwarePath(false,mockReport with{GpuResident=true,ResidentQualification="Sample passed"}).Contains("GPU decode + encode"),"Resident result label");
        Check(Get<TextBlock>(main,"GpuChoiceGuide").Text.Contains("Open a video"),"GPU guidance starts with source selection");
        Check(!Get<Expander>(main,"AdvancedOptions").IsExpanded&&!Get<Expander>(main,"HardwareOptions").IsExpanded&&!Get<Expander>(main,"ResearchOptions").IsExpanded,"Advanced and research paths are initially collapsed");
        Check(!Get<Button>(main,"ResetPlanButton").IsEnabled,"No reset before source");
        Check(Get<TextBlock>(main,"HardwareHelp").Text.Contains("Open a video"),"Disabled GPU explains next action");
        Check(!Get<Button>(main,"HardwareTrialButton").IsEnabled&&Get<ComboBox>(main,"HardwareBox").SelectedIndex==-1,"No automatic hardware path");
        Check(!Get<Button>(main,"HardwareBenchButton").IsEnabled,"Benchmark requires explicit backend");
        Get<ComboBox>(main,"HardwareBox").SelectedItem="hevc_nvenc";Check(Get<Button>(main,"HardwareBenchButton").IsEnabled,"Synthetic benchmark does not need user source");Get<ComboBox>(main,"HardwareBox").SelectedIndex=-1;
        Check(Get<TextBlock>(main,"ActivePlanSummary").Visibility==Visibility.Collapsed,"No applied settings before source");
        Check(Get<FrameworkElement>(main,"ProgressCard").Visibility==Visibility.Collapsed&&Get<TextBlock>(main,"EtaText").Text==""&&Get<TextBlock>(main,"ThroughputText").Text=="","No stale ETA or speed on startup");
        Check(!Get<Button>(main,"CopyPerformanceButton").IsEnabled&&main.CompletedPerformanceEvidence is null&&!Get<Button>(main,"ResultFolderButton").IsEnabled&&!Get<Button>(main,"CopyResultButton").IsEnabled&&!Get<Button>(main,"PlayResultButton").IsEnabled&&Get<TextBlock>(main,"ResultSummary").Visibility==Visibility.Collapsed,"No result before successful encode");
        Check(Get<CheckBox>(main,"SplitBox").IsChecked!=true,"Split disabled initially");
        var media=new MediaInfo(10_000_000,60,1920,1080,30,"h264",0,0);
        var dialog=new BatchPlanDialog(media,["libx264","libx265"],new Plan("Custom","libx264",720,300_000,0,"fast",false));
        var apply=Get<Button>(dialog,"ApplyButton");
        Check(apply.IsEnabled,"Valid initial individual plan");
        Get<TextBox>(dialog,"HeightBox").Text="721";
        Check(!apply.IsEnabled,"Invalid odd height disables apply");
        Get<TextBox>(dialog,"HeightBox").Text="720";
        Check(apply.IsEnabled,"Corrected height enables apply");
        Get<TextBox>(dialog,"RateBox").Text="invalid";
        Check(!apply.IsEnabled,"Invalid bitrate disables apply");
        Get<TextBox>(dialog,"RateBox").Text="500";
        Check(apply.IsEnabled,"Valid bitrate enables apply");
        Get<TextBox>(dialog,"RateBox").Text="500.0001";
        Check(!apply.IsEnabled,"Fractional-bit bitrate rejected");
        Get<TextBox>(dialog,"RateBox").Text="500.001";
        Check(apply.IsEnabled,"Exact single-bit resolution accepted");
        var targetEditor=Get<TextBox>(dialog,"TargetBox");
        var targetApply=Get<Button>(dialog,"TargetApplyButton");
        var oldRate=Get<TextBox>(dialog,"RateBox").Text;
        targetEditor.Text="invalid";
        Check(!apply.IsEnabled,"Unapplied target blocks stale plan");
        targetApply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(!apply.IsEnabled&&Get<TextBox>(dialog,"RateBox").Text==oldRate,"Invalid target cannot replace or apply prior plan");
        apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(dialog.Result is null,"Routed apply cannot bypass invalid target");
        targetEditor.Text="5";
        targetApply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(apply.IsEnabled&&targetEditor.Text=="5","Valid target enables apply");
        targetEditor.Text="6";
        Check(!apply.IsEnabled,"Edited target must be applied again");
        targetEditor.Clear();
        Check(apply.IsEnabled,"Clear target restores current bitrate");
        targetEditor.Text="5";
        Get<TextBox>(dialog,"RateBox").Text="600";
        Check(Get<TextBox>(dialog,"TargetBox").Text=="","Manual edit clears stale target");
        Get<ComboBox>(dialog,"HeightChoicesBox").SelectedItem=480;
        Check(Get<TextBox>(dialog,"HeightBox").Text=="480","Quick height updates actual editor");
        Get<ComboBox>(dialog,"RateChoicesBox").SelectedItem="500";
        Check(Get<TextBox>(dialog,"RateBox").Text=="500","Quick rate updates actual editor");
        Get<Button>(dialog,"MoreCompressionButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(Get<TextBox>(dialog,"RateBox").Text=="375","More compression changes only budget");
        Get<TextBox>(dialog,"RateBox").Text="64";
        Check(!Get<Button>(dialog,"MoreCompressionButton").IsEnabled,"More compression stops at minimum");
        Check(Get<ListBox>(main,"Plans").ItemTemplate is not null,"Recommendation tiles expose separate fields");
        var batch=new BatchWindow();
        Check(!Get<Expander>(batch,"BatchAdvancedOptions").IsExpanded&&!Get<Expander>(batch,"BatchHardwareOptions").IsExpanded,"Batch advanced paths initially collapsed");
        Check(Get<Button>(batch,"BatchGuidedGpuButton").Visibility==Visibility.Collapsed&&batch.GuidedBackend() is null,"Empty batch never recommends a GPU");
        Check(!Get<Button>(batch,"EditPlanButton").IsEnabled&&!Get<Button>(batch,"RemoveButton").IsEnabled&&!Get<Button>(batch,"OpenResultButton").IsEnabled&&!Get<Button>(batch,"StartButton").IsEnabled,"Empty queue disables row actions and encoding");
        Check(!Get<Button>(batch,"QueueFirstButton").IsEnabled&&!Get<Button>(batch,"QueueUpButton").IsEnabled&&!Get<Button>(batch,"QueueDownButton").IsEnabled&&!Get<DataGrid>(batch,"Queue").CanUserSortColumns,"Empty queue and display order guard");
        Check(Get<TextBlock>(batch,"SelectedVideoText").Text=="No video selected","Selection is explicit");
        Check(Get<Expander>(batch,"SelectedDetailsExpander").Visibility==Visibility.Collapsed,
            "No selected video means no details");
        Check(!Get<Button>(batch,"ClearCompletedButton").IsEnabled,"Empty queue cannot clear completed rows");
        Check(!Get<Button>(batch,"RetryAllButton").IsEnabled,"Empty queue cannot prepare retries");
        Check(!Get<Button>(batch,"ReanalyzeButton").IsEnabled,"Empty queue cannot reanalyze");
        Check(UiLanguage.SizeExpansion(false, 100, 101, estimated: true).Contains("budget") &&
            UiLanguage.SizeExpansion(true, 100, 101, estimated: false).Contains("출력이 원본보다 큼") &&
            UiLanguage.SizeExpansion(false, 100, 100, estimated: false) == "" &&
            UiLanguage.SizeExpansion(true, 100, 99, estimated: true) == "" &&
            UiLanguage.SizeExpansion(false, 0, 100, estimated: false) == "" &&
            UiLanguage.SizeExpansion(false, 100, double.NaN, estimated: true) == "",
            "Actual and estimated size expansion are distinct, with safe bounds");
        var language=Get<ComboBox>(main,"LanguageBox");
        var beforeThreads=Get<ComboBox>(main,"ThreadsBox").SelectedIndex;
        language.SelectedIndex=1;
        Check(ButtonLabel(Get<Button>(main,"OpenButton"))=="영상 열기… (여러 개 가능)","Korean main captions");
        Check(Get<ComboBox>(main,"ThreadsBox").SelectedIndex==beforeThreads&&!Get<Button>(main,"EncodeButton").IsEnabled,"Language switch preserves idle state and thread choice");
        language.SelectedIndex=0;
        Check(ButtonLabel(Get<Button>(main,"OpenButton"))=="Open videos… (one or many)","English main captions restored");
        var koreanBatch=new BatchWindow(korean:true);
        Check(Get<TextBlock>(koreanBatch,"Summary").Text.Contains("영상 0개 · 준비 0"),"Korean queue summary");
        Check((string)Get<Button>(koreanBatch,"StartButton").Content=="CPU 일괄 압축 시작","Batch has distinct primary action");
        Check((string)Get<ComboBox>(koreanBatch,"SharedPresetBox").SelectedValue=="medium"||PlanRules.Presets.Contains((string)Get<ComboBox>(koreanBatch,"SharedPresetBox").SelectedValue),"Shared speed is valid");
        Check(ButtonLabel(Get<Button>(koreanBatch,"AddButton"))=="영상 추가…"&&!Get<Button>(koreanBatch,"StartButton").IsEnabled,"Korean batch labels and idle gate");
        Check((string)Get<DataGrid>(koreanBatch,"Queue").Columns[0].Header=="원본","Korean grid header");
        // Settings panel: labelled, default-off, and its hardware default is not auto-selected.
        Check((string)Get<Expander>(koreanBatch,"SettingsExpander").Header=="설정","Korean settings panel header");
        Check(Get<CheckBox>(koreanBatch,"OverlapBox").IsChecked==false&&Get<CheckBox>(koreanBatch,"HardwareDefaultBox").IsChecked==false,"Settings default off");
        Check(Get<CheckBox>(koreanBatch,"HardwareDefaultBox").Content is string hw&&hw.Contains("GPU"),"Hardware default states GPU is never auto-chosen");
        Check(Get<Button>(koreanBatch,"FixedFolderClearButton").IsEnabled==false,"Fixed folder clear is off without a fixed folder");
        Check(Get<TextBlock>(koreanBatch,"FixedFolderText").Text.Contains("고정 폴더 없음"),"Korean fixed folder state");
        // Shared tokens resolve through the merged theme dictionaries (no App.xaml in this host).
        Check(koreanBatch.TryFindResource("IconRetry") is System.Windows.Media.Geometry&&koreanBatch.TryFindResource("IconTrash") is System.Windows.Media.Geometry,"Icon geometries resolve");
        Check(koreanBatch.TryFindResource("SpaceLg") is Thickness&&koreanBatch.TryFindResource("VantaFocusRing") is Style,"Spacing and focus ring tokens resolve");
        Check(koreanBatch.TryFindResource(typeof(CheckBox)) is Style&&koreanBatch.TryFindResource(typeof(TextBox)) is Style&&koreanBatch.TryFindResource(typeof(ComboBox)) is Style,"Field and check control styles resolve");
        Check(Get<Button>(koreanBatch,"StartButton").Style is Style,"Primary action style applied");
        // Icon-bearing buttons keep their Korean labels.
        Check(ButtonLabel(Get<Button>(koreanBatch,"RetryAllButton")).Length>0&&ButtonLabel(Get<Button>(koreanBatch,"ClearButton")).Length>0,"Icon buttons keep visible labels");
        // Drop zone: accepting by default, with the empty-state hint.
        Check(Get<Border>(koreanBatch,"EmptyDropZone").Visibility==Visibility.Visible&&Get<TextBlock>(koreanBatch,"EmptyDropText").Text.Contains("끌어다"),"Empty drop zone shows the accepting state");
        Get<ComboBox>(koreanBatch,"LanguageBox").SelectedIndex=0;
        Check((string)Get<DataGrid>(koreanBatch,"Queue").Columns[0].Header=="Source","Grid header follows live language");
        Get<ComboBox>(koreanBatch,"LanguageBox").SelectedIndex=1;
        Check(System.Windows.Automation.AutomationProperties.GetName(Get<ComboBox>(koreanBatch,"SharedPresetBox"))=="공통 압축 속도","Localized accessible field name");
        Check(UiLanguage.Preset(true,"medium")=="균형"&&UiLanguage.Preset(true,"veryfast")=="매우 빠르게"&&UiLanguage.Preset(true,"superfast")=="초고속","Korean speed labels");
        var koreanDialog=new BatchPlanDialog(media,["libx264"],new Plan("Custom","libx264",720,300_000,0,"fast",false),true);
        Check((string)Get<Button>(koreanDialog,"ApplyButton").Content=="설정 적용"&&Get<Button>(koreanDialog,"ApplyButton").IsEnabled,"Korean individual editor");
        CheckLayout(main,"Status","EncodeButton",560,480);
        CheckLayout(main,"Status","LanguageBox",560,480);
        CheckLayout(koreanBatch,"Summary","StartButton",720,580);
        CheckLayout(batch,"Summary","StartButton",720,580);
        Get<Expander>(batch,"BatchAdvancedOptions").IsExpanded=true;Get<Expander>(batch,"BatchHardwareOptions").IsExpanded=true;
        CheckLayout(batch,"Summary","StartButton",720,580);
        CheckLayout(batch,"Summary","CancelButton",720,580);
        koreanDialog.Close();koreanBatch.Close();batch.Close();dialog.Close();main.Close();app.Shutdown();
        Console.WriteLine("WPF construction and individual editor routed-event smoke passed.");
    }
    private static void RunMediaWorkflow(Application app)
    {
        var dispatcher=Dispatcher.CurrentDispatcher;
        var frame=new DispatcherFrame();
        var task=dispatcher.InvokeAsync(async ()=>await MediaWorkflow()).Task.Unwrap();
        _=task.ContinueWith(_=>dispatcher.BeginInvoke(new Action(()=>frame.Continue=false)),TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
        app.Shutdown();
        Console.WriteLine("Real media load, loaded-language state, verified output and collision UI workflow passed.");
    }
    private static async Task MediaWorkflow()
    {
        var root=Path.Combine(Path.GetTempPath(),"VANTA-desktop-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var main=new MainWindow(false);
        try
        {
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var tools=await Toolchain.DiscoverAsync(deadline.Token);
            var source=Path.Combine(root,"source clip.mp4");
            var output=Path.Combine(root,"output clip.mp4");
            var fixture=await ProcessRunner.RunAsync(tools.Ffmpeg,["-v","error","-nostdin","-n","-f","lavfi","-i","testsrc2=s=640x360:r=30:d=3","-c:v","libx264","-crf","18","-threads","2","-pix_fmt","yuv420p",source],deadline.Token);
            Check(fixture.ExitCode==0&&File.Exists(source),"Actual desktop fixture");
            // Deterministic pending diagnostic: CPU remains available, settings stay editable,
            // cancel/join before the real encoder starts. No physical GPU required.
            var started=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var stopped=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var autoMain=new MainWindow(false,automaticGpuCheck:true,diagnostic:async (_,_,token)=>
            {
                started.TrySetResult(true);
                try{await Task.Delay(Timeout.Infinite,token);return Array.Empty<EncoderDiagnostic>();}
                finally{stopped.TrySetResult(true);}
            });
            try
            {
                await autoMain.LoadAsync(source);await started.Task.WaitAsync(deadline.Token);
                Check(autoMain.AutoGpuPending&&Get<Button>(autoMain,"EncodeButton").IsEnabled&&Get<ComboBox>(autoMain,"CodecBox").IsEnabled,"CPU and settings stay available during automatic GPU discovery");
                Check(Get<TextBlock>(autoMain,"GpuChoiceGuide").Text.Contains("CPU compression is ready now"),"Nonblocking GPU discovery guidance");
                string autoOut=Path.Combine(root,"auto-discovery-cpu.mp4");
                await autoMain.EncodeToAsync(autoOut);
                Check(stopped.Task.IsCompleted&&!autoMain.AutoGpuPending&&File.Exists(autoOut),"CPU encode cancels and joins discovery before publishing");
            }
            finally{await autoMain.StopAutoGpuAsync();autoMain.Close();}
            await main.LoadAsync(source);
            var plans=Get<ListBox>(main,"Plans");
            var height=Get<TextBox>(main,"HeightBox");
            var rate=Get<TextBox>(main,"RateBox");
            var language=Get<ComboBox>(main,"LanguageBox");
            var codec=Get<ComboBox>(main,"CodecBox");
            var threads=Get<ComboBox>(main,"ThreadsBox");
            var target=Get<TextBox>(main,"TargetBox");
            var split=Get<CheckBox>(main,"SplitBox");
            var encode=Get<Button>(main,"EncodeButton");
            Check(plans.Items.Count>0&&encode.IsEnabled,"Real source yields a usable plan");
            var singlePreview=Get<Button>(main,"VerificationPreviewButton");
            Check(singlePreview.IsEnabled,"Valid single plan enables explicit verification preview");
            split.IsChecked=true;Check(!singlePreview.IsEnabled,"Split excludes single verification preview");split.IsChecked=false;Check(singlePreview.IsEnabled,"Continuous plan restores preview");
            Check(Get<TextBlock>(main,"PlanSelectionText").Text.Contains("Selected:")&&Get<Button>(main,"ResetPlanButton").IsEnabled,"Default plan is identified");
            var defaultCodec=codec.SelectedItem;var defaultHeight=height.Text;var defaultRate=rate.Text;
            codec.SelectedItem=(string)defaultCodec! =="libx265"?"libx264":"libx265";
            Check(Get<TextBlock>(main,"PlanSelectionText").Text.Contains("Custom settings"),"Codec change is neutral custom state");
            Get<Button>(main,"ResetPlanButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Equals(codec.SelectedItem,defaultCodec)&&height.Text==defaultHeight&&rate.Text==defaultRate&&plans.SelectedIndex>=0&&encode.IsEnabled,"Reset restores default plan");
            var speed=Get<Button>(main,"SpeedFirstButton");
            var oldHeight=height.Text;var oldRate=rate.Text;
            split.IsChecked=true;
            Check(speed.IsEnabled,"Speed shortcut available");
            speed.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(codec.SelectedItem as string=="libx264"&&Get<ComboBox>(main,"PresetBox").SelectedValue as string=="veryfast"&&height.Text==oldHeight&&rate.Text==oldRate&&split.IsChecked==false&&plans.SelectedIndex==-1&&encode.IsEnabled,"Speed shortcut changes only codec/preset and clears split");
            var fastHevc=Get<Button>(main,"FastHevcButton");
            Check(fastHevc.IsEnabled,"HEVC speed path available");
            fastHevc.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(codec.SelectedItem as string=="libx265"&&Get<ComboBox>(main,"PresetBox").SelectedValue as string=="veryfast"&&height.Text==oldHeight&&rate.Text==oldRate&&encode.IsEnabled,"HEVC shortcut retains rate and dimensions");
            var hardware=Get<ComboBox>(main,"HardwareBox");var hardwareTrial=Get<Button>(main,"HardwareTrialButton");var gpuPreview=Get<Button>(main,"GpuVerificationPreviewButton");
            hardware.SelectedItem="h264_nvenc";Check(!gpuPreview.IsEnabled&&!hardwareTrial.IsEnabled&&Get<TextBlock>(main,"HardwareHelp").Text.Contains("same H.264 or HEVC"),"Mismatched hardware family disabled with next action");
            hardware.SelectedItem="hevc_nvenc";Check(hardwareTrial.IsEnabled&&gpuPreview.IsEnabled,"Matching explicit device and combined verification choices available");
            var residentTrial=Get<Button>(main,"ResidentTrialButton");Check(residentTrial.IsEnabled,"Matching NVIDIA resident trial available");
            var fastHardware=Get<CheckBox>(main,"HardwareFastBox");Check(fastHardware.IsEnabled,"NVIDIA P1 is explicit");fastHardware.IsChecked=true;
            hardware.SelectedItem="hevc_qsv";Check(hardwareTrial.IsEnabled&&residentTrial.IsEnabled&&fastHardware.IsEnabled,"QSV resident and explicit Intel speed preset");
            fastHardware.IsChecked=false;hardware.SelectedItem="hevc_nvenc";
            var guided=Get<Button>(main,"GuidedGpuButton");
            main.SetDeviceEvidence([new("hevc_qsv","Sample passed","synthetic test control"),new("hevc_nvenc","Failed","test control")]);
            Check(guided.IsEnabled&&guided.Visibility==Visibility.Visible&&main.GuidedBackend()=="hevc_qsv","Unique qualified matching GPU exposed independently of manual selection");
            Check(Get<TextBlock>(main,"GpuChoiceGuide").Text.Contains("Intel Quick Sync")&&Get<TextBlock>(main,"GpuChoiceGuide").Text.Contains("unknown"),"Unique tested device is identified without claiming speed");
            CheckLayout(main,"Status","GuidedGpuButton",560,480);
            main.SetDeviceEvidence([new("hevc_qsv","Sample passed","control"),new("hevc_nvenc","Sample passed","control")]);
            Check(main.GuidedBackend() is null&&!guided.IsEnabled,"No arbitrary choice among multiple qualified devices");
            Check(Get<TextBlock>(main,"GpuChoiceGuide").Text.Contains("More than one matching GPU")&&Get<TextBlock>(main,"GpuChoiceGuide").Text.Contains("NVIDIA"),"Multiple-device guidance explains explicit choice");
            main.SetDeviceEvidence([new("hevc_qsv","Sample passed","control")]);
            split.IsChecked=true;Check(!guided.IsEnabled&&Get<TextBlock>(main,"GpuChoiceGuide").Text.Contains("split encoding"),"Guided GPU cannot bypass split and explains correction");split.IsChecked=false;Check(guided.IsEnabled,"Valid settings restore shortcut");
            main.SetDeviceEvidence([new("h264_qsv","Sample passed","control")]);
            Check(!guided.IsEnabled&&Get<TextBlock>(main,"GpuChoiceGuide").Text.Contains("do not match the current codec"),"Passed device with wrong codec explains correction");
            main.SetDeviceEvidence([]);Check(!guided.IsEnabled&&Get<TextBlock>(main,"GpuChoiceGuide").Text.Contains("No passed GPU test"),"Cleared evidence disables shortcut and gives next step");
            split.IsChecked=true;Check(!hardwareTrial.IsEnabled&&!gpuPreview.IsEnabled,"Split excludes hardware trials");split.IsChecked=false;
            threads.SelectedIndex=1;Check(!hardwareTrial.IsEnabled&&!gpuPreview.IsEnabled,"Manual thread budget excludes device trials");threads.SelectedIndex=0;
            target.Text="invalid";Check(!gpuPreview.IsEnabled&&!hardwareTrial.IsEnabled&&!residentTrial.IsEnabled&&Get<Expander>(main,"AdvancedOptions").IsExpanded,"Pending target excludes hardware trial and reveals correction");
            await main.EncodeToAsync(Path.Combine(root,"blocked-hardware.mp4"),"hevc_nvenc");
            Check(!File.Exists(Path.Combine(root,"blocked-hardware.mp4")),"Invalid target cannot launch hardware trial");
            await main.EncodeToAsync(Path.Combine(root,"blocked-gpu-preview.mp4"),"hevc_nvenc",autoResident:true,acceleratedVerification:true);
            Check(!File.Exists(Path.Combine(root,"blocked-gpu-preview.mp4")),"Invalid target cannot launch GPU verification preview");
            Check(!fastHevc.IsEnabled,"Pending target disables HEVC speed shortcut");
            Check(!speed.IsEnabled,"Pending target disables speed shortcut");
            speed.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(target.Text=="invalid"&&!encode.IsEnabled,"Speed shortcut cannot bypass target gate");
            target.Clear();
            plans.SelectedIndex=0;
            var planIndex=plans.SelectedIndex;
            var originalHeight=height.Text;var originalRate=rate.Text;
            language.SelectedIndex=1;
            Check(plans.SelectedIndex==planIndex&&height.Text==originalHeight&&rate.Text==originalRate&&encode.IsEnabled,"Selected recommendation survives localization");
            codec.SelectedItem="libx264";height.Text="360";rate.Text="250.001";
            threads.SelectedIndex=1;target.Text="0.1";split.IsChecked=true;
            language.SelectedIndex=0;
            Check(plans.SelectedIndex==-1&&height.Text=="360"&&rate.Text=="250.001"&&codec.SelectedItem as string=="libx264"&&threads.SelectedIndex==1&&target.Text=="0.1"&&split.IsChecked==true&&!encode.IsEnabled,"Manual settings and unapplied target gate survive localization");
            target.Text="invalid";
            Get<Button>(main,"TargetApplyButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!encode.IsEnabled&&rate.Text=="250.001","Invalid target blocks old plan");
            var rejectedOutput=Path.Combine(root,"invalid target.mp4");
            await main.EncodeToAsync(rejectedOutput);
            Check(!File.Exists(rejectedOutput),"Invalid target cannot encode even through shared entry point");
            Check(!singlePreview.IsEnabled,"Pending target disables single preview");
            await main.EncodeToAsync(rejectedOutput,acceleratedVerification:true);
            Check(!File.Exists(rejectedOutput),"Invalid target cannot start preview through direct call");
            language.SelectedIndex=1;
            Check(!encode.IsEnabled,"Language cannot revive stale target");
            target.Clear();
            Check(encode.IsEnabled,"Clearing target restores encoding");
            language.SelectedIndex=0;
            split.IsChecked=false;
            Check(Get<TextBlock>(main,"ActivePlanSummary").Visibility==Visibility.Visible&&Get<TextBlock>(main,"ActivePlanSummary").Text.Contains("H.264")&&Get<TextBlock>(main,"ActivePlanSummary").Text.Contains("kbps"),"Applied plan visible near save command");
            // A typed non-MP4 save name is refused before any encode work.
            var nonMp4=Path.Combine(root,"not a video.bat");
            await main.EncodeToAsync(nonMp4);
            Check(!File.Exists(nonMp4)&&Get<TextBlock>(main,"Status").Text.Contains(".mp4"),
                "A non-MP4 output name is refused before encoding");
            var before=await File.ReadAllBytesAsync(source);
            var encodingTask=main.EncodeToAsync(output);
            Check(language.IsEnabled&&!encode.IsEnabled,"Language available during single encode");
            Check(Get<FrameworkElement>(main,"ProgressCard").Visibility==Visibility.Visible&&Get<TextBlock>(main,"ElapsedText").Text.StartsWith("Elapsed:"),"Live progress card at encode start");
            language.SelectedIndex=1;
            Check((string)encode.Content=="CPU로 압축 및 저장…"&&Get<ComboBox>(main,"PresetBox").SelectedValue is string&&!encode.IsEnabled,"Active encode settings preserved on language switch");
            await encodingTask;
            language.SelectedIndex=0;
            Check(Get<FrameworkElement>(main,"ProgressCard").Visibility==Visibility.Collapsed&&Get<TextBlock>(main,"EtaText").Text==""&&Get<TextBlock>(main,"ThroughputText").Text==""&&Get<TextBlock>(main,"PreflightEta").Text.Contains("Previous same-setting total"),"Live ETA cleared and same-setting total retained");
            Check(File.Exists(output)&&Get<Button>(main,"ResultFolderButton").IsEnabled&&Get<Button>(main,"CopyResultButton").IsEnabled&&Get<TextBlock>(main,"ResultPath").Text==output&&encode.IsEnabled,"Validated output reaches real desktop controls");
            Check(Get<Button>(main,"CopyPerformanceButton").IsEnabled&&main.CompletedPerformanceEvidence is not null,"Completed performance evidence available");
            using(var evidence=System.Text.Json.JsonDocument.Parse(main.CompletedPerformanceEvidence!))
            {
                var data=evidence.RootElement;
                Check(data.GetProperty("ffmpegVersion").ValueKind==System.Text.Json.JsonValueKind.String&&!data.GetProperty("execution").GetProperty("singleDecodeValidation").GetBoolean(),"Ordinary evidence reflects actual route and discovered version");
                Check(!main.CompletedPerformanceEvidence!.Contains(System.IO.Path.GetFileName(source))&&!main.CompletedPerformanceEvidence.Contains(System.IO.Path.GetFileName(output)),"Evidence omits source and output names");
            }
            Check(Get<Button>(main,"PlayResultButton").IsEnabled&&Get<TextBlock>(main,"ResultSummary").Text.Contains("actual savings")&&Get<TextBlock>(main,"ResultSummary").Text.Contains("encoding")&&Get<TextBlock>(main,"ResultSummary").Text.Contains("libx264"),"Playable output and persistent actual summary");
            var outputBytes=await File.ReadAllBytesAsync(output);
            await main.EncodeToAsync(output);
            Check((await File.ReadAllBytesAsync(output)).SequenceEqual(outputBytes),"Existing output remains unchanged");
            Check((await File.ReadAllBytesAsync(source)).SequenceEqual(before),"Source bytes remain unchanged");
            Check(!Directory.EnumerateFileSystemEntries(root,".vanta-*").Any(),"Desktop workflow leaves no temporary files");
            language.SelectedIndex=1;
            Check(Get<TextBlock>(main,"ResultPath").Text==output&&Get<Button>(main,"ResultFolderButton").IsEnabled,"Completed result survives localization");
            Check((string)encode.Content=="CPU로 압축 및 저장…","Single action is a save command");
            Check(Get<TextBlock>(main,"ResultSummary").Text.Contains("실제 절감률")&&(string)Get<Button>(main,"PlayResultButton").Content=="결과 재생","Persistent result localizes after unrelated status changes");
            var second=Path.Combine(root,"second source.mp4");File.Copy(source,second);
            var batchHistory=new TimingHistory();
            var gpuResult=new TaskCompletionSource<IReadOnlyList<EncoderDiagnostic>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var batch=new BatchWindow(korean:true,sessionHistory:batchHistory,automaticGpuCheck:true,diagnostic:(_,_,token)=>gpuResult.Task.WaitAsync(token));
            try
            {
                Get<ComboBox>(batch,"SharedPresetBox").SelectedValue="veryfast";
                Get<ComboBox>(batch,"ParallelBox").SelectedItem=2;
                Get<ComboBox>(batch,"ThreadsBox").SelectedIndex=0;
                await batch.AddAsync([source, second, source, Path.Combine(root, ".", Path.GetFileName(second))]);
                var intakeQueue = Get<DataGrid>(batch, "Queue");
                Check(intakeQueue.Items.Count == 2 &&
                    ((BatchWorkspaceRow)intakeQueue.Items[0]).Input == source &&
                    ((BatchWorkspaceRow)intakeQueue.Items[1]).Input == second,
                    "Duplicate paths in an intake preserve only the first occurrence and queue order");
                var firstIntakeRow = (BatchWorkspaceRow)intakeQueue.Items[0];
                int planningRefreshes = 0;
                firstIntakeRow.PropertyChanged += (_, _) => planningRefreshes++;
                await batch.AddAsync([source, second, source]);
                Check(intakeQueue.Items.Count == 2 && firstIntakeRow.CanBeginRun &&
                    planningRefreshes == 1,
                    "Duplicate-only intake revalidates existing rows in one planning pass");
                Check(ReferenceEquals(Get<DataGrid>(batch,"Queue").SelectedItem,Get<DataGrid>(batch,"Queue").Items[0])
                    &&Get<Button>(batch,"EditPlanButton").IsEnabled,"First intake selects a ready row for immediate editing");
                // An illegible entry and an unknown option must not discard the
                // rest of the intake or enter the queue as a path.
                var intakeValidOne = Path.Combine(root, "intake valid one.mp4");
                var intakeValidTwo = Path.Combine(root, "intake valid two.mp4");
                File.Copy(source, intakeValidOne);
                File.Copy(source, intakeValidTwo);
                int claimed = intakeQueue.Items.Count;
                await batch.AddAsync(["--help", "bad\0one.mp4", "bad\0two.mp4", intakeValidOne, intakeValidTwo]);
                Check(intakeQueue.Items.Count == claimed + 2 &&
                    ((BatchWorkspaceRow)intakeQueue.Items[claimed]).State == "Ready" &&
                    ((BatchWorkspaceRow)intakeQueue.Items[claimed + 1]).State == "Ready" &&
                    Get<TextBlock>(batch, "Summary").Text.Contains("2개 항목은 경로를 읽을 수 없어 제외"),
                    "Unusable paths and options leave the rest of the intake ready");
                foreach (var probe in new[] { intakeQueue.Items[claimed + 1], intakeQueue.Items[claimed] })
                {
                    intakeQueue.SelectedItem = probe;
                    Get<Button>(batch, "RemoveButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                Check(intakeQueue.Items.Count == claimed, "Intake probe rows removed before the run checks");
                intakeQueue.SelectedIndex = 0;
                Check(ReferenceEquals(intakeQueue.SelectedItem, intakeQueue.Items[0]),
                    "Removing the intake probe rows restores the first ready selection");
                Check(Get<TextBlock>(batch,"SelectedSizeText").Text.Contains("원본") &&
                    Get<TextBlock>(batch,"SelectedSizeText").Text.Contains("용량 예산") &&
                    !Get<TextBlock>(batch,"SelectedSizeText").Text.Contains("실제"),
                    "Ready selection distinguishes source from budget");
                var inspector = Get<Expander>(batch,"SelectedDetailsExpander");
                Check(inspector.Visibility == Visibility.Visible && !inspector.IsExpanded &&
                    Get<TextBlock>(batch,"SelectedDetailsText").Text.Contains("예정 설정") &&
                    !Get<TextBlock>(batch,"SelectedDetailsText").Text.Contains("검증 및 저장 완료"),
                    "Ready inspector presents plan, not a completed verification claim");
                var batchFast=Get<Button>(batch,"BatchSpeedButton");
                Check(batchFast.IsEnabled,"Shared fast path available for analyzed files");
                batchFast.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(Get<ComboBox>(batch,"RecommendationBox").SelectedItem?.ToString()=="H.264"&&Get<ComboBox>(batch,"SharedPresetBox").SelectedValue as string=="veryfast","Batch fast path selects AVC veryfast");
                var gpuBox=Get<ComboBox>(batch,"BatchHardwareBox");
                var gpuStart=Get<Button>(batch,"BatchHardwareStartButton");
                var gpuCombined=Get<Button>(batch,"BatchGpuVerificationPreviewButton");
                var batchGuide=Get<Button>(batch,"BatchGuidedGpuButton");
                Check(batch.AutoGpuPending&&Get<Button>(batch,"StartButton").IsEnabled&&batchGuide.Visibility==Visibility.Collapsed,"Pending automatic batch GPU check leaves CPU available");
                gpuResult.SetResult(new[]{new EncoderDiagnostic("h264_qsv","Sample passed","injected"),new EncoderDiagnostic("hevc_qsv","Sample passed","injected"),new EncoderDiagnostic("hevc_nvenc","Sample passed","injected")});
                await batch.AutoGpuCompletion;
                Check(batch.GuidedBackend()=="h264_qsv"&&batchGuide.IsEnabled&&batchGuide.Visibility==Visibility.Visible,"Unique matching device yields guided batch action");
                CheckLayout(batch,"Summary","BatchGuidedGpuButton",720,580);
                Get<ComboBox>(batch,"RecommendationBox").SelectedIndex=0;
                Check(batch.GuidedBackend() is null&&batchGuide.Visibility==Visibility.Collapsed,"Multiple matching devices have no arbitrary recommendation");
                batchFast.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!gpuStart.IsEnabled,"GPU batch requires explicit device");
                gpuBox.SelectedItem="hevc_qsv";Check(!gpuStart.IsEnabled&&!gpuCombined.IsEnabled,"Mismatched family disables both GPU batch actions");
                await batch.StartAsync("hevc_qsv",true,true,true);
                await batch.StartAsync("hevc_qsv",true,true,true,acceleratedVerification:true);
                Check(!File.Exists(Path.Combine(root,"source clip_vanta.mp4")),"Mismatched direct call does not publish");
                gpuBox.SelectedItem="h264_qsv";Check(gpuStart.IsEnabled&&gpuCombined.IsEnabled,"Matching GPU batch actions available");
                Get<CheckBox>(batch,"BatchResidentBox").IsChecked=true;
                Get<ComboBox>(batch,"ThreadsBox").SelectedIndex=1;Check(!gpuStart.IsEnabled&&!gpuCombined.IsEnabled,"GPU batch requires auto threads");
                Get<ComboBox>(batch,"ThreadsBox").SelectedIndex=0;Check(gpuStart.IsEnabled&&gpuCombined.IsEnabled,"Auto threads restore GPU trials");
                gpuBox.SelectedIndex=-1;Check(!gpuStart.IsEnabled&&!gpuCombined.IsEnabled,"Device deselection disables GPU trials");
                // Restore the initial shared codec to keep the prior timing-context scenario comparable.
                Get<ComboBox>(batch,"RecommendationBox").SelectedIndex=0;
                // A destination that disappears after planning is refused before admission.
                var destinationField=typeof(BatchWindow).GetField("destinationDirectory",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!;
                destinationField.SetValue(batch,Path.Combine(root,"vanished output"));
                await batch.StartAsync();
                Check(!File.Exists(Path.Combine(root,"source clip_vanta.mp4"))&&
                    Get<TextBlock>(batch,"Summary").Text.Contains("저장 폴더를 사용할 수 없습니다"),
                    "A vanished output folder is refused before any job is admitted");
                destinationField.SetValue(batch,null);
                var start=Get<Button>(batch,"StartButton");
                Check(start.IsEnabled&&(string)start.Content=="CPU로 영상 2개 압축 시작","Batch action counts ready files");
                Check(Get<TextBlock>(batch,"BatchPreflightText").Text.Contains("0/2"),"First batch preflight does not invent time");
                var batchLanguage=Get<ComboBox>(batch,"LanguageBox");
                var orderGrid=Get<DataGrid>(batch,"Queue");
                var first=orderGrid.Items[0];var secondRow=orderGrid.Items[1];
                orderGrid.SelectedItem=secondRow;
                Check(Get<Button>(batch,"QueueFirstButton").IsEnabled&&Get<Button>(batch,"QueueUpButton").IsEnabled,"Ready row can move ahead");
                Get<Button>(batch,"QueueFirstButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(ReferenceEquals(orderGrid.Items[0],secondRow)&&ReferenceEquals(orderGrid.SelectedItem,secondRow),"Move first preserves row selection and submission order");
                Get<Button>(batch,"QueueDownButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(ReferenceEquals(orderGrid.Items[0],first),"Move down restores original order");
                Get<Button>(batch,"QueueUpButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(ReferenceEquals(orderGrid.Items[0],secondRow),"Move up changes submission order");
                var batchRun=batch.StartAsync();
                Check(!Get<Button>(batch,"QueueDownButton").IsEnabled,"Running queue cannot reorder");
                Check(!batchGuide.IsEnabled&&!batchFast.IsEnabled&&!Get<Button>(batch,"BatchHevcButton").IsEnabled&&!gpuStart.IsEnabled&&!gpuCombined.IsEnabled&&!gpuBox.IsEnabled,"Running batch disables shared fast paths and device selection");
                Get<Button>(batch,"QueueDownButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(ReferenceEquals(orderGrid.Items[0],secondRow),"Routed reorder event cannot bypass running guard");
                Check(batchLanguage.IsEnabled&&!start.IsEnabled,"Language available during batch encode");
                Check(Get<FrameworkElement>(batch,"BatchProgressCard").Visibility==Visibility.Visible&&Get<TextBlock>(batch,"BatchProgressText").Text.Contains("0/2"),"Batch progress card starts with current run count");
                Check(Get<TextBlock>(batch,"BatchEtaText").Text.Contains("0/2"),"Unknown queue time reports absent references");
                batchLanguage.SelectedIndex=0;
                Check((string)start.Content=="Processing…"&&(string)Get<ComboBox>(batch,"SharedPresetBox").SelectedValue=="veryfast","Batch language change preserves running settings");
                batchLanguage.SelectedIndex=1;
                await batchRun;
                Check(Get<FrameworkElement>(batch,"BatchProgressCard").Visibility==Visibility.Collapsed&&Get<TextBlock>(batch,"BatchEtaText").Text=="","Batch progress cleared at terminal settlement");
                Check(File.Exists(Path.Combine(root,"source clip_vanta.mp4"))&&File.Exists(Path.Combine(root,"second source_vanta.mp4")),"Batch produces separate validated outputs");
                Check(!start.IsEnabled&&Get<TextBlock>(batch,"Summary").Text.Contains("완료 2")&&Get<TextBlock>(batch,"Summary").Text.Contains("최근 실행 경과 시간"),"Batch completion and wall time reflected in command bar");
                Check(Get<TextBlock>(batch,"Summary").Text.Contains("최근 실행: 완료 2/2") &&
                    Get<TextBlock>(batch,"Summary").Text.Contains("최근 실행 검증 결과"),
                    "Latest run records its own verified totals");
                var queue=Get<DataGrid>(batch,"Queue");queue.SelectedIndex=0;
                Check(Get<Button>(batch,"PlayResultButton").IsEnabled,"Completed batch row enables playback");
                Check(!Get<Button>(batch,"ReanalyzeButton").IsEnabled,"Completed job cannot be overwritten by reanalysis");
                await batch.ReanalyzeSelectedAsync();
                Check(File.Exists(Path.Combine(root,"source clip_vanta.mp4")),"Direct reanalysis call keeps completed output");
                Check(Get<TextBlock>(batch,"SelectedSizeText").Text.Contains("실제") &&
                    !Get<TextBlock>(batch,"SelectedSizeText").Text.Contains("용량 예산"),
                    "Completed selection replaces estimated budget with measured bytes");
                Check(Get<TextBlock>(batch,"SelectedDetailsText").Text.Contains("실제 실행 경로: CPU") &&
                    Get<TextBlock>(batch,"SelectedDetailsText").Text.Contains("검증 및 저장 완료") &&
                    Get<TextBlock>(batch,"SelectedDetailsText").Text.Contains("적용 설정") &&
                    !Get<TextBlock>(batch,"SelectedDetailsText").Text.Contains("예정 설정"),
                    "Completed inspector uses actual applied plan and report");
                var third=Path.Combine(root,"third source.mp4");File.Copy(source,third);
                var fourth=Path.Combine(root,"fourth source.mp4");File.Copy(source,fourth);
                Get<ComboBox>(batch,"ParallelBox").SelectedItem=1;
                var retainedSelection=queue.SelectedItem;
                await batch.AddAsync([third,fourth]);
                Check(ReferenceEquals(queue.SelectedItem,retainedSelection),"Adding files does not steal an existing selection");
                var run=batch.StartAsync();
                var cancel=Get<Button>(batch,"CancelButton");
                cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!cancel.IsEnabled&&(string)cancel.Content=="취소 중…"
                    &&Get<TextBlock>(batch,"BatchEtaText").Text=="취소 중…"
                    &&Get<TextBlock>(batch,"Summary").Text.Contains("완료된 출력은 유지됩니다"),"Cancel immediately acknowledges request and disables repeated clicks");
                batchLanguage.SelectedIndex=0;
                Check(!cancel.IsEnabled&&(string)cancel.Content=="Canceling…","Cancellation label follows language without reenabling");
                batchLanguage.SelectedIndex=1;
                await run;
                Check((string)cancel.Content=="작업 취소","Settled cancellation restores idle caption");
                Check(Get<FrameworkElement>(batch,"BatchProgressCard").Visibility==Visibility.Collapsed&&Get<TextBlock>(batch,"BatchEtaText").Text=="","Canceled batch clears ETA card");
                Check(Get<TextBlock>(batch,"Summary").Text.Contains("완료 2")&&Get<TextBlock>(batch,"Summary").Text.Contains("취소 2")&&!Get<Button>(batch,"CancelButton").IsEnabled,"Cancel retains previous completed results and settles pending rows");
                Check(!File.Exists(Path.Combine(root,"third source_vanta.mp4"))&&!File.Exists(Path.Combine(root,"fourth source_vanta.mp4"))&&!Directory.EnumerateFileSystemEntries(root,".vanta-*").Any(),"Canceled batch does not publish or leak staging files");
                Check(Get<TextBlock>(batch,"Summary").Text.Contains("최근 실행: 완료 0/2 · 실패 0 · 취소 2") &&
                    !Get<TextBlock>(batch,"Summary").Text.Contains("최근 실행 검증 결과"),
                    "Canceled run does not inherit previous completed output totals");
                batchLanguage.SelectedIndex=0;
                Check(Get<TextBlock>(batch,"Summary").Text.Contains("Last run: 0/2 complete") &&
                    Get<TextBlock>(batch,"Summary").Text.Contains("2 canceled"),
                    "Terminal snapshot localizes without changing its counts");
                batchLanguage.SelectedIndex=1;
                var retryAll = Get<Button>(batch,"RetryAllButton");
                Check(retryAll.IsEnabled, "Canceled analyzed jobs can be prepared for retry");
                var clearCompleted = Get<Button>(batch,"ClearCompletedButton");
                Check(clearCompleted.IsEnabled, "Completed entries can be cleared after settlement");
                clearCompleted.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(queue.Items.Count == 2 && !clearCompleted.IsEnabled
                    && Get<TextBlock>(batch,"Summary").Text.Contains("취소 2"),
                    "Clearing completed entries retains canceled rows");
                Check(Get<TextBlock>(batch,"Summary").Text.Contains("최근 실행: 완료 0/2 · 실패 0 · 취소 2"),
                    "Removing completed rows does not change last run snapshot");
                Check(File.Exists(Path.Combine(root,"source clip_vanta.mp4"))
                    && File.Exists(Path.Combine(root,"second source_vanta.mp4")),
                    "Clearing completed entries preserves published files");
                // Only the disposable test fixture is modified, never an actual user file.
                using (var stream = File.Open(fourth, FileMode.Append, FileAccess.Write))
                    stream.WriteByte(0);
                long modifiedLength = new FileInfo(fourth).Length;
                retryAll.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(queue.Items.Count == 2 &&
                    Get<TextBlock>(batch,"Summary").Text.Contains("재시도 준비 1/2") &&
                    Get<TextBlock>(batch,"Summary").Text.Contains("준비 1") &&
                    Get<TextBlock>(batch,"Summary").Text.Contains("실패 1") && start.IsEnabled,
                    "Bulk retry prepares unchanged source and rejects changed source");
                Check(!File.Exists(Path.Combine(root,"third source_vanta.mp4")) &&
                    !File.Exists(Path.Combine(root,"fourth source_vanta.mp4")) &&
                    new FileInfo(fourth).Length == modifiedLength &&
                    !Get<Button>(batch,"CancelButton").IsEnabled,
                    "Bulk preparation does not encode or modify sources");
                Check(Get<TextBlock>(batch,"Summary").Text.Contains("최근 실행: 완료 0/2 · 실패 0 · 취소 2"),
                    "Preparing retries leaves prior run snapshot unchanged");
                queue.SelectedIndex = 1;
                var failedSelection = queue.SelectedItem;
                Check(Get<Button>(batch,"ReanalyzeButton").IsEnabled &&
                    !Get<Button>(batch,"RetryButton").IsEnabled && !retryAll.IsEnabled &&
                    Get<TextBlock>(batch,"SelectedSizeText").Visibility == Visibility.Collapsed,
                    "Changed source requires explicit reanalysis; stale retry and metadata are unavailable");
                File.Copy(second, fourth, overwrite: true);
                long replacementBytes = new FileInfo(fourth).Length;
                await batch.ReanalyzeSelectedAsync();
                Check(queue.Items.Count == 2 && ReferenceEquals(queue.SelectedItem, failedSelection) &&
                    Get<TextBlock>(batch,"Summary").Text.Contains("준비 2") &&
                    Get<TextBlock>(batch,"SelectedSizeText").Text.Contains("용량 예산"),
                    "Explicit reanalysis replaces stale metadata without duplicating or reordering rows");
                Check(new FileInfo(fourth).Length == replacementBytes &&
                    !File.Exists(Path.Combine(root,"fourth source_vanta.mp4")) &&
                    Get<TextBlock>(batch,"Summary").Text.Contains("최근 실행: 완료 0/2"),
                    "Reanalysis prepares only and retains last run");
                File.Delete(fourth);
                // The actual edit command must refuse a stale source before
                // opening a modal dialog and invalidate the old ready row.
                Get<Button>(batch,"EditPlanButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(((BatchWorkspaceRow)queue.SelectedItem).Phase == JobPhase.Failed &&
                    Get<TextBlock>(batch,"SelectedSizeText").Visibility == Visibility.Collapsed &&
                    !Get<Button>(batch,"EditPlanButton").IsEnabled &&
                    !Get<Button>(batch,"RetryButton").IsEnabled &&
                    Get<Button>(batch,"ReanalyzeButton").IsEnabled,
                    "Edit admission refuses missing source and clears stale ready state");
                await batch.ReanalyzeSelectedAsync();
                Check(Get<TextBlock>(batch,"Summary").Text.Contains("실패 1") &&
                    Get<TextBlock>(batch,"SelectedSizeText").Visibility == Visibility.Collapsed &&
                    !Get<Button>(batch,"RetryButton").IsEnabled,
                    "Missing source clears stale plan and metadata");
                Check(!Get<TextBlock>(batch,"SelectedDetailsText").Text.Contains("예정 설정") &&
                    !Get<TextBlock>(batch,"SelectedDetailsText").Text.Contains("검증 및 저장 완료"),
                    "Failed reanalysis cannot retain stale plan or verification");
                File.Copy(second, fourth);
                await batch.ReanalyzeSelectedAsync();
                Check(Get<TextBlock>(batch,"Summary").Text.Contains("준비 2"),
                    "Restored source can recover after missing-file failure");
            }
            finally{await batch.StopAutoGpuAsync();batch.Close();}
            Check(batchHistory.Count==2,"Only successful batch jobs recorded, including short inputs");
            var reopened=new BatchWindow(korean:false,sessionHistory:batchHistory);
            try
            {
                Get<ComboBox>(reopened,"SharedPresetBox").SelectedValue="veryfast";
                Get<ComboBox>(reopened,"ParallelBox").SelectedItem=2;
                Get<ComboBox>(reopened,"ThreadsBox").SelectedIndex=0;
                await reopened.AddAsync([source,second]);
                Check(Get<TextBlock>(reopened,"BatchPreflightText").Text.StartsWith("Before start ≈ "), "Reopened batch uses previous matching verified job times");
                Get<ComboBox>(reopened,"ParallelBox").SelectedItem=1;
                Check(Get<TextBlock>(reopened,"BatchPreflightText").Text.Contains("0/2"),"Changed parallelism withholds prior timings");
                Get<ComboBox>(reopened,"ParallelBox").SelectedItem=2;
                Check(Get<TextBlock>(reopened,"BatchPreflightText").Text.StartsWith("Before start ≈ "),"Restoring matching settings restores references");
                Get<ComboBox>(reopened,"LanguageBox").SelectedIndex=1;
                Check(Get<TextBlock>(reopened,"BatchPreflightText").Text.StartsWith("시작 전 예상 ≈ "),"Preflight ETA localizes");
                var preview=Get<Button>(reopened,"BatchVerificationPreviewButton");
                Check(preview.IsEnabled,"Ready queue enables explicit CPU verification preview");
                var previewRun=reopened.StartAsync(acceleratedVerification:true);
                Check(!preview.IsEnabled&&!Get<Button>(reopened,"StartButton").IsEnabled,"Preview locks both start actions");
                Check(Get<TextBlock>(reopened,"BatchEtaText").Text.Contains("일반 압축 참고값 미적용"),"Preview excludes ordinary timings");
                await previewRun;
                Check(Get<TextBlock>(reopened,"Summary").Text.Contains("완료 2"),"Preview produces verified outputs");
                foreach(var item in Get<DataGrid>(reopened,"Queue").Items)
                {
                    var report=item.GetType().GetProperty("Report")?.GetValue(item) as EncodeReport;
                    Check(report is not null&&report.SingleDecodeValidation&&report.HardwareEncoder is null,"Explicit preview actually uses CPU combined verifier");
                    var path=(string)item.GetType().GetProperty("Output")!.GetValue(item)!;
                    Check(File.Exists(path),"Preview published output exists");
                }
                Check(batchHistory.Count==2,"Preview does not contaminate ordinary timing history");
                var canceledSource=Path.Combine(root,"preview cancel.mp4");File.Copy(source,canceledSource);
                await reopened.AddAsync([canceledSource]);
                var canceledPreview=reopened.StartAsync(acceleratedVerification:true);
                Get<Button>(reopened,"CancelButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await canceledPreview;
                Check(!File.Exists(Path.Combine(root,"preview cancel_vanta.mp4"))&&!Directory.EnumerateFileSystemEntries(root,".vanta-*").Any(),"Canceled preview leaves no staged output");

                // Exercise the actual selected-row WPF action, not only the Core token.
                var keepSource = Path.Combine(root, "individual keep.mp4");
                var stopSource = Path.Combine(root, "individual stop.mp4");
                File.Copy(source, keepSource);
                File.Copy(source, stopSource);
                Get<ComboBox>(reopened, "ParallelBox").SelectedItem = 1;
                await reopened.AddAsync([keepSource, stopSource]);
                var selectedQueue = Get<DataGrid>(reopened, "Queue");
                selectedQueue.SelectedIndex = selectedQueue.Items.Count - 1;
                var selectedCancel = Get<Button>(reopened, "CancelSelectedButton");
                var individualRun = reopened.StartAsync();
                Check(selectedCancel.IsEnabled, "Admitted queued row enables individual cancellation");
                selectedCancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!selectedCancel.IsEnabled && Get<TextBlock>(reopened, "SelectedVideoText").Text.Contains("정리 중") &&
                    Get<TextBlock>(reopened, "BatchEtaText").Text.Contains("전체 ETA 미정"),
                    "Individual cancel acknowledges cleanup and withholds queue ETA");
                await individualRun;
                Check(File.Exists(Path.Combine(root, "individual keep_vanta.mp4")) &&
                    !File.Exists(Path.Combine(root, "individual stop_vanta.mp4")) &&
                    !Directory.EnumerateFileSystemEntries(root, ".vanta-*").Any() &&
                    Get<TextBlock>(reopened, "Summary").Text.Contains("최근 실행: 완료 1/2 · 실패 0 · 취소 1") &&
                    !selectedCancel.IsEnabled, "Selected row cancels while sibling completes in WPF");
            }
            finally{reopened.Close();}
            File.Delete(output);
            Get<Button>(main,"PlayResultButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!Get<Button>(main,"PlayResultButton").IsEnabled&&Get<TextBlock>(main,"ResultSummary").Visibility==Visibility.Visible,"Deleted output cannot launch; historical summary remains");
            var singlePreviewOutput=Path.Combine(root,"single preview.mp4");
            string ordinaryReference=Get<TextBlock>(main,"PreflightEta").Text;
            Check(singlePreview.IsEnabled,"Single preview is available after ordinary completion");
            var singlePreviewRun=main.EncodeToAsync(singlePreviewOutput,acceleratedVerification:true);
            Check(!singlePreview.IsEnabled&&!encode.IsEnabled,"Preview locks ordinary and preview start commands");
            await singlePreviewRun;
            Check(File.Exists(singlePreviewOutput)&&Get<TextBlock>(main,"ResultSummary").Text.Contains("통합 검증 미리보기"),"Actual single preview output and localized route");
            Check(Get<TextBlock>(main,"PreflightEta").Text==ordinaryReference,"Single preview does not overwrite ordinary timing reference");
            using(var evidence=System.Text.Json.JsonDocument.Parse(main.CompletedPerformanceEvidence!))Check(evidence.RootElement.GetProperty("execution").GetProperty("singleDecodeValidation").GetBoolean(),"Preview evidence reflects actual route");
            Check((await File.ReadAllBytesAsync(source)).SequenceEqual(before),"Single preview preserves original bytes");
            var canceledSingle=Path.Combine(root,"single preview canceled.mp4");
            var cancelSingleRun=main.EncodeToAsync(canceledSingle,acceleratedVerification:true);
            Get<Button>(main,"CancelButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await cancelSingleRun;
            Check(!File.Exists(canceledSingle)&&!Directory.EnumerateFileSystemEntries(root,".vanta-*").Any(),"Canceled single preview publishes nothing and cleans staging");
            var unifiedSource=Path.Combine(root,"unified workspace.mp4");File.Copy(source,unifiedSource);
            var unified=new BatchWindow(korean:true,automaticGpuCheck:true,primaryWorkspace:true,diagnostic:(_,_,_)=>Task.FromResult<IReadOnlyList<EncoderDiagnostic>>([]));
            try
            {
                await unified.AddAsync([unifiedSource]);await unified.AutoGpuCompletion;
                Check(((string)Get<Button>(unified,"StartButton").Content).Contains("CPU + 통합 검증"),"Unified CPU route clearly labeled without matching GPU");
                // Simulate a stale rendered device choice without changing the actual FFmpeg tools.
                var displayed = typeof(BatchWindow).GetField("displayedSelection", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                displayed.SetValue(unified, new WorkspaceStartSelection(new WorkspaceRoute("hevc_qsv", true, false), 1));
                await unified.StartPrimaryAsync();
                Check(!File.Exists(Path.Combine(root, "unified workspace_vanta.mp4")) && Get<TextBlock>(unified, "Summary").Text.Contains("실행 경로가 변경"), "Stale GPU caption cannot silently start CPU");
                await unified.StartPrimaryAsync();
                var row=Get<DataGrid>(unified,"Queue").Items[0];
                var report=row.GetType().GetProperty("Report")?.GetValue(row) as EncodeReport;
                Check(report is {SingleDecodeValidation:true,HardwareEncoder:null}&&File.Exists(Path.Combine(root,"unified workspace_vanta.mp4")),"Primary one-row workflow uses actual combined CPU verification");
                Get<DataGrid>(unified,"Queue").SelectedItem=row;
                var evidence=row.GetType().GetProperty("PerformanceEvidence")?.GetValue(row) as string;
                Check(Get<Button>(unified,"CopyPerformanceButton").IsEnabled&&evidence is not null&&!evidence.Contains(Path.GetFileName(unifiedSource)),"Unified row exposes path-free performance evidence");
                using(var parsed=System.Text.Json.JsonDocument.Parse(evidence!))Check(parsed.RootElement.GetProperty("execution").GetProperty("singleDecodeValidation").GetBoolean(),"Row evidence matches actual verifier");
            }
            finally{unified.Close();}
            await main.LoadAsync(second);
            Check(Get<TextBlock>(main,"ResultSummary").Visibility==Visibility.Collapsed&&!Get<Button>(main,"PlayResultButton").IsEnabled&&!Get<Button>(main,"CopyPerformanceButton").IsEnabled&&main.CompletedPerformanceEvidence is null,"New source clears completed result and evidence");
        }
        finally {main.Close();Directory.Delete(root,true);}
    }
    private static void CheckLayout(Window window,string messageName,string commandName,double width,double height)
    {
        var message=Get<TextBlock>(window,messageName);
        message.Text=string.Join(Environment.NewLine,Enumerable.Repeat("Long diagnostic / 긴 진단 메시지",60));
        var content=(FrameworkElement)window.Content;
        content.Measure(new Size(width,height));content.Arrange(new Rect(0,0,width,height));content.UpdateLayout();
        var command=Get<FrameworkElement>(window,commandName);
        var bounds=command.TransformToAncestor(content).TransformBounds(new Rect(command.RenderSize));
        Check(bounds.Height>0&&bounds.Top>=0&&bounds.Bottom<=height+1, $"Primary command {commandName} stays in viewport ({width}×{height}, bounds {bounds}) with long diagnostics");
    }
    static T Get<T>(FrameworkElement window,string name) where T:FrameworkElement
        =>window.FindName(name) as T??throw new Exception("Missing WPF element: "+name);
    static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
}