using System.Globalization;

using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Haul.Animation;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Core.Water;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Diagnostics;
using AgGradeDesigner.Rendering;
using AgGradeDesigner.Services;
using AgGradeDesigner.Services;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// Haul Builder integration for <see cref="MainWindowViewModel"/> (HAUL-SPEC Phase 1).
    /// </summary>
    public sealed partial class MainWindowViewModel
    {
        /// <summary>Route scrub controller for frame cache and prefetch.</summary>
        private readonly HaulScrubController _HaulScrubController = new HaulScrubController();

        /// <summary>Whether the current project includes displayable haul data.</summary>
        [ObservableProperty]
        private bool _HasHaulData;

        /// <summary>Whether the haul field content view can be selected.</summary>
        [ObservableProperty]
        private bool _CanHaulView;

        /// <summary>Whether the haul view button is highlighted.</summary>
        [ObservableProperty]
        private bool _IsHaulActive;

        /// <summary>Whether the HAUL ROUTE sidebar section is visible.</summary>
        [ObservableProperty]
        private bool _ShowHaulRouteSection;

        /// <summary>Current route scrub index bound to the vertical slider.</summary>
        [ObservableProperty]
        private int _RouteScrubIndex;

        /// <summary>Maximum route scrub index (<c>N - 1</c>).</summary>
        [ObservableProperty]
        private int _RouteScrubMaximum;

        /// <summary>Pinned route scrub index used for haul 3D surface rendering, or -1 when unset.</summary>
        [ObservableProperty]
        private int _HaulThreeDRouteScrubIndex = -1;

        /// <summary>Read-only route position label (<c>{current}/{total}</c>).</summary>
        [ObservableProperty]
        private string _RoutePositionLabel = "0/0";

        /// <summary>Whether haul plan statistics are available for display.</summary>
        [ObservableProperty]
        private bool _HasHaulPlanStatistics;

        /// <summary>Formatted cut in the whole design, for comparing the haul plan with the cut sheet.</summary>
        [ObservableProperty]
        private string _HaulPlanDesignCutLabel = string.Empty;

        /// <summary>Formatted hauled cut volume label for the haul plan summary.</summary>
        [ObservableProperty]
        private string _HaulPlanTotalCutLabel = string.Empty;

        /// <summary>Formatted finished fill volume label for the haul plan summary.</summary>
        [ObservableProperty]
        private string _HaulPlanTotalFillLabel = string.Empty;

        /// <summary>Formatted total plan time label for the haul plan summary.</summary>
        [ObservableProperty]
        private string _HaulPlanTotalTimeLabel = string.Empty;

        /// <summary>Whether the haul plan panel should show the diesel cost.</summary>
        [ObservableProperty]
        private bool _ShowHaulDieselCost;

        /// <summary>Formatted diesel cost for the haul plan summary.</summary>
        [ObservableProperty]
        private string _HaulPlanDieselCostLabel = string.Empty;

        /// <summary>Formatted cumulative time label before the active route starts.</summary>
        [ObservableProperty]
        private string _HaulRouteTimeBeforeLabel = string.Empty;

        /// <summary>Formatted cumulative cut volume label before the active route starts.</summary>
        [ObservableProperty]
        private string _HaulRouteCutBeforeLabel = string.Empty;

        /// <summary>Formatted cumulative fill volume label before the active route starts.</summary>
        [ObservableProperty]
        private string _HaulRouteFillBeforeLabel = string.Empty;

        /// <summary>Formatted load label for the active route.</summary>
        [ObservableProperty]
        private string _HaulRouteLoadLabel = string.Empty;

        /// <summary>Formatted time label for the active route.</summary>
        [ObservableProperty]
        private string _HaulRouteTimeLabel = string.Empty;

        /// <summary>Formatted cut-complete percentage label for the active route scrub index.</summary>
        [ObservableProperty]
        private string _HaulRouteCutCompleteLabel = string.Empty;

        /// <summary>Whether the slider is on a landplane pass instead of a haul.</summary>
        [ObservableProperty]
        private bool _ShowLandplanePass;

        /// <summary>Whether the panel lists where to park the pivot arm.</summary>
        [ObservableProperty]
        private bool _ShowPivotStops;

        /// <summary>Where to park the pivot arm, in order.</summary>
        [ObservableProperty]
        private IReadOnlyList<PivotStopRow> _PivotStopRows = Array.Empty<PivotStopRow>();

        /// <summary>Whether the pivot arm has to be moved after the haul on the slider.</summary>
        [ObservableProperty]
        private bool _ShowPivotMoveNow;

        /// <summary>How to move the pivot arm after the haul on the slider.</summary>
        [ObservableProperty]
        private string _PivotMoveNowLabel = string.Empty;

        /// <summary>Whether the panel lists low spots to fill before planing.</summary>
        [ObservableProperty]
        private bool _ShowFillSpots;

        /// <summary>Low spots to fill before planing, numbered as on the map.</summary>
        [ObservableProperty]
        private IReadOnlyList<FillSpotRow> _FillSpotRows = Array.Empty<FillSpotRow>();

        /// <summary>Number and direction of the landplane pass.</summary>
        [ObservableProperty]
        private string _LandplanePassTitle = string.Empty;

        /// <summary>Caption saying which ground the landplane shares count.</summary>
        [ObservableProperty]
        private string _LandplaneCloseCaption = string.Empty;

        /// <summary>Share of the ground close to the design before planing.</summary>
        [ObservableProperty]
        private string _LandplaneBeforeLabel = string.Empty;

        /// <summary>Share of the ground close to the design after the landplane pass.</summary>
        [ObservableProperty]
        private string _LandplaneAfterLabel = string.Empty;

        /// <summary>Whether the statistics panel shows how the finished field turns out.</summary>
        [ObservableProperty]
        private bool _ShowHaulFinish;

        /// <summary>Caption naming the grade tolerance.</summary>
        [ObservableProperty]
        private string _HaulFinishToleranceCaption = string.Empty;

        /// <summary>Share of the field within the tolerance.</summary>
        [ObservableProperty]
        private string _HaulFinishShareLabel = string.Empty;

        /// <summary>Cut left on each acre.</summary>
        [ObservableProperty]
        private string _HaulFinishLeftLabel = string.Empty;

        /// <summary>Cut left where the machine cannot drive.</summary>
        [ObservableProperty]
        private string _HaulFinishOutOfReachLabel = string.Empty;

        /// <summary>True when the plan says how much fill is left.</summary>
        [ObservableProperty]
        private bool _ShowHaulFinishFill;

        /// <summary>Fill left on the finished field.</summary>
        [ObservableProperty]
        private string _HaulFinishFillLabel = string.Empty;

        /// <summary>Why hauling stopped, when it met the stop point.</summary>
        [ObservableProperty]
        private string _HaulFinishStopLabel = string.Empty;

        /// <summary>Why hauling stopped, when it ended with more left to cut than the stop point.</summary>
        [ObservableProperty]
        private string _HaulFinishStoppedEarlyLabel = string.Empty;

        /// <summary>How much dirt the field is short of, or empty when there is enough.</summary>
        [ObservableProperty]
        private string _HaulFinishShortageLabel = string.Empty;

        /// <summary>Resolved haul plan summary used for route statistics.</summary>
        private HaulPlanSummary? _HaulPlanSummary;

        /// <summary>Resolved route-ordered cut/fill pairs for haul plan statistics.</summary>
        private IReadOnlyList<HaulCutFillPairDto> _HaulCutFillPairs = Array.Empty<HaulCutFillPairDto>();

        /// <summary>Whether the haul plan statistics overlay should be visible.</summary>
        public bool ShowHaulPlanStatistics => IsHaulActive && HasHaulPlanStatistics;

        /// <summary>PNG bytes for the active haul scrub frame.</summary>
        [ObservableProperty]
        private byte[]? _HaulFramePngBytes;

        /// <summary>PNG bytes for the transparent route overlay on complete haul frames.</summary>
        [ObservableProperty]
        private byte[]? _HaulRouteOverlayPngBytes;

        /// <summary>Where the route overlay sits relative to the field-grid bitmap.</summary>
        [ObservableProperty]
        private HaulRouteOverlayPlacement _HaulRouteOverlayPlacement = HaulRouteOverlayPlacement.SameAsGrid;

        /// <summary>PNG bytes for the haul field boundary layer (set once per haul session).</summary>
        [ObservableProperty]
        private byte[]? _HaulFieldBoundaryPngBytes;

        /// <summary>Southern edge of the haul field boundary bitmap.</summary>
        [ObservableProperty]
        private double _HaulFieldBoundaryMinLat;

        /// <summary>Northern edge of the haul field boundary bitmap.</summary>
        [ObservableProperty]
        private double _HaulFieldBoundaryMaxLat;

        /// <summary>Western edge of the haul field boundary bitmap.</summary>
        [ObservableProperty]
        private double _HaulFieldBoundaryMinLon;

        /// <summary>Eastern edge of the haul field boundary bitmap.</summary>
        [ObservableProperty]
        private double _HaulFieldBoundaryMaxLon;

        /// <summary>Whether <see cref="HaulFramePngBytes"/> has geographic placement in the viewer.</summary>
        [ObservableProperty]
        private bool _HasHaulFramePlacement;

        /// <summary>Southern edge of the active haul route sprite.</summary>
        [ObservableProperty]
        private double _HaulFrameMinLat;

        /// <summary>Northern edge of the active haul route sprite.</summary>
        [ObservableProperty]
        private double _HaulFrameMaxLat;

        /// <summary>Western edge of the active haul route sprite.</summary>
        [ObservableProperty]
        private double _HaulFrameMinLon;

        /// <summary>Eastern edge of the active haul route sprite.</summary>
        [ObservableProperty]
        private double _HaulFrameMaxLon;

        /// <summary>Whether the active haul frame is a partial route sprite or a complete leveled map.</summary>
        [ObservableProperty]
        private HaulScrubFrameKind _HaulFrameKind = HaulScrubFrameKind.Complete;

        /// <summary>Suppresses scrub drag notifications while bindings are synced from the controller.</summary>
        private bool _SuppressHaulScrubNotify;

        /// <summary>Whether the route scrub slider is currently being dragged.</summary>
        private bool _HaulRouteScrubDragging;

        /// <summary>Progress percent when the haul calculation starts, and when it ends. It takes nearly all of the time.</summary>
        private const int HAUL_PLAN_FROM_PERCENT = 1;
        private const int HAUL_PLAN_TO_PERCENT = 90;

        /// <summary>Progress percent when the first haul frame starts to be drawn, and the most it reaches meanwhile.</summary>
        private const int HAUL_FRAME_FROM_PERCENT = 95;
        private const int HAUL_FRAME_TO_PERCENT = 99;

        /// <summary>Longest wait for the first haul frame. Drawing it goes on after that.</summary>
        private static readonly TimeSpan FIRST_FRAME_WAIT = TimeSpan.FromSeconds(30);

        /// <summary>Cancels the foreground haul frame progress pump.</summary>
        private CancellationTokenSource? _HaulFrameProgressCts;

        /// <summary>Stops the haul calculation, or null when none is running.</summary>
        private CancellationTokenSource? _HaulPlanCts;

        /// <summary>Whether a haul calculation is running that can still be cancelled.</summary>
        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(CancelHaulGenerationCommand))]
        private bool _CanCancelHaulGeneration;

        /// <summary>Whether generate-haul is available for the current project.</summary>
        public bool CanGenerateHaul => CanOpenHaulPanel;

        /// <summary>
        /// True when the committed route scrub index has a cached complete cut/fill haul frame.
        /// </summary>
        public bool HasCurrentHaulCutFillFrame =>
            IsHaulActive &&
            _HaulScrubController.Cache.IsCached(RouteScrubIndex);

        /// <summary>
        /// Shows the haul route scrub slider only while haul content is displayed in 2D mode.
        /// </summary>
        private void SyncHaulRouteSectionVisibility
            (
            )
        {
            ShowHaulRouteSection = IsHaulActive && IsTwoD;
        }

        /// <summary>
        /// Refreshes 3D toggle enablement and returns to 2D when haul 3D is no longer valid.
        /// </summary>
        private void NotifyHaulThreeDViewAvailability
            (
            )
        {
            OnPropertyChanged(nameof(HasCurrentHaulCutFillFrame));
            OnPropertyChanged(nameof(CanSwitchToThreeDView));
            NotifyOverlayToggleAvailability();
            EnsureHaulTwoDWhenThreeDUnavailable();
        }

        /// <summary>
        /// Forces the haul viewer into 2D mode and refreshes bound viewer state.
        /// </summary>
        private void ForceHaulTwoDView
            (
            )
        {
            _SuppressModeChange = true;
            _Project.ViewerState.ViewMode = ViewMode.TwoD;
            IsTwoD = true;
            IsThreeD = false;
            ShowVerticalExaggeration = false;
            SyncHaulRouteSectionVisibility();
            OnPropertyChanged(nameof(ViewMode));
            _SuppressModeChange = false;
            NotifyHaulThreeDViewAvailability();
            HaulThreeDRouteScrubIndex = -1;
            _HaulScrubController.ResumeAfterTwoDView();
            InvalidateViewer3DFrameCache?.Invoke();
            InvalidateViewerVisual?.Invoke();
        }

        /// <summary>
        /// Forces haul view back to 2D when 3D is active but no cut/fill frame is available.
        /// </summary>
        private void EnsureHaulTwoDWhenThreeDUnavailable
            (
            )
        {
            if (!IsHaulActive || !IsThreeD || HasCurrentHaulCutFillFrame)
                return;

            ForceHaulTwoDView();
        }

        /// <summary>
        /// Pins the current route scrub index for haul 3D surface rendering.
        /// </summary>
        private void PinHaulThreeDScrubIndex
            (
            )
        {
            HaulThreeDRouteScrubIndex = RouteScrubIndex;
            SyncHaulThreeDRouteScrubIndexToViewer?.Invoke(RouteScrubIndex);
            if (ImportDiagnosticsLog.ShouldLog())
            {
                ImportDiagnosticsLog.WriteHaulThreeDSurface(
                    "PinScrubIndex",
                    $"liveScrub={RouteScrubIndex} pinned={HaulThreeDRouteScrubIndex} " +
                    $"hasCutFillFrame={HasCurrentHaulCutFillFrame}");
            }
        }

        /// <summary>
        /// Discards the pinned haul 3D surface after the user returns to 2D and optionally scrubs.
        /// </summary>
        private void DiscardHaulThreeDSurface
            (
            )
        {
            if (HaulThreeDRouteScrubIndex < 0)
                return;

            HaulThreeDRouteScrubIndex = -1;
            HaulSurfaceBuilder.InvalidateLeveledGridCache();
            InvalidateViewer3DFrameCache?.Invoke();
        }

        /// <summary>
        /// Initializes haul scrub controller callbacks.
        /// </summary>
        private void InitializeHaulIntegration
            (
            )
        {
            _HaulScrubController.FrameChanged += OnHaulFrameChanged;
            _HaulScrubController.StateChanged += OnHaulScrubStateChanged;
            _HaulScrubController.ForegroundGenerationStarted += OnHaulForegroundGenerationStarted;
            _HaulScrubController.ForegroundGenerationCompleted += OnHaulForegroundGenerationCompleted;
            _HaulScrubController.PrefetchDiagnosticSink = (Phase, Detail) =>
                ImportDiagnosticsLog.WriteHaulPrefetch(Phase, Detail);
            _HaulScrubController.ScrubDiagnosticSink = (Phase, Detail) =>
                ImportDiagnosticsLog.WriteHaulScrub(Phase, Detail);
        }

        /// <summary>
        /// Switches the viewer to the haul field content view.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanHaulView))]
        private async Task SelectHaulAsync
            (
            )
        {
            if (!CanHaulView || IsViewerBusy)
            {
                ViewerLifecycleDiagnostics.Write(
                    "HaulView.SelectSkipped",
                    FormatViewerLifecycleState($"canHaul={CanHaulView} busy={IsViewerBusy}"));
                return;
            }

            ViewerLifecycleDiagnostics.BeginSession("HaulView");
            ViewerLifecycleDiagnostics.Write(
                "HaulView.Select",
                FormatViewerLifecycleState());
            DeactivateMapTool();
            await ActivateHaulViewAsync(Generated: false).ConfigureAwait(true);
            // A new landplane puts the slider back at the first haul.
            ClearDrainPlanOfOtherHaul(RouteScrubIndex);
        }

        /// <summary>
        /// Opens the haul configuration dialog; OK saves settings, OK &amp; Run also generates haul routes.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanGenerateHaul))]
        private async Task OpenHaulDialogAsync
            (
            )
        {
            if (!CanGenerateHaul)
                return;

            HaulDialogViewModel? Result = await DialogService.ShowHaulDialogAsync(_Project).ConfigureAwait(true);
            if (Result == null)
                return;

            _Project.HaulSettings.CopyFrom(Result.ToHaulSettings());
            OnPropertyChanged(nameof(PivotToggleEnabled));
            _Project.MarkModified();
            InvalidateViewerVisual?.Invoke();
            if (Result.RunHaulAfterClose)
                await RunHaulGenerationAsync().ConfigureAwait(true);
            // A new plan brings its ground with it. Without one, changed settings can still change the roads.
            _ = RefreshFinishedGroundAfterEditAsync();
        }

        /// <summary>
        /// Opens the haul animation dialog. Its settings are kept in the project.
        /// </summary>
        [RelayCommand]
        private async Task AnimateHaulAsync
            (
            )
        {
            if ((_Project.HaulData is not HaulData Data) || !Data.IsValid)
                return;

            HaulAnimationSettings Initial = _Project.HaulAnimation
                ?? new HaulAnimationSettings { HeightExaggeration = _Project.ViewerState.Display.VerticalExaggeration };
            HaulAnimationSettings? Chosen = await DialogService.ShowHaulAnimationDialogAsync(Data, Initial).ConfigureAwait(true);
            if ((Chosen == null) || (Chosen == Initial))
                return;

            _Project.HaulAnimation = Chosen;
            _Project.MarkModified();
            RefreshTitle();
        }

        /// <summary>
        /// Stops the haul calculation. The haul that was there before stays.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanCancelHaulGeneration))]
        private void CancelHaulGeneration
            (
            )
        {
            CanCancelHaulGeneration = false;
            _HaulPlanCts?.Cancel();
            DesignBusyMessage = "Cancelling…";
            DesignBusyDetail = "";
        }

        /// <summary>
        /// Runs haul generation for the active project using persisted haul settings.
        /// </summary>
        private async Task RunHaulGenerationAsync
            (
            )
        {
            IsDesignBusy = true;
            SetDesignBusyProgress(HAUL_PLAN_FROM_PERCENT, "Generating haul plan…");
            using CancellationTokenSource PlanCts = new CancellationTokenSource();
            _HaulPlanCts = PlanCts;
            CanCancelHaulGeneration = true;
            await YieldUiAsync().ConfigureAwait(true);
            try
            {
                HaulSettings Settings = _Project.HaulSettings;
                Progress<HaulBuilder.HaulProgress> PlanProgress = new Progress<HaulBuilder.HaulProgress>(ReportHaulEngineProgress);
                HaulData Data = await Task.Run(
                    () => HaulEngineService.Generate(_Project, Settings, PlanProgress, PlanCts.Token)).ConfigureAwait(true);

                // Cancel can be clicked after the engine is done. Past this point the new haul replaces the old one.
                PlanCts.Token.ThrowIfCancellationRequested();
                EndHaulCancellation();

                if (!Data.IsValid)
                {
                    string Detail = Data.Payload.Messages.Count > 0
                        ? string.Join(Environment.NewLine, Data.Payload.Messages)
                        : "The haul engine did not produce any routes.";
                    await DialogService.ShowMessageAsync("Haul generation failed", Detail).ConfigureAwait(true);
                    return;
                }

                _Project.HaulData = Data;
                if (_Project.FinishedGround?.IsCurrent(_Project) != true)
                {
                    _Project.FinishedGround = FinishedGround.FromNewHaul(_Project);
                    WaterLayerInvalidation.DiscardProposedSurfaceCache(_Project);
                    _Project.TopoGeometryDirty.MarkProposedDirty();
                }

                HaulFlowFieldResolver.ClearCache();
                WaterLayerInvalidation.DiscardHaulCaches(_Project);
                WaterSessionCache.BindHaulData(Data);
                _Project.MarkModified();
                RefreshHaulState();
                using CancellationTokenSource PrepareProgressCts = new CancellationTokenSource();
                Task PrepareProgressTask = RunDesignProgressPumpAsync(
                    HAUL_PLAN_TO_PERCENT,
                    HAUL_FRAME_FROM_PERCENT,
                    "Preparing haul view…",
                    PrepareProgressCts.Token);
                await ActivateHaulViewAsync(Generated: true).ConfigureAwait(true);
                PrepareProgressCts.Cancel();
                await PrepareProgressTask.ConfigureAwait(true);
                DesignBusyDetail = "Drawing the field before the first haul";
                using CancellationTokenSource FrameProgressCts = new CancellationTokenSource();
                Task FrameProgressTask = RunDesignProgressPumpAsync(
                    HAUL_FRAME_FROM_PERCENT,
                    HAUL_FRAME_TO_PERCENT,
                    "Rendering haul frame…",
                    FrameProgressCts.Token);
                await WaitForFirstHaulFrameAsync().ConfigureAwait(true);
                FrameProgressCts.Cancel();
                await FrameProgressTask.ConfigureAwait(true);
                ForceHaulTwoDView();
                SetDesignBusyProgress(100, "Ready");
            }
            catch (Exception) when (PlanCts.IsCancellationRequested)
            {
                // The user cancelled. Nothing in the project has changed.
            }
            catch (Exception Ex)
            {
                EndHaulCancellation();
                await DialogService.ShowMessageAsync("Haul generation failed", Ex.Message).ConfigureAwait(true);
            }
            finally
            {
                EndHaulCancellation();
                ClearDesignBusyOverlay();
            }
        }

        /// <summary>
        /// Hides the cancel button, and drops progress that the haul calculation reported late.
        /// </summary>
        private void EndHaulCancellation
            (
            )
        {
            _HaulPlanCts = null;
            CanCancelHaulGeneration = false;
        }

        /// <summary>
        /// Works out the landplane passes again when the plan or the landplane size has changed.
        /// </summary>
        /// <param name="Project">Project whose haul is planed.</param>
        /// <returns>True when the passes changed.</returns>
        private async Task<bool> RefreshLandplaneAsync
            (
            ProjectDocument Project
            )
        {
            HaulData? Data = Project.HaulData;
            HaulSettings Settings = Project.HaulSettings.Clone();
            if (Data == null || LandplaneService.IsCurrent(Data, Settings))
                return false;

            LandplaneResult? Result = await Task.Run(
                () => LandplaneService.Simulate(Project, Data, Settings)).ConfigureAwait(true);
            // Frames being drawn in the background still count the old steps, so they are stopped first.
            if (_HaulScrubController.IsAttachedTo(Data))
                _HaulScrubController.Clear();
            Data.Landplane = Result;
            if (ReferenceEquals(Project.HaulData, Data))
                WaterLayerInvalidation.DiscardHaulCaches(Project);
            return true;
        }

        /// <summary>
        /// Shows a new landplane size at once when the haul is on screen. Otherwise it is picked up when the haul is next shown.
        /// </summary>
        private async Task ApplyLandplaneSettingsAsync
            (
            )
        {
            if (!IsHaulActive || _Project.HaulData == null || LandplaneService.IsCurrent(_Project.HaulData, _Project.HaulSettings))
                return;

            int StepBefore = RouteScrubIndex;
            await ActivateHaulViewAsync(Generated: false).ConfigureAwait(true);
            StepHaulRouteScrub(StepBefore);
        }

        /// <summary>
        /// Shows what is being worked on under the design busy message, when that overlay is open.
        /// </summary>
        /// <param name="Detail">What is being worked on now.</param>
        private void ShowDesignBusyDetail
            (
            string Detail
            )
        {
            if (IsDesignBusy)
                DesignBusyDetail = Detail;
        }

        /// <summary>
        /// Activates the haul view, forces 2D mode, and attaches scrub state.
        /// </summary>
        /// <param name="Generated">True when activation follows a fresh haul generation run.</param>
        private async Task ActivateHaulViewAsync
            (
            bool Generated
            )
        {
            if (_Project.HaulData == null || !_Project.HasHaulData)
            {
                ViewerLifecycleDiagnostics.Write(
                    "HaulView.ActivateSkipped",
                    FormatViewerLifecycleState($"generated={Generated} haulDataNull={_Project.HaulData == null}"));
                return;
            }

            ViewerLifecycleDiagnostics.BeginSession("HaulView");
            ViewerLifecycleDiagnostics.Write(
                "HaulView.Activate.Start",
                FormatViewerLifecycleState($"generated={Generated}"));

            ShowDesignBusyDetail("Simulating the landplane passes");
            bool Planed = await RefreshLandplaneAsync(_Project).ConfigureAwait(true);
            // intent: the project can be closed or planned again while the landplane is worked out
            if (_Project.HaulData == null)
                return;

            if (Generated || Planed)
            {
                _HaulScrubController.Clear();
                HaulSurfaceBuilder.InvalidateLeveledGridCache();
                _Project.TopoGeometryDirty.MarkHaulDirty();
            }

            _Project.ViewerState.FieldContentView = FieldContentView.Haul;
            ForceHaulTwoDView();
            ShowHaulRouteSection = false;

            RefreshViewButtons();
            UpdateLegend();
            OnPropertyChanged(nameof(FieldContentView));
            OnPropertyChanged(nameof(CanSwitchViewerView));
            NotifyHaulThreeDViewAvailability();

            if (!Generated && !Planed && _HaulScrubController.IsAttachedTo(_Project.HaulData))
            {
                _HaulScrubController.ResumeAfterFieldViewSwitch();
                _HaulScrubController.RefreshFieldBoundary(_Project);
                ViewerLifecycleDiagnostics.Write("HaulView.ScrubResume", FormatViewerLifecycleState());
            }
            else
            {
                ShowDesignBusyDetail("Drawing the field boundary");
                await _HaulScrubController.AttachAsync(_Project, _Project.HaulData).ConfigureAwait(true);
                ViewerLifecycleDiagnostics.Write("HaulView.ScrubAttach", FormatViewerLifecycleState());
            }

            ShowDesignBusyDetail("Loading the haul statistics and the map view");
            SyncHaulFieldBoundary();
            SyncHaulScrubBindings();
            LoadHaulPlanStatistics();
            await YieldUiAsync().ConfigureAwait(true);
            SyncHaulRouteSectionVisibility();

            if (PrepareViewerAsync != null)
            {
                SuppressViewerFrameInvalidation = true;
                try
                {
                    using (ViewerLifecycleDiagnostics.Time("HaulView.Prepare", "mode=TwoD"))
                    {
                        await PrepareViewerAsync(EmptyViewerProgress, ViewMode.TwoD).ConfigureAwait(true);
                    }
                }
                finally
                {
                    SuppressViewerFrameInvalidation = false;
                }
            }

            // Showing the same haul again changes no ground.
            if (Generated || Planed)
                InvalidateViewerSurface?.Invoke();
            else
                InvalidateViewerVisual?.Invoke();

            // It takes seconds on a large field, so nothing waits for it.
            _ = RefreshRainRiskAsync();
            ViewerLifecycleDiagnostics.Write(
                "HaulView.Activate.Done",
                FormatViewerLifecycleState($"generated={Generated}"));
        }

        /// <summary>
        /// Refreshes haul-related enablement flags from project state.
        /// </summary>
        private void RefreshHaulState
            (
            )
        {
            HasHaulData = _Project.HasHaulData;
            CanHaulView = HasHaulData;
            RefreshHaulFlowToggleAvailability();
            OnPropertyChanged(nameof(PivotToggleEnabled));
            NotifyGenerateHaulAvailability();
            SelectHaulCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// Refreshes haul flow toggle enablement and clears the toggle when flow arrows are unavailable.
        /// </summary>
        private void RefreshHaulFlowToggleAvailability
            (
            )
        {
            bool Enabled = HasHaulData &&
                HaulFlowFieldResolver.HasFlowArrowData(_Project.HaulData);
            HaulFlowToggleEnabled = Enabled;

            if (!Enabled && HaulFlowToggle)
            {
                _SuppressDisplaySync = true;
                HaulFlowToggle = false;
                _Project.ViewerState.Display.HaulFlow = false;
                _SuppressDisplaySync = false;
                OnPropertyChanged(nameof(Display));
            }
        }

        /// <summary>
        /// Notifies bindings and commands that depend on <see cref="CanGenerateHaul"/>.
        /// </summary>
        private void NotifyGenerateHaulAvailability
            (
            )
        {
            OnPropertyChanged(nameof(CanGenerateHaul));
            OpenHaulDialogCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// Copies the session field boundary PNG into bindable properties.
        /// </summary>
        private void SyncHaulFieldBoundary
            (
            )
        {
            HaulFieldBoundaryPngBytes = _Project.HaulData?.FieldBoundaryPngBytes;
            HaulFramePresenter.ClearBoundaryCache();
            if (_Project.HaulData?.FieldBoundaryBounds is FieldBounds Bounds)
            {
                HaulFieldBoundaryMinLat = Bounds.MinLat;
                HaulFieldBoundaryMaxLat = Bounds.MaxLat;
                HaulFieldBoundaryMinLon = Bounds.MinLon;
                HaulFieldBoundaryMaxLon = Bounds.MaxLon;
            }
            else
            {
                HaulFieldBoundaryMinLat = 0;
                HaulFieldBoundaryMaxLat = 0;
                HaulFieldBoundaryMinLon = 0;
                HaulFieldBoundaryMaxLon = 0;
            }
        }

        /// <summary>
        /// Copies scrub controller state into bindable properties.
        /// </summary>
        private void SyncHaulScrubBindings
            (
            )
        {
            _SuppressHaulScrubNotify = true;
            try
            {
                RouteScrubIndex = _HaulScrubController.RouteScrubIndex;
                RouteScrubMaximum = Math.Max(0, _HaulScrubController.RouteStepCount - 1);
                RoutePositionLabel = _HaulScrubController.RoutePositionLabel;
                RefreshHaulRouteStatistics(RouteScrubIndex);
                OnPropertyChanged(nameof(HaulFrameCacheTicks));
                OnPropertyChanged(nameof(HaulFrameCacheRevision));
            }
            finally
            {
                _SuppressHaulScrubNotify = false;
            }

            NotifyHaulThreeDViewAvailability();
        }

        /// <summary>
        /// Handles user-driven route scrub slider changes from the overlay control.
        /// </summary>
        /// <param name="Value">New slider value.</param>
        public void HandleRouteScrubSliderChanged
            (
            int Value
            )
        {
            if (!ShowHaulRouteSection || _Project.ViewerState.FieldContentView != FieldContentView.Haul)
                return;

            _HaulRouteScrubDragging = true;
            RouteScrubIndex = Value;
            RoutePositionLabel = _HaulScrubController.RouteStepCount <= 0 || _Project.HaulData == null
                ? "0/0"
                : _Project.HaulData.StepLabel(Value);
            RefreshHaulRouteStatistics(Value);
            ClearDrainPlanOfOtherHaul(Value);
            _HaulScrubController.NotifySliderDrag(Value);
        }

        /// <summary>
        /// Tick-mark cache states for the route scrub slider (§7.4.27).
        /// </summary>
        public IReadOnlyList<bool> HaulFrameCacheTicks
        {
            get
            {
                int Count = _HaulScrubController.RouteStepCount;
                bool[] Ticks = new bool[Count];
                for (int Index = 0; Index < Count; Index++)
                    Ticks[Index] = _HaulScrubController.Cache.IsCached(Index);

                return Ticks;
            }
        }

        /// <summary>
        /// Increments whenever prefetch or foreground generation updates the frame cache.
        /// </summary>
        public int HaulFrameCacheRevision { get; private set; }

        /// <summary>
        /// Updates the live route scrub index while the slider is dragged.
        /// </summary>
        /// <param name="Value">New slider value.</param>
        partial void OnRouteScrubIndexChanged
            (
            int Value
            )
        {
            if (_SuppressHaulScrubNotify)
                return;

            RefreshHaulRouteStatistics(Value);

            // intent: defer heavy viewer work until slider release; stats already updated above
            if (_HaulRouteScrubDragging)
                return;

            if (IsHaulActive && IsTwoD)
                DiscardHaulThreeDSurface();

            NotifyHaulThreeDViewAvailability();
            RefreshWaterToggleAfterViewSwitch();
        }

        /// <summary>
        /// Commits the route scrub index when the slider is released.
        /// </summary>
        public void CommitRouteScrubFromSlider
            (
            )
        {
            _HaulRouteScrubDragging = false;
            _HaulScrubController.NotifySliderReleased();
            SyncHaulScrubBindings();
        }

        /// <summary>
        /// Steps the route scrub index from keyboard input (§7.4.32).
        /// </summary>
        /// <param name="Delta">Frame delta.</param>
        /// <param name="Multiply">Multiplier for Ctrl+arrow stepping.</param>
        public void StepHaulRouteScrub
            (
            int Delta,
            int Multiply = 1
            )
        {
            _HaulScrubController.StepRouteScrubIndex(Delta * Multiply);
            SyncHaulScrubBindings();
            ClearDrainPlanOfOtherHaul(RouteScrubIndex);
        }

        /// <summary>
        /// Goes to the first haul (§7.4.42).
        /// </summary>
        public void GoToFirstHaul
            (
            )
        {
            StepHaulRouteScrub(-_HaulScrubController.RouteScrubIndex);
        }

        /// <summary>
        /// Goes to the last haul, or to the last landplane pass when already at the last haul or past it (§7.4.43).
        /// </summary>
        public void GoToLastHaul
            (
            )
        {
            int LastHaul = (_Project.HaulData?.Payload.OrderedPasses.Count ?? 0) - 1;
            int Current = _HaulScrubController.RouteScrubIndex;
            int Target = (Current < LastHaul) ? LastHaul : _HaulScrubController.RouteStepCount - 1;
            StepHaulRouteScrub(Target - Current);
        }

        /// <summary>
        /// Names a slider step in a few characters, for the ends of the fine slider.
        /// </summary>
        /// <param name="StepIndex">Slider step, from 0.</param>
        /// <returns>Haul number, or the landplane pass.</returns>
        public string HaulStepEndLabel
            (
            int StepIndex
            )
        {
            return _Project.HaulData?.LandplanePassAt(StepIndex) is int Pass
                ? $"Plane {Pass + 1}"
                : (StepIndex + 1).ToString(CultureInfo.CurrentCulture);
        }

        /// <summary>
        /// Jumps to a haul by its number (§7.4.39).
        /// </summary>
        /// <param name="Text">Typed haul number, from 1. Numbers past either end go to the first or last haul.</param>
        /// <returns>True when the text was a number and the view moved to that haul.</returns>
        public bool JumpToHaul
            (
            string? Text
            )
        {
            // Landplane passes follow the last haul on the slider but have no haul number.
            int HaulCount = _Project.HaulData?.Payload.OrderedPasses.Count ?? 0;
            if (!ShowHaulRouteSection || (HaulCount <= 0))
                return false;

            if (!int.TryParse(Text, NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out int HaulNumber))
                return false;

            int TargetIndex = Math.Clamp(HaulNumber, 1, HaulCount) - 1;
            StepHaulRouteScrub(TargetIndex - _HaulScrubController.RouteScrubIndex);
            return true;
        }

        /// <summary>
        /// Handles haul frame updates from the scrub controller.
        /// </summary>
        /// <param name="Frame">New cropped route sprite frame.</param>
        private void OnHaulFrameChanged
            (
            HaulScrubFrame? Frame
            )
        {
            long EnqueuedAt = Environment.TickCount64;
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () =>
                {
                    if (ImportDiagnosticsLog.ShouldLog() && Frame != null)
                    {
                        long DispatchMs = Environment.TickCount64 - EnqueuedAt;
                        ImportDiagnosticsLog.WriteHaulScrub(
                            "Frame.UIApply",
                            $"kind={Frame.Kind} index={Frame.RouteScrubIndex} dispatchMs={DispatchMs} pngKB={Frame.PngBytes.Length / 1024}");
                    }

                    IsApplyingHaulFrame = true;
                    try
                    {
                        if (Frame == null || !Frame.HasPlacement)
                        {
                            HaulFramePngBytes = null;
                            HaulRouteOverlayPngBytes = null;
                            HaulRouteOverlayPlacement = HaulRouteOverlayPlacement.SameAsGrid;
                            HasHaulFramePlacement = false;
                            HaulFrameKind = HaulScrubFrameKind.Complete;
                        }
                        else
                        {
                            HaulFramePngBytes = Frame.PngBytes;
                            HaulRouteOverlayPngBytes = Frame.RouteOverlayPngBytes;
                            HaulRouteOverlayPlacement = Frame.Kind == HaulScrubFrameKind.Complete
                                ? Frame.RouteOverlayPlacement
                                : HaulRouteOverlayPlacement.SameAsGrid;
                            HaulFrameKind = Frame.Kind;
                            HasHaulFramePlacement = Frame.Kind == HaulScrubFrameKind.Partial;
                            HaulFrameMinLat = Frame.MinLat;
                            HaulFrameMaxLat = Frame.MaxLat;
                            HaulFrameMinLon = Frame.MinLon;
                            HaulFrameMaxLon = Frame.MaxLon;
                        }
                    }
                    finally
                    {
                        IsApplyingHaulFrame = false;
                    }

                    if (Frame == null || !Frame.HasPlacement)
                        InvalidateViewerSurface?.Invoke();
                    else
                        InvalidateViewerVisual?.Invoke();

                    NotifyHaulThreeDViewAvailability();
                },
                Avalonia.Threading.DispatcherPriority.Render);
        }

        /// <summary>
        /// Handles scrub cache and label updates from the scrub controller.
        /// </summary>
        private void OnHaulScrubStateChanged
            (
            )
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () =>
                {
                    int DisplayedIndex = _HaulScrubController.DisplayedRouteScrubIndex;
                    RoutePositionLabel = _HaulScrubController.RoutePositionLabel;
                    RefreshHaulRouteStatistics(DisplayedIndex);
                    HaulFrameCacheRevision++;
                    OnPropertyChanged(nameof(HaulFrameCacheTicks));
                    OnPropertyChanged(nameof(HaulFrameCacheRevision));
                    NotifyHaulThreeDViewAvailability();
                },
                Avalonia.Threading.DispatcherPriority.Normal);
        }

        /// <summary>
        /// Clears haul scrub state when haul data is removed.
        /// </summary>
        private void ClearHaulSession
            (
            )
        {
            _HaulFrameProgressCts?.Cancel();
            ClearRainRisk();
            _HaulScrubController.Clear();
            HaulFramePngBytes = null;
            HaulRouteOverlayPngBytes = null;
            HaulRouteOverlayPlacement = HaulRouteOverlayPlacement.SameAsGrid;
            HaulFieldBoundaryPngBytes = null;
            HaulFieldBoundaryMinLat = 0;
            HaulFieldBoundaryMaxLat = 0;
            HaulFieldBoundaryMinLon = 0;
            HaulFieldBoundaryMaxLon = 0;
            HasHaulFramePlacement = false;
            HaulFrameKind = HaulScrubFrameKind.Complete;
            HaulFramePresenter.ClearSession();
            ShowHaulRouteSection = false;
            RouteScrubMaximum = 0;
            RouteScrubIndex = 0;
            RoutePositionLabel = "0/0";
            _HaulRouteScrubDragging = false;
            ClearHaulPlanStatistics();
            HaulFrameCacheRevision = 0;
            HaulThreeDRouteScrubIndex = -1;
            NotifyHaulThreeDViewAvailability();
        }

        /// <summary>
        /// Maps haul engine progress snapshots onto the design busy overlay.
        /// </summary>
        /// <param name="Snapshot">How much is done, and what is being worked on.</param>
        private void ReportHaulEngineProgress
            (
            HaulBuilder.HaulProgress Snapshot
            )
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () =>
                {
                    if (_HaulPlanCts is not { IsCancellationRequested: false })
                        return;

                    double Percent = HAUL_PLAN_FROM_PERCENT +
                        (Math.Clamp(Snapshot.Share, 0.0, 1.0) * (HAUL_PLAN_TO_PERCENT - HAUL_PLAN_FROM_PERCENT));
                    SetDesignBusyProgress((int)Percent, "Generating haul plan…");
                    DesignBusyDetail = Snapshot.Doing;
                },
                Avalonia.Threading.DispatcherPriority.Background);
        }

        /// <summary>
        /// Advances the design busy overlay gradually while long-running haul work continues.
        /// </summary>
        /// <param name="StartPercent">Starting progress percent.</param>
        /// <param name="EndPercent">Maximum progress percent for this phase.</param>
        /// <param name="Message">Status message.</param>
        /// <param name="CancellationToken">Cancellation token.</param>
        /// <returns>A task that completes when the pump stops.</returns>
        private async Task RunDesignProgressPumpAsync
            (
            int StartPercent,
            int EndPercent,
            string Message,
            CancellationToken CancellationToken
            )
        {
            int Current = StartPercent;
            SetDesignBusyProgress(Current, Message);
            using PeriodicTimer Timer = new PeriodicTimer(TimeSpan.FromMilliseconds(350));
            try
            {
                while (Current < EndPercent &&
                       await Timer.WaitForNextTickAsync(CancellationToken).ConfigureAwait(true))
                {
                    Current++;
                    SetDesignBusyProgress(Current, Message);
                }
            }
            catch (OperationCanceledException)
            {
                SetDesignBusyProgress(Math.Max(Current, StartPercent), Message);
            }
        }

        /// <summary>
        /// Shows the viewer progress overlay while a haul scrub frame is generated on demand.
        /// </summary>
        /// <param name="RouteScrubIndex">Route scrub index being rendered.</param>
        private void OnHaulForegroundGenerationStarted
            (
            int RouteScrubIndex
            )
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () =>
                {
                    _HaulFrameProgressCts?.Cancel();
                    _HaulFrameProgressCts = new CancellationTokenSource();
                    string Message = _Project.HaulData?.LandplanePassAt(RouteScrubIndex) is int Pass
                        ? $"Rendering landplane pass {Pass + 1}…"
                        : $"Rendering route {RouteScrubIndex + 1}…";
                    BeginViewerBusy(Message, 10);
                    _ = RunHaulFrameProgressPumpAsync(Message, _HaulFrameProgressCts.Token);
                },
                Avalonia.Threading.DispatcherPriority.Normal);
        }

        /// <summary>
        /// Dismisses the viewer progress overlay after haul foreground frame generation completes.
        /// </summary>
        private void OnHaulForegroundGenerationCompleted
            (
            )
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () =>
                {
                    _HaulFrameProgressCts?.Cancel();
                    if (!IsViewerBusy)
                        return;

                    SetViewerBusyProgress(100, "Ready");
                    EndViewerBusy();
                    NotifyHaulThreeDViewAvailability();
                },
                Avalonia.Threading.DispatcherPriority.Normal);
        }

        /// <summary>
        /// Advances the viewer busy overlay while a haul scrub frame is rendered.
        /// </summary>
        /// <param name="Message">Status message.</param>
        /// <param name="CancellationToken">Cancellation token.</param>
        /// <returns>A task that completes when the pump stops.</returns>
        private async Task RunHaulFrameProgressPumpAsync
            (
            string Message,
            CancellationToken CancellationToken
            )
        {
            int Current = 10;
            try
            {
                using PeriodicTimer Timer = new PeriodicTimer(TimeSpan.FromMilliseconds(300));
                while (Current < 90 &&
                       await Timer.WaitForNextTickAsync(CancellationToken).ConfigureAwait(true))
                {
                    Current += 5;
                    SetViewerBusyProgress(Current, Message);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        /// <summary>
        /// Waits until the scrub controller has drawn the first haul frame.
        /// </summary>
        private async Task WaitForFirstHaulFrameAsync
            (
            )
        {
            TaskCompletionSource Drawn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnCompleted() => Drawn.TrySetResult();
            _HaulScrubController.ForegroundGenerationCompleted += OnCompleted;
            try
            {
                // The frame can be finished before this starts to listen, and then nothing tells about it any more.
                if (_HaulScrubController.IsDrawingFrame)
                    await Task.WhenAny(Drawn.Task, Task.Delay(FIRST_FRAME_WAIT)).ConfigureAwait(true);
            }
            finally
            {
                _HaulScrubController.ForegroundGenerationCompleted -= OnCompleted;
            }
        }

        /// <summary>
        /// Updates haul plan statistics overlay visibility when statistics availability changes.
        /// </summary>
        /// <param name="Value">New statistics availability flag.</param>
        partial void OnHasHaulPlanStatisticsChanged
            (
            bool Value
            )
        {
            OnPropertyChanged(nameof(ShowHaulPlanStatistics));
        }

        /// <summary>
        /// Updates haul plan statistics overlay visibility when the haul view is toggled.
        /// </summary>
        /// <param name="Value">New haul-active flag.</param>
        partial void OnIsHaulActiveChanged
            (
            bool Value
            )
        {
            OnPropertyChanged(nameof(ShowHaulPlanStatistics));
        }

        /// <summary>
        /// Loads haul plan totals and route statistics from the active project haul data.
        /// </summary>
        private void LoadHaulPlanStatistics
            (
            )
        {
            HaulData? Data = _Project.HaulData;
            if (Data == null || !Data.IsValid)
            {
                ClearHaulPlanStatistics();
                return;
            }

            _HaulCutFillPairs = Data.Payload.CutFillPairs;
            HaulGuidanceTimeDto? GuidanceTime = Data.Payload.GuidanceTime;
            double CutFillRatio = HaulPlanStatistics.ResolveCutFillRatio(Data.Payload, _Project.HaulSettings);
            _HaulPlanSummary = HaulPlanStatistics.BuildPlanSummary(
                _HaulCutFillPairs,
                CutFillRatio,
                GuidanceTime?.TotalSeconds);
            HasHaulPlanStatistics = _HaulPlanSummary != null;

            if (_HaulPlanSummary == null)
            {
                ClearHaulPlanStatisticsLabels();
                OnPropertyChanged(nameof(ShowHaulPlanStatistics));
                return;
            }

            DisplayUnitSystem Units = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;
            HaulPlanDesignCutLabel = HaulPlanStatistics.FormatBankVolume(HaulPlanStatistics.SumDesignCutBcy(Data.Grid), Units);
            HaulPlanTotalCutLabel = HaulPlanStatistics.FormatBankVolume(_HaulPlanSummary.TotalCutBcy, Units);
            HaulPlanTotalFillLabel = HaulPlanStatistics.FormatBankVolume(_HaulPlanSummary.TotalFillCy, Units);
            HaulPlanTotalTimeLabel = HaulPlanStatistics.FormatHours(_HaulPlanSummary.TotalTimeSeconds);
            ApplyHaulDieselCost(Data.Payload.DieselCost);
            ApplyHaulFinish(Data.Payload.Finish, CutFillRatio, Units);
            RefreshHaulRouteStatistics(RouteScrubIndex);
            OnPropertyChanged(nameof(ShowHaulPlanStatistics));
        }

        /// <summary>
        /// Fills the haul-panel diesel cost, or hides it when the run did not price fuel.
        /// </summary>
        /// <param name="CostUsd">Persisted cost in dollars. Null hides the row.</param>
        private void ApplyHaulDieselCost
            (
            double? CostUsd
            )
        {
            if (CostUsd is not double Cost)
            {
                ShowHaulDieselCost = false;
                HaulPlanDieselCostLabel = string.Empty;
                return;
            }

            ShowHaulDieselCost = true;
            HaulPlanDieselCostLabel = HaulPlanStatistics.FormatDieselCost(Cost);
        }

        /// <summary>
        /// Shows how close the finished field comes to the design.
        /// </summary>
        /// <param name="Finish">What the haul engine measured, or null.</param>
        /// <param name="CutFillRatio">Bank yards of cut for one yard of finished fill.</param>
        /// <param name="Units">Shown units.</param>
        private void ApplyHaulFinish
            (
            HaulFinishDto? Finish,
            double CutFillRatio,
            DisplayUnitSystem Units
            )
        {
            ShowHaulFinish = Finish != null;
            if (Finish == null)
                return;

            HaulFinishToleranceCaption = HaulPlanStatistics.FormatToleranceCaption(Finish.ToleranceMm, Units);
            HaulFinishShareLabel = HaulPlanStatistics.FormatCutCompletePercent(Finish.FinishedShare);
            HaulFinishLeftLabel = HaulPlanStatistics.FormatLeftToCut(Finish, Units);
            HaulFinishOutOfReachLabel = HaulPlanStatistics.FormatBankVolume(Finish.OutOfReachBcy, Units);
            ShowHaulFinishFill = Finish.LeftToFillBcy != null;
            HaulFinishFillLabel = HaulPlanStatistics.FormatBankVolume(
                HaulPlanStatistics.ToFinishedFill(Finish.LeftToFillBcy ?? 0.0, CutFillRatio),
                Units);
            HaulFinishShortageLabel = HaulPlanStatistics.FormatShortage(Finish, Units);
            bool Early = HaulPlanStatistics.StoppedEarly(Finish);
            HaulFinishStopLabel = Early ? string.Empty : Finish.StopReason;
            HaulFinishStoppedEarlyLabel = Early
                ? $"Stopped before the {HaulPlanStatistics.FormatBankVolume(Finish.StopBcyPerAcre ?? 0.0, Units)}/acre stop point. {Finish.StopReason}"
                : string.Empty;
        }

        /// <summary>
        /// Places the pivot. The hauls have to be planned again to work around it.
        /// </summary>
        /// <param name="Latitude">Latitude in degrees.</param>
        /// <param name="Longitude">Longitude in degrees.</param>
        public void SetPivot
            (
            double Latitude,
            double Longitude
            )
        {
            _Project.HaulSettings.Pivot = true;
            _Project.HaulSettings.PivotLatitudeDeg = Latitude;
            _Project.HaulSettings.PivotLongitudeDeg = Longitude;
            OnPropertyChanged(nameof(PivotToggleEnabled));

            // A pivot that was just placed must show.
            PivotToggle = true;
            _Project.MarkModified();
            RefreshTitle();
            InvalidateViewerVisual?.Invoke();
        }

        /// <summary>
        /// Takes the pivot out of the project. A haul already planned around it keeps showing it until it is planned again.
        /// </summary>
        public void RemovePivot
            (
            )
        {
            _Project.HaulSettings.Pivot = false;
            OnPropertyChanged(nameof(PivotToggleEnabled));
            _Project.MarkModified();
            RefreshTitle();
            InvalidateViewerVisual?.Invoke();
        }

        /// <summary>
        /// Lists where to park the pivot arm, and says when the haul on the slider is the last before a move.
        /// </summary>
        /// <param name="Pivot">Pivot of the plan, or null.</param>
        /// <param name="StepIndex">Slider step, from 0.</param>
        private void RefreshPivotStops
            (
            HaulPivotDto? Pivot,
            int StepIndex
            )
        {
            ShowPivotStops = Pivot != null && Pivot.Stops.Count > 0;
            int Now = Pivot?.StopOf(StepIndex + 1) ?? -1;
            ShowPivotMoveNow = Now >= 0 && Now + 1 < Pivot!.Stops.Count && StepIndex + 1 == Pivot.Stops[Now].LastHaul;
            if (ShowPivotMoveNow)
            {
                HaulPivotStopDto Next = Pivot!.Stops[Now + 1];
                PivotMoveNowLabel = $"After this haul, {HaulPlanStatistics.FormatPivotTurn(Next).ToLowerInvariant()} to {HaulPlanStatistics.FormatBearing(Next.BearingDeg)}.";
            }

            if (Pivot == null)
                return;

            PivotStopRows = Pivot.Stops
                .Select((Stop, Index) => new PivotStopRow(
                    Stop.FirstHaul == Stop.LastHaul ? $"Haul {Stop.FirstHaul}" : $"Hauls {Stop.FirstHaul} to {Stop.LastHaul}",
                    HaulPlanStatistics.FormatBearing(Stop.BearingDeg),
                    Index == 0 ? string.Empty : HaulPlanStatistics.FormatPivotTurn(Stop),
                    Index == Now ? Avalonia.Media.FontWeight.Bold : Avalonia.Media.FontWeight.Normal))
                .ToList();
        }

        /// <summary>
        /// Lists the low spots to fill before planing, once the slider is past the hauling.
        /// </summary>
        /// <param name="Data">Haul plan, or null.</param>
        /// <param name="StepIndex">Slider step, from 0.</param>
        private void RefreshFillSpots
            (
            HaulData? Data,
            int StepIndex
            )
        {
            IReadOnlyList<FillSpot> Spots = Data?.FillSpotsAtStep(StepIndex) ?? Array.Empty<FillSpot>();
            ShowFillSpots = Spots.Count > 0;
            if (Spots.Count == 0)
                return;

            DisplayUnitSystem Units = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;
            // Dirt packs down, so a yard of fill takes more than a yard of cut. Loads are counted the same way.
            double CutPerFill = HaulPlanStatistics.ResolveCutFillRatio(_Project);
            FillSpotRows = Spots
                .Select((Spot, Index) => new FillSpotRow(
                    (Index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    HaulPlanStatistics.FormatBankVolume(Spot.Yards * CutPerFill, Units),
                    HaulDisplayUnits.DepthToDisplay(Spot.DepthM * 1000.0, Units).ToString(
                        Units == DisplayUnitSystem.Metric ? "0" : "0.0",
                        System.Globalization.CultureInfo.InvariantCulture)
                        + (Units == DisplayUnitSystem.Metric ? " mm deep" : " in deep")))
                .ToList();
        }

        /// <summary>
        /// Shows what a landplane pass does, when the slider is on one.
        /// </summary>
        /// <param name="StepIndex">Slider step, from 0.</param>
        private void RefreshLandplanePass
            (
            int StepIndex
            )
        {
            HaulData? Data = _Project.HaulData;
            RefreshPivotStops(Data?.Payload.Pivot, StepIndex);
            RefreshFillSpots(Data, StepIndex);
            RefreshRainStep(StepIndex);
            if (Data?.Landplane is not LandplaneResult Landplane || Data.LandplanePassAt(StepIndex) is not int Number)
            {
                ShowLandplanePass = false;
                return;
            }

            DisplayUnitSystem Units = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;
            LandplanePass Pass = Landplane.Passes[Number];
            string Edge = HaulDisplayUnits.LengthToDisplay(Landplane.LengthFt, Units).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
                + (Units == DisplayUnitSystem.Metric ? " m" : " ft");
            LandplanePassTitle = $"Landplane pass {Number + 1} of {Landplane.Passes.Count}, {Pass.Direction}";
            LandplaneCloseCaption = HaulPlanStatistics.FormatToleranceCaption(LandplaneSimulator.CLOSE_MM, Units)
                + $" of design, over {Edge} from the edge";
            LandplaneBeforeLabel = HaulPlanStatistics.FormatCutCompletePercent(Landplane.CloseShareBefore);
            LandplaneAfterLabel = HaulPlanStatistics.FormatCutCompletePercent(Pass.CloseShare);
            ShowLandplanePass = true;
        }

        /// <summary>
        /// Updates route-scoped haul statistics for the supplied scrub index.
        /// </summary>
        /// <param name="RouteScrubIndex">Zero-based route scrub index.</param>
        private void RefreshHaulRouteStatistics
            (
            int RouteScrubIndex
            )
        {
            if (_HaulPlanSummary == null || _HaulCutFillPairs.Count == 0)
                return;

            RefreshLandplanePass(RouteScrubIndex);
            HaulRouteStatistics? RouteStats = HaulPlanStatistics.BuildRouteStatistics(
                _HaulCutFillPairs,
                RouteScrubIndex,
                _HaulPlanSummary);
            if (RouteStats == null)
                return;

            DisplayUnitSystem Units = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;
            HaulRouteTimeBeforeLabel = HaulPlanStatistics.FormatHours(RouteStats.TimeBeforeSeconds);
            HaulRouteCutBeforeLabel = HaulPlanStatistics.FormatBankVolume(RouteStats.CutBeforeBcy, Units);
            HaulRouteFillBeforeLabel = HaulPlanStatistics.FormatBankVolume(RouteStats.FillBeforeCy, Units);
            HaulRouteLoadLabel = HaulPlanStatistics.FormatBankVolume(RouteStats.LoadBcy, Units);
            HaulRouteTimeLabel = HaulPlanStatistics.FormatHours(RouteStats.RouteTimeSeconds);
            HaulRouteCutCompleteLabel = HaulPlanStatistics.FormatCutCompletePercent(RouteStats.CutCompleteFraction);
        }

        /// <summary>
        /// Clears cached haul plan statistics and hides the statistics overlay.
        /// </summary>
        private void ClearHaulPlanStatistics
            (
            )
        {
            _HaulPlanSummary = null;
            _HaulCutFillPairs = Array.Empty<HaulCutFillPairDto>();
            HasHaulPlanStatistics = false;
            ClearHaulPlanStatisticsLabels();
            OnPropertyChanged(nameof(ShowHaulPlanStatistics));
        }

        /// <summary>
        /// Clears formatted haul plan and route statistic labels.
        /// </summary>
        private void ClearHaulPlanStatisticsLabels
            (
            )
        {
            HaulPlanDesignCutLabel = string.Empty;
            HaulPlanTotalCutLabel = string.Empty;
            HaulPlanTotalFillLabel = string.Empty;
            HaulPlanTotalTimeLabel = string.Empty;
            ShowHaulDieselCost = false;
            HaulPlanDieselCostLabel = string.Empty;
            HaulRouteTimeBeforeLabel = string.Empty;
            HaulRouteCutBeforeLabel = string.Empty;
            HaulRouteFillBeforeLabel = string.Empty;
            HaulRouteLoadLabel = string.Empty;
            HaulRouteTimeLabel = string.Empty;
            HaulRouteCutCompleteLabel = string.Empty;
            ShowLandplanePass = false;
            ShowFillSpots = false;
            ShowPivotStops = false;
            ShowPivotMoveNow = false;
            ShowHaulFinish = false;
        }
    }
}
