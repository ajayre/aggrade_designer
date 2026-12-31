using System.Collections.ObjectModel;
using System.Globalization;

using Avalonia.Media;
using Avalonia.Threading;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using AgGradeDesigner.Core.Ai.SurfaceTools;
using AgGradeDesigner.Core.Color;
using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Export;
using AgGradeDesigner.Core.Export.CutSheet;
using AgGradeDesigner.Core.Export.Generic;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Import;
using AgGradeDesigner.Core.Lidar;
using AgGradeDesigner.Core.MapTools;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Core.Water;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Diagnostics;
using AgGradeDesigner.Helpers;
using AgGradeDesigner.Rendering;
using AgGradeDesigner.Services;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// Main window state: project, viewer bindings, toolbar and sidebar commands.
    /// </summary>
    public sealed partial class MainWindowViewModel : ViewModelBase
    {
        /// <summary>Default status-bar latitude before a project is loaded.</summary>
        private const double DEFAULT_STATUS_LATITUDE = Camera2DState.DEFAULT_CENTRE_LAT;

        /// <summary>Default status-bar longitude before a project is loaded.</summary>
        private const double DEFAULT_STATUS_LONGITUDE = Camera2DState.DEFAULT_CENTRE_LON;

        /// <summary>Default vertical exaggeration multiplier for 3D view.</summary>
        private const double DEFAULT_VERTICAL_EXAGGERATION = DisplaySettings.DEFAULT_VERTICAL_EXAGGERATION;

        /// <summary>Default viewport width used before the viewer reports its size.</summary>
        private const int DEFAULT_VIEWPORT_WIDTH = 800;

        /// <summary>Default viewport height used before the viewer reports its size.</summary>
        private const int DEFAULT_VIEWPORT_HEIGHT = 600;

        /// <summary>Fraction of field extent used when computing initial 3D camera distance.</summary>
        private const double CAMERA_DISTANCE_EXTENT_FACTOR = GeoConstants.MAP_FIT_VIEWPORT_FILL_FRACTION;

        /// <summary>Minimum orbit camera distance from the field in metres.</summary>
        private const double CAMERA_DISTANCE_MIN_M = 80.0;

        /// <summary>Maximum orbit camera distance from the field in metres.</summary>
        private const double CAMERA_DISTANCE_MAX_M = 5000.0;

        /// <summary>Bit shift used to extract the alpha channel from ARGB integers.</summary>
        private const int ARGB_ALPHA_SHIFT = 24;

        /// <summary>Bit shift used to extract the red channel from ARGB integers.</summary>
        private const int ARGB_RED_SHIFT = 16;

        /// <summary>Bit shift used to extract the green channel from ARGB integers.</summary>
        private const int ARGB_GREEN_SHIFT = 8;

        /// <summary>Bitmask used to isolate one ARGB byte.</summary>
        private const int ARGB_BYTE_MASK = 0xFF;

        /// <summary>Minimum progress percentage displayed in the status bar.</summary>
        private const int PROGRESS_PERCENT_MIN = 0;

        /// <summary>Maximum progress percentage displayed in the status bar.</summary>
        private const int PROGRESS_PERCENT_MAX = 100;

        /// <summary>Progress cap for the survey import reading phase.</summary>
        private const int IMPORT_PHASE_READING_MAX_PERCENT = 18;

        /// <summary>Progress cap for the survey import grid-building phase.</summary>
        private const int IMPORT_PHASE_BUILDING_MAX_PERCENT = 45;

        /// <summary>Progress cap for the survey import preview phase.</summary>
        private const int IMPORT_PHASE_PREVIEW_MAX_PERCENT = 72;

        /// <summary>Progress cap for the survey import finishing phase.</summary>
        private const int IMPORT_PHASE_FINISHING_MAX_PERCENT = 92;

        /// <summary>Progress cap for the project open reading phase.</summary>
        private const int OPEN_PHASE_READING_MAX_PERCENT = 12;

        /// <summary>Base progress percent when MLS smoothing begins.</summary>
        private const int MLS_PROGRESS_BASE_PERCENT = 15;

        /// <summary>Progress span allocated to MLS smoothing updates.</summary>
        private const int MLS_PROGRESS_SPAN_PERCENT = 40;

        /// <summary>Fallback progress percent when MLS phase is unknown.</summary>
        private const int MLS_PROGRESS_FALLBACK_PERCENT = 30;

        /// <summary>Progress percent reported when design grid build starts.</summary>
        private const int DESIGN_PROGRESS_GRID_BUILD_PERCENT = 5;

        /// <summary>Progress percent reported during design smoothing.</summary>
        private const int DESIGN_PROGRESS_SMOOTHING_PERCENT = 58;

        /// <summary>Progress percent reported when existing surface is ready.</summary>
        private const int DESIGN_PROGRESS_EXISTING_READY_PERCENT = 62;

        /// <summary>Progress percent reported during plane solve.</summary>
        private const int DESIGN_PROGRESS_PLANE_SOLVE_PERCENT = 72;

        /// <summary>Progress percent reported during cut/fill ratio solve.</summary>
        private const int DESIGN_PROGRESS_RATIO_SOLVE_PERCENT = 82;

        /// <summary>Progress percent reported during volume calculation.</summary>
        private const int DESIGN_PROGRESS_VOLUMES_PERCENT = 90;

        /// <summary>Progress shown while the design is balanced over the ground the scraper can reach.</summary>
        private const int DESIGN_BALANCE_PERCENT = 97;

        /// <summary>Progress percent reported while the roads and well pads are built into the design.</summary>
        private const int DESIGN_FEATURES_PERCENT = 98;

        /// <summary>Progress message shown while the roads and well pads are built into the design.</summary>
        private const string DESIGN_FEATURES_MESSAGE = "Building the roads and well pads…";

        /// <summary>Quiet time after an edit before the roads and pads are built again, in milliseconds.</summary>
        private const int FINISHED_GROUND_WAIT_MS = 700;

        /// <summary>Counts edits of roads, pads and the ground under them, so only the last one builds them again.</summary>
        private int _FinishedGroundEdit;

        /// <summary>Progress percent reported when design generation completes.</summary>
        private const int DESIGN_PROGRESS_COMPLETE_PERCENT = 100;

        /// <summary>Fallback progress percent for unknown design phases.</summary>
        private const int DESIGN_PROGRESS_UNKNOWN_PERCENT = 50;

        /// <summary>Progress percent reported immediately after survey file read completes.</summary>
        private const int SURVEY_IMPORT_PROGRESS_AFTER_READ_PERCENT = 20;

        /// <summary>Active project document owned by the main window.</summary>
        private ProjectDocument _Project = new ProjectDocument();

        /// <summary>Session map-editing tool data overlay (TOOLS-SPEC §4).</summary>
        private readonly ToolDataSession _ToolDataSession = new ToolDataSession();

        /// <summary>Currently active map-editing toggle tool, if any.</summary>
        private MapEditingToolKind _ActiveMapTool = MapEditingToolKind.None;

        /// <summary>View centre latitude mirrored for status bar revert when the pointer leaves.</summary>
        private double _StatusBarCentreLatitude = DEFAULT_STATUS_LATITUDE;

        /// <summary>View centre longitude mirrored for status bar revert when the pointer leaves.</summary>
        private double _StatusBarCentreLongitude = DEFAULT_STATUS_LONGITUDE;

        /// <summary>True while the pointer is over an active field viewer control.</summary>
        private bool _PointerOverView;

        /// <summary>
        /// Window title derived from the project name and modified flag.
        /// </summary>
        [ObservableProperty]
        private string _ProjectTitle = "Untitled";

        /// <summary>
        /// Application name and version shown in the toolbar.
        /// </summary>
        public string ApplicationBranding { get; } = FormatApplicationBranding();

        /// <summary>
        /// Formats the product name and major.minor.patch version for the toolbar.
        /// </summary>
        /// <returns>Branding text shown in the main window toolbar.</returns>
        static private string FormatApplicationBranding
            (
            )
        {
            Version Version = Version.Parse(ProjectDocument.APPLICATION_VERSION);
            return $"AgGrade Designer V{Version.ToString(3)}";
        }

        /// <summary>
        /// Status bar latitude formatted for display (pointer position while hovering the view).
        /// </summary>
        [ObservableProperty]
        private string _StatusLatitude = CoordinateFormat.FormatLatitude(DEFAULT_STATUS_LATITUDE);

        /// <summary>
        /// Status bar longitude formatted for display (pointer position while hovering the view).
        /// </summary>
        [ObservableProperty]
        private string _StatusLongitude = CoordinateFormat.FormatLongitude(DEFAULT_STATUS_LONGITUDE);

        /// <summary>
        /// Whether the 2D map view mode toggle is active.
        /// </summary>
        [ObservableProperty]
        private bool _IsTwoD = true;

        /// <summary>
        /// Whether the 3D orbit view mode toggle is active.
        /// </summary>
        [ObservableProperty]
        private bool _IsThreeD;

        /// <summary>
        /// Whether the existing-surface content view button is highlighted.
        /// </summary>
        [ObservableProperty]
        private bool _IsExistingActive;

        /// <summary>
        /// Whether the proposed design content view button is highlighted.
        /// </summary>
        [ObservableProperty]
        private bool _IsProposedActive;

        /// <summary>
        /// Whether the cut/fill content view button is highlighted.
        /// </summary>
        [ObservableProperty]
        private bool _IsCutFillActive;

        /// <summary>
        /// Whether the Add Point tool button is highlighted.
        /// </summary>
        [ObservableProperty]
        private bool _IsAddPointToolActive;

        /// <summary>
        /// Whether the Add Polyline tool button is highlighted.
        /// </summary>
        [ObservableProperty]
        private bool _IsAddPolylineToolActive;

        /// <summary>
        /// Whether the Erase tool button is highlighted.
        /// </summary>
        [ObservableProperty]
        private bool _IsEraseToolActive;

        /// <summary>
        /// Whether the Polygon tool button is highlighted.
        /// </summary>
        [ObservableProperty]
        private bool _IsPolygonToolActive;

        /// <summary>
        /// Session map-editing tool data exposed to the field viewer and AI tools API.
        /// </summary>
        public ToolDataSession ToolDataSession => _ToolDataSession;

        /// <summary>
        /// Active map-editing tool forwarded to the field viewer.
        /// </summary>
        public MapEditingToolKind ActiveMapTool => _ActiveMapTool;

        /// <summary>
        /// Whether map-editing tool buttons are enabled (2D field views only, requires a loaded design surface).
        /// </summary>
        public bool CanUseMapTools =>
            CanProposedView &&
            IsTwoD &&
            !IsViewerBusy &&
            IsMapToolFieldView;

        /// <summary>
        /// Whether add-point, polyline, and polygon tools are enabled.
        /// </summary>
        public bool CanAddMapToolData => CanUseMapTools;

        /// <summary>
        /// Returns whether the active field content view supports map-editing tools.
        /// </summary>
        private bool IsMapToolFieldView =>
            FieldContentView is FieldContentView.Existing
                or FieldContentView.Proposed
                or FieldContentView.CutFill
                or FieldContentView.Haul;

        /// <summary>
        /// Whether the current project includes survey data.
        /// </summary>
        [ObservableProperty]
        private bool _HasSurvey;

        /// <summary>
        /// Whether the current project includes a generated design.
        /// </summary>
        [ObservableProperty]
        private bool _HasDesign;

        /// <summary>
        /// Whether the Design panel command is enabled.
        /// </summary>
        [ObservableProperty]
        private bool _CanDesign;

        /// <summary>True while viewer or design progress overlays block project-panel interactions.</summary>
        public bool IsProjectPanelBusy => IsViewerBusy || IsDesignBusy;

        /// <summary>Whether the Survey project-panel action is enabled.</summary>
        public bool CanOpenSurveyPanel => HasSurvey && !IsProjectPanelBusy;

        /// <summary>Whether the Design project-panel action is enabled.</summary>
        public bool CanOpenDesignPanel => HasSurvey && !IsProjectPanelBusy;

        /// <summary>Whether the Haul project-panel action is enabled.</summary>
        public bool CanOpenHaulPanel => HasDesign && !IsProjectPanelBusy;

        /// <summary>True when the Water dialog can be opened.</summary>
        public bool CanOpenWaterPanel => HasSurvey && !IsProjectPanelBusy;

        /// <summary>Whether the AI project-panel action is enabled.</summary>
        public bool CanOpenAiPanel => HasDesign && !IsProjectPanelBusy;

        /// <summary>
        /// Whether the Features project-panel action is enabled.
        /// Wells and roads are placed on the survey, so the button stays off until survey data is loaded.
        /// </summary>
        public bool CanOpenFeaturesPanel => HasSurvey && !IsProjectPanelBusy;

        /// <summary>Whether the Slice project-panel action is enabled.</summary>
        public bool CanOpenSlicePanel => HasSurvey && !IsProjectPanelBusy;

        /// <summary>Whether the Settings project-panel action is enabled.</summary>
        public bool CanOpenSettingsPanel => !IsProjectPanelBusy;

        /// <summary>
        /// Whether the proposed surface view can be selected.
        /// </summary>
        [ObservableProperty]
        private bool _CanProposedView;

        /// <summary>
        /// Whether the cut/fill comparison view can be selected.
        /// </summary>
        [ObservableProperty]
        private bool _CanCutFillView;

        /// <summary>
        /// Whether the elevation legend sidebar is visible.
        /// </summary>
        [ObservableProperty]
        private bool _ShowLegend;

        /// <summary>
        /// Whether the contour distances are shown above the legend colours.
        /// </summary>
        [ObservableProperty]
        private bool _ShowContourSpacing;

        /// <summary>
        /// Height between neighbouring contour lines, with its unit.
        /// </summary>
        [ObservableProperty]
        private string _MinorContourText = string.Empty;

        /// <summary>
        /// Height between colour changes, with its unit.
        /// </summary>
        [ObservableProperty]
        private string _MajorContourText = string.Empty;

        /// <summary>
        /// Whether the vertical exaggeration slider is visible (3D mode).
        /// </summary>
        [ObservableProperty]
        private bool _ShowVerticalExaggeration;

        /// <summary>
        /// Vertical exaggeration multiplier bound to the 3D viewer.
        /// </summary>
        [ObservableProperty]
        private double _VerticalExaggeration = DEFAULT_VERTICAL_EXAGGERATION;

        /// <summary>
        /// Formatted vertical exaggeration label for the status bar.
        /// </summary>
        [ObservableProperty]
        private string _VerticalExaggerationLabel = FormatVerticalExaggerationLabel(DEFAULT_VERTICAL_EXAGGERATION);

        /// <summary>
        /// Opacity percentage for the active topo or cut/fill colour surface.
        /// </summary>
        [ObservableProperty]
        private double _TopoCutFillOpacity = DisplaySettings.OPACITY_PERCENT_MAX;

        /// <summary>
        /// Formatted topo/cut-fill opacity label for the sidebar slider.
        /// </summary>
        [ObservableProperty]
        private string _TopoCutFillOpacityLabel = "100%";

        /// <summary>
        /// Survey point overlay visibility toggle.
        /// </summary>
        [ObservableProperty]
        private bool _SurveyPointsToggle = true;

        /// <summary>
        /// Whether the survey points overlay toggle is enabled (Existing view only).
        /// </summary>
        public bool SurveyPointsToggleEnabled => HasSurvey && IsExistingActive;

        /// <summary>
        /// Contour overlay visibility toggle.
        /// </summary>
        [ObservableProperty]
        private bool _ContoursToggle = true;

        /// <summary>
        /// Hillshade overlay visibility toggle.
        /// </summary>
        [ObservableProperty]
        private bool _HillshadeToggle = true;

        /// <summary>
        /// Benchmark marker overlay visibility toggle.
        /// </summary>
        [ObservableProperty]
        private bool _BenchmarksToggle = true;

        /// <summary>
        /// Saved road and well pad visibility toggle.
        /// </summary>
        [ObservableProperty]
        private bool _FeaturesToggle = true;

        /// <summary>
        /// Shows the ridge line, the slope arrows and the names of the areas.
        /// </summary>
        [ObservableProperty]
        private bool _DesignMarksToggle = true;

        /// <summary>
        /// Feature edit mode at the last session change, so the start of an edit can be told from a later step.
        /// </summary>
        private FeatureEditMode _LastFeatureEditMode = FeatureEditMode.None;

        /// <summary>
        /// Haul transport flow arrow overlay visibility toggle.
        /// </summary>
        [ObservableProperty]
        private bool _HaulFlowToggle;

        /// <summary>
        /// Surface water layer decoration visibility toggle.
        /// </summary>
        [ObservableProperty]
        private bool _WaterToggle;

        /// <summary>
        /// Shows the proposed surface over the current ground in the haul 3D view.
        /// </summary>
        [ObservableProperty]
        private bool _DesignOverlayToggle;

        /// <summary>
        /// Center pivot visibility toggle.
        /// </summary>
        [ObservableProperty]
        private bool _PivotToggle = true;

        /// <summary>
        /// Visibility toggle of the ditches to cut before rain.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowDitchKey))]
        private bool _DitchesToggle = true;

        /// <summary>
        /// Satellite basemap visibility toggle.
        /// </summary>
        [ObservableProperty]
        private bool _SatelliteToggle;

        /// <summary>
        /// Whether the benchmarks overlay toggle is enabled (benchmarks present).
        /// </summary>
        [ObservableProperty]
        private bool _BenchmarksToggleEnabled;

        /// <summary>
        /// Whether the haul flow overlay toggle is enabled (haul flow arrows present).
        /// </summary>
        [ObservableProperty]
        private bool _HaulFlowToggleEnabled;

        /// <summary>
        /// Whether the water layer overlay toggle is enabled for the active view.
        /// </summary>
        [ObservableProperty]
        private bool _WaterToggleEnabled;

        /// <summary>
        /// Whether the contours overlay toggle is enabled.
        /// </summary>
        public bool ContoursToggleEnabled => HasSurvey && (!IsHaulActive || IsThreeD);

        /// <summary>
        /// Whether the hillshade overlay toggle is enabled.
        /// </summary>
        public bool HillshadeToggleEnabled => HasSurvey && (!IsHaulActive || IsThreeD);

        /// <summary>
        /// Whether the proposed overlay toggle is enabled (haul 3D view only).
        /// </summary>
        public bool DesignOverlayToggleEnabled => IsHaulActive && IsThreeD;

        /// <summary>
        /// Whether the pivot toggle is enabled: in the haul view, when the hauls work around the pivot or the plan on show does.
        /// </summary>
        public bool PivotToggleEnabled => IsHaulActive &&
            ((_Project.HaulSettings.Pivot && (_Project.Features.Pivot != null)) || (_Project.HaulData?.Payload.Pivot != null));

        /// <summary>
        /// Whether the ditches toggle is enabled: in the haul view, once ditches are planned.
        /// </summary>
        public bool DitchesToggleEnabled => IsHaulActive && HasDrainPlan && (_Project.Water.DrainPlan?.Ditches.Count > 0);

        /// <summary>
        /// Whether the key to the depth colors of the ditches is shown.
        /// </summary>
        public bool ShowDitchKey => DitchesToggleEnabled && DitchesToggle && IsThreeD &&
            new DisplaySettings { TopoCutFillOpacityPercent = TopoCutFillOpacity }.BelowSurfaceShare > 0.0;

        /// <summary>
        /// Whether the key to the proposed overlay is shown over the viewer.
        /// </summary>
        public bool ShowDesignOverlayKey => DesignOverlayToggleEnabled && DesignOverlayToggle;

        /// <summary>
        /// Whether the ground is faded out, so that the proposed overlay has nothing to be compared with.
        /// </summary>
        public bool IsGroundHidden => new DisplaySettings { TopoCutFillOpacityPercent = TopoCutFillOpacity }.IsSurfaceHidden;

        /// <summary>
        /// Whether the central viewer is performing background preparation work.
        /// </summary>
        [ObservableProperty]
        private bool _IsViewerBusy;

        /// <summary>
        /// True when 2D/3D mode toggles are allowed (including while the haul view is active).
        /// </summary>
        public bool CanSwitchViewerView => !IsViewerBusy;

        /// <summary>
        /// True when the 3D view toggle is allowed (haul view requires a cached cut/fill frame).
        /// </summary>
        public bool CanSwitchToThreeDView =>
            !IsViewerBusy &&
            (!IsHaulActive || HasCurrentHaulCutFillFrame);

        partial void OnIsViewerBusyChanged
            (
            bool Value
            )
        {
            if (Value)
                DeactivateMapTool();

            NotifyViewSwitchAvailability();
            NotifyProjectPanelAvailability();
            NotifyMapToolAvailability();
        }

        /// <summary>
        /// Refreshes project-panel availability when design busy state changes.
        /// </summary>
        /// <param name="Value">New design-busy flag.</param>
        partial void OnIsDesignBusyChanged
            (
            bool Value
            )
        {
            NotifyProjectPanelAvailability();
        }

        /// <summary>
        /// Notifies bindings and commands for the PROJECT sidebar panel enablement rules.
        /// </summary>
        private void NotifyProjectPanelAvailability
            (
            )
        {
            OnPropertyChanged(nameof(IsProjectPanelBusy));
            OnPropertyChanged(nameof(CanOpenSurveyPanel));
            OnPropertyChanged(nameof(CanOpenDesignPanel));
            OnPropertyChanged(nameof(CanOpenHaulPanel));
            OnPropertyChanged(nameof(CanOpenWaterPanel));
            OnPropertyChanged(nameof(CanOpenAiPanel));
            OnPropertyChanged(nameof(CanOpenFeaturesPanel));
            OnPropertyChanged(nameof(CanOpenSlicePanel));
            OnPropertyChanged(nameof(CanOpenSettingsPanel));
            CanDesign = HasSurvey && !IsProjectPanelBusy;
            ShowSurveyStatisticsCommand.NotifyCanExecuteChanged();
            ToggleDesignPanelCommand.NotifyCanExecuteChanged();
            OpenWaterDialogCommand.NotifyCanExecuteChanged();
            NotifyGenerateHaulAvailability();
            ToggleAiPanelCommand.NotifyCanExecuteChanged();
            ToggleFeaturesPanelCommand.NotifyCanExecuteChanged();
            ToggleSlicePanelCommand.NotifyCanExecuteChanged();
            OpenSettingsDialogCommand.NotifyCanExecuteChanged();
            Features.NotifyAvailability();
            Slices.NotifyAvailability();
            Design.NotifyAvailability();
        }

        /// <summary>
        /// Notifies bindings and commands that depend on viewer busy state.
        /// </summary>
        private void NotifyViewSwitchAvailability
            (
            )
        {
            OnPropertyChanged(nameof(CanSwitchViewerView));
            OnPropertyChanged(nameof(CanSwitchToThreeDView));
            NotifyOverlayToggleAvailability();
            SelectExistingCommand.NotifyCanExecuteChanged();
            SelectProposedCommand.NotifyCanExecuteChanged();
            SelectCutFillCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// Refreshes overlay toggle enablement when haul view mode or survey availability changes.
        /// </summary>
        private void NotifyOverlayToggleAvailability
            (
            )
        {
            OnPropertyChanged(nameof(ContoursToggleEnabled));
            OnPropertyChanged(nameof(HillshadeToggleEnabled));
            OnPropertyChanged(nameof(SurveyPointsToggleEnabled));
            OnPropertyChanged(nameof(HaulFlowToggleEnabled));
            OnPropertyChanged(nameof(DesignOverlayToggleEnabled));
            OnPropertyChanged(nameof(PivotToggleEnabled));
            NotifyDitchesToggle();
            OnPropertyChanged(nameof(ShowDesignOverlayKey));
        }

        /// <summary>
        /// Refreshes map-editing tool command availability when view mode or content view changes.
        /// </summary>
        private void NotifyMapToolAvailability
            (
            )
        {
            OnPropertyChanged(nameof(CanUseMapTools));
            OnPropertyChanged(nameof(CanAddMapToolData));
            AddPointToolCommand.NotifyCanExecuteChanged();
            AddPolylineToolCommand.NotifyCanExecuteChanged();
            PolygonToolCommand.NotifyCanExecuteChanged();
            EraseToolCommand.NotifyCanExecuteChanged();
        }

        private bool CanSelectExistingView
            (
            )
        {
            return HasSurvey && !IsViewerBusy;
        }

        private bool CanSelectProposedView
            (
            )
        {
            return CanProposedView && !IsViewerBusy;
        }

        private bool CanSelectCutFillView
            (
            )
        {
            return CanCutFillView && !IsViewerBusy;
        }

        /// <summary>
        /// Status text shown over the viewer progress overlay.
        /// </summary>
        [ObservableProperty]
        private string _ViewerBusyMessage = "";

        /// <summary>
        /// Graphics runtime summary shown in the status bar (Vulkan probe at startup).
        /// </summary>
        [ObservableProperty]
        private string _GraphicsRuntimeStatus = "";

        /// <summary>
        /// Whether the AI chat panel is visible below the field viewer.
        /// </summary>
        [ObservableProperty]
        private bool _IsAiPanelVisible;

        /// <summary>
        /// Whether the Features palette is docked below the field viewer.
        /// </summary>
        [ObservableProperty]
        private bool _IsFeaturesPanelVisible;

        /// <summary>
        /// Whether the Slice panel is docked below the field viewer. The slice lines only show while it is.
        /// </summary>
        [ObservableProperty]
        private bool _IsSlicePanelVisible;

        /// <summary>
        /// Whether the Design panel is docked below the field viewer.
        /// </summary>
        [ObservableProperty]
        private bool _IsDesignPanelVisible;

        /// <summary>
        /// True when the AI chat panel is hidden.
        /// </summary>
        public bool IsAiPanelHidden => !IsAiPanelVisible;

        /// <summary>
        /// True when a bottom palette (AI chat, Design, Features or Slice) is docked under the field viewer.
        /// </summary>
        public bool IsBottomPaletteVisible => IsAiPanelVisible || IsDesignPanelVisible || IsFeaturesPanelVisible || IsSlicePanelVisible;

        /// <summary>
        /// True when no bottom palette is open and the field viewer uses the full central height.
        /// </summary>
        public bool IsFullViewerVisible => !IsBottomPaletteVisible;

        /// <summary>
        /// Notifies layout bindings after the AI palette opens or closes.
        /// </summary>
        /// <param name="Value">New AI palette visibility.</param>
        partial void OnIsAiPanelVisibleChanged
            (
            bool Value
            )
        {
            NotifyBottomPaletteLayout();
        }

        /// <summary>
        /// Notifies layout bindings after the Features palette opens or closes.
        /// </summary>
        /// <param name="Value">New Features palette visibility.</param>
        partial void OnIsFeaturesPanelVisibleChanged
            (
            bool Value
            )
        {
            NotifyBottomPaletteLayout();
            RefreshOpenings();
        }

        /// <summary>
        /// Shows or hides the slice lines with the Slice panel.
        /// </summary>
        /// <param name="Value">New Slice panel visibility.</param>
        partial void OnIsSlicePanelVisibleChanged
            (
            bool Value
            )
        {
            Slices.SetOpen(Value);
            NotifyBottomPaletteLayout();
        }

        /// <summary>
        /// Stops drawing or editing the ridge when the Design panel closes, and shows or hides the slope arrows of the field.
        /// </summary>
        /// <param name="Value">New Design panel visibility.</param>
        partial void OnIsDesignPanelVisibleChanged
            (
            bool Value
            )
        {
            Design.SetOpen(Value);
            NotifyBottomPaletteLayout();
            InvalidateViewerVisual?.Invoke();
        }

        /// <summary>
        /// Notifies bindings that depend on which bottom palette, if any, is docked.
        /// </summary>
        private void NotifyBottomPaletteLayout
            (
            )
        {
            OnPropertyChanged(nameof(IsAiPanelHidden));
            OnPropertyChanged(nameof(IsBottomPaletteVisible));
            OnPropertyChanged(nameof(IsFullViewerVisible));
        }

        /// <summary>
        /// View model for the embedded AI chat panel.
        /// </summary>
        public AiChatViewModel AiChat { get; }

        /// <summary>
        /// Well and road placement session shared with the field viewers.
        /// </summary>
        public FeatureEditSession FeatureEdits { get; }

        /// <summary>
        /// Wells and Roads lists shown in the bottom Features palette.
        /// </summary>
        public FeaturesPaletteViewModel Features { get; }

        /// <summary>
        /// Slice lines shared with the field viewer.
        /// </summary>
        public SliceEditSession SliceEdits { get; }

        /// <summary>
        /// Slice list and cross section shown in the bottom Slice panel.
        /// </summary>
        public SlicePaletteViewModel Slices { get; }

        /// <summary>
        /// Ridge line shared with the field viewer.
        /// </summary>
        public SliceEditSession RidgeEdits { get; }

        /// <summary>
        /// Design settings and ridge shown in the bottom Design panel.
        /// </summary>
        public DesignPaletteViewModel Design { get; }

        /// <summary>
        /// Viewer preparation progress from 0 to 100.
        /// </summary>
        [ObservableProperty]
        private double _ViewerBusyProgress;

        /// <summary>True while a viewport-size cache miss is redrawing the field.</summary>
        [ObservableProperty]
        private bool _IsFrameCacheRebuildBusy;

        /// <summary>Progress from 0 to 100 for a viewport-size cache miss.</summary>
        [ObservableProperty]
        private double _FrameCacheRebuildProgress;

        /// <summary>Status text for the viewport-size cache-miss progress bar.</summary>
        [ObservableProperty]
        private string _FrameCacheRebuildMessage = "";

        /// <summary>Highest progress shown for the current cache-miss redraw, so the bar does not move backward.</summary>
        private int _FrameCacheRebuildFloor;

        /// <summary>
        /// Whether a design calculation is running on a worker thread.
        /// </summary>
        [ObservableProperty]
        private bool _IsDesignBusy;

        /// <summary>
        /// Design calculation progress from 0 to 100.
        /// </summary>
        [ObservableProperty]
        private double _DesignBusyProgress;

        /// <summary>
        /// Status text shown on the design-generation overlay in the central viewer.
        /// </summary>
        [ObservableProperty]
        private string _DesignBusyMessage = "";

        /// <summary>
        /// Second line under <see cref="DesignBusyMessage"/>: what is being worked on right now. Empty hides it.
        /// </summary>
        [ObservableProperty]
        private string _DesignBusyDetail = "";

        /// <summary>True while the project file is being written. The window takes no input until it is done.</summary>
        [ObservableProperty]
        private bool _IsSaving;

        /// <summary>Save progress from 0 to 100.</summary>
        [ObservableProperty]
        private double _SaveProgress;

        /// <summary>Status text under the save progress bar.</summary>
        [ObservableProperty]
        private string _SaveMessage = "";

        /// <summary>Prevents view-mode toggle handlers from re-entering during programmatic sync.</summary>
        private bool _SuppressModeChange;

        /// <summary>Prevents display-toggle handlers from writing back during programmatic sync.</summary>
        private bool _SuppressDisplaySync;

        /// <summary>Ensures viewer overlay progress never decreases during one busy session.</summary>
        private readonly MonotonicProgressTracker _ViewerBusyProgressTracker = new MonotonicProgressTracker();

        /// <summary>True when the next 3D entry should queue the standard initial camera fit.</summary>
        private bool _ApplyInitial3DCameraOnNextEntry;

        /// <summary>No-op progress reporter used when viewer preparation does not report progress.</summary>
        private static readonly IProgress<int> EmptyViewerProgress = new Progress<int>(_ => { });

        /// <summary>
        /// Optional callback that rebuilds and warms the field viewer on a worker thread.
        /// </summary>
        public Func<IProgress<int>, ViewMode, Task<bool>>? PrepareViewerAsync { get; set; }

        /// <summary>
        /// Optional callback that queues post-import background prewarm on the viewer.
        /// </summary>
        public Action? ScheduleViewerBackgroundPrewarm { get; set; }

        /// <summary>
        /// Optional callback that rebuilds composite frames at the live viewport before import handoff completes.
        /// </summary>
        public Func<Task>? EnsureViewerImportHandoffReadyAsync { get; set; }

        /// <summary>
        /// Optional callback for progressive viewer prepare (preview frame, then full quality).
        /// </summary>
        public Func<IProgress<int>, Action, ViewMode, Task>? PrepareViewerProgressiveAsync { get; set; }

        /// <summary>
        /// Optional callback that reports whether a cached frame exists for the target view mode.
        /// </summary>
        public Func<ViewMode, bool>? HasCachedViewerFrame { get; set; }

        /// <summary>
        /// Optional callback that reports whether viewer preparation can reuse an existing frame cache.
        /// </summary>
        public Func<ViewMode, bool>? CanReusePreparedViewerFrame { get; set; }

        /// <summary>
        /// When true, the main window skips frame-cache invalidation during view-mode transitions.
        /// </summary>
        internal bool SuppressViewerFrameInvalidation { get; set; }

        /// <summary>
        /// Optional callback that queues initial 3D camera fit on the worker thread.
        /// </summary>
        public Action? QueueInitial3DCameraFit { get; set; }

        /// <summary>
        /// Optional callback that pushes the pinned haul 3D scrub index to viewer controls before prepare.
        /// </summary>
        public Action<int>? SyncHaulThreeDRouteScrubIndexToViewer { get; set; }

        /// <summary>
        /// Optional callback that discards cached 3D frame bitmaps after the orbit camera changes.
        /// </summary>
        public Action? InvalidateViewer3DFrameCache { get; set; }

        /// <summary>
        /// Optional callback that discards cached 2D frame bitmaps before entering 2D view.
        /// </summary>
        public Action? InvalidateViewer2DFrameCache { get; set; }

        /// <summary>
        /// Cancels in-flight 3D interactive frame workers without discarding warm cached frames.
        /// </summary>
        public Action? CancelViewer3DInteractiveFrameBuilds { get; set; }

        /// <summary>
        /// Cancels in-flight 2D interactive frame workers without discarding warm cached frames.
        /// </summary>
        public Action? CancelViewer2DInteractiveFrameBuilds { get; set; }

        /// <summary>
        /// Rebuilds the elevation mesh from the current design grid on all viewers.
        /// </summary>
        public Action? InvalidateViewerSurface { get; set; }

        /// <summary>
        /// Requests a lightweight redraw on all viewers without rebuilding topo or frame caches.
        /// </summary>
        public Action? InvalidateViewerVisual { get; set; }

        /// <summary>
        /// Writes the field view on screen to a picture file.
        /// </summary>
        public Action<string>? SaveViewerImage { get; set; }

        /// <summary>
        /// Writes the open cross section to a picture file.
        /// </summary>
        public Action<string>? SaveSliceImage { get; set; }

        /// <summary>
        /// While true, haul frame binding updates coalesce to a single viewer redraw.
        /// </summary>
        internal bool IsApplyingHaulFrame { get; set; }

        /// <summary>
        /// Optional callback invoked before viewer preparation so the UI thread does not sync-render.
        /// </summary>
        public Action? EnterViewerTransition { get; set; }

        /// <summary>
        /// Optional callback that blocks viewer pointer and wheel input during AGD import.
        /// </summary>
        public Action? EnterImportInputBlock { get; set; }

        /// <summary>
        /// Optional callback that restores viewer pointer and wheel input after AGD import handoff.
        /// </summary>
        public Action? ExitImportInputBlock { get; set; }

        /// <summary>
        /// Optional callback invoked after import handoff completes successfully.
        /// </summary>
        public Action? MarkViewerImportHandoffPendingFirstDraw { get; set; }

        /// <summary>
        /// Optional callback invoked after viewer preparation completes.
        /// </summary>
        public Action? ExitViewerTransition { get; set; }

        /// <summary>
        /// Optional callback that publishes the latest cached viewer frame to the screen.
        /// </summary>
        public Action? PresentViewerCachedFrame { get; set; }

        /// <summary>
        /// Optional callback returning true when all composite layer bitmaps are ready for the current view.
        /// </summary>
        public Func<bool>? HasMaterializedViewerCompositeFrame { get; set; }

        /// <summary>
        /// Optional callback returning the active viewer viewport size in pixels.
        /// </summary>
        public Func<(int Width, int Height)>? GetViewerViewportSize { get; set; }

        /// <summary>
        /// Optional callback that writes detailed import handoff diagnostics from the active viewer.
        /// </summary>
        public Action<string>? WriteViewerImportDiagnosticsDelegate { get; set; }

        /// <summary>
        /// Optional callback invoked when import prepare finishes so the viewer surface stays clean.
        /// </summary>
        public Action? MarkViewerImportPrepareComplete { get; set; }

        /// <summary>
        /// Optional callback that clears the viewer after the project is reset to empty.
        /// </summary>
        public Action? ResetViewerForEmptyProject { get; set; }

        /// <summary>
        /// Legend colour bands for the active field content view.
        /// </summary>
        public ObservableCollection<LegendBandViewModel> LegendBands { get; } = new ObservableCollection<LegendBandViewModel>();

        /// <summary>
        /// The open project document shared with persistence and rendering.
        /// </summary>
        public ProjectDocument Project => _Project;

        /// <summary>
        /// Current 2D or 3D viewer mode from project viewer state.
        /// </summary>
        public ViewMode ViewMode => _Project.ViewerState.ViewMode;

        /// <summary>
        /// Active field surface view (existing, proposed, cut/fill).
        /// </summary>
        public FieldContentView FieldContentView => _Project.ViewerState.FieldContentView;

        /// <summary>
        /// Layer and overlay display settings bound to the map viewer.
        /// </summary>
        public DisplaySettings Display => _Project.ViewerState.Display;

        /// <summary>
        /// Map centre latitude in degrees (WGS84).
        /// </summary>
        public double CentreLat => _Project.ViewerState.Camera2D.CentreLat;

        /// <summary>
        /// Map centre longitude in degrees (WGS84).
        /// </summary>
        public double CentreLon => _Project.ViewerState.Camera2D.CentreLon;

        /// <summary>
        /// Map zoom factor for the 2D camera.
        /// </summary>
        public double Zoom => _Project.ViewerState.Camera2D.Zoom;

        /// <summary>
        /// 3D orbit heading in degrees.
        /// </summary>
        public double OrbitHeading => _Project.ViewerState.Camera3D.OrbitHeadingDeg;

        /// <summary>
        /// 3D orbit pitch in degrees.
        /// </summary>
        public double OrbitPitch => _Project.ViewerState.Camera3D.OrbitPitchDeg;

        /// <summary>
        /// 3D camera distance from the orbit pivot in metres.
        /// </summary>
        public double OrbitDistance => _Project.ViewerState.Camera3D.DistanceM;

        /// <summary>
        /// 3D orbit pivot latitude in degrees.
        /// </summary>
        public double OrbitCentreLat => _Project.ViewerState.Camera3D.OrbitCentreLat;

        /// <summary>
        /// 3D orbit pivot longitude in degrees.
        /// </summary>
        public double OrbitCentreLon => _Project.ViewerState.Camera3D.OrbitCentreLon;

        /// <summary>
        /// Initializes the main window view model and synchronizes bindings from the default project.
        /// </summary>
        public MainWindowViewModel
            (
            )
        {
            FeatureEdits = new FeatureEditSession();
            Features = new FeaturesPaletteViewModel(
                () => _Project,
                FeatureEdits,
                () => UserSettingsService.Instance.ActiveDisplayUnitsSettings.System,
                () =>
                {
                    _Project.MarkModified();
                    RefreshTitle();
                    OnPropertyChanged(nameof(PivotToggleEnabled));
                    // Features are drawn on the map, so a delete has to redraw as well as mark the file dirty.
                    InvalidateViewerVisual?.Invoke();
                    _ = RefreshFinishedGroundAfterEditAsync();
                },
                OnExclusionsMoved,
                OnExitsMoved,
                RefreshOpenings,
                () => IsProjectPanelBusy);
            FeatureEdits.Changed += OnFeatureEditChanged;
            SliceEdits = new SliceEditSession();
            Slices = new SlicePaletteViewModel(
                () => _Project,
                SliceEdits,
                () => RouteScrubIndex,
                () => UserSettingsService.Instance.ActiveDisplayUnitsSettings.System,
                () => IsProjectPanelBusy);
            SliceEdits.Changed += _ => InvalidateViewerVisual?.Invoke();
            SliceEdits.Edited += () =>
            {
                _Project.MarkModified();
                RefreshTitle();
                InvalidateViewerVisual?.Invoke();
            };
            RidgeEdits = new SliceEditSession();
            Design = new DesignPaletteViewModel(
                () => _Project,
                RidgeEdits,
                () => UserSettingsService.Instance.ActiveDisplayUnitsSettings.System,
                () => IsProjectPanelBusy,
                () =>
                {
                    _Project.MarkModified();
                    RefreshTitle();
                    InvalidateViewerVisual?.Invoke();
                },
                CalculateDesignAsync);
            Design.DirectionArrow.Changed += () => InvalidateViewerVisual?.Invoke();
            RidgeEdits.Changed += _ =>
            {
                // Otherwise a new ridge would vanish from the map as soon as it was drawn.
                if (RidgeEdits.IsOpen)
                    DesignMarksToggle = true;
                InvalidateViewerVisual?.Invoke();
            };
            PropertyChanged += (_, Args) =>
            {
                // The cross section shows the ground of the view and the haul on screen, and the benchmarks when they are on.
                if (Args.PropertyName is nameof(FieldContentView) or nameof(RouteScrubIndex) or nameof(Display))
                    Slices.RefreshProfile();
            };
            AiChat = new AiChatViewModel(
                () => _Project,
                () => UserSettingsService.Instance.ActiveAiSettings,
                () => _ToolDataSession);
            AiChat.SurfaceEditLifecycleChanged += OnAiSurfaceEditLifecycleChanged;
            _ToolDataSession.Changed += OnToolDataSessionChanged;
            InitializeHaulIntegration();
            RefreshAll();
        }

        /// <summary>
        /// Requests a viewer redraw when AI surface preview or commit state changes.
        /// </summary>
        /// <param name="Kind">Lifecycle event kind.</param>
        private void OnAiSurfaceEditLifecycleChanged
            (
            SurfaceEditLifecycleKind Kind
            )
        {
            if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() => OnAiSurfaceEditLifecycleChanged(Kind));
                return;
            }

            ImportDiagnosticsLog.Write(
                "AiViewer",
                "SurfaceEditLifecycle",
                $"kind={Kind} previewActive={AiChat.EditSession.PreviewActive} " +
                $"lastOperation={AiChat.EditSession.LastOperation} contentView={_Project.ViewerState.FieldContentView} " +
                $"proposedTopoDirty={_Project.TopoGeometryDirty.ProposedIsDirty}");

            // The edit is made in the design grid itself, so the ground built from it before no longer fits.
            _Project.FinishedGround = null;
            if (Kind == SurfaceEditLifecycleKind.Committed)
                WaterLayerInvalidation.DiscardProposedSurfaceCache(_Project);

            // The edit changes the design in place, so its totals have to be added up again.
            _DesignStatisticsGrid = null;
            RefreshAll();
            if (Kind == SurfaceEditLifecycleKind.Committed)
                RefreshWaterToggleAvailability();
            InvalidateViewerSurface?.Invoke();
            InvalidateViewer2DFrameCache?.Invoke();
            InvalidateViewer3DFrameCache?.Invoke();
            _ = RefreshFinishedGroundAfterEditAsync();
        }

        /// <summary>
        /// Builds the roads and pads into the proposed ground again when they, the design or the machine have changed.
        /// </summary>
        /// <returns>True when the proposed ground to show has changed.</returns>
        private async Task<bool> UpdateFinishedGroundAsync
            (
            )
        {
            ProjectDocument Project = _Project;
            if (!FinishedGround.IsNeeded(Project))
            {
                bool HadGround = Project.FinishedGround?.Grid != null;
                Project.FinishedGround = null;
                return HadGround;
            }

            if (Project.FinishedGround?.IsCurrent(Project) == true)
                return false;

            FinishedGround Built;
            try
            {
                // Being busy also keeps the features from being edited while they are read.
                IsDesignBusy = true;
                SetDesignBusyProgress(DESIGN_FEATURES_PERCENT, DESIGN_FEATURES_MESSAGE);
                Built = await Task.Run(() => FinishedGround.Build(Project)).ConfigureAwait(true);
            }
            finally
            {
                ClearDesignBusyOverlay();
            }

            Project.FinishedGround = Built;
            // Its water was worked out without these roads.
            WaterLayerInvalidation.DiscardProposedSurfaceCache(Project);
            await WarnAboutFinishedGroundAsync(Built).ConfigureAwait(true);
            return true;
        }

        /// <summary>
        /// Says why the proposed ground has no roads and pads in it, when they could not be built.
        /// </summary>
        /// <param name="Ground">Ground that was just built, or null when none was needed.</param>
        private static async Task WarnAboutFinishedGroundAsync
            (
            FinishedGround? Ground
            )
        {
            if (Ground?.Problem == null)
                return;

            await DialogService.ShowMessageAsync(
                "Roads and well pads not built",
                "The proposed surface is shown without the roads and well pads. " + Ground.Problem).ConfigureAwait(true);
        }

        /// <summary>
        /// Shows roads and pads in the proposed ground after an edit. It waits for typing to stop, and for work that is
        /// already going on or a feature that is still being drawn.
        /// </summary>
        private async Task RefreshFinishedGroundAfterEditAsync
            (
            )
        {
            if (!FinishedGround.IsNeeded(_Project) && _Project.FinishedGround == null)
                return;

            int Edit = ++_FinishedGroundEdit;
            do
            {
                await Task.Delay(FINISHED_GROUND_WAIT_MS).ConfigureAwait(true);
                if (Edit != _FinishedGroundEdit)
                    return;
            }
            while (IsProjectPanelBusy || FeatureEdits.IsActive || AiChat.EditSession.PreviewActive);

            ProjectDocument Project = _Project;
            if (!await UpdateFinishedGroundAsync().ConfigureAwait(true) || !ReferenceEquals(Project, _Project))
                return;

            Project.TopoGeometryDirty.MarkProposedDirty();
            UpdateLegend();
            Slices.RefreshProfile();
            // The pipe of a final exit goes by the finished ground.
            Features.Reload();
            await RunViewerPrepareAsync("Updating field view").ConfigureAwait(true);
        }

        /// <summary>
        /// Redraws the field when a well or road draft moves or is committed.
        /// </summary>
        /// <param name="Kind">Whether the list structure or only a vertex moved.</param>
        private void OnFeatureEditChanged
            (
            FeatureEditChangeKind Kind
            )
        {
            if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() => OnFeatureEditChanged(Kind));
                return;
            }

            FeatureEditMode Mode = FeatureEdits.Mode;
            bool EditStarted = Mode != _LastFeatureEditMode;
            _LastFeatureEditMode = Mode;
            bool IsHiddenByToggle =
                (Mode == FeatureEditMode.AddWells) ||
                (Mode == FeatureEditMode.EditWell) ||
                (Mode == FeatureEditMode.AddRoad) ||
                (Mode == FeatureEditMode.AddEdgeRoad) ||
                (Mode == FeatureEditMode.EditRoad) ||
                (Mode == FeatureEditMode.AddReferencePoints) ||
                (Mode == FeatureEditMode.EditReferencePoint) ||
                FeatureEdits.IsMarkingExit ||
                FeatureEdits.IsPlacingPivot ||
                FeatureEdits.IsDrawingExclusion;
            // Otherwise a new feature would vanish from the map as soon as it was saved.
            if (EditStarted && IsHiddenByToggle)
                FeaturesToggle = true;
            if (EditStarted && FeatureEdits.IsPlacingPivot)
                PivotToggle = true;

            InvalidateViewerVisual?.Invoke();
        }

        /// <summary>
        /// Balances the design again without the dirt inside exclusions, and rebuilds the ground that changed.
        /// </summary>
        private void OnExclusionsMoved
            (
            )
        {
            DesignGrid? Before = _Project.DesignGrid;
            bool FieldChanged = _Project.ApplyIgnoredAreas();
            if (FieldChanged)
            {
                _Project.FitPivot();
                Features.Reload();
                WaterLayerInvalidation.DiscardExistingSurfaceCache(_Project);
                WaterLayerInvalidation.DiscardProposedSurfaceCache(_Project);
                WaterLayerInvalidation.DiscardHaulCaches(_Project);
            }

            // Without a design there is no proposed ground to change.
            if (HasDesign)
                _ = BalanceAroundExclusionsAsync(Before!, FieldChanged);
            else if (FieldChanged)
                _ = ShowChangedFieldAsync();
        }

        /// <summary>
        /// Draws every view again after an area was taken out of the field or put back.
        /// </summary>
        private async Task ShowChangedFieldAsync
            (
            )
        {
            int StepBefore = RouteScrubIndex;
            _HaulScrubController.Clear();
            HaulSurfaceBuilder.InvalidateLeveledGridCache();
            _Project.TopoGeometryDirty.MarkAllDirty();
            RefreshAll();
            UpdateLegend();
            Slices.RefreshProfile();
            // A large field takes seconds, so it is built off the UI thread with the progress bar showing.
            await RunViewerPrepareAsync("Updating field view").ConfigureAwait(true);
            if (!IsHaulActive || !_Project.HasHaulData)
                return;

            await ActivateHaulViewAsync(Generated: true).ConfigureAwait(true);
            StepHaulRouteScrub(StepBefore);
        }

        /// <summary>
        /// Balances the design again after the exclusions changed. An imported or edited design keeps its heights.
        /// </summary>
        /// <param name="Before">Design before the change.</param>
        /// <param name="FieldChanged">True when an area was taken out of the field or put back.</param>
        private async Task BalanceAroundExclusionsAsync
            (
            DesignGrid Before,
            bool FieldChanged
            )
        {
            DesignGrid Old = _Project.DesignGrid!;
            SurveyModel Survey = _Project.Survey!;
            // The ground beside an ignored area must not follow the points in it, so it is worked out from the survey again.
            // The points of an AGD file can be too far apart for that, and then its grid has the ground.
            bool FromSurvey = FieldChanged && _Project.SurveySourceFormat != SurveySourceFormat.Agd;
            DesignParameters Params = _Project.DesignParameters!;
            DesignGrid? Balanced = null;
            try
            {
                IsDesignBusy = true;
                SetDesignBusyProgress(0, "Balancing the design around the exclusions…");
                Func<IReadOnlyList<(double X, double Y)>, bool[]> FindReach = HaulReach.For(_Project);
                Balanced = await Task.Run(() =>
                {
                    if (!DesignBalancer.IsAsCalculated(Before, Params))
                        return null;

                    DesignGrid Ground = FromSurvey
                        ? new FieldCreator(Message => SetDesignBusyProgress(MapDesignProgress(Message), Message)).CreateDesign(Survey, Params).Grid
                        : Old;
                    return DesignBalancer.Balance(Ground, Params, FindReach);
                }).ConfigureAwait(true);
            }
            catch (Exception Ex)
            {
                await DialogService.ShowMessageAsync("Design not balanced", "The design could not be balanced around the exclusions. " + Ex.Message);
            }
            finally
            {
                ClearDesignBusyOverlay();
            }

            if (!ReferenceEquals(_Project.DesignGrid, Old))
                return;

            if (Balanced != null)
            {
                _Project.DesignGrid = Balanced;
                WaterLayerInvalidation.DiscardProposedSurfaceCache(_Project);
                _Project.MarkModified();
                RefreshAll();
            }
            else
            {
                // The totals leave out the ground inside exclusions, so they change even when the design does not.
                _DesignStatisticsGrid = null;
                await RefreshDesignStatisticsAsync().ConfigureAwait(true);
            }

            await UpdateFinishedGroundAsync().ConfigureAwait(true);

            if (FieldChanged)
            {
                await ShowChangedFieldAsync().ConfigureAwait(true);
                return;
            }

            _Project.TopoGeometryDirty.MarkProposedDirty();
            UpdateLegend();
            Slices.RefreshProfile();
            // A large field takes seconds, so it is built off the UI thread with the progress bar showing.
            await RunViewerPrepareAsync("Updating field view").ConfigureAwait(true);
        }

        /// <summary>
        /// Requests a viewer redraw when session tool data changes.
        /// </summary>
        private void OnToolDataSessionChanged
            (
            )
        {
            if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(OnToolDataSessionChanged);
                return;
            }

            OnPropertyChanged(nameof(ToolDataSession));
            InvalidateViewerDecorations?.Invoke();
        }

        /// <summary>
        /// Invalidates only the decorations layer on the active field viewer.
        /// </summary>
        public Action? InvalidateViewerDecorations { get; set; }

        /// <summary>
        /// Toggles visibility of the AI chat panel below the field viewer.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanOpenAiPanel))]
        private void ToggleAiPanel
            (
            )
        {
            if (!CanOpenAiPanel)
                return;

            DeactivateMapTool();
            if (IsAiPanelVisible)
            {
                IsAiPanelVisible = false;
                return;
            }

            // Open AI before hiding the others so the dock stays open during the switch.
            IsAiPanelVisible = true;
            IsDesignPanelVisible = false;
            IsFeaturesPanelVisible = false;
            IsSlicePanelVisible = false;
        }

        /// <summary>
        /// Toggles the Features palette docked under the field viewer.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanOpenFeaturesPanel))]
        private void ToggleFeaturesPanel
            (
            )
        {
            if (!CanOpenFeaturesPanel)
                return;

            DeactivateMapTool();
            if (IsFeaturesPanelVisible)
            {
                // Closing the palette hides Save, so drop the unsaved edit with it.
                Features.CancelEdit();
                IsFeaturesPanelVisible = false;
                return;
            }

            // Open Features before hiding the others so the dock stays open during the switch.
            IsFeaturesPanelVisible = true;
            IsAiPanelVisible = false;
            IsDesignPanelVisible = false;
            IsSlicePanelVisible = false;
        }

        /// <summary>
        /// Opens the Slice panel and shows the slice lines, or closes it and hides them.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanOpenSlicePanel))]
        private void ToggleSlicePanel
            (
            )
        {
            if (!CanOpenSlicePanel)
                return;

            DeactivateMapTool();
            if (IsSlicePanelVisible)
            {
                IsSlicePanelVisible = false;
                return;
            }

            // Features hides its Save button when it closes, so its unsaved edit goes too.
            Features.CancelEdit();
            IsSlicePanelVisible = true;
            IsDesignPanelVisible = false;
            IsFeaturesPanelVisible = false;
            IsAiPanelVisible = false;
        }

        /// <summary>
        /// Opens or closes the Design panel.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanDesign))]
        private void ToggleDesignPanel
            (
            )
        {
            if (!CanOpenDesignPanel)
                return;

            DeactivateMapTool();
            if (IsDesignPanelVisible)
            {
                IsDesignPanelVisible = false;
                return;
            }

            // Features hides its Save button when it closes, so its unsaved edit goes too.
            Features.CancelEdit();
            IsDesignPanelVisible = true;
            IsFeaturesPanelVisible = false;
            IsSlicePanelVisible = false;
            IsAiPanelVisible = false;
        }

        /// <summary>
        /// Updates the 2D camera when the map view centre or zoom changes.
        /// </summary>
        /// <param name="Lat">New centre latitude in degrees.</param>
        /// <param name="Lon">New centre longitude in degrees.</param>
        /// <param name="Zoom">New zoom factor.</param>
        public void OnViewCentreChanged
            (
            double Lat,
            double Lon,
            double Zoom
            )
        {
            // Mirror camera centre and zoom into project state; status bar follows the pointer when over the view.
            _Project.ViewerState.Camera2D.CentreLat = Lat;
            _Project.ViewerState.Camera2D.CentreLon = Lon;
            _Project.ViewerState.Camera2D.Zoom = Zoom;
            RememberViewCentreForStatusBar(Lat, Lon);
        }

        /// <summary>
        /// Updates the status bar with geographic coordinates under the pointer.
        /// </summary>
        /// <param name="Lat">Pointer latitude in degrees.</param>
        /// <param name="Lon">Pointer longitude in degrees.</param>
        public void OnPointerPositionChanged
            (
            double Lat,
            double Lon
            )
        {
            _PointerOverView = true;
            SetStatusBarCoordinates(Lat, Lon);
        }

        /// <summary>
        /// Reverts the status bar to the view centre when the pointer leaves the field viewer.
        /// </summary>
        public void OnPointerLeftView
            (
            )
        {
            _PointerOverView = false;
            SetStatusBarCoordinates(_StatusBarCentreLatitude, _StatusBarCentreLongitude);
        }

        /// <summary>
        /// Formats and assigns latitude and longitude strings for the status bar.
        /// </summary>
        /// <param name="Lat">Latitude in degrees.</param>
        /// <param name="Lon">Longitude in degrees.</param>
        private void SetStatusBarCoordinates
            (
            double Lat,
            double Lon
            )
        {
            StatusLatitude = CoordinateFormat.FormatLatitude(Lat);
            StatusLongitude = CoordinateFormat.FormatLongitude(Lon);
        }

        /// <summary>
        /// Stores the view centre for status bar revert and updates labels when the pointer is not over the view.
        /// </summary>
        /// <param name="Lat">View centre latitude in degrees.</param>
        /// <param name="Lon">View centre longitude in degrees.</param>
        private void RememberViewCentreForStatusBar
            (
            double Lat,
            double Lon
            )
        {
            _StatusBarCentreLatitude = Lat;
            _StatusBarCentreLongitude = Lon;
            if (!_PointerOverView)
                SetStatusBarCoordinates(Lat, Lon);
        }

        /// <summary>
        /// Fits 2D and 3D cameras to the project field bounds for the given viewport size.
        /// </summary>
        /// <param name="ViewportWidth">Viewport width in pixels.</param>
        /// <param name="ViewportHeight">Viewport height in pixels.</param>
        /// <param name="ScheduleInitial3DView">
        /// When true, the next 3D entry (or an immediate fit when already in 3D) uses the
        /// standard north-east oblique orientation and viewport fit.
        /// </param>
        public void FitViewerCameraToField
            (
            int ViewportWidth = DEFAULT_VIEWPORT_WIDTH,
            int ViewportHeight = DEFAULT_VIEWPORT_HEIGHT,
            bool ScheduleInitial3DView = false
            )
        {
            if (!FieldBounds.TryFromProject(_Project, out FieldBounds Bounds))
                return;

            MapViewFitResult Fit = MapViewFitter.Fit(Bounds, ViewportWidth, ViewportHeight);
            _Project.ViewerState.Camera2D.CentreLat = Fit.CentreLat;
            _Project.ViewerState.Camera2D.CentreLon = Fit.CentreLon;
            _Project.ViewerState.Camera2D.Zoom = Fit.ZoomFactor;
            RememberViewCentreForStatusBar(Fit.CentreLat, Fit.CentreLon);

            _Project.ViewerState.Camera3D.OrbitCentreLat = Fit.CentreLat;
            _Project.ViewerState.Camera3D.OrbitCentreLon = Fit.CentreLon;

            if (ScheduleInitial3DView)
            {
                OrbitViewFitter.ApplyInitialOrientation(_Project.ViewerState.Camera3D);
                _ApplyInitial3DCameraOnNextEntry = true;
                if (_Project.ViewerState.ViewMode == ViewMode.ThreeD)
                {
                    QueueInitial3DCameraFit?.Invoke();
                    _ApplyInitial3DCameraOnNextEntry = false;
                }
            }
            else
            {
                // Derive 3D distance from field extent so the whole site remains in frame.
                UTM.UTMCoordinate SouthWest = UTM.FromLatLon(Bounds.MinLat, Bounds.MinLon);
                UTM.UTMCoordinate NorthEast = UTM.FromLatLon(Bounds.MaxLat, Bounds.MaxLon);
                double ExtentM = Math.Max(
                    Math.Abs(NorthEast.Easting - SouthWest.Easting),
                    Math.Abs(NorthEast.Northing - SouthWest.Northing));
                _Project.ViewerState.Camera3D.DistanceM = Math.Clamp(
                    ExtentM * CAMERA_DISTANCE_EXTENT_FACTOR,
                    CAMERA_DISTANCE_MIN_M,
                    CAMERA_DISTANCE_MAX_M);
            }

            NotifyViewerProperties();
        }

        /// <summary>
        /// Clears the pending initial 3D camera fit flag once queued on the viewer.
        /// </summary>
        private void ApplyInitial3DViewIfNeeded
            (
            )
        {
            if (!_ApplyInitial3DCameraOnNextEntry || !HasSurvey)
                return;

            QueueInitial3DCameraFit?.Invoke();
            _ApplyInitial3DCameraOnNextEntry = false;
        }

        /// <summary>
        /// Ends the viewer busy overlay and restores normal synchronous render fallback.
        /// </summary>
        private void EndViewerBusy
            (
            )
        {
            ProgressiveThreeDDiagnostics.Write("Vm.EndViewerBusy.Start", $"isViewerBusy={IsViewerBusy}");
            IsViewerBusy = false;
            ClearViewerBusyProgress();
            if (FieldContentView != FieldContentView.Haul)
            {
                if (HasMaterializedViewerCompositeFrame?.Invoke() != true)
                    PresentViewerCachedFrame?.Invoke();
            }
            else
            {
                // intent: 2D/3D toggles keep the committed haul-leveled channel; 2D scrub discards via DiscardHaulThreeDSurface
                InvalidateViewerVisual?.Invoke();
            }

            ExitViewerTransition?.Invoke();
            ProgressiveThreeDDiagnostics.Write("Vm.EndViewerBusy.Complete", $"isViewerBusy={IsViewerBusy}");
        }

        /// <summary>
        /// Hides the viewer busy overlay without re-enabling synchronous render fallback.
        /// </summary>
        private void DismissViewerBusyOverlay
            (
            )
        {
            IsViewerBusy = false;
            ClearViewerBusyProgress();
        }

        /// <summary>
        /// Finishes AGD import: ensure composite bitmaps are ready, then restore normal rendering.
        /// </summary>
        private void CompleteViewerImport
            (
            )
        {
            ImportDiagnosticsLog.Write("Import", "CompleteViewerImport START");
            WriteViewerImportDiagnostics("before-complete");

            bool HandoffComplete = ImportViewerHandoff.CompleteImport(
                ImportViewerHandoffTelemetry.Recorder,
                () => HasMaterializedViewerCompositeFrame?.Invoke() == true,
                () =>
                {
                    PresentViewerCachedFrame?.Invoke();
                    return HasMaterializedViewerCompositeFrame?.Invoke() == true;
                },
                () => MarkViewerImportPrepareComplete?.Invoke(),
                () => ExitViewerTransition?.Invoke());

            if (!HandoffComplete)
            {
                ImportDiagnosticsLog.Write(
                    "Import",
                    "CompleteViewerImport DEFERRED",
                    "composite not materialized; suppress and input block retained");
                WriteViewerImportDiagnostics("complete-deferred");
                return;
            }

            MarkViewerImportHandoffPendingFirstDraw?.Invoke();
            ExitImportInputBlock?.Invoke();
            IsViewerBusy = false;
            ClearViewerBusyProgress();
            ImportViewerHandoff.NotifyOverlayDismissed(ImportViewerHandoffTelemetry.Recorder);
            WriteViewerImportDiagnostics("after-complete");
            ImportDiagnosticsLog.Mark("CompleteViewerImport", "handoff complete, suppress released");
        }

        /// <summary>
        /// Writes import handoff diagnostics from the active viewer when logging is enabled.
        /// </summary>
        private void WriteViewerImportDiagnostics
            (
            string Phase
            )
        {
            WriteViewerImportDiagnosticsDelegate?.Invoke(Phase);
        }

        /// <summary>
        /// Fits the 3D orbit camera using the live viewer surface and viewport size.
        /// </summary>
        public void FitOrbitCameraFromViewer
            (
            FieldSurfaceSampler Surface,
            int ViewportWidth,
            int ViewportHeight
            )
        {
            if (!HasSurvey || (Surface.SampleWidth <= 0))
                return;

            OrbitViewFitter.FitToField(
                _Project,
                Surface,
                _Project.ViewerState.Camera3D,
                _Project.ViewerState.Display.VerticalExaggeration,
                ViewportWidth,
                ViewportHeight);
            NotifyViewerProperties();
        }

        /// <summary>
        /// Updates the 3D orbit pivot stored in project viewer state.
        /// </summary>
        /// <param name="Lat">Orbit pivot latitude in degrees.</param>
        /// <param name="Lon">Orbit pivot longitude in degrees.</param>
        public void OnOrbitCentreChanged
            (
            double Lat,
            double Lon
            )
        {
            _Project.ViewerState.Camera3D.OrbitCentreLat = Lat;
            _Project.ViewerState.Camera3D.OrbitCentreLon = Lon;
        }

        /// <summary>
        /// Mirrors the live 3D orbit camera from the viewer into project viewer state.
        /// </summary>
        public void OnOrbitCameraChanged
            (
            double HeadingDeg,
            double PitchDeg,
            double DistanceM,
            double CentreLat,
            double CentreLon
            )
        {
            Camera3DState Camera = _Project.ViewerState.Camera3D;
            Camera.OrbitHeadingDeg = HeadingDeg;
            Camera.OrbitPitchDeg = PitchDeg;
            Camera.DistanceM = DistanceM;
            Camera.OrbitCentreLat = CentreLat;
            Camera.OrbitCentreLon = CentreLon;
        }

        /// <summary>
        /// Recentres the active view on the field geometric centre (clears pan offset from the prior mode).
        /// </summary>
        private void ResetViewCentreToField
            (
            )
        {
            if (!FieldBounds.TryFromProject(_Project, out FieldBounds Bounds))
                return;

            if (_Project.ViewerState.ViewMode == ViewMode.TwoD)
            {
                _Project.ViewerState.Camera2D.CentreLat = Bounds.CentreLat;
                _Project.ViewerState.Camera2D.CentreLon = Bounds.CentreLon;
                RememberViewCentreForStatusBar(Bounds.CentreLat, Bounds.CentreLon);
            }
            else
            {
                _Project.ViewerState.Camera3D.OrbitCentreLat = Bounds.CentreLat;
                _Project.ViewerState.Camera3D.OrbitCentreLon = Bounds.CentreLon;
            }
        }

        /// <summary>
        /// Keeps view mode, display toggles, and project viewer state aligned when 2D is selected.
        /// </summary>
        /// <param name="Value">New value of the 2D mode toggle.</param>
        partial void OnIsTwoDChanged
            (
            bool Value
            )
        {
            // intent: only log blocked enable attempts; complementary false toggles are noise
            if (!Value || _SuppressModeChange || IsViewerBusy)
            {
                if (Value)
                {
                    ViewerLifecycleDiagnostics.Write(
                        "ViewMode.TwoDToggleIgnored",
                        FormatViewerLifecycleState(
                            $"suppress={_SuppressModeChange} busy={IsViewerBusy}"));
                }

                return;
            }

            ViewerLifecycleDiagnostics.Write(
                "ViewMode.TwoDToggle",
                FormatViewerLifecycleState());
            _ = TransitionViewModeAsync(ViewMode.TwoD);
        }

        /// <summary>
        /// Keeps view mode, display toggles, and project viewer state aligned when 3D is selected.
        /// </summary>
        /// <param name="Value">New value of the 3D mode toggle.</param>
        partial void OnIsThreeDChanged
            (
            bool Value
            )
        {
            // intent: only log blocked enable attempts; complementary false toggles are noise
            if (!Value || _SuppressModeChange || IsViewerBusy || !CanSwitchToThreeDView)
            {
                if (Value)
                {
                    ViewerLifecycleDiagnostics.Write(
                        "ViewMode.ThreeDToggleIgnored",
                        FormatViewerLifecycleState(
                            $"suppress={_SuppressModeChange} busy={IsViewerBusy} can3D={CanSwitchToThreeDView}"));
                }

                return;
            }

            ViewerLifecycleDiagnostics.Write(
                "ViewMode.ThreeDToggle",
                FormatViewerLifecycleState());
            _ = TransitionViewModeAsync(ViewMode.ThreeD);
        }

        /// <summary>
        /// Switches 2D/3D view mode on a worker thread while showing a viewer progress overlay.
        /// </summary>
        /// <param name="Mode">Target view mode.</param>
        private async Task TransitionViewModeAsync
            (
            ViewMode Mode
            )
        {
            if (PrepareViewerAsync == null)
                return;

            ViewerLifecycleDiagnostics.BeginSession("ViewMode");
            ViewerLifecycleDiagnostics.Write(
                "ViewMode.Start",
                FormatViewerLifecycleState($"targetMode={Mode}"));

            string Message = Mode == ViewMode.TwoD ? "Switching to 2D view" : "Switching to 3D view";
            SuppressViewerFrameInvalidation = true;

            ProgressiveThreeDDiagnostics.Write(
                "Vm.Transition.Start",
                $"mode={Mode} isViewerBusy={IsViewerBusy}");
            await YieldUiAsync().ConfigureAwait(true);
            await YieldUiAsync().ConfigureAwait(true);
            bool ViewerBusyStarted = false;
            try
            {
                // Haul 2D uses bitmap scrub rendering; haul 3D uses the standard existing-surface pipeline.
                if (FieldContentView == FieldContentView.Haul)
                {
                    if (Mode == ViewMode.ThreeD && !HasCurrentHaulCutFillFrame)
                    {
                        ViewerLifecycleDiagnostics.Write(
                            "ViewMode.Haul3DBlocked",
                            FormatViewerLifecycleState("noCutFillFrame=true"));
                        return;
                    }

                    if (Mode == ViewMode.TwoD)
                    {
                        _SuppressModeChange = true;
                        IsThreeD = false;
                        ShowVerticalExaggeration = false;
                        _Project.ViewerState.ViewMode = Mode;
                        SyncHaulRouteSectionVisibility();
                        OnPropertyChanged(nameof(ViewMode));
                        _SuppressModeChange = false;
                        NotifyOverlayToggleAvailability();
                        _HaulScrubController.ResumeAfterTwoDView();

                        // intent: stop 3D orbit workers and prewarm while haul 2D composites prefetched bitmaps
                        CancelViewer3DInteractiveFrameBuilds?.Invoke();

                        await YieldUiAsync().ConfigureAwait(true);
                        InvalidateViewerVisual?.Invoke();
                        ViewerLifecycleDiagnostics.Write(
                            "ViewMode.Haul2DFastPath",
                            FormatViewerLifecycleState());
                        return;
                    }

                    _HaulScrubController.SuspendForThreeDView();
                    PinHaulThreeDScrubIndex();
                    CancelViewer2DInteractiveFrameBuilds?.Invoke();
                }

                _SuppressModeChange = true;
                if (Mode == ViewMode.TwoD)
                {
                    IsThreeD = false;
                    ShowVerticalExaggeration = false;
                    if (FieldContentView == FieldContentView.Haul)
                        _HaulScrubController.ResumeAfterTwoDView();
                }
                else
                {
                    IsTwoD = false;
                    ShowVerticalExaggeration = true;
                }

                _Project.ViewerState.ViewMode = Mode;
                SyncDisplayToProject();
                if (FieldContentView == FieldContentView.Haul)
                    SyncHaulRouteSectionVisibility();
                OnPropertyChanged(nameof(ViewMode));
                NotifyOverlayToggleAvailability();
                DeactivateMapTool();

                NotifyMapToolAvailability();
                _SuppressModeChange = false;

                await YieldUiAsync().ConfigureAwait(true);

                bool NeedsInitialCameraFit = Mode == ViewMode.ThreeD && _ApplyInitial3DCameraOnNextEntry && HasSurvey;
                bool HasCachedFrame = !NeedsInitialCameraFit && (HasCachedViewerFrame?.Invoke(Mode) ?? false);
                ViewerLifecycleDiagnostics.Write(
                    "ViewMode.Prepare",
                    FormatViewerLifecycleState(
                        $"needsInitialCameraFit={NeedsInitialCameraFit} hasCachedFrame={HasCachedFrame}"));
                if (Mode == ViewMode.ThreeD)
                {
                    if (NeedsInitialCameraFit)
                    {
                        QueueInitial3DCameraFit?.Invoke();
                        _ApplyInitial3DCameraOnNextEntry = false;
                    }
                }

                IProgress<int>? Progress = null;
                if (!HasCachedFrame)
                {
                    BeginViewerBusy(Message);
                    ViewerBusyStarted = true;
                    await YieldUiAsync().ConfigureAwait(true);
                    Progress = CreateViewerProgressReporter(Message);
                }

                await PrepareViewerAsync(Progress ?? EmptyViewerProgress, Mode).ConfigureAwait(true);

                if (ViewerBusyStarted)
                    SetViewerBusyProgress(100, Message);

                if (Mode == ViewMode.ThreeD)
                    NotifyViewerProperties();
            }
            finally
            {
                SuppressViewerFrameInvalidation = false;
                ProgressiveThreeDDiagnostics.Write(
                    "Vm.Transition.Finally",
                    $"isViewerBusy={IsViewerBusy}");
                ViewerLifecycleDiagnostics.Write(
                    "ViewMode.Done",
                    FormatViewerLifecycleState($"viewerBusyStarted={ViewerBusyStarted}"));
                if (ViewerBusyStarted)
                    EndViewerBusy();
            }
        }

        /// <summary>
        /// Runs viewer preparation with a centred progress overlay.
        /// </summary>
        /// <param name="Message">Progress message shown over the viewer.</param>
        /// <param name="ApplyProjectChange">Optional project mutation to run after the overlay is visible.</param>
        /// <param name="ProgressMin">Minimum percent for the preparation phase.</param>
        /// <param name="ProgressMax">Maximum percent for the preparation phase.</param>
        private async Task RunViewerPrepareAsync
            (
            string Message,
            Action? ApplyProjectChange = null,
            int ProgressMin = 0,
            int ProgressMax = 100
            )
        {
            if (PrepareViewerAsync == null)
                return;

            BeginViewerBusy(Message, ProgressMin);
            await YieldUiAsync().ConfigureAwait(true);
            try
            {
                ApplyProjectChange?.Invoke();
                IProgress<int> Progress = CreateViewerProgressReporter(Message, ProgressMin, ProgressMax);
                await PrepareViewerAsync(Progress, _Project.ViewerState.ViewMode).ConfigureAwait(true);
                SetViewerBusyProgress(ProgressMax, Message);
            }
            finally
            {
                EndViewerBusy();
            }
        }

        /// <summary>
        /// Shows or hides the progress bar for a viewport-size frame cache miss.
        /// </summary>
        /// <param name="Busy">True while the replacement frame is rendering.</param>
        /// <param name="Percent">Progress from 0 to 100.</param>
        public void SetFrameCacheRebuildProgress
            (
            bool Busy,
            int Percent
            )
        {
            if (!Busy)
            {
                _FrameCacheRebuildFloor = 0;
                IsFrameCacheRebuildBusy = false;
                FrameCacheRebuildProgress = 0;
                FrameCacheRebuildMessage = "";
                return;
            }

            if (!IsFrameCacheRebuildBusy || (Percent == 0))
                _FrameCacheRebuildFloor = 0;

            int Shown = Math.Clamp(Percent, 0, 100);
            if (Shown < _FrameCacheRebuildFloor)
                Shown = _FrameCacheRebuildFloor;
            else
                _FrameCacheRebuildFloor = Shown;

            IsFrameCacheRebuildBusy = true;
            FrameCacheRebuildProgress = Shown;
            FrameCacheRebuildMessage = $"Updating view ({Shown:0}%)";
        }

        /// <summary>
        /// Shows the viewer busy overlay and resets progress to the given starting percent.
        /// </summary>
        /// <param name="Message">Overlay status message.</param>
        /// <param name="StartPercent">Initial progress percentage.</param>
        private void BeginViewerBusy
            (
            string Message,
            int StartPercent = 0
            )
        {
            DeactivateMapTool();
            IsViewerBusy = true;
            EnterViewerTransition?.Invoke();
            ResetViewerBusyProgress(StartPercent);
            SetViewerBusyProgress(StartPercent, Message);
        }

        /// <summary>
        /// Shows the viewer busy overlay for AGD import and records handoff telemetry.
        /// </summary>
        private void BeginImportViewerBusy
            (
            string Message,
            int StartPercent = 0
            )
        {
            ImportViewerHandoff.BeginImport(
                ImportViewerHandoffTelemetry.Recorder,
                () =>
                {
                    DeactivateMapTool();
                    IsViewerBusy = true;
                    EnterViewerTransition?.Invoke();
                    ResetViewerBusyProgress(StartPercent);
                    SetViewerBusyProgress(StartPercent, Message);
                });
            EnterImportInputBlock?.Invoke();
        }

        /// <summary>
        /// Updates viewer overlay progress and message with a percentage suffix.
        /// </summary>
        /// <param name="Percent">Progress percentage to display.</param>
        /// <param name="Message">Overlay status message without the percent suffix.</param>
        private void SetViewerBusyProgress
            (
            int Percent,
            string Message
            )
        {
            void Apply()
            {
                int Monotonic = _ViewerBusyProgressTracker.Advance(Percent);
                ViewerBusyProgress = Monotonic;
                ViewerBusyMessage = $"{Message} ({Monotonic:0}%)";
            }

            if (Dispatcher.UIThread.CheckAccess())
                Apply();
            else
                Dispatcher.UIThread.Post(Apply, DispatcherPriority.Render);
        }

        /// <summary>
        /// Updates import overlay progress using phase-specific messages derived from the monotonic percent.
        /// </summary>
        /// <param name="Percent">Requested import progress percent.</param>
        private void SetImportViewerBusyProgress
            (
            int Percent
            )
        {
            void Apply()
            {
                int Monotonic = _ViewerBusyProgressTracker.Advance(Percent);
                ViewerBusyProgress = Monotonic;
                ViewerBusyMessage = $"{GetImportPhaseMessage(Monotonic)} ({Monotonic:0}%)";
            }

            if (Dispatcher.UIThread.CheckAccess())
                Apply();
            else
                Dispatcher.UIThread.Post(Apply, DispatcherPriority.Render);
        }

        /// <summary>
        /// Resets monotonic progress tracking for a new viewer busy session.
        /// </summary>
        /// <param name="StartPercent">Initial progress percent.</param>
        private void ResetViewerBusyProgress
            (
            int StartPercent = 0
            )
        {
            void Apply()
            {
                _ViewerBusyProgressTracker.Reset(StartPercent);
            }

            if (Dispatcher.UIThread.CheckAccess())
                Apply();
            else
                Dispatcher.UIThread.Post(Apply, DispatcherPriority.Render);
        }

        /// <summary>
        /// Clears overlay progress state when the viewer busy session ends.
        /// </summary>
        private void ClearViewerBusyProgress
            (
            )
        {
            _ViewerBusyProgressTracker.Reset(0);
            ViewerBusyProgress = 0;
        }

        /// <summary>
        /// Creates a progress reporter that maps 0–100 sub-progress into a percent range on the viewer overlay.
        /// </summary>
        /// <param name="Message">Overlay status message.</param>
        /// <param name="MinPercent">Minimum mapped progress percent.</param>
        /// <param name="MaxPercent">Maximum mapped progress percent.</param>
        /// <returns>Progress reporter for long-running viewer operations.</returns>
        private IProgress<int> CreateViewerProgressReporter
            (
            string Message,
            int MinPercent = 0,
            int MaxPercent = 100
            )
        {
            return new Progress<int>(Value =>
            {
                int Scaled = MinPercent + (int)Math.Round(Value * (MaxPercent - MinPercent) / (double)PROGRESS_PERCENT_MAX);
                SetViewerBusyProgress(Scaled, Message);
            });
        }

        /// <summary>
        /// Creates a progress reporter for AGD import with phase-specific overlay messages.
        /// </summary>
        /// <returns>Progress reporter for AGD import.</returns>
        private IProgress<int> CreateImportProgressReporter
            (
            )
        {
            return new Progress<int>(SetImportViewerBusyProgress);
        }

        /// <summary>
        /// Returns the viewer overlay message for an AGD import progress percent.
        /// </summary>
        /// <param name="Percent">Current import progress percent.</param>
        /// <returns>Phase-specific overlay message.</returns>
        private static string GetImportPhaseMessage
            (
            int Percent
            )
        {
            if (Percent < IMPORT_PHASE_READING_MAX_PERCENT)
                return "Reading design file";
            if (Percent < IMPORT_PHASE_BUILDING_MAX_PERCENT)
                return "Building surface";
            if (Percent < IMPORT_PHASE_PREVIEW_MAX_PERCENT)
                return "Preparing preview";
            if (Percent < IMPORT_PHASE_FINISHING_MAX_PERCENT)
                return "Finishing display";
            return "Preparing view";
        }

        /// <summary>
        /// Returns the viewer overlay message for a project open progress percent.
        /// </summary>
        /// <param name="Percent">Current open progress percent.</param>
        /// <returns>Phase-specific overlay message.</returns>
        private static string GetOpenProjectPhaseMessage
            (
            int Percent
            )
        {
            if (Percent < OPEN_PHASE_READING_MAX_PERCENT)
                return "Reading project file";
            if (Percent < IMPORT_PHASE_BUILDING_MAX_PERCENT)
                return "Building surface";
            if (Percent < IMPORT_PHASE_PREVIEW_MAX_PERCENT)
                return "Preparing preview";
            if (Percent < IMPORT_PHASE_FINISHING_MAX_PERCENT)
                return "Finishing display";
            return "Loading project";
        }

        /// <summary>
        /// Creates a progress reporter for project open with phase-specific overlay messages.
        /// </summary>
        /// <returns>Progress reporter for project open.</returns>
        private IProgress<int> CreateOpenProjectProgressReporter
            (
            )
        {
            return new Progress<int>(Percent => SetViewerBusyProgress(Percent, GetOpenProjectPhaseMessage(Percent)));
        }

        /// <summary>
        /// Updates the design-generation overlay progress and status message on the UI thread.
        /// </summary>
        /// <param name="Percent">Progress percent from 0 to 100.</param>
        /// <param name="Message">Field-creator phase description.</param>
        private void SetDesignBusyProgress
            (
            int Percent,
            string Message
            )
        {
            void Apply()
            {
                DesignBusyProgress = Percent;
                DesignBusyMessage = $"{Message} ({Percent:0}%)";
            }

            if (Dispatcher.UIThread.CheckAccess())
                Apply();
            else
                Dispatcher.UIThread.Post(Apply, DispatcherPriority.Render);
        }

        /// <summary>
        /// Maps field-creator status strings to design progress percentages.
        /// </summary>
        /// <param name="Message">Field creator status message.</param>
        /// <returns>Progress percent for the design busy overlay.</returns>
        private static int MapDesignProgress
            (
            string Message
            )
        {
            if (Message.StartsWith("MLS interpolation", StringComparison.Ordinal))
            {
                int SlashIndex = Message.IndexOf('/', StringComparison.Ordinal);
                int RowsIndex = Message.IndexOf("rows", StringComparison.Ordinal);
                if ((SlashIndex > 0) && (RowsIndex > SlashIndex))
                {
                    ReadOnlySpan<char> RowPart = Message.AsSpan(0, SlashIndex).Trim();
                    int LastSpace = RowPart.LastIndexOf(' ');
                    if (LastSpace >= 0)
                    {
                        ReadOnlySpan<char> CurrentText = RowPart[(LastSpace + 1)..];
                        ReadOnlySpan<char> TotalText = Message.AsSpan(SlashIndex + 1, RowsIndex - SlashIndex - 1).Trim();
                        if (int.TryParse(CurrentText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int Current) &&
                            int.TryParse(TotalText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int Total) &&
                            (Total > 0))
                        {
                            return MLS_PROGRESS_BASE_PERCENT + (int)Math.Round(MLS_PROGRESS_SPAN_PERCENT * (double)Current / Total);
                        }
                    }
                }

                return MLS_PROGRESS_FALLBACK_PERCENT;
            }

            return Message switch
            {
                "Building bin grid and existing surface…" => DESIGN_PROGRESS_GRID_BUILD_PERCENT,
                "Smoothing baseline and warping toward survey bins…" => DESIGN_PROGRESS_SMOOTHING_PERCENT,
                "Existing surface ready." => DESIGN_PROGRESS_EXISTING_READY_PERCENT,
                "Building per-bin samples and solving design plane…" => DESIGN_PROGRESS_PLANE_SOLVE_PERCENT,
                "Solving cut/fill ratio (plane offset)…" => DESIGN_PROGRESS_RATIO_SOLVE_PERCENT,
                "Computing per-bin targets and volumes…" => DESIGN_PROGRESS_VOLUMES_PERCENT,
                "Done." => DESIGN_PROGRESS_COMPLETE_PERCENT,
                _ => DESIGN_PROGRESS_UNKNOWN_PERCENT
            };
        }

        /// <summary>
        /// Yields one UI frame so bindings (progress overlay) can paint before heavy work.
        /// </summary>
        private static async Task YieldUiAsync
            (
            )
        {
            await Dispatcher.UIThread.InvokeAsync(
                () => { },
                DispatcherPriority.Loaded);
            await Dispatcher.UIThread.InvokeAsync(
                () => { },
                DispatcherPriority.Render);
        }

        /// <summary>
        /// Propagates vertical exaggeration to the status label and project display settings.
        /// </summary>
        /// <param name="Value">New vertical exaggeration multiplier.</param>
        partial void OnVerticalExaggerationChanged
            (
            double Value
            )
        {
            VerticalExaggerationLabel = FormatVerticalExaggerationLabel(Value);
            if (_SuppressDisplaySync)
                return;

            DeactivateMapToolForDisplayChange();
            _Project.ViewerState.Display.VerticalExaggeration = Value;
        }

        /// <summary>
        /// Propagates topo/cut-fill opacity to the sidebar label and project display settings.
        /// </summary>
        /// <param name="Value">New opacity percentage (0–100).</param>
        partial void OnTopoCutFillOpacityChanged
            (
            double Value
            )
        {
            double Clamped = Math.Clamp(Value, DisplaySettings.OPACITY_PERCENT_MIN, DisplaySettings.OPACITY_PERCENT_MAX);
            TopoCutFillOpacityLabel = Clamped.ToString("F0", CultureInfo.InvariantCulture) + "%";
            OnPropertyChanged(nameof(IsGroundHidden));
            OnPropertyChanged(nameof(ShowDitchKey));
            if (_SuppressDisplaySync)
                return;

            DeactivateMapToolForDisplayChange();
            _Project.ViewerState.Display.TopoCutFillOpacityPercent = Clamped;
        }

        /// <summary>
        /// Deactivates the active map tool when a DISPLAY panel toggle changes.
        /// </summary>
        private void DeactivateMapToolForDisplayChange
            (
            )
        {
            if (_SuppressDisplaySync)
                return;

            DeactivateMapTool();
        }

        /// <summary>
        /// Mirrors the survey-points overlay toggle into project display settings.
        /// </summary>
        /// <param name="Value">New survey-points visibility.</param>
        partial void OnSurveyPointsToggleChanged
            (
            bool Value
            )
        {
            DeactivateMapToolForDisplayChange();
            if (_SuppressDisplaySync)
                return;

            SyncDisplayToProject();
            OnPropertyChanged(nameof(Display));
        }

        /// <summary>
        /// Mirrors the contours overlay toggle into project display settings.
        /// </summary>
        /// <param name="Value">New contours visibility.</param>
        partial void OnContoursToggleChanged
            (
            bool Value
            )
        {
            DeactivateMapToolForDisplayChange();
            if (_SuppressDisplaySync)
                return;

            SyncDisplayToProject();
            UpdateLegend();
            OnPropertyChanged(nameof(Display));
        }

        /// <summary>
        /// Mirrors the hillshade overlay toggle into project display settings.
        /// </summary>
        /// <param name="Value">New hillshade visibility.</param>
        partial void OnHillshadeToggleChanged
            (
            bool Value
            )
        {
            DeactivateMapToolForDisplayChange();
            if (_SuppressDisplaySync)
                return;

            SyncDisplayToProject();
            OnPropertyChanged(nameof(Display));
        }

        /// <summary>
        /// Mirrors the benchmarks overlay toggle into project display settings.
        /// </summary>
        /// <param name="Value">New benchmarks visibility.</param>
        partial void OnBenchmarksToggleChanged
            (
            bool Value
            )
        {
            DeactivateMapToolForDisplayChange();
            if (_SuppressDisplaySync)
                return;

            SyncDisplayToProject();
            OnPropertyChanged(nameof(Display));
        }

        /// <summary>
        /// Mirrors the features toggle into project display settings.
        /// </summary>
        /// <param name="Value">New road and well pad visibility.</param>
        partial void OnFeaturesToggleChanged
            (
            bool Value
            )
        {
            if (_SuppressDisplaySync)
                return;

            SyncDisplayToProject();
            // Features are drawn over the finished frame, so the frame itself does not need rebuilding.
            InvalidateViewerVisual?.Invoke();
        }

        /// <summary>
        /// Mirrors the design toggle into project display settings.
        /// </summary>
        /// <param name="Value">New visibility of the ridge and the slope arrows.</param>
        partial void OnDesignMarksToggleChanged
            (
            bool Value
            )
        {
            if (_SuppressDisplaySync)
                return;

            SyncDisplayToProject();
            // They are drawn over the finished frame, like the features.
            InvalidateViewerVisual?.Invoke();
        }

        /// <summary>
        /// Mirrors the haul flow overlay toggle into project display settings.
        /// </summary>
        /// <param name="Value">New haul flow visibility.</param>
        partial void OnHaulFlowToggleChanged
            (
            bool Value
            )
        {
            DeactivateMapToolForDisplayChange();
            if (_SuppressDisplaySync)
                return;

            SyncDisplayToProject();
            OnPropertyChanged(nameof(Display));
        }

        /// <summary>
        /// Mirrors the water layer overlay toggle into project display settings.
        /// </summary>
        /// <param name="Value">New water layer visibility.</param>
        partial void OnWaterToggleChanged
            (
            bool Value
            )
        {
            DeactivateMapToolForDisplayChange();
            RefreshPondList();
            if (_SuppressDisplaySync)
                return;

            SyncDisplayToProject();
            OnPropertyChanged(nameof(Display));
        }

        /// <summary>
        /// Mirrors the design overlay toggle into project display settings.
        /// </summary>
        /// <param name="Value">New design overlay visibility.</param>
        partial void OnDesignOverlayToggleChanged
            (
            bool Value
            )
        {
            OnPropertyChanged(nameof(ShowDesignOverlayKey));
            DeactivateMapToolForDisplayChange();
            if (_SuppressDisplaySync)
                return;

            SyncDisplayToProject();
            OnPropertyChanged(nameof(Display));
        }

        /// <summary>
        /// Mirrors the pivot toggle into project display settings.
        /// </summary>
        /// <param name="Value">New pivot visibility.</param>
        partial void OnPivotToggleChanged
            (
            bool Value
            )
        {
            if (_SuppressDisplaySync)
                return;

            SyncDisplayToProject();

            // It is drawn over the finished frame, like the features.
            InvalidateViewerVisual?.Invoke();
        }

        /// <summary>
        /// Mirrors the ditches toggle into project display settings.
        /// </summary>
        /// <param name="Value">New visibility of the ditches.</param>
        partial void OnDitchesToggleChanged
            (
            bool Value
            )
        {
            if (_SuppressDisplaySync)
                return;

            SyncDisplayToProject();

            // They are drawn over the finished frame, like the features.
            InvalidateViewerVisual?.Invoke();
        }

        private void NotifyDitchesToggle
            (
            )
        {
            OnPropertyChanged(nameof(DitchesToggleEnabled));
            OnPropertyChanged(nameof(ShowDitchKey));
        }

        /// <summary>
        /// Mirrors the satellite basemap toggle into project display settings.
        /// </summary>
        /// <param name="Value">New satellite basemap visibility.</param>
        partial void OnSatelliteToggleChanged
            (
            bool Value
            )
        {
            DeactivateMapToolForDisplayChange();
            if (_SuppressDisplaySync)
                return;

            if (!HasSurvey)
            {
                if (Value)
                {
                    _SuppressDisplaySync = true;
                    SatelliteToggle = false;
                    _SuppressDisplaySync = false;
                }
                return;
            }

            SyncDisplayToProject();
            OnPropertyChanged(nameof(Display));
        }

        /// <summary>
        /// Prompts to save when the project has unsaved changes before a destructive action.
        /// </summary>
        /// <param name="ActionDescription">Phrase completing "before {ActionDescription}?" (for example "closing").</param>
        /// <returns>True when the action may proceed; false when the user cancelled or save did not complete.</returns>
        public async Task<bool> TryPromptSaveModifiedProjectAsync
            (
            string ActionDescription
            )
        {
            if (!_Project.IsModified)
                return true;

            // Offer save-before-discard when the current project has unsaved edits.
            bool Save = await DialogService.ShowConfirmAsync(
                "Unsaved changes",
                $"Save changes to the current project before {ActionDescription}?");
            if (Save)
            {
                await SaveProjectAsync();
                // intent: stay on the current project when save-as was cancelled or the write failed
                if (_Project.IsModified)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Creates a blank project after optional save of unsaved changes.
        /// </summary>
        [RelayCommand]
        private async Task NewProjectAsync
            (
            )
        {
            if (!await TryPromptSaveModifiedProjectAsync("starting a new one"))
                return;

            ViewerLifecycleDiagnostics.BeginSession("NewProject");
            ViewerLifecycleDiagnostics.Write(
                "NewProject.Start",
                FormatViewerLifecycleState("before-reset"));

            FeatureEdits.Cancel();
            _Project.ResetToEmpty();
            _Project.HaulSettings.CopyFrom(UserSettingsService.Instance.ActiveHaulSettings);
            ApplyDefaultFieldContentView();
            ClearToolData();
            RefreshAll();

            ViewerLifecycleDiagnostics.Write(
                "NewProject.AfterReset",
                FormatViewerLifecycleState());

            BeginViewerBusy("Resetting view");
            await YieldUiAsync().ConfigureAwait(true);
            try
            {
                ResetViewerForEmptyProject?.Invoke();
                SetViewerBusyProgress(100, "Resetting view");
            }
            finally
            {
                EndViewerBusy();
                ViewerLifecycleDiagnostics.Write(
                    "NewProject.Done",
                    FormatViewerLifecycleState());
            }
        }

        /// <summary>
        /// Opens a project file from disk and refreshes all bindings.
        /// </summary>
        [RelayCommand]
        private async Task OpenProjectAsync
            (
            )
        {
            string? Path = await DialogService.PickOpenFileAsync("Open Project", "*.agproject");
            if (Path == null)
                return;

            ViewerLifecycleDiagnostics.BeginSession("OpenProject");
            ViewerLifecycleDiagnostics.Write(
                "OpenProject.Start",
                FormatViewerLifecycleState($"path=\"{Path}\""));

            try
            {
                BeginViewerBusy("Reading project file");
                await YieldUiAsync().ConfigureAwait(true);

                IProgress<int> OpenProgress = CreateOpenProjectProgressReporter();
                using (ViewerLifecycleDiagnostics.Time("OpenProject.Load", Path))
                {
                    ProjectDocument Loaded = await Task.Run(() =>
                    {
                        ProjectDocument Opened = AgDesignSerializer.Load(Path);
                        if (FinishedGround.IsNeeded(Opened))
                            Opened.FinishedGround = FinishedGround.Build(Opened);
                        return Opened;
                    }).ConfigureAwait(true);
                    SetViewerBusyProgress(12, GetOpenProjectPhaseMessage(12));

                    ViewerLifecycleDiagnostics.Write(
                        "OpenProject.Loaded",
                        ViewerLifecycleDiagnostics.FormatProjectState(
                            Loaded,
                            $"savedContent={Loaded.ViewerState.FieldContentView} savedMode={Loaded.ViewerState.ViewMode}"));

                    SuppressViewerFrameInvalidation = true;
                    try
                    {
                        FeatureEdits.Cancel();
                        _Project = Loaded;
                        _Project.TopoGeometryDirty.MarkAllDirty();
                        ClearToolData();
                        ApplyOpenFieldContentView();
                        FitViewerCameraToField();
                        RefreshAll();
                    }
                    finally
                    {
                        SuppressViewerFrameInvalidation = false;
                    }
                }

                ViewerLifecycleDiagnostics.Write(
                    "OpenProject.AfterApply",
                    FormatViewerLifecycleState());
                ViewerLifecycleDiagnostics.Mark("OpenProject.AfterApply");

                await YieldUiAsync().ConfigureAwait(true);

                if (PrepareViewerProgressiveAsync == null)
                {
                    ViewerLifecycleDiagnostics.Write("OpenProject.PrepareFallback", "PrepareViewerProgressiveAsync null");
                    await RunViewerPrepareAsync("Loading project…", ProgressMin: 12).ConfigureAwait(true);
                    return;
                }

                bool OverlayDismissed = false;
                using (ViewerLifecycleDiagnostics.Time(
                    "OpenProject.Prepare",
                    $"mode={_Project.ViewerState.ViewMode} content={_Project.ViewerState.FieldContentView}"))
                {
                    await PrepareViewerProgressiveAsync(
                        ProgressMapper.Subrange(OpenProgress, 12, 100),
                        () =>
                        {
                            if (OverlayDismissed)
                                return;

                            OverlayDismissed = true;
                            ViewerLifecycleDiagnostics.Write(
                                "OpenProject.EarlyPreview",
                                FormatViewerLifecycleState());
                            PresentViewerCachedFrame?.Invoke();
                        },
                        _Project.ViewerState.ViewMode).ConfigureAwait(true);
                }
            }
            catch (Exception Ex)
            {
                ViewerLifecycleDiagnostics.Write(
                    "OpenProject.Failed",
                    $"{Ex.GetType().Name}: {Ex.Message}");
                ImportDiagnosticsLog.WriteException("OpenProjectAsync", Ex);
                await DialogService.ShowMessageAsync("Open failed", Ex.Message);
            }
            finally
            {
                EndViewerBusy();
                ViewerLifecycleDiagnostics.Write(
                    "OpenProject.Done",
                    FormatViewerLifecycleState());
            }
        }

        /// <summary>
        /// Saves the project to its current path, or prompts for a path when none is set.
        /// </summary>
        [RelayCommand]
        private async Task SaveProjectAsync
            (
            )
        {
            if (string.IsNullOrWhiteSpace(_Project.FilePath))
            {
                await SaveProjectAsAsync();
                return;
            }

            await WriteProjectAsync(_Project.FilePath);
        }

        /// <summary>
        /// Writes the project file behind the save progress bar.
        /// </summary>
        /// <param name="Path">Project file to write.</param>
        private async Task WriteProjectAsync
            (
            string Path
            )
        {
            if (IsSaving)
                return;

            string? Error = null;
            ProjectDocument Saved = _Project;
            SaveProgress = 0;
            SaveMessage = "Saving project (0%)";
            IsSaving = true;
            try
            {
                await YieldUiAsync().ConfigureAwait(true);
                if (IsProjectPanelBusy)
                {
                    // A running haul or view build stores its result on the UI thread. Saving there keeps the two apart.
                    AgDesignSerializer.Save(Saved, Path);
                }
                else
                {
                    IProgress<int> Progress = new Progress<int>(Percent =>
                    {
                        SaveProgress = Percent;
                        SaveMessage = $"Saving project ({Percent}%)";
                    });
                    await Task.Run(() => AgDesignSerializer.Save(Saved, Path, Progress)).ConfigureAwait(true);
                }

                RefreshTitle();
            }
            catch (Exception Ex)
            {
                Error = Ex.Message;
            }
            finally
            {
                IsSaving = false;
            }

            if (Error != null)
                await DialogService.ShowMessageAsync("Save failed", Error);
        }

        /// <summary>
        /// Prompts for a save path and writes the project file.
        /// </summary>
        [RelayCommand]
        private async Task SaveProjectAsAsync
            (
            )
        {
            string? Path = await DialogService.PickSaveFileAsync(
                "Save Project As",
                _Project.SuggestedFileName,
                "*.agproject");
            if (Path == null)
                return;

            await WriteProjectAsync(Path);
        }

        /// <summary>
        /// Shows the import choice dialog and runs the selected import workflow.
        /// </summary>
        [RelayCommand]
        private async Task ImportAsync
            (
            )
        {
            ImportChoiceViewModel.ImportKind? Kind = await DialogService.ShowImportChoiceAsync();
            if ((Kind == null) || (Kind == ImportChoiceViewModel.ImportKind.None))
                return;

            if (Kind == ImportChoiceViewModel.ImportKind.Survey)
                await ImportSurveyAsync();
            else if (Kind == ImportChoiceViewModel.ImportKind.UsgsLidar)
                await ImportUsgsLidarAsync();
            else
                await ImportDesignAsync();
        }

        /// <summary>
        /// Shows the export choice dialog and writes the selected artefact to disk.
        /// </summary>
        [RelayCommand]
        private async Task ExportAsync
            (
            )
        {
            if (IsProjectPanelBusy)
                return;

            ExportChoiceViewModel.ExportKind? Kind = await DialogService.ShowExportChoiceAsync(
                HasSurvey,
                HasDesign,
                IsHaulActive && _Project.HasHaulData,
                IsThreeD,
                Slices.Profile != null,
                _Project.Water.DrainPlan?.Ditches.Count > 0);
            if ((Kind == null) || (Kind == ExportChoiceViewModel.ExportKind.None))
                return;

            try
            {
                if (Kind == ExportChoiceViewModel.ExportKind.SurveyAgs)
                {
                    string? Path = await DialogService.PickSaveFileAsync("Export Survey", "survey.ags", "*.ags");
                    if ((Path != null) && (_Project.Survey != null))
                        _Project.Survey.SaveToAgs(Path);
                }
                else if (Kind == ExportChoiceViewModel.ExportKind.SurveyMultiplane)
                {
                    string? Path = await DialogService.PickSaveFileAsync("Export Survey", "survey.txt", "*.txt");
                    if ((Path != null) && (_Project.Survey != null))
                        _Project.Survey.SaveToMultiplane(Path);
                }
                else if (Kind == ExportChoiceViewModel.ExportKind.DesignAgd)
                {
                    string? Path = await DialogService.PickSaveFileAsync("Export Design", "design.agd", "*.agd");
                    if ((Path != null) && (_Project.Survey != null) && (_Project.DesignGrid != null) && (_Project.DesignParameters != null))
                        AgdService.Export(Path, _Project.Survey, _Project.DesignGrid, _Project.DesignParameters);
                }
                else if (Kind == ExportChoiceViewModel.ExportKind.AgControl)
                {
                    await ExportAgControlAsync();
                }
                else if (Kind == ExportChoiceViewModel.ExportKind.Generic)
                {
                    await ExportGenericAsync();
                }
                else if (Kind == ExportChoiceViewModel.ExportKind.CutSheet)
                {
                    await ExportCutSheetAsync();
                }
                else if (Kind == ExportChoiceViewModel.ExportKind.HaulSurfaceObj)
                {
                    await ExportHaulSurfaceAsync("Export 3D Model", HaulSurfaceObjExporter.FILE_EXTENSION, HaulSurfaceObjExporter.Export);
                }
                else if (Kind == ExportChoiceViewModel.ExportKind.HaulSurfaceGeoTiff)
                {
                    await ExportHaulSurfaceAsync("Export GeoTIFF", HaulSurfaceGeoTiffExporter.FILE_EXTENSION, HaulSurfaceGeoTiffExporter.Export);
                }
                else if (Kind == ExportChoiceViewModel.ExportKind.ViewPng)
                {
                    await ExportViewImageAsync(ViewImageExport.PNG_EXTENSION);
                }
                else if (Kind == ExportChoiceViewModel.ExportKind.ViewJpeg)
                {
                    await ExportViewImageAsync(ViewImageExport.JPEG_EXTENSION);
                }
                else if (Kind == ExportChoiceViewModel.ExportKind.SlicePng)
                {
                    await ExportSliceImageAsync(ViewImageExport.PNG_EXTENSION);
                }
                else if (Kind == ExportChoiceViewModel.ExportKind.SliceJpeg)
                {
                    await ExportSliceImageAsync(ViewImageExport.JPEG_EXTENSION);
                }
                else if (Kind == ExportChoiceViewModel.ExportKind.SliceCsv)
                {
                    await ExportSliceCsvAsync();
                }
                else if (Kind == ExportChoiceViewModel.ExportKind.DitchCsv)
                {
                    await ExportDitchesAsync(
                        DitchCsvExporter.FILE_EXTENSION,
                        (Path, Plan) => DitchCsvExporter.Export(Path, Plan, UserSettingsService.Instance.ActiveDisplayUnitsSettings.System));
                }
                else if (Kind == ExportChoiceViewModel.ExportKind.DitchSqlite)
                {
                    await ExportDitchesAsync(AgDitchSchema.FILE_EXTENSION, (Path, _) => AgDitchExporter.Export(Path, _Project));
                }
            }
            catch (Exception Ex)
            {
                await DialogService.ShowMessageAsync("Export failed", Ex.Message);
            }
        }

        /// <summary>
        /// Validates, prompts for a path, and writes an <c>.agfield</c> file with progress (§7.1).
        /// </summary>
        private async Task ExportAgControlAsync
            (
            )
        {
            // intent: validate before the save dialog so users see clear precondition errors
            AgControlExportValidationResult Validation = AgControlExportValidator.Validate(_Project);
            if (!Validation.IsValid)
            {
                await DialogService.ShowMessageAsync("Cannot export", Validation.FormatErrors());
                return;
            }

            string SuggestedName = AgControlExporter.SuggestFileName(_Project);
            string? Path = await DialogService.PickSaveFileAsync(
                "Export AgGrade Field",
                SuggestedName,
                "*" + AgControlConstants.FILE_EXTENSION);
            if (Path == null)
                return;

            Path = AgControlExporter.EnsureExtension(Path);

            // intent: confirm overwrite when the destination already exists (§7.1.5)
            if (File.Exists(Path))
            {
                bool Overwrite = await DialogService.ShowConfirmAsync(
                    "Overwrite file?",
                    "A file already exists at this location. Overwrite it?");
                if (!Overwrite)
                    return;
            }

            BeginViewerBusy("Exporting AgGrade Field…", AgControlConstants.PROGRESS_VALIDATED_PERCENT);
            await YieldUiAsync().ConfigureAwait(true);
            try
            {
                IProgress<int> Progress = CreateViewerProgressReporter(
                    "Exporting AgGrade Field…",
                    0,
                    AgControlConstants.PROGRESS_COMPLETE_PERCENT);

                AgControlExportValidationResult Result = await Task.Run(
                    () => AgControlExporter.Export(Path, _Project, Progress)).ConfigureAwait(true);

                SetViewerBusyProgress(AgControlConstants.PROGRESS_COMPLETE_PERCENT, "Exporting AgGrade Field…");

                string SuccessMessage = "Exported to:" + Environment.NewLine + Path;
                string Warnings = Result.FormatWarnings();
                if (!string.IsNullOrEmpty(Warnings))
                    SuccessMessage += Environment.NewLine + Environment.NewLine + Warnings;

                await DialogService.ShowMessageAsync("Export complete", SuccessMessage);
            }
            finally
            {
                EndViewerBusy();
            }
        }

        /// <summary>
        /// Asks for the level of detail and a path, and writes files that others can convert for their own systems.
        /// </summary>
        private async Task ExportGenericAsync
            (
            )
        {
            GenericExportOptions? Options = await DialogService.ShowGenericExportDialogAsync(_Project.HasHaulData);
            if (Options == null)
                return;

            string? Path = await PickExportPathAsync(
                "Export for Other Systems",
                GenericExporter.SuggestFileName(_Project),
                GenericExporter.FILE_EXTENSION);
            if (Path == null)
                return;

            BeginViewerBusy("Exporting for other systems…");
            await YieldUiAsync().ConfigureAwait(true);
            IReadOnlyList<string> Notes;
            try
            {
                ProjectDocument Project = _Project;
                Notes = await Task.Run(() => GenericExporter.Export(Path, Project, Options, DateTime.Now)).ConfigureAwait(true);
            }
            finally
            {
                EndViewerBusy();
            }

            string Message = "Exported to:" + Environment.NewLine + Path;
            foreach (string Note in Notes)
                Message += Environment.NewLine + Environment.NewLine + Note;
            await DialogService.ShowMessageAsync("Export complete", Message);
        }

        /// <summary>
        /// Asks for the landowner details and a path, and writes the PDF cut sheet for the contractor or the USDA.
        /// </summary>
        private async Task ExportCutSheetAsync
            (
            )
        {
            CutSheetDialogViewModel? Details = await DialogService.ShowCutSheetDialogAsync(_Project.Property);
            if (Details == null)
                return;

            // Kept even when the save dialog is cancelled, so nothing has to be typed twice.
            if (Details.ApplyTo(_Project.Property))
            {
                _Project.MarkModified();
                RefreshTitle();
            }

            string? Path = await PickExportPathAsync(
                "Export Cut Sheet",
                CutSheetPdfExporter.SuggestFileName(_Project),
                CutSheetPdfExporter.FILE_EXTENSION);
            if (Path == null)
                return;

            BeginViewerBusy("Exporting cut sheet…");
            await YieldUiAsync().ConfigureAwait(true);
            IReadOnlyList<string> Notes;
            try
            {
                ProjectDocument Project = _Project;
                DisplayUnitSystem Units = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;
                CutSheetAssets Assets = CutSheetAssetLoader.Load();
                Notes = await Task.Run(() => CutSheetPdfExporter.ExportAsync(
                    Path,
                    Project,
                    Units,
                    Assets,
                    new SatelliteTileService(),
                    DateTime.Now)).ConfigureAwait(true);
            }
            finally
            {
                EndViewerBusy();
            }

            string Message = "Exported to:" + Environment.NewLine + Path;
            foreach (string Note in Notes)
                Message += Environment.NewLine + Environment.NewLine + Note;
            await DialogService.ShowMessageAsync("Export complete", Message);
        }

        /// <summary>
        /// Prompts for a path and writes the surface shown by the haul display.
        /// </summary>
        /// <param name="Title">Save dialog title.</param>
        /// <param name="Extension">File extension including the leading dot.</param>
        /// <param name="Export">Writes the file from the path, project and zero-based route position.</param>
        private async Task ExportHaulSurfaceAsync
            (
            string Title,
            string Extension,
            Action<string, ProjectDocument, int> Export
            )
        {
            const string BusyMessage = "Exporting haul surface…";

            // Haul 3D stays on the route that was selected when the view was opened.
            int RouteIndex = IsThreeD && HaulThreeDRouteScrubIndex >= 0
                ? HaulThreeDRouteScrubIndex
                : _HaulScrubController.DisplayedRouteScrubIndex;

            string? Path = await PickExportPathAsync(
                Title,
                HaulSurfaceExport.SuggestFileName(_Project, RouteIndex, Extension),
                Extension);
            if (Path == null)
                return;

            BeginViewerBusy(BusyMessage);
            await YieldUiAsync().ConfigureAwait(true);
            try
            {
                ProjectDocument Project = _Project;
                await Task.Run(() => Export(Path, Project, RouteIndex)).ConfigureAwait(true);
            }
            finally
            {
                EndViewerBusy();
            }

            await DialogService.ShowMessageAsync("Export complete", "Exported to:" + Environment.NewLine + Path);
        }

        /// <summary>
        /// Prompts for a path and writes the 2D or 3D view on screen as a picture.
        /// </summary>
        /// <param name="Extension">File extension including the leading dot.</param>
        private async Task ExportViewImageAsync
            (
            string Extension
            )
        {
            string ViewName = IsThreeD ? "3D view" : "2D view";
            await ExportImageAsync("Export " + ViewName, ViewName, Extension, SaveViewerImage);
        }

        /// <summary>
        /// Prompts for a path and writes the open cross section as a picture.
        /// </summary>
        /// <param name="Extension">File extension including the leading dot.</param>
        private async Task ExportSliceImageAsync
            (
            string Extension
            )
        {
            await ExportImageAsync("Export Slice", Slices.SelectedRow?.Name ?? "slice", Extension, SaveSliceImage);
        }

        /// <summary>
        /// Prompts for a path and writes the open cross section as a table.
        /// </summary>
        private async Task ExportSliceCsvAsync
            (
            )
        {
            if (Slices.Profile is not SliceProfile Profile)
                return;

            string? Path = await PickExportPathAsync(
                "Export Slice",
                ViewImageExport.SuggestFileName(_Project.DisplayName, Slices.SelectedRow?.Name ?? "slice", SliceCsvExporter.FILE_EXTENSION),
                SliceCsvExporter.FILE_EXTENSION);
            if (Path == null)
                return;

            SliceCsvExporter.Export(Path, Profile, Slices.DisplayUnits, Slices.LockAxes);
            await DialogService.ShowMessageAsync("Export complete", "Exported to:" + Environment.NewLine + Path);
        }

        /// <summary>
        /// Prompts for a path and writes a picture.
        /// </summary>
        /// <param name="Title">Save dialog title.</param>
        /// <param name="PictureName">What the picture shows, for the suggested file name.</param>
        /// <param name="Extension">File extension including the leading dot.</param>
        /// <param name="Save">Writes the picture to a path.</param>
        private async Task ExportImageAsync
            (
            string Title,
            string PictureName,
            string Extension,
            Action<string>? Save
            )
        {
            if (Save == null)
                return;

            string? Path = await PickExportPathAsync(
                Title,
                ViewImageExport.SuggestFileName(_Project.DisplayName, PictureName, Extension),
                Extension);
            if (Path == null)
                return;

            Save(Path);
            await DialogService.ShowMessageAsync("Export complete", "Exported to:" + Environment.NewLine + Path);
        }

        /// <summary>
        /// Prompts for a path that ends with the export's extension.
        /// </summary>
        /// <param name="Title">Save dialog title.</param>
        /// <param name="SuggestedName">Default file name.</param>
        /// <param name="Extension">File extension including the leading dot.</param>
        /// <returns>Path to write, or null when cancelled.</returns>
        private static async Task<string?> PickExportPathAsync
            (
            string Title,
            string SuggestedName,
            string Extension
            )
        {
            string? PickedPath = await DialogService.PickSaveFileAsync(Title, SuggestedName, "*" + Extension);
            if (PickedPath == null)
                return null;

            // The save dialog confirmed the picked name, not the name with an extension added.
            string Path = HaulSurfaceExport.EnsureExtension(PickedPath, Extension);
            if (Path != PickedPath && File.Exists(Path))
            {
                bool Overwrite = await DialogService.ShowConfirmAsync(
                    "Overwrite file?",
                    "A file already exists at this location. Overwrite it?");
                if (!Overwrite)
                    return null;
            }

            return Path;
        }

        /// <summary>
        /// Generates or replaces the field design from survey data.
        /// </summary>
        /// <param name="Params">Settings from the Design panel.</param>
        private async Task CalculateDesignAsync
            (
            DesignParameters Params
            )
        {
            if (!HasSurvey)
                return;

            if (HasDesign)
            {
                // Confirm overwrite when a design already exists for this project.
                bool Overwrite = await DialogService.ShowConfirmAsync(
                    "Replace design?",
                    "A design already exists. Replace it with the new parameters?");
                if (!Overwrite)
                    return;
            }

            try
            {
                IsDesignBusy = true;
                SetDesignBusyProgress(0, "Generating design…");
                await YieldUiAsync().ConfigureAwait(true);
                Func<IReadOnlyList<(double X, double Y)>, bool[]> FindReach = HaulReach.For(_Project);
                (DesignGrid Grid, FinishedGround? Finished) = await Task.Run(
                    () =>
                    {
                        FieldCreator Creator = new FieldCreator(Message =>
                            SetDesignBusyProgress(MapDesignProgress(Message), Message));
                        (DesignGrid Solved, _) = Creator.CreateDesign(_Project.Survey!, Params);
                        SetDesignBusyProgress(DESIGN_BALANCE_PERCENT, "Balancing the ground the scraper can reach…");
                        DesignGrid Balanced = DesignBalancer.Balance(Solved, Params, FindReach);
                        SetDesignBusyProgress(DESIGN_FEATURES_PERCENT, DESIGN_FEATURES_MESSAGE);
                        return (Balanced, FinishedGround.BuildFor(_Project, Balanced, Params));
                    }).ConfigureAwait(true);
                ClearDesignBusyOverlay();
                await YieldUiAsync().ConfigureAwait(true);
                bool HadDesign = HasDesign;
                await RunViewerPrepareAsync(
                    "Updating field view",
                    () =>
                    {
                        _Project.DesignParameters = Params;
                        _Project.DesignInputs = null;
                        _Project.DesignGrid = Grid;
                        _Project.FinishedGround = Finished;
                        _Project.CopyCutFillRatioToHaul();
                        WaterLayerInvalidation.DiscardProposedSurfaceCache(_Project);
                        _Project.TopoGeometryDirty.MarkProposedDirty();
                        _Project.ViewerState.FieldContentView = FieldContentView.Proposed;
                        _Project.MarkModified();
                        FitViewerCameraToField(ScheduleInitial3DView: true);
                        if (HadDesign)
                            ClearToolData();
                        RefreshAll();
                    }).ConfigureAwait(true);
                await WarnAboutFinishedGroundAsync(Finished).ConfigureAwait(true);
            }
            catch (Exception Ex)
            {
                await DialogService.ShowMessageAsync("Design failed", Ex.Message);
            }
            finally
            {
                ClearDesignBusyOverlay();
            }
        }

        /// <summary>
        /// Clears overlay progress state when the design busy session ends.
        /// </summary>
        private void ClearDesignBusyOverlay
            (
            )
        {
            IsDesignBusy = false;
            DesignBusyProgress = 0;
            DesignBusyMessage = "";
            DesignBusyDetail = "";
        }

        /// <summary>
        /// Shows survey statistics for the current project survey, if any.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanOpenSurveyPanel))]
        private async Task ShowSurveyStatisticsAsync
            (
            )
        {
            if (!CanOpenSurveyPanel)
                return;

            await DialogService.ShowSurveyStatisticsAsync(_Project.Survey);
        }

        /// <summary>
        /// Opens the settings dialog. Equipment and diesel edits update the open project and the user defaults.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanOpenSettingsPanel))]
        private async Task OpenSettingsDialogAsync
            (
            )
        {
            if (!CanOpenSettingsPanel)
                return;

            DeactivateMapTool();
            HaulSettings Before = _Project.HaulSettings.Clone();
            bool Confirmed = await DialogService.ShowSettingsDialogAsync(_Project.HaulSettings);
            if (!Confirmed)
                return;

            UpdateLegend();
            ShowDesignStatisticsRows();
            Slices.Reload();
            Design.Reload();
            bool EquipmentChanged = !_Project.HaulSettings.HasSameEquipment(Before);
            bool DieselPriceChanged = _Project.HaulSettings.PricePerGallon != Before.PricePerGallon;
            if (!EquipmentChanged && !DieselPriceChanged)
                return;

            // intent: a price change belongs on the project even though it does not move the map
            _Project.MarkModified();
            RefreshTitle();
            if (!EquipmentChanged)
                return;

            Features.ApplyBladeWidthToFollowingRoad();
            InvalidateViewerVisual?.Invoke();
            await ApplyLandplaneSettingsAsync().ConfigureAwait(true);
            _ = RefreshFinishedGroundAfterEditAsync();
        }

        /// <summary>
        /// Activates or deactivates the Add Point map-editing tool.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanAddMapToolData))]
        private void AddPointTool
            (
            )
        {
            ToggleMapTool(MapEditingToolKind.AddPoint);
        }

        /// <summary>
        /// Activates or deactivates the Add Polyline map-editing tool.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanAddMapToolData))]
        private void AddPolylineTool
            (
            )
        {
            ToggleMapTool(MapEditingToolKind.AddPolyline);
        }

        /// <summary>
        /// Activates or deactivates the Polygon map-editing tool.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanAddMapToolData))]
        private void PolygonTool
            (
            )
        {
            ToggleMapTool(MapEditingToolKind.Polygon);
        }

        /// <summary>
        /// Activates or deactivates the Erase map-editing tool.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanUseMapTools))]
        private void EraseTool
            (
            )
        {
            ToggleMapTool(MapEditingToolKind.Erase);
        }

        /// <summary>
        /// Toggles one map-editing tool on or off, deactivating any other active tool.
        /// </summary>
        /// <param name="Tool">Tool the user selected.</param>
        private void ToggleMapTool
            (
            MapEditingToolKind Tool
            )
        {
            if (!HasDesign)
                return;

            if ((Tool == MapEditingToolKind.AddPoint) || (Tool == MapEditingToolKind.AddPolyline) || (Tool == MapEditingToolKind.Polygon))
            {
                if (!IsTwoD)
                    return;
            }

            if (_ActiveMapTool == Tool)
            {
                DeactivateMapTool();
                return;
            }

            if (_ActiveMapTool == MapEditingToolKind.AddPolyline)
                _ToolDataSession.CompleteCurrentPolyline();

            if (_ActiveMapTool == MapEditingToolKind.Polygon)
                _ToolDataSession.CompleteCurrentPolygon();

            _ActiveMapTool = Tool;
            if (Tool == MapEditingToolKind.AddPolyline)
                _ToolDataSession.BeginNewPolyline();
            if (Tool == MapEditingToolKind.Polygon)
                _ToolDataSession.BeginNewPolygon();

            RefreshMapToolButtons();
        }

        /// <summary>
        /// Deactivates the active map-editing tool with the same effect as toggling it off.
        /// </summary>
        public void DeactivateMapTool
            (
            )
        {
            if (_ActiveMapTool == MapEditingToolKind.None)
                return;

            if (_ActiveMapTool == MapEditingToolKind.AddPolyline)
                _ToolDataSession.CompleteCurrentPolyline();

            if (_ActiveMapTool == MapEditingToolKind.Polygon)
                _ToolDataSession.CompleteCurrentPolygon();

            _ActiveMapTool = MapEditingToolKind.None;
            RefreshMapToolButtons();
        }

        /// <summary>
        /// Clears all session tool data (TOOLS-SPEC §4.2.3).
        /// </summary>
        public void ClearToolData
            (
            )
        {
            DeactivateMapTool();
            _ToolDataSession.Clear();
        }

        /// <summary>
        /// Synchronizes map-editing tool button highlight state from the active tool.
        /// </summary>
        private void RefreshMapToolButtons
            (
            )
        {
            IsAddPointToolActive = (_ActiveMapTool == MapEditingToolKind.AddPoint);
            IsAddPolylineToolActive = (_ActiveMapTool == MapEditingToolKind.AddPolyline);
            IsPolygonToolActive = (_ActiveMapTool == MapEditingToolKind.Polygon);
            IsEraseToolActive = (_ActiveMapTool == MapEditingToolKind.Erase);
            OnPropertyChanged(nameof(ActiveMapTool));
        }

        /// <summary>
        /// Switches the viewer to the existing-surface field content view.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanSelectExistingView))]
        private async Task SelectExistingAsync
            (
            )
        {
            if (!HasSurvey || IsViewerBusy)
                return;

            DeactivateMapTool();
            await TransitionFieldContentViewAsync(FieldContentView.Existing, "Switching to existing view").ConfigureAwait(true);
        }

        /// <summary>
        /// Switches the viewer to the proposed design field content view.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanSelectProposedView))]
        private async Task SelectProposedAsync
            (
            )
        {
            if (!CanProposedView || IsViewerBusy)
                return;

            DeactivateMapTool();
            await TransitionFieldContentViewAsync(FieldContentView.Proposed, "Switching to proposed view").ConfigureAwait(true);
        }

        /// <summary>
        /// Switches the viewer to the cut/fill comparison field content view.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanSelectCutFillView))]
        private async Task SelectCutFillAsync
            (
            )
        {
            if (!CanCutFillView || IsViewerBusy)
                return;

            DeactivateMapTool();
            await TransitionFieldContentViewAsync(FieldContentView.CutFill, "Switching to cut/fill view").ConfigureAwait(true);
        }

        /// <summary>
        /// Switches existing/proposed/cut-fill on a worker thread with frame-cache reuse.
        /// </summary>
        private async Task TransitionFieldContentViewAsync
            (
            FieldContentView View,
            string Message
            )
        {
            if (PrepareViewerAsync == null || IsViewerBusy)
            {
                ViewerLifecycleDiagnostics.Write(
                    "ContentView.Skipped",
                    FormatViewerLifecycleState(
                        $"target={View} prepareNull={PrepareViewerAsync == null} busy={IsViewerBusy}"));
                return;
            }

            ViewerLifecycleDiagnostics.BeginSession("ContentView");
            FieldContentView PreviousView = _Project.ViewerState.FieldContentView;
            ViewerLifecycleDiagnostics.Write(
                "ContentView.Start",
                FormatViewerLifecycleState($"from={PreviousView} to={View} message=\"{Message}\""));

            if (PreviousView == FieldContentView.Haul && View != FieldContentView.Haul)
                _HaulScrubController.SuspendForFieldViewSwitch();

            if (View != FieldContentView.Haul)
                ShowHaulRouteSection = false;

            SuppressViewerFrameInvalidation = true;
            try
            {
                _Project.ViewerState.FieldContentView = View;
                RefreshViewButtons();
                UpdateLegend();
                OnPropertyChanged(nameof(FieldContentView));

                // intent: align water overlay visibility with the target view before cache lookup / prepare
                RefreshWaterToggleAvailability();

                bool HasCachedFrame = HasCachedViewerFrame?.Invoke(_Project.ViewerState.ViewMode) ?? false;
                ViewerLifecycleDiagnostics.Write(
                    "ContentView.Prepare",
                    FormatViewerLifecycleState($"hasCachedFrame={HasCachedFrame}"));
                IProgress<int>? Progress = null;
                if (!HasCachedFrame)
                {
                    BeginViewerBusy(Message);
                    await YieldUiAsync().ConfigureAwait(true);
                    Progress = CreateViewerProgressReporter(Message);
                }

                bool CacheHit = await PrepareViewerAsync(
                    Progress ?? EmptyViewerProgress,
                    _Project.ViewerState.ViewMode).ConfigureAwait(true);
                ViewerLifecycleDiagnostics.Write(
                    "ContentView.Prepared",
                    FormatViewerLifecycleState($"cacheHit={CacheHit}"));
                if (!HasCachedFrame && !CacheHit)
                    SetViewerBusyProgress(100, Message);
            }
            finally
            {
                SuppressViewerFrameInvalidation = false;
                EndViewerBusy();
                ViewerLifecycleDiagnostics.Write(
                    "ContentView.Done",
                    FormatViewerLifecycleState($"from={PreviousView} to={View}"));
            }
        }

        /// <summary>
        /// Notifies bindings that only the active field content view (and related display toggles) changed.
        /// </summary>
        private void NotifyFieldContentViewChanged
            (
            )
        {
            OnPropertyChanged(nameof(FieldContentView));
        }

        /// <summary>
        /// Imports survey data from AGS or multiplane text, merging or replacing as chosen.
        /// </summary>
        private async Task ImportSurveyAsync
            (
            )
        {
            string? Path = await DialogService.PickOpenFileAsync("Import Survey", "*.ags", "*.txt");
            if (Path == null)
                return;

            await LoadSurveyIntoProjectAsync(
                Path,
                () =>
                {
                    SurveyModel Model = new SurveyModel();
                    Model.LoadAuto(Path);
                    return Model;
                });
        }

        /// <summary>
        /// Lets the user generate a survey from USGS LiDAR, then loads it as if it were an imported AGS file.
        /// </summary>
        private async Task ImportUsgsLidarAsync
            (
            )
        {
            GeneratedSurvey? Generated = await DialogService.ShowUsgsLidarAsync();
            if (Generated == null)
                return;

            // The extension marks the survey as AGS and keeps a field name with a dot in it whole.
            await LoadSurveyIntoProjectAsync(Generated.Name + ".ags", () => Generated.Survey);
        }

        /// <summary>
        /// Loads a survey into the project, merging or replacing as chosen, and shows it.
        /// </summary>
        /// <param name="Path">Path or name of the survey file. It names the project and gives the survey's format.</param>
        /// <param name="ReadSurvey">Reads the survey. It runs in the background.</param>
        private async Task LoadSurveyIntoProjectAsync
            (
            string Path,
            Func<SurveyModel> ReadSurvey
            )
        {
            try
            {
                BeginViewerBusy("Reading survey");
                await YieldUiAsync().ConfigureAwait(true);

                SurveyModel Imported = await Task.Run(ReadSurvey).ConfigureAwait(true);

                SetViewerBusyProgress(SURVEY_IMPORT_PROGRESS_AFTER_READ_PERCENT, "Reading survey");

                bool ReplaceExisting = false;
                if (HasSurvey)
                {
                    EndViewerBusy();
                    ReplaceExisting = await DialogService.ShowConfirmAsync(
                        "Survey import",
                        "Replace existing survey data? Choose No to add imported points to the current survey.").ConfigureAwait(true);
                }

                await RunViewerPrepareAsync(
                    "Loading survey",
                    () =>
                    {
                        _Project.NameAfterImport(Path, IsAdded: HasSurvey && !ReplaceExisting);
                        if (HasSurvey)
                        {
                            if (ReplaceExisting)
                                _Project.Survey = Imported;
                            else
                            {
                                _Project.Survey ??= new SurveyModel();
                                _Project.Survey.MergeFrom(Imported);
                            }
                        }
                        else
                        {
                            _Project.Survey = Imported;
                        }

                        _Project.FitPivot();
                        _Project.SurveySourceFormat = Path.EndsWith(".ags", StringComparison.OrdinalIgnoreCase)
                            ? SurveySourceFormat.Ags
                            : SurveySourceFormat.Multiplane;
                        _Project.TopoGeometryDirty.MarkExistingDirty();
                        WaterLayerInvalidation.DiscardExistingSurfaceCache(_Project);
                        _Project.ViewerState.FieldContentView = FieldContentView.Existing;
                        _Project.ViewerState.Display.SurveyPoints = false;
                        _Project.MarkModified();
                        FitViewerCameraToField(ScheduleInitial3DView: true);
                        ClearToolData();
                        RefreshAll();
                    },
                    ProgressMin: SURVEY_IMPORT_PROGRESS_AFTER_READ_PERCENT).ConfigureAwait(true);
            }
            catch (Exception Ex)
            {
                await DialogService.ShowMessageAsync("Import failed", Ex.Message);
            }
            finally
            {
                EndViewerBusy();
            }
        }

        /// <summary>
        /// Imports a complete AGD design package, replacing existing survey and design when confirmed.
        /// </summary>
        private async Task ImportDesignAsync
            (
            )
        {
            string? Path = await DialogService.PickOpenFileAsync("Import Design", "*.agd");
            if (Path == null)
                return;

            if (HasDesign || HasSurvey)
            {
                // AGD import replaces both survey and design; confirm before destructive merge.
                bool Replace = await DialogService.ShowConfirmAsync(
                    "Import design",
                    "Replace existing project survey and design data with the imported AGD file?");
                if (!Replace)
                    return;
            }

            string? CutFillRatioNote = null;
            try
            {
                string BusyMessage = ImportDiagnosticsLog.IsEnabled
                    ? $"Reading design file — log: {System.IO.Path.GetFileName(ImportDiagnosticsLog.LogFilePath ?? "aggradedesigner.log")}"
                    : "Reading design file";
                ImportDiagnosticsLog.Write("Import", "BeginImportViewerBusy", BusyMessage);
                ImportDiagnosticsLog.Write("Import", "ImportDesign", Path);
                BeginImportViewerBusy(BusyMessage);
                await YieldUiAsync().ConfigureAwait(true);
                ImportDiagnosticsLog.Mark("AfterYieldUi", "overlay shown");

                IProgress<int> ImportProgress = CreateImportProgressReporter();
                AgdImportResult Result;
                using (ImportDiagnosticsLog.Time("Import", "AgdService.Import", Path))
                {
                    Result = await Task.Run(() =>
                        AgdService.Import(Path, ProgressMapper.Subrange(ImportProgress, 0, 18))).ConfigureAwait(true);
                    ImportDiagnosticsLog.Mark("AgdImportDone", $"interior={Result.Survey?.InteriorPoints.Count ?? 0} boundary={Result.Survey?.BoundaryPoints.Count ?? 0}");
                }

                SuppressViewerFrameInvalidation = true;
                try
                {
                    _Project.NameAfterImport(Path);
                    _Project.Survey = Result.Survey;
                    _Project.DesignParameters = Result.Parameters;
                    _Project.DesignInputs = null;
                    _Project.DesignGrid = Result.Grid;
                    _Project.FinishedGround = null;
                    _Project.CopyCutFillRatioToHaul();
                    _Project.FitPivot();
                    CutFillRatioNote = Result.CutFillRatioNote;
                    WaterLayerInvalidation.DiscardExistingSurfaceCache(_Project);
                    WaterLayerInvalidation.DiscardProposedSurfaceCache(_Project);
                    _Project.SurveySourceFormat = SurveySourceFormat.Agd;
                    _Project.TopoGeometryDirty.MarkAllDirty();
                    _Project.ViewerState.FieldContentView = FieldContentView.Proposed;
                    _Project.MarkModified();
                    (int ViewportWidth, int ViewportHeight) = GetViewerViewportSize?.Invoke()
                        ?? (DEFAULT_VIEWPORT_WIDTH, DEFAULT_VIEWPORT_HEIGHT);
                    ImportDiagnosticsLog.WriteViewport("FitViewerCamera", ViewportWidth, ViewportHeight);
                    FitViewerCameraToField(ViewportWidth, ViewportHeight, ScheduleInitial3DView: true);
                    ClearToolData();
                    RefreshAll();
                    WriteViewerImportDiagnostics("after-refresh-all");
                }
                finally
                {
                    SuppressViewerFrameInvalidation = false;
                }

                await YieldUiAsync().ConfigureAwait(true);
                ImportDiagnosticsLog.Mark("BeforePrepare", "starting progressive prepare");

                if (PrepareViewerProgressiveAsync == null)
                {
                    ImportDiagnosticsLog.Write("Import", "PrepareFallback", "PrepareViewerProgressiveAsync null, using RunViewerPrepareAsync");
                    await RunViewerPrepareAsync("Loading design…", ProgressMin: 18).ConfigureAwait(true);
                }
                else
                {
                    bool EarlyPreviewPresented = false;
                    using (ImportDiagnosticsLog.Time("Import", "PrepareViewerProgressiveAsync"))
                    {
                        await PrepareViewerProgressiveAsync(
                            ProgressMapper.Subrange(ImportProgress, 18, 100),
                            () =>
                            {
                                if (EarlyPreviewPresented)
                                    return;

                                EarlyPreviewPresented = true;
                                ImportDiagnosticsLog.Write("Import", "EarlyPreviewReady", "presenting preview behind overlay");
                                WriteViewerImportDiagnostics("early-preview");
                                ImportViewerHandoff.NotifyEarlyPreviewReady(
                                    ImportViewerHandoffTelemetry.Recorder,
                                    () => PresentViewerCachedFrame?.Invoke(),
                                    DismissOverlay: null);
                            },
                            _Project.ViewerState.ViewMode).ConfigureAwait(true);
                    }
                }

                ImportViewerHandoffTelemetry.Recorder.Record(ImportViewerHandoffEventKind.PrepareReturned);
                WriteViewerImportDiagnostics("prepare-returned");
                ImportDiagnosticsLog.Mark("PrepareReturned", "progressive prepare finished");
            }
            catch (Exception Ex)
            {
                ImportDiagnosticsLog.WriteException("ImportDesignAsync", Ex);
                ExitImportInputBlock?.Invoke();
                EndViewerBusy();
                await DialogService.ShowMessageAsync("Import failed", Ex.Message).ConfigureAwait(true);
            }
            finally
            {
                if (ImportViewerHandoffTelemetry.Recorder.Contains(ImportViewerHandoffEventKind.PrepareReturned))
                {
                    ImportDiagnosticsLog.Write("Import", "Finally START", "ensure handoff + complete");
                    WriteViewerImportDiagnostics("finally-before-ensure");
                    if (EnsureViewerImportHandoffReadyAsync != null)
                    {
                        using (ImportDiagnosticsLog.Time("Import", "EnsureViewerImportHandoffReadyAsync"))
                        {
                            await EnsureViewerImportHandoffReadyAsync().ConfigureAwait(true);
                        }
                    }

                    WriteViewerImportDiagnostics("finally-after-ensure");
                    CompleteViewerImport();
                    ImportDiagnosticsLog.Write("Import", "Finally END", ImportDiagnosticsLog.LogFilePath);
                }
            }

            if (CutFillRatioNote != null)
                await DialogService.ShowMessageAsync("Cut to fill ratio", CutFillRatioNote).ConfigureAwait(true);

            // Roads and pads that were drawn before the import stay.
            _ = RefreshFinishedGroundAfterEditAsync();
        }

        /// <summary>
        /// Synchronizes all observable flags and derived UI from the current project document.
        /// </summary>
        private void RefreshAll
            (
            )
        {
            // Push derived flags and toggles from project state into bindable properties.
            HasSurvey = _Project.HasSurvey;
            HasDesign = _Project.HasDesign;
            if (!HasSurvey && IsFeaturesPanelVisible)
            {
                // The palette only edits the survey, so close it when the survey is gone.
                Features.CancelEdit();
                IsFeaturesPanelVisible = false;
            }
            if (!HasSurvey)
            {
                IsSlicePanelVisible = false;
                IsDesignPanelVisible = false;
            }
            CanProposedView = (HasSurvey) && (HasDesign);
            CanCutFillView = (HasSurvey) && (HasDesign);
            _ = RefreshDesignStatisticsAsync();
            RefreshHaulState();
            NotifyProjectPanelAvailability();
            BenchmarksToggleEnabled = (_Project.Survey != null) && (_Project.Survey.Benchmarks.Count > 0);
            RefreshHaulFlowToggleAvailability();
            RefreshWaterToggleAvailability();

            _SuppressModeChange = true;
            IsTwoD = (_Project.ViewerState.ViewMode == ViewMode.TwoD);
            IsThreeD = (_Project.ViewerState.ViewMode == ViewMode.ThreeD);
            ShowVerticalExaggeration = IsThreeD;
            _SuppressModeChange = false;

            _SuppressDisplaySync = true;
            SurveyPointsToggle = _Project.ViewerState.Display.SurveyPoints;
            ContoursToggle = _Project.ViewerState.Display.Contours;
            HillshadeToggle = _Project.ViewerState.Display.Hillshade;
            BenchmarksToggle = _Project.ViewerState.Display.Benchmarks;
            FeaturesToggle = _Project.ViewerState.Display.Features;
            DesignMarksToggle = _Project.ViewerState.Display.DesignMarks;
            HaulFlowToggle = _Project.ViewerState.Display.HaulFlow;
            WaterToggle = _Project.ViewerState.Display.Water;
            DesignOverlayToggle = _Project.ViewerState.Display.DesignOverlay;
            PivotToggle = _Project.ViewerState.Display.Pivot;
            DitchesToggle = _Project.ViewerState.Display.Ditches;
            SatelliteToggle = HasSurvey && _Project.ViewerState.Display.Satellite;
            if (!HasSurvey)
                _Project.ViewerState.Display.Satellite = false;
            VerticalExaggeration = _Project.ViewerState.Display.VerticalExaggeration;
            TopoCutFillOpacity = _Project.ViewerState.Display.TopoCutFillOpacityPercent;
            _SuppressDisplaySync = false;

            RememberViewCentreForStatusBar(_Project.ViewerState.Camera2D.CentreLat, _Project.ViewerState.Camera2D.CentreLon);

            RefreshTitle();
            Features.Reload();
            Slices.Reload();
            Design.Reload();
            RefreshViewButtons();
            RefreshMapToolButtons();
            UpdateLegend();
            NotifyViewerProperties();
            NotifyViewSwitchAvailability();
            NotifyMapToolAvailability();
        }

        /// <summary>
        /// Formats the sidebar vertical exaggeration label from the stored slider value.
        /// </summary>
        /// <param name="Value">Stored exaggeration value where 0 maps to 1.0× (true scale) and each +1 step doubles relief.</param>
        /// <returns>Human-readable exaggeration multiplier label.</returns>
        private static string FormatVerticalExaggerationLabel
            (
            double Value
            )
        {
            double DisplayMultiplier = Value + 1.0;
            return DisplayMultiplier.ToString("F1", CultureInfo.InvariantCulture) + "×";
        }

        /// <summary>
        /// Deactivates map tools when design is removed and refreshes tool command availability.
        /// </summary>
        /// <param name="Value">New design-loaded flag.</param>
        partial void OnHasDesignChanged
            (
            bool Value
            )
        {
            if (!Value)
                DeactivateMapTool();

            NotifyProjectPanelAvailability();
            NotifyMapToolAvailability();
        }

        /// <summary>
        /// Raises change notification for viewer-facing properties backed by project state.
        /// </summary>
        private void NotifyViewerProperties
            (
            )
        {
            // Re-raise viewer-facing passthrough properties after project mutations.
            OnPropertyChanged(nameof(Project));
            OnPropertyChanged(nameof(ViewMode));
            OnPropertyChanged(nameof(FieldContentView));
            OnPropertyChanged(nameof(Display));
            OnPropertyChanged(nameof(CentreLat));
            OnPropertyChanged(nameof(CentreLon));
            OnPropertyChanged(nameof(Zoom));
            OnPropertyChanged(nameof(OrbitHeading));
            OnPropertyChanged(nameof(OrbitPitch));
            OnPropertyChanged(nameof(OrbitDistance));
            OnPropertyChanged(nameof(OrbitCentreLat));
            OnPropertyChanged(nameof(OrbitCentreLon));
        }

        /// <summary>
        /// Updates the window title from the project title bar name.
        /// </summary>
        private void RefreshTitle
            (
            )
        {
            ProjectTitle = _Project.TitleBarName;
        }

        /// <summary>
        /// Synchronizes field-content view toggle button active states from project state.
        /// </summary>
        private void RefreshViewButtons
            (
            )
        {
            FieldContentView View = _Project.ViewerState.FieldContentView;
            IsExistingActive = (View == FieldContentView.Existing);
            IsProposedActive = (View == FieldContentView.Proposed);
            IsCutFillActive = (View == FieldContentView.CutFill);
            IsHaulActive = (View == FieldContentView.Haul);
            OnPropertyChanged(nameof(ShowDesignStatistics));
            SyncHaulRouteSectionVisibility();
            OnPropertyChanged(nameof(CanSwitchViewerView));
            NotifyHaulThreeDViewAvailability();
            NotifyOverlayToggleAvailability();
            NotifyMapToolAvailability();
            RefreshWaterToggleAvailability();

            if (!IsExistingActive && SurveyPointsToggle)
            {
                _SuppressDisplaySync = true;
                SurveyPointsToggle = false;
                _Project.ViewerState.Display.SurveyPoints = false;
                _SuppressDisplaySync = false;
            }
        }

        /// <summary>
        /// Copies overlay and exaggeration toggles from view-model properties into project display settings.
        /// </summary>
        private void SyncDisplayToProject
            (
            )
        {
            DisplaySettings D = _Project.ViewerState.Display;
            D.SurveyPoints = SurveyPointsToggle;
            D.Contours = ContoursToggle;
            D.Hillshade = HillshadeToggle;
            D.Benchmarks = BenchmarksToggle;
            D.Features = FeaturesToggle;
            D.DesignMarks = DesignMarksToggle;
            D.HaulFlow = HaulFlowToggle;
            D.Water = WaterToggle;
            D.DesignOverlay = DesignOverlayToggle;
            D.Pivot = PivotToggle;
            D.Ditches = DitchesToggle;
            D.Satellite = SatelliteToggle;
            D.VerticalExaggeration = VerticalExaggeration;
            D.TopoCutFillOpacityPercent = TopoCutFillOpacity;
        }

        /// <summary>
        /// Resets field content view after creating a new empty project.
        /// </summary>
        private void ApplyDefaultFieldContentView
            (
            )
        {
            FieldContentView Previous = _Project.ViewerState.FieldContentView;
            _Project.ViewerState.FieldContentView = FieldContentView.None;
            ViewerLifecycleDiagnostics.Write(
                "ApplyDefaultContentView",
                FormatViewerLifecycleState($"from={Previous}"));
        }

        /// <summary>
        /// Chooses an initial field content view after opening a project from disk.
        /// Prefers proposed when a design exists; haul is available via the haul view button.
        /// </summary>
        private void ApplyOpenFieldContentView
            (
            )
        {
            FieldContentView Saved = _Project.ViewerState.FieldContentView;
            ViewMode SavedMode = _Project.ViewerState.ViewMode;

            if (_Project.HasDesign)
                _Project.ViewerState.FieldContentView = FieldContentView.Proposed;
            else if (_Project.HasSurvey)
                _Project.ViewerState.FieldContentView = FieldContentView.Existing;
            else
                _Project.ViewerState.FieldContentView = FieldContentView.None;

            ViewerLifecycleDiagnostics.Write(
                "ApplyOpenContentView",
                FormatViewerLifecycleState(
                    $"savedContent={Saved} savedMode={SavedMode} chosen={_Project.ViewerState.FieldContentView}"));
        }

        /// <summary>
        /// Builds a compact viewer lifecycle detail string from current VM and project state.
        /// </summary>
        /// <param name="Extra">Optional trailing key=value fragments.</param>
        /// <returns>Space-separated key=value summary for diagnostic logs.</returns>
        private string FormatViewerLifecycleState
            (
            string? Extra = null
            )
        {
            string Vm =
                $"is2D={IsTwoD} is3D={IsThreeD} busy={IsViewerBusy} " +
                $"existingActive={IsExistingActive} proposedActive={IsProposedActive} " +
                $"cutFillActive={IsCutFillActive} haulActive={IsHaulActive} " +
                $"suppressInvalidate={SuppressViewerFrameInvalidation}";
            string Combined = $"{ViewerLifecycleDiagnostics.FormatProjectState(_Project)} {Vm}";
            return string.IsNullOrEmpty(Extra) ? Combined : $"{Combined} {Extra}";
        }

        /// <summary>
        /// Rebuilds legend bands from the scalar range for the active field content view.
        /// </summary>
        private void UpdateLegend
            (
            )
        {
            LegendBands.Clear();
            ShowLegend = HasSurvey;
            ShowContourSpacing = false;

            if (!HasSurvey)
                return;

            FieldContentView View = _Project.ViewerState.FieldContentView;
            // Default legend view when none is selected: proposed if designed, else existing survey.
            if (View == FieldContentView.None)
                View = HasDesign ? FieldContentView.Proposed : FieldContentView.Existing;

            FieldSurfaceSampler.ComputeScalarRangeFromProject(_Project, View, out double VMin, out double VMax);
            DisplayUnitSystem DisplayUnits = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;

            if (VMax - VMin <= 0)
            {
                // intent: zero cut/fill (or other flat scalar fields) map to one neutral legend band
                uint Argb = NineBandColorScale.GetColor(VMin, VMin, VMax);
                byte A = (byte)((Argb >> ARGB_ALPHA_SHIFT) & ARGB_BYTE_MASK);
                byte R = (byte)((Argb >> ARGB_RED_SHIFT) & ARGB_BYTE_MASK);
                byte G = (byte)((Argb >> ARGB_GREEN_SHIFT) & ARGB_BYTE_MASK);
                byte B = (byte)(Argb & ARGB_BYTE_MASK);

                LegendBands.Add(new LegendBandViewModel
                {
                    BoundaryText = DisplayUnitFormatter.FormatElevation(VMin, DisplayUnits),
                    Swatch = new SolidColorBrush(Color.FromArgb(A, R, G, B))
                });
                return;
            }

            // intent: the haul surface has its own range, which this legend does not measure, so no distance is claimed for it
            ShowContourSpacing = View != FieldContentView.Haul && ContourVisibility.ShouldDrawContours(Display, _Project, View);
            MinorContourText = DisplayUnitFormatter.FormatContourSpacing(ContourRenderer.GetContourSpacing(VMin, VMax), DisplayUnits);
            MajorContourText = DisplayUnitFormatter.FormatContourSpacing(NineBandColorScale.GetBandSpacing(VMin, VMax), DisplayUnits);

            double[] Boundaries = NineBandColorScale.GetBandBoundaries(VMin, VMax);

            for (Int32 BandIndex = 0; BandIndex < NineBandColorScale.BandNames.Length; BandIndex++)
            {
                uint Argb = NineBandColorScale.BandColorsArgb[BandIndex];
                byte A = (byte)((Argb >> ARGB_ALPHA_SHIFT) & ARGB_BYTE_MASK);
                byte R = (byte)((Argb >> ARGB_RED_SHIFT) & ARGB_BYTE_MASK);
                byte G = (byte)((Argb >> ARGB_GREEN_SHIFT) & ARGB_BYTE_MASK);
                byte B = (byte)(Argb & ARGB_BYTE_MASK);

                LegendBands.Add(new LegendBandViewModel
                {
                    BoundaryText = DisplayUnitFormatter.FormatElevation(Boundaries[BandIndex], DisplayUnits),
                    Swatch = new SolidColorBrush(Color.FromArgb(A, R, G, B))
                });
            }
        }
    }
}
