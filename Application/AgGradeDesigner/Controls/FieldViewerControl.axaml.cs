using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

using SkiaSharp;

using AgGradeDesigner.Core.Ai.SurfaceTools;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Import;
using AgGradeDesigner.Core.MapTools;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Diagnostics;
using AgGradeDesigner.Rendering;
using AgGradeDesigner.Rendering;

namespace AgGradeDesigner.Controls
{
    /// <summary>
    /// Central field viewer with 2D pan/zoom and 3D orbit rendering via SkiaSharp.
    /// GPU-accelerated rendering will use <see cref="GraphicsRuntime"/> when available.
    /// </summary>
    public partial class FieldViewerControl : Control
    {
        /// <summary>True when startup Vulkan probing found a usable graphics device.</summary>
        static public bool IsVulkanGraphicsAvailable => GraphicsRuntime.IsVulkanAvailable;
        /// <summary>Default map centre latitude when no project is loaded.</summary>
        private const double DEFAULT_CENTRE_LATITUDE = 36.0;
        /// <summary>Default map centre longitude when no project is loaded.</summary>
        private const double DEFAULT_CENTRE_LONGITUDE = -90.0;
        /// <summary>Default 2D zoom factor (metres per pixel scale).</summary>
        private const double DEFAULT_ZOOM_FACTOR = 1.0;
        /// <summary>Default 3D orbit heading in degrees.</summary>
        private const double DEFAULT_ORBIT_HEADING_DEG = 45.0;
        /// <summary>Default 3D orbit pitch in degrees.</summary>
        private const double DEFAULT_ORBIT_PITCH_DEG = 45.0;
        /// <summary>Default orbit camera distance in metres.</summary>
        private const double DEFAULT_ORBIT_DISTANCE_M = 500.0;
        /// <summary>Pointer drag scale for orbit heading changes.</summary>
        private const double ORBIT_HEADING_SENSITIVITY = 0.4;
        /// <summary>Pointer drag scale for orbit pitch changes.</summary>
        private const double ORBIT_PITCH_SENSITIVITY = 0.3;
        /// <summary>Maximum allowed orbit pitch in degrees.</summary>
        private const double MAX_ORBIT_PITCH_DEG = 89.0;
        /// <summary>2D wheel zoom multiplier when zooming in.</summary>
        private const double WHEEL_ZOOM_IN_FACTOR = 1.12;
        /// <summary>2D wheel zoom multiplier when zooming out.</summary>
        private const double WHEEL_ZOOM_OUT_FACTOR = 0.89;
        /// <summary>3D wheel zoom multiplier when moving closer.</summary>
        private const double ORBIT_WHEEL_ZOOM_IN_FACTOR = 0.9;
        /// <summary>3D wheel zoom multiplier when moving farther.</summary>
        private const double ORBIT_WHEEL_ZOOM_OUT_FACTOR = 1.1;
        /// <summary>Minimum orbit camera distance in metres.</summary>
        private const double MIN_ORBIT_DISTANCE_M = 50.0;
        /// <summary>Maximum orbit camera distance in metres.</summary>
        private const double MAX_ORBIT_DISTANCE_M = 5000.0;
        /// <summary>Approximate metres per degree of latitude for pan math.</summary>
        private const double METRES_PER_DEGREE_LATITUDE = 111320.0;
        /// <summary>Degrees in a full circle for heading wrap.</summary>
        private const double DEGREES_IN_FULL_CIRCLE = 360.0;
        /// <summary>Orbit heading that presents north toward the top of the screen.</summary>
        private const double NORTH_UP_HEADING_DEG = 180.0;
        /// <summary>Duration of view-cube orientation animation in milliseconds.</summary>
        private const int VIEW_CUBE_ANIMATION_MS = 420;
        /// <summary>Number of rotating slots in the frame cache ring buffer.</summary>
        /// <summary>One cache slot per <see cref="FieldContentView"/> value (None through Haul).</summary>
        private const int FRAME_CACHE_SLOT_COUNT = 5;
        /// <summary>Bytes per RGBA pixel when copying frame buffers.</summary>
        private const int BYTES_PER_PIXEL = 4;
        /// <summary>Minimum viewport width or height for rendering.</summary>
        private const int MIN_VIEWPORT_DIMENSION = 1;
        private const int MIN_INTERACTIVE_VIEWPORT_DIMENSION = 32;
        /// <summary>Opacity percent above which 3D uses monolithic instead of layered compositing.</summary>
        private const double TOPO_OPACITY_LAYERED_THRESHOLD_PERCENT = 99.999;
        /// <summary>Cache key tolerance for topo opacity percent changes.</summary>
        private const double TOPO_OPACITY_CACHE_TOLERANCE = 0.01;
        /// <summary>Delay before releasing stale layered 3D bitmaps after defer.</summary>
        private const int LAYERED_3D_DEFER_RELEASE_MS = 200;
        /// <summary>Delay before opposite-mode background prewarm so the UI can present the current frame.</summary>
        private const int OPPOSITE_MODE_PREWARM_DELAY_MS = 250;
        /// <summary>Fraction used when defaulting view centre to field midpoint.</summary>
        private const double FIELD_CENTRE_FRACTION = 0.5;
        /// <summary>Divisor converting opacity percent to 0–1 unit range.</summary>
        private const double OPACITY_PERCENT_TO_UNIT = 100.0;
        /// <summary>Minimum topo overlay opacity in unit range.</summary>
        private const double MIN_OPACITY_UNIT = 0.0;
        /// <summary>Opacity percent representing fully opaque topo overlay.</summary>
        private const double FULL_TOPO_OPACITY_PERCENT = 100.0;
        /// <summary>Multiplier for plinth diagonal when testing tile coverage.</summary>
        private const double PLINTH_DIAGONAL_SIDE_MULTIPLIER = 2.0;
        /// <summary>Progress percent reported during frame pixel copy.</summary>
        private const int FRAME_PIXEL_COPY_PROGRESS_PERCENT = 96;
        /// <summary>Target frames per second for view-cube animation timer.</summary>
        private const int VIEW_CUBE_ANIMATION_FPS = 60;
        /// <summary>Ease-in exponent for view-cube animation interpolation.</summary>
        private const double ANIMATION_EASE_IN_FACTOR = 1.0;
        /// <summary>Offset added before heading lerp to handle 360° wrap.</summary>
        private const double LERP_HEADING_WRAP_OFFSET_DEG = 540.0;
        /// <summary>Half circle in degrees for heading wrap normalization.</summary>
        private const double LERP_HEADING_HALF_CIRCLE_DEG = 180.0;
        /// <summary>Default vertical exaggeration when none is specified.</summary>
        private const double DEFAULT_VERTICAL_EXAGGERATION = 1.0;
        /// <summary>DPI used when creating writeable bitmaps.</summary>
        private const double BITMAP_DPI = 96.0;
        /// <summary>Progress percent indicating prepare/render complete.</summary>
        private const int PROGRESS_COMPLETE_PERCENT = 100;
        /// <summary>Progress percent at start of view prepare.</summary>
        private const int PROGRESS_PREPARE_START_PERCENT = 5;
        /// <summary>Progress percent when surface sampler build starts.</summary>
        private const int PROGRESS_SURFACE_BUILD_START_PERCENT = 25;
        /// <summary>Progress percent when surface sampler build ends.</summary>
        private const int PROGRESS_SURFACE_BUILD_END_PERCENT = 42;
        /// <summary>Prewarm start percent when surface was rebuilt.</summary>
        private const int PROGRESS_PREWARM_START_WITH_SURFACE_PERCENT = 42;
        /// <summary>Prewarm end percent when surface was rebuilt.</summary>
        private const int PROGRESS_PREWARM_END_WITH_SURFACE_PERCENT = 58;
        /// <summary>Prewarm start percent without surface rebuild.</summary>
        private const int PROGRESS_PREWARM_START_PERCENT = 25;
        /// <summary>Prewarm end percent without surface rebuild.</summary>
        private const int PROGRESS_PREWARM_END_PERCENT = 40;
        /// <summary>Frame render start percent when surface was rebuilt.</summary>
        private const int PROGRESS_FRAME_START_WITH_SURFACE_PERCENT = 58;
        /// <summary>Frame render end percent before completion.</summary>
        private const int PROGRESS_FRAME_END_PERCENT = 99;
        /// <summary>Frame render start percent without surface rebuild.</summary>
        private const int PROGRESS_FRAME_START_PERCENT = 42;
        /// <summary>Progress percent at start of initial 3D camera fit.</summary>
        private const int PROGRESS_INITIAL_FIT_PERCENT = 2;
        /// <summary>Progress percent when initial fit surface step completes.</summary>
        private const int PROGRESS_INITIAL_FIT_SURFACE_END_PERCENT = 20;
        /// <summary>Progress percent when initial 3D fit completes.</summary>
        private const int PROGRESS_INITIAL_FIT_COMPLETE_PERCENT = 22;
        /// <summary>Progressive prepare: surface build start.</summary>
        private const int PROGRESS_PROGRESSIVE_SURFACE_START_PERCENT = 5;
        /// <summary>Progressive prepare: surface build end.</summary>
        private const int PROGRESS_PROGRESSIVE_SURFACE_END_PERCENT = 40;
        /// <summary>Progressive prepare: early preview frame start.</summary>
        private const int PROGRESS_PROGRESSIVE_PREVIEW_START_PERCENT = 55;
        /// <summary>Progressive prepare: early preview frame end.</summary>
        private const int PROGRESS_PROGRESSIVE_PREVIEW_END_PERCENT = 72;
        /// <summary>Progressive prepare: prewarm start.</summary>
        private const int PROGRESS_PROGRESSIVE_PREWARM_START_PERCENT = 40;
        /// <summary>Progressive prepare: prewarm end.</summary>
        private const int PROGRESS_PROGRESSIVE_PREWARM_END_PERCENT = 55;
        /// <summary>Progressive prepare: alternate content view prewarm start.</summary>
        private const int PROGRESS_PROGRESSIVE_UPGRADE_START_PERCENT = 72;
        /// <summary>Progressive prepare: alternate content view prewarm end.</summary>
        private const int PROGRESS_PROGRESSIVE_UPGRADE_END_PERCENT = 80;
        /// <summary>Progressive prepare: active view quality upgrade start.</summary>
        private const int PROGRESS_PROGRESSIVE_QUALITY_START_PERCENT = 80;
        /// <summary>Progressive prepare: active view quality upgrade end.</summary>
        private const int PROGRESS_PROGRESSIVE_QUALITY_END_PERCENT = 90;
        /// <summary>Progressive prepare: full-quality frame start.</summary>
        private const int PROGRESS_PROGRESSIVE_FULL_START_PERCENT = 90;
        /// <summary>Progressive prepare: full-quality frame end.</summary>
        private const int PROGRESS_PROGRESSIVE_FULL_END_PERCENT = 98;
        /// <summary>Progressive prepare: nearly complete tick.</summary>
        private const int PROGRESS_PROGRESSIVE_ALMOST_DONE_PERCENT = 99;
        /// <summary>2D layered prepare: base layer end percent.</summary>
        private const int PROGRESS_2D_BASE_LAYER_END_PERCENT = 34;
        /// <summary>2D layered prepare: topo layer end percent.</summary>
        private const int PROGRESS_2D_TOPO_LAYER_END_PERCENT = 67;

        /// <summary>Sampled field surface rebuilt when the project or grid changes.</summary>
        private readonly FieldSurfaceSampler _Surface = new FieldSurfaceSampler();
        /// <summary>Satellite tile service shared across frame prepares.</summary>
        private readonly SatelliteTileService _Satellite = new SatelliteTileService();
        /// <summary>Current display toggles and opacity settings for rendering.</summary>
        private DisplaySettings _Display = new DisplaySettings();
        /// <summary>True while the user is left-dragging to pan or orbit.</summary>
        private bool _IsDragging;
        /// <summary>True while the user is right-dragging to pan the orbit pivot.</summary>
        private bool _IsRightDragging;
        /// <summary>True while waiting to tell a right-click from a right-drag in 3D.</summary>
        private bool _PendingRightPress;
        /// <summary>Where the right button was pressed.</summary>
        private Point _RightPressOrigin;
        /// <summary>Pointer movement up to this many pixels is a click, not a drag.</summary>
        private const double CLICK_MOVEMENT_PX = 4.0;
        /// <summary>Last pointer position in control coordinates for drag deltas.</summary>
        private Point _LastPointer;
        /// <summary>True when the surface sampler must be rebuilt before render.</summary>
        private bool _SurfaceDirty = true;
        /// <summary>Cached full 2D frame bitmaps by ring-buffer slot.</summary>
        private readonly WriteableBitmap?[] _FrameCaches2D = new WriteableBitmap?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cached 2D frame pixel packets by ring-buffer slot.</summary>
        private readonly RenderedFramePacket?[] _FramePixelCaches2D = new RenderedFramePacket?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cache keys for 2D full-frame slots.</summary>
        private readonly string[] _FrameCacheKeys2D = new string[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Satellite cache generation per 2D frame slot.</summary>
        private readonly int[] _FrameSatelliteGenerations2D = new int[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Whether all satellite tiles finished loading per 2D slot.</summary>
        private readonly bool[] _FrameSatelliteTilesComplete2D = new bool[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cached 2D topo overlay bitmaps by slot.</summary>
        private readonly WriteableBitmap?[] _FrameTopoCaches2D = new WriteableBitmap?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cached 2D topo overlay pixel packets by slot.</summary>
        private readonly RenderedFramePacket?[] _FrameTopoPixelCaches2D = new RenderedFramePacket?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cached 2D decoration overlay bitmaps by slot.</summary>
        private readonly WriteableBitmap?[] _FrameDecorationsCaches2D = new WriteableBitmap?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cached 2D decoration pixel packets by slot.</summary>
        private readonly RenderedFramePacket?[] _FrameDecorationsPixelCaches2D = new RenderedFramePacket?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cached 3D base layer bitmaps by slot.</summary>
        private readonly WriteableBitmap?[] _FrameCaches3D = new WriteableBitmap?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cached 3D base layer pixel packets by slot.</summary>
        private readonly RenderedFramePacket?[] _FramePixelCaches3D = new RenderedFramePacket?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cache keys for 3D base-layer slots.</summary>
        private readonly string[] _FrameCacheKeys3D = new string[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Satellite cache generation per 3D frame slot.</summary>
        private readonly int[] _FrameSatelliteGenerations3D = new int[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Whether all satellite tiles finished loading per 3D slot.</summary>
        private readonly bool[] _FrameSatelliteTilesComplete3D = new bool[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cached 3D topo overlay bitmaps by slot.</summary>
        private readonly WriteableBitmap?[] _FrameTopoCaches3D = new WriteableBitmap?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cached 3D topo overlay pixel packets by slot.</summary>
        private readonly RenderedFramePacket?[] _FrameTopoPixelCaches3D = new RenderedFramePacket?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cached 3D decoration overlay bitmaps by slot.</summary>
        private readonly WriteableBitmap?[] _FrameDecorationsCaches3D = new WriteableBitmap?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cached 3D decoration pixel packets by slot.</summary>
        private readonly RenderedFramePacket?[] _FrameDecorationsPixelCaches3D = new RenderedFramePacket?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cached monolithic 3D frame bitmaps by slot.</summary>
        private readonly WriteableBitmap?[] _FrameMonolithicCaches2D = new WriteableBitmap?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Rendered monolithic 2D pixel packets awaiting UI materialization.</summary>
        private readonly RenderedFramePacket?[] _FrameMonolithicPixelCaches2D = new RenderedFramePacket?[FRAME_CACHE_SLOT_COUNT];
        private readonly WriteableBitmap?[] _FrameMonolithicCaches3D = new WriteableBitmap?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Cached monolithic 3D pixel packets by slot.</summary>
        private readonly RenderedFramePacket?[] _FrameMonolithicPixelCaches3D = new RenderedFramePacket?[FRAME_CACHE_SLOT_COUNT];
        /// <summary>Incremented to cancel in-flight background prewarm work.</summary>
        /// <summary>Coordinates pause/resume and invalidation for background prewarm workers.</summary>
        private readonly BackgroundPrewarmCoordinator _BackgroundPrewarm = new BackgroundPrewarmCoordinator();
        /// <summary>Generation counter for interactive 3D render invalidation.</summary>
        private int _Interactive3DRenderGeneration;
        /// <summary>Cache key of the 3D frame currently rendering on a worker.</summary>
        private string _InFlightInteractive3DCacheKey = "";
        /// <summary>Cache key of the last successfully presented 3D frame.</summary>
        private string _LastSuccessful3DCacheKey = "";
        /// <summary>Route scrub index baked into the committed shared surface for haul 3D.</summary>
        private int _CommittedHaulThreeDRouteScrubIndex = -1;
        /// <summary>Generation counter for interactive 2D render invalidation.</summary>
        private int _Interactive2DRenderGeneration;
        /// <summary>Cache key of the 2D frame currently rendering on a worker.</summary>
        private string _InFlightInteractive2DCacheKey = "";
        /// <summary>Cache key of the last successfully presented 2D frame.</summary>
        private string _LastSuccessful2DCacheKey = "";
        /// <summary>Display snapshot from the last interactive refresh; used for haul 3D toggle diagnostics.</summary>
        private DisplaySettings? _LastKnownDisplayForToggleLog;
        /// <summary>Fixed-interval timer that coalesces interactive view refreshes.</summary>
        private Avalonia.Threading.DispatcherTimer? _InteractiveViewRefreshTimer;
        /// <summary>True when the view should refresh on the next timer tick.</summary>
        private bool _InteractiveViewNeedsRefresh;
        /// <summary>Latest 2D snapshot/cache key waiting for refresh or rebuild.</summary>
        private RenderSnapshot? _PendingInteractive2DSnapshot;
        private string _PendingInteractive2DCacheKey = "";
        /// <summary>Coalesced interactive view refresh interval in milliseconds.</summary>
        private const int INTERACTIVE_VIEW_REFRESH_MS = 150;

        /// <summary>The same interval in 3D, where the graphics card makes the frames.</summary>
        private const int INTERACTIVE_3D_VIEW_REFRESH_MS = 33;

        /// <summary>Coalesced satellite tile arrival handling interval in milliseconds.</summary>
        private const int SATELLITE_TILE_REFRESH_MS = 150;

        /// <summary>True when a coalesced satellite tile refresh is already queued.</summary>
        private bool _SatelliteTileRefreshQueued;
        /// <summary>Latest 3D snapshot/cache key waiting for refresh or rebuild.</summary>
        private RenderSnapshot? _PendingInteractive3DSnapshot;
        private string _PendingInteractive3DCacheKey = "";
        /// <summary>When true, layered 3D rebuild is deferred until orbit ends.</summary>
        private bool _DeferLayered3DRebuild;
        /// <summary>Test hook: import handoff completed and first render should be observed.</summary>
        private bool _ImportHandoffCompleteForTests;
        /// <summary>When true, pointer and wheel input are ignored during AGD import handoff.</summary>
        private bool _ImportInputBlocked;
        /// <summary>When true, background prewarm waits for the first composite draw after handoff.</summary>
        private bool _DeferBackgroundPrewarmUntilFirstCompositeDraw;
        /// <summary>Test hook: synchronous frame builds during instrumented render.</summary>
        internal int TestSyncFrameBuildCount { get; private set; }
        /// <summary>Test hook: synchronous surface rebuilds during instrumented render.</summary>
        internal int TestSurfaceRebuildCount { get; private set; }
        /// <summary>Test hook: first render after import handoff was observed.</summary>
        internal bool TestFirstRenderAfterHandoffObserved { get; private set; }
        /// <summary>Test hook: haul 3D overlay stamps since the last reset.</summary>
        internal int TestHaulThreeDBuildCount { get; private set; }
        /// <summary>Test hook: committed haul 3D shared-surface reuses since the last reset.</summary>
        internal int TestHaulThreeDCommittedSurfaceReuseCount { get; private set; }
        /// <summary>Timer that releases stale layered 3D bitmaps after defer.</summary>
        private Avalonia.Threading.DispatcherTimer? _Layered3DDeferReleaseTimer;
        /// <summary>Bitmap currently presented on the control surface.</summary>
        private WriteableBitmap? _PresentedFrame;
        /// <summary>Previous monolithic 2D frame kept while a new frame is rendering.</summary>
        private WriteableBitmap? _Stale2DMonolithicFrame;
        /// <summary>Previous monolithic 3D frame kept during layered transition.</summary>
        private WriteableBitmap? _Stale3DMonolithicFrame;
        /// <summary>Previous 3D base layer kept during layered transition.</summary>
        private WriteableBitmap? _Stale3DBaseFrame;
        /// <summary>Previous 3D topo layer kept during layered transition.</summary>
        private WriteableBitmap? _Stale3DTopoFrame;
        /// <summary>Previous 3D decorations layer kept during layered transition.</summary>
        private WriteableBitmap? _Stale3DDecorationsFrame;
        /// <summary>Camera state of the last successfully presented frame (keeps tool overlay aligned during stale draws).</summary>
        private RenderSnapshot? _PresentedFrameCameraSnapshot;
        /// <summary>Serializes synchronous and background view prepare paths.</summary>
        private readonly object _PrepareLock = new object();

        /// <summary>Count of timed-out prepare lock waits observed on the UI thread (test instrumentation).</summary>
        internal int TestPrepareLockUiTimeoutCount { get; private set; }

        /// <summary>
        /// Attempts to enter the prepare lock on the UI thread without blocking indefinitely.
        /// </summary>
        private bool TryEnterPrepareLockOnUi
            (
            int TimeoutMs,
            [CallerMemberName] string Caller = ""
            )
        {
            bool Entered = ViewerPrepareLock.TryEnterForUi(_PrepareLock, TimeoutMs, Caller);
            if (!Entered)
                TestPrepareLockUiTimeoutCount++;

            return Entered;
        }

        /// <summary>
        /// Attempts to acquire the prepare lock for interactive UI rendering.
        /// </summary>
        private bool TryEnterPrepareLockForInteractiveRender
            (
            )
        {
            return TryEnterPrepareLockOnUi(ViewerPrepareLock.UiRenderAcquireTimeoutMs);
        }

        /// <summary>Active view-cube hover target for highlight and click.</summary>
        private ViewCubeHit _ViewCubeHover = ViewCubeHit.None;
        /// <summary>Timer driving animated view-cube orientation transitions.</summary>
        private Avalonia.Threading.DispatcherTimer? _ViewCubeAnimTimer;
        /// <summary>Heading at the start of view-cube animation.</summary>
        private double _ViewCubeAnimStartHeadingDeg;
        /// <summary>Pitch at the start of view-cube animation.</summary>
        private double _ViewCubeAnimStartPitchDeg;
        /// <summary>Target heading for view-cube animation.</summary>
        private double _ViewCubeAnimTargetHeadingDeg;
        /// <summary>Target pitch for view-cube animation.</summary>
        private double _ViewCubeAnimTargetPitchDeg;
        /// <summary>Stopwatch ticks when view-cube animation started.</summary>
        private long _ViewCubeAnimStartTicks;

        /// <summary>
        /// Styled property backing <see cref="Project"/>.
        /// </summary>
        static public readonly StyledProperty<ProjectDocument?> ProjectProperty =
            AvaloniaProperty.Register<FieldViewerControl, ProjectDocument?>(nameof(Project));

        /// <summary>
        /// Styled property backing <see cref="ViewMode"/>.
        /// </summary>
        static public readonly StyledProperty<ViewMode> ViewModeProperty =
            AvaloniaProperty.Register<FieldViewerControl, ViewMode>(nameof(ViewMode));

        /// <summary>
        /// Styled property backing <see cref="ContentView"/>.
        /// </summary>
        static public readonly StyledProperty<FieldContentView> ContentViewProperty =
            AvaloniaProperty.Register<FieldViewerControl, FieldContentView>(nameof(ContentView));

        /// <summary>
        /// Styled property backing <see cref="DisplaySettings"/>.
        /// </summary>
        static public readonly StyledProperty<DisplaySettings?> DisplaySettingsProperty =
            AvaloniaProperty.Register<FieldViewerControl, DisplaySettings?>(nameof(DisplaySettings));

        /// <summary>
        /// Styled property backing <see cref="CentreLatitude"/>.
        /// </summary>
        static public readonly StyledProperty<double> CentreLatitudeProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(CentreLatitude), DEFAULT_CENTRE_LATITUDE);

        /// <summary>
        /// Styled property backing <see cref="CentreLongitude"/>.
        /// </summary>
        static public readonly StyledProperty<double> CentreLongitudeProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(CentreLongitude), DEFAULT_CENTRE_LONGITUDE);

        /// <summary>
        /// Styled property backing <see cref="ZoomFactor"/>.
        /// </summary>
        static public readonly StyledProperty<double> ZoomFactorProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(ZoomFactor), DEFAULT_ZOOM_FACTOR);

        /// <summary>
        /// Styled property backing <see cref="HaulFramePngBytes"/>.
        /// </summary>
        static public readonly StyledProperty<byte[]?> HaulFramePngBytesProperty =
            AvaloniaProperty.Register<FieldViewerControl, byte[]?>(nameof(HaulFramePngBytes));

        /// <summary>
        /// Styled property backing <see cref="HaulRouteOverlayPngBytes"/>.
        /// </summary>
        static public readonly StyledProperty<byte[]?> HaulRouteOverlayPngBytesProperty =
            AvaloniaProperty.Register<FieldViewerControl, byte[]?>(nameof(HaulRouteOverlayPngBytes));

        /// <summary>
        /// Styled property backing <see cref="HaulRouteOverlayPlacement"/>.
        /// </summary>
        static public readonly StyledProperty<HaulRouteOverlayPlacement> HaulRouteOverlayPlacementProperty =
            AvaloniaProperty.Register<FieldViewerControl, HaulRouteOverlayPlacement>(
                nameof(HaulRouteOverlayPlacement),
                HaulRouteOverlayPlacement.SameAsGrid);

        /// <summary>
        /// Styled property backing <see cref="HaulFieldBoundaryPngBytes"/>.
        /// </summary>
        static public readonly StyledProperty<byte[]?> HaulFieldBoundaryPngBytesProperty =
            AvaloniaProperty.Register<FieldViewerControl, byte[]?>(nameof(HaulFieldBoundaryPngBytes));

        /// <summary>
        /// Styled property backing <see cref="HaulFieldBoundaryMinLat"/>.
        /// </summary>
        static public readonly StyledProperty<double> HaulFieldBoundaryMinLatProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(HaulFieldBoundaryMinLat));

        /// <summary>
        /// Styled property backing <see cref="HaulFieldBoundaryMaxLat"/>.
        /// </summary>
        static public readonly StyledProperty<double> HaulFieldBoundaryMaxLatProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(HaulFieldBoundaryMaxLat));

        /// <summary>
        /// Styled property backing <see cref="HaulFieldBoundaryMinLon"/>.
        /// </summary>
        static public readonly StyledProperty<double> HaulFieldBoundaryMinLonProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(HaulFieldBoundaryMinLon));

        /// <summary>
        /// Styled property backing <see cref="HaulFieldBoundaryMaxLon"/>.
        /// </summary>
        static public readonly StyledProperty<double> HaulFieldBoundaryMaxLonProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(HaulFieldBoundaryMaxLon));

        /// <summary>
        /// Styled property backing <see cref="HasHaulFramePlacement"/>.
        /// </summary>
        static public readonly StyledProperty<bool> HasHaulFramePlacementProperty =
            AvaloniaProperty.Register<FieldViewerControl, bool>(nameof(HasHaulFramePlacement));

        /// <summary>
        /// Styled property backing <see cref="HaulFrameMinLat"/>.
        /// </summary>
        static public readonly StyledProperty<double> HaulFrameMinLatProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(HaulFrameMinLat));

        /// <summary>
        /// Styled property backing <see cref="HaulFrameMaxLat"/>.
        /// </summary>
        static public readonly StyledProperty<double> HaulFrameMaxLatProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(HaulFrameMaxLat));

        /// <summary>
        /// Styled property backing <see cref="HaulFrameMinLon"/>.
        /// </summary>
        static public readonly StyledProperty<double> HaulFrameMinLonProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(HaulFrameMinLon));

        /// <summary>
        /// Styled property backing <see cref="HaulFrameMaxLon"/>.
        /// </summary>
        static public readonly StyledProperty<double> HaulFrameMaxLonProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(HaulFrameMaxLon));

        /// <summary>
        /// Styled property backing <see cref="HaulFrameKind"/>.
        /// </summary>
        static public readonly StyledProperty<HaulScrubFrameKind> HaulFrameKindProperty =
            AvaloniaProperty.Register<FieldViewerControl, HaulScrubFrameKind>(
                nameof(HaulFrameKind),
                HaulScrubFrameKind.Complete);

        /// <summary>Styled property backing <see cref="HaulThreeDRouteScrubIndex"/>.</summary>
        static public readonly StyledProperty<int> HaulThreeDRouteScrubIndexProperty =
            AvaloniaProperty.Register<FieldViewerControl, int>(nameof(HaulThreeDRouteScrubIndex), -1);

        /// <summary>Styled property backing <see cref="HaulRouteScrubIndex"/>.</summary>
        static public readonly StyledProperty<int> HaulRouteScrubIndexProperty =
            AvaloniaProperty.Register<FieldViewerControl, int>(nameof(HaulRouteScrubIndex), 0);

        /// <summary>
        /// Styled property backing <see cref="OrbitHeadingDeg"/>.
        /// </summary>
        static public readonly StyledProperty<double> OrbitHeadingDegProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(OrbitHeadingDeg), DEFAULT_ORBIT_HEADING_DEG);

        /// <summary>
        /// Styled property backing <see cref="OrbitPitchDeg"/>.
        /// </summary>
        static public readonly StyledProperty<double> OrbitPitchDegProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(OrbitPitchDeg), DEFAULT_ORBIT_PITCH_DEG);

        /// <summary>
        /// Styled property backing <see cref="OrbitDistanceM"/>.
        /// </summary>
        static public readonly StyledProperty<double> OrbitDistanceMProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(OrbitDistanceM), DEFAULT_ORBIT_DISTANCE_M);

        /// <summary>
        /// Styled property backing <see cref="OrbitCentreLatitude"/>.
        /// </summary>
        static public readonly StyledProperty<double> OrbitCentreLatitudeProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(OrbitCentreLatitude), double.NaN);

        /// <summary>
        /// Styled property backing <see cref="OrbitCentreLongitude"/>.
        /// </summary>
        static public readonly StyledProperty<double> OrbitCentreLongitudeProperty =
            AvaloniaProperty.Register<FieldViewerControl, double>(nameof(OrbitCentreLongitude), double.NaN);

        /// <summary>
        /// Styled property backing <see cref="SuppressSynchronousPrepare"/>.
        /// </summary>
        static public readonly StyledProperty<bool> SuppressSynchronousPrepareProperty =
            AvaloniaProperty.Register<FieldViewerControl, bool>(nameof(SuppressSynchronousPrepare));

        /// <summary>
        /// Styled property backing <see cref="IsPresentationActive"/>.
        /// </summary>
        static public readonly StyledProperty<bool> IsPresentationActiveProperty =
            AvaloniaProperty.Register<FieldViewerControl, bool>(nameof(IsPresentationActive), true);

        /// <summary>
        /// Raised after pan, zoom, or orbit gestures change the view camera.
        /// </summary>
        public event EventHandler? ViewCentreChanged;

        /// <summary>
        /// Raised when the pointer moves over the control with updated geographic coordinates.
        /// </summary>
        public event Action<double, double>? PointerPositionChanged;

        /// <summary>
        /// Raised when the pointer leaves the control so listeners can revert status display.
        /// </summary>
        public event EventHandler? PointerLeftView;

        /// <summary>
        /// Raised when keyboard route scrub stepping is requested in haul view (§7.4.32).
        /// </summary>
        public event Action<int, int>? HaulRouteScrubStepRequested;

        /// <summary>
        /// When set, returns true for viewport points over the haul route scrub chrome so pan/zoom can be suppressed.
        /// </summary>
        public Func<Point, bool>? IsPointerOverHaulScrubChrome { get; set; }

        /// <summary>
        /// Reports progress while a viewport-size cache miss is redrawing the field.
        /// The first argument is false when that redraw has finished. The second is 0–100.
        /// </summary>
        public Action<bool, int>? FrameCacheRebuildProgressChanged { get; set; }

        /// <summary>
        /// Registers styled properties that invalidate rendering when they change.
        /// </summary>
        static FieldViewerControl
            (
            )
        {
            AffectsRender<FieldViewerControl>(
                ProjectProperty,
                ViewModeProperty,
                ContentViewProperty,
                DisplaySettingsProperty,
                CentreLatitudeProperty,
                CentreLongitudeProperty,
                ZoomFactorProperty,
                HaulFramePngBytesProperty,
                HaulRouteOverlayPngBytesProperty,
                HaulRouteOverlayPlacementProperty,
                HaulFieldBoundaryPngBytesProperty,
                HaulFieldBoundaryMinLatProperty,
                HaulFieldBoundaryMaxLatProperty,
                HaulFieldBoundaryMinLonProperty,
                HaulFieldBoundaryMaxLonProperty,
                HasHaulFramePlacementProperty,
                HaulFrameMinLatProperty,
                HaulFrameMaxLatProperty,
                HaulFrameMinLonProperty,
                HaulFrameMaxLonProperty,
                HaulFrameKindProperty,
                HaulRouteScrubIndexProperty,
                OrbitHeadingDegProperty,
                OrbitPitchDegProperty,
                OrbitDistanceMProperty,
                OrbitCentreLatitudeProperty,
                OrbitCentreLongitudeProperty,
                SuppressSynchronousPrepareProperty,
                IsPresentationActiveProperty);
            SuppressSynchronousPrepareProperty.Changed.AddClassHandler<FieldViewerControl>((Control, Args) =>
            {
                bool NewValue = Args.NewValue is bool Value && Value;
                if (NewValue || (Control._ViewportResizeProgressBuildId == 0))
                {
                    // Prepare covers the viewer. Also drop a resize bar that no build still owns,
                    // so its last percent cannot stay up after survey or design loading finishes.
                    Control.DismissViewportResizeProgress();
                }

                if (!ImportDiagnosticsLog.ShouldLog())
                    return;

                ImportDiagnosticsLog.Write(
                    "Viewer",
                    "SuppressSynchronousPrepare",
                    $"{NewValue} arranged={Control._LastArrangedSize.Width:0}x{Control._LastArrangedSize.Height:0}");
            });
            BoundsProperty.Changed.AddClassHandler<FieldViewerControl>((Control, Args) =>
            {
                if (!ImportDiagnosticsLog.ShouldLog())
                    return;

                (int Width, int Height) Dimensions = Control.GetRenderDimensions();
                ImportDiagnosticsLog.WriteViewport(
                    "ViewerBounds",
                    Dimensions.Width,
                    Dimensions.Height,
                    $"bounds={Control.Bounds.Width:0}x{Control.Bounds.Height:0}");
            });
            HaulThreeDRouteScrubIndexProperty.Changed.AddClassHandler<FieldViewerControl>((Control, Args) =>
            {
                if (Control is not FieldViewerControl Viewer)
                    return;

                int NewIndex = Args.NewValue is int Value ? Value : -1;
                if (NewIndex >= 0)
                    return;

                Viewer._CommittedHaulThreeDRouteScrubIndex = -1;
                Viewer._Surface.ClearHaulLeveledChannel();
                HaulSurfaceBuilder.InvalidateLeveledGridCache();
            });
            ActiveMapToolProperty.Changed.AddClassHandler<FieldViewerControl>((Control, Args) =>
            {
                if (Args.NewValue is MapEditingToolKind Tool && Tool == MapEditingToolKind.None)
                {
                    Control.CancelEraseDragOnExternalDeactivate();
                    Control.ClearPolygonPreviewState();
                }
            });
        }

        /// <summary>
        /// Initializes the control and wires pointer and satellite tile callbacks.
        /// </summary>
        public FieldViewerControl
            (
            )
        {
            InitializeComponent();
            GraphicsRuntime.EnsureInitialized();
            // Refresh the Skia frame when background satellite tiles finish loading.
            _Satellite.TilesUpdated += OnSatelliteTilesUpdated;
            PointerPressed += OnPointerPressed;
            PointerMoved += OnPointerMoved;
            PointerReleased += OnPointerReleased;
            PointerWheelChanged += OnPointerWheelChanged;
            PointerExited += OnPointerExited;
            KeyDown += OnMapToolKeyDown;
            Focusable = true;
        }

        /// <summary>
        /// Handles Escape for active map-editing tools.
        /// </summary>
        /// <param name="Sender">Event source.</param>
        /// <param name="Args">Key event arguments.</param>
        private void OnMapToolKeyDown
            (
            object? Sender,
            KeyEventArgs Args
            )
        {
            if (IsHaulTwoDView() &&
                TryHandleHaulRouteScrubKey(Args))
            {
                return;
            }

            if (Args.Key != Key.Escape)
                return;

            if (!TryHandleMapToolEscape())
                return;

            Args.Handled = true;
        }

        /// <summary>
        /// Handles haul route scrub keyboard shortcuts (§7.4.32).
        /// </summary>
        /// <param name="Args">Key event arguments.</param>
        /// <returns>True when the key was handled.</returns>
        private bool TryHandleHaulRouteScrubKey
            (
            KeyEventArgs Args
            )
        {
            bool Ctrl = Args.KeyModifiers.HasFlag(KeyModifiers.Control);
            int Step = Ctrl ? 10 : 1;
            int Delta = Args.Key switch
            {
                Key.Left or Key.Down => -Step,
                Key.Right or Key.Up => Step,
                _ => 0
            };

            if (Delta == 0)
                return false;

            HaulRouteScrubStepRequested?.Invoke(Delta, 1);
            Args.Handled = true;
            return true;
        }

        /// <summary>
        /// Logs detailed import handoff cache state for diagnostic sessions.
        /// </summary>
        internal void WriteImportDiagnostics
            (
            string Phase
            )
        {
            if (!ImportDiagnosticsLog.ShouldLog())
                return;

            ImportHandoffDiagnosticSnapshot Diagnostics = TestCollectImportHandoffDiagnostics();
            ImportDiagnosticsLog.Write(
                "HandoffState",
                Phase,
                $"vp={Diagnostics.ViewportWidth}x{Diagnostics.ViewportHeight} mode={ViewMode} content={ResolveContentView()} " +
                $"keyMatch={Diagnostics.CacheKeysMatch} materialized={Diagnostics.HasMaterializedComposite} " +
                $"baseBmp={Diagnostics.HasBaseBitmap} topoBmp={Diagnostics.HasTopoBitmap} decBmp={Diagnostics.HasDecorationsBitmap} " +
                $"basePkt={Diagnostics.HasBasePacket} topoPkt={Diagnostics.HasTopoPacket} decPkt={Diagnostics.HasDecorationsPacket} " +
                $"surfaceDirty={Diagnostics.SurfaceDirty} suppress={Diagnostics.SuppressSynchronousPrepare} " +
                $"curKey={Diagnostics.CurrentCacheKey} storedKey={Diagnostics.StoredProposedCacheKey}");
        }

        /// <summary>
        /// Logs viewer bounds changes triggered from the main window layout.
        /// </summary>
        internal void NotifyDiagnosticsBoundsChanged
            (
            string Label
            )
        {
            if (!ImportDiagnosticsLog.ShouldLog())
                return;

            (int Width, int Height) Dimensions = GetRenderDimensions();
            ImportDiagnosticsLog.WriteViewport(Label, Dimensions.Width, Dimensions.Height, $"bounds={Bounds.Width:0}x{Bounds.Height:0}");
        }

        /// <summary>
        /// Clears view-cube hover when the pointer leaves the control.
        /// </summary>
        private void OnPointerExited
            (
            object? Sender,
            PointerEventArgs Args
            )
        {
            if (_ViewCubeHover.IsHit)
            {
                _ViewCubeHover = ViewCubeHit.None;
                InvalidateVisual();
            }

            _HasRoadHover = false;
            _RoadSegmentSnapHeld = false;
            ClearRoadPreview();
            ClearWellPreview();
            ClearReferencePreview();
            RaisePointerLeftView();
        }

        /// <summary>
        /// Marshals satellite tile updates onto the UI thread for a safe redraw.
        /// </summary>
        private void OnSatelliteTilesUpdated
            (
            )
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(QueueCoalescedSatelliteTileRefresh);
        }

        /// <summary>
        /// Coalesces rapid tile arrivals into one cache invalidation and rebuild request.
        /// </summary>
        private void QueueCoalescedSatelliteTileRefresh
            (
            )
        {
            if (_SatelliteTileRefreshQueued)
                return;

            _SatelliteTileRefreshQueued = true;
            Avalonia.Threading.DispatcherTimer Timer = new Avalonia.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(SATELLITE_TILE_REFRESH_MS)
            };
            Timer.Tick += (_, _) =>
            {
                Timer.Stop();
                _SatelliteTileRefreshQueued = false;
                ApplySatelliteTileRefresh();
            };
            Timer.Start();
        }

        /// <summary>
        /// Drops stale satellite frame caches and schedules one interactive rebuild.
        /// </summary>
        private void ApplySatelliteTileRefresh
            (
            )
        {
            if (ResolveContentView() == FieldContentView.Haul)
                HaulFramePresenter.ClearSatelliteCache();

            InvalidateSatelliteBaseFrameCaches(ViewMode);
            if (ViewMode == ViewMode.TwoD)
                _LastSuccessful2DCacheKey = "";
            else
                _LastSuccessful3DCacheKey = "";

            ClearPresentedFrameCamera();
            MarkInteractiveViewDirty();
            InvalidateVisual();
        }

        /// <summary>
        /// Gets or sets the project document rendered in the viewer.
        /// </summary>
        public ProjectDocument? Project
        {
            get => GetValue(ProjectProperty);
            set => SetValue(ProjectProperty, value);
        }

        /// <summary>
        /// Gets or sets the active view mode (2D map or 3D orbit).
        /// </summary>
        public ViewMode ViewMode
        {
            get => GetValue(ViewModeProperty);
            set => SetValue(ViewModeProperty, value);
        }

        /// <summary>
        /// Gets or sets which field content layer is displayed.
        /// </summary>
        public FieldContentView ContentView
        {
            get => GetValue(ContentViewProperty);
            set => SetValue(ContentViewProperty, value);
        }

        /// <summary>
        /// Gets or sets display options such as satellite and contour overlays.
        /// </summary>
        public DisplaySettings? DisplaySettings
        {
            get => GetValue(DisplaySettingsProperty);
            set => SetValue(DisplaySettingsProperty, value);
        }

        /// <summary>
        /// Gets or sets the map centre latitude in decimal degrees.
        /// </summary>
        public double CentreLatitude
        {
            get => GetValue(CentreLatitudeProperty);
            set => SetValue(CentreLatitudeProperty, value);
        }

        /// <summary>
        /// Gets or sets the map centre longitude in decimal degrees.
        /// </summary>
        public double CentreLongitude
        {
            get => GetValue(CentreLongitudeProperty);
            set => SetValue(CentreLongitudeProperty, value);
        }

        /// <summary>
        /// Gets or sets the 2D zoom factor applied to the map view.
        /// </summary>
        public double ZoomFactor
        {
            get => GetValue(ZoomFactorProperty);
            set => SetValue(ZoomFactorProperty, value);
        }

        /// <summary>
        /// Gets or sets PNG bytes for the active haul scrub frame bitmap.
        /// </summary>
        public byte[]? HaulFramePngBytes
        {
            get => GetValue(HaulFramePngBytesProperty);
            set => SetValue(HaulFramePngBytesProperty, value);
        }

        /// <summary>
        /// Gets or sets PNG bytes for the transparent route overlay on complete haul frames.
        /// </summary>
        public byte[]? HaulRouteOverlayPngBytes
        {
            get => GetValue(HaulRouteOverlayPngBytesProperty);
            set => SetValue(HaulRouteOverlayPngBytesProperty, value);
        }

        /// <summary>
        /// Gets or sets where the route overlay sits relative to the field-grid bitmap.
        /// </summary>
        public HaulRouteOverlayPlacement HaulRouteOverlayPlacement
        {
            get => GetValue(HaulRouteOverlayPlacementProperty);
            set => SetValue(HaulRouteOverlayPlacementProperty, value);
        }

        /// <summary>
        /// Gets or sets PNG bytes for the haul field boundary layer (stable while scrubbing).
        /// </summary>
        public byte[]? HaulFieldBoundaryPngBytes
        {
            get => GetValue(HaulFieldBoundaryPngBytesProperty);
            set => SetValue(HaulFieldBoundaryPngBytesProperty, value);
        }

        /// <summary>
        /// Gets or sets the southern edge of the haul field boundary bitmap.
        /// </summary>
        public double HaulFieldBoundaryMinLat
        {
            get => GetValue(HaulFieldBoundaryMinLatProperty);
            set => SetValue(HaulFieldBoundaryMinLatProperty, value);
        }

        /// <summary>
        /// Gets or sets the northern edge of the haul field boundary bitmap.
        /// </summary>
        public double HaulFieldBoundaryMaxLat
        {
            get => GetValue(HaulFieldBoundaryMaxLatProperty);
            set => SetValue(HaulFieldBoundaryMaxLatProperty, value);
        }

        /// <summary>
        /// Gets or sets the western edge of the haul field boundary bitmap.
        /// </summary>
        public double HaulFieldBoundaryMinLon
        {
            get => GetValue(HaulFieldBoundaryMinLonProperty);
            set => SetValue(HaulFieldBoundaryMinLonProperty, value);
        }

        /// <summary>
        /// Gets or sets the eastern edge of the haul field boundary bitmap.
        /// </summary>
        public double HaulFieldBoundaryMaxLon
        {
            get => GetValue(HaulFieldBoundaryMaxLonProperty);
            set => SetValue(HaulFieldBoundaryMaxLonProperty, value);
        }

        /// <summary>
        /// Gets or sets whether <see cref="HaulFramePngBytes"/> has geographic placement.
        /// </summary>
        public bool HasHaulFramePlacement
        {
            get => GetValue(HasHaulFramePlacementProperty);
            set => SetValue(HasHaulFramePlacementProperty, value);
        }

        /// <summary>
        /// Gets or sets the southern edge of the active haul route sprite.
        /// </summary>
        public double HaulFrameMinLat
        {
            get => GetValue(HaulFrameMinLatProperty);
            set => SetValue(HaulFrameMinLatProperty, value);
        }

        /// <summary>
        /// Gets or sets the northern edge of the active haul route sprite.
        /// </summary>
        public double HaulFrameMaxLat
        {
            get => GetValue(HaulFrameMaxLatProperty);
            set => SetValue(HaulFrameMaxLatProperty, value);
        }

        /// <summary>
        /// Gets or sets the western edge of the active haul route sprite.
        /// </summary>
        public double HaulFrameMinLon
        {
            get => GetValue(HaulFrameMinLonProperty);
            set => SetValue(HaulFrameMinLonProperty, value);
        }

        /// <summary>
        /// Gets or sets the eastern edge of the active haul route sprite.
        /// </summary>
        public double HaulFrameMaxLon
        {
            get => GetValue(HaulFrameMaxLonProperty);
            set => SetValue(HaulFrameMaxLonProperty, value);
        }

        /// <summary>
        /// Gets or sets whether the active haul frame is partial or complete.
        /// </summary>
        public HaulScrubFrameKind HaulFrameKind
        {
            get => GetValue(HaulFrameKindProperty);
            set => SetValue(HaulFrameKindProperty, value);
        }

        /// <summary>
        /// Gets or sets the pinned haul route scrub index used for haul 3D surface rendering.
        /// </summary>
        public int HaulThreeDRouteScrubIndex
        {
            get => GetValue(HaulThreeDRouteScrubIndexProperty);
            set => SetValue(HaulThreeDRouteScrubIndexProperty, value);
        }

        /// <summary>
        /// Gets or sets the live haul route scrub index for haul 2D overlays.
        /// </summary>
        public int HaulRouteScrubIndex
        {
            get => GetValue(HaulRouteScrubIndexProperty);
            set => SetValue(HaulRouteScrubIndexProperty, value);
        }

        /// <summary>
        /// Gets or sets the 3D orbit heading in degrees.
        /// </summary>
        public double OrbitHeadingDeg
        {
            get => GetValue(OrbitHeadingDegProperty);
            set => SetValue(OrbitHeadingDegProperty, value);
        }

        /// <summary>
        /// Gets or sets the 3D orbit pitch in degrees.
        /// </summary>
        public double OrbitPitchDeg
        {
            get => GetValue(OrbitPitchDegProperty);
            set => SetValue(OrbitPitchDegProperty, value);
        }

        /// <summary>
        /// Gets or sets the 3D camera distance from the field centre in metres.
        /// </summary>
        public double OrbitDistanceM
        {
            get => GetValue(OrbitDistanceMProperty);
            set => SetValue(OrbitDistanceMProperty, value);
        }

        /// <summary>
        /// Gets or sets the 3D orbit pivot latitude in decimal degrees (NaN uses field centre).
        /// </summary>
        public double OrbitCentreLatitude
        {
            get => GetValue(OrbitCentreLatitudeProperty);
            set => SetValue(OrbitCentreLatitudeProperty, value);
        }

        /// <summary>
        /// Gets or sets the 3D orbit pivot longitude in decimal degrees (NaN uses field centre).
        /// </summary>
        public double OrbitCentreLongitude
        {
            get => GetValue(OrbitCentreLongitudeProperty);
            set => SetValue(OrbitCentreLongitudeProperty, value);
        }

        /// <summary>
        /// When true, skips synchronous surface build and frame rendering (background prep in progress).
        /// </summary>
        public bool SuppressSynchronousPrepare
        {
            get => GetValue(SuppressSynchronousPrepareProperty);
            set => SetValue(SuppressSynchronousPrepareProperty, value);
        }

        /// <summary>
        /// When false, the viewer is hidden and must not run synchronous surface or frame rebuilds.
        /// </summary>
        public bool IsPresentationActive
        {
            get => GetValue(IsPresentationActiveProperty);
            set => SetValue(IsPresentationActiveProperty, value);
        }

        /// <summary>
        /// Marks the surface mesh stale and requests a visual redraw.
        /// </summary>
        public void InvalidateSurface
            (
            )
        {
            // Rebuild elevation sampling on the next render pass.
            _SurfaceDirty = true;
            _CommittedHaulThreeDRouteScrubIndex = -1;
            _Surface.ClearHaulLeveledChannel();
            HaulSurfaceBuilder.InvalidateLeveledGridCache();
            SurfaceToolDiagnostics.LogViewerSurfaceInvalidate(
                "InvalidateSurface",
                Project?.DesignGrid,
                _SurfaceDirty,
                ResolveContentView().ToString(),
                Project?.TopoGeometryDirty.ProposedIsDirty ?? false);
            InvalidateFrameCaches();
            InvalidateVisual();
        }

        /// <summary>
        /// Ensures the elevation mesh is built for camera fitting on the UI thread.
        /// </summary>
        public void EnsureSurfaceBuiltForFit
            (
            )
        {
            if (!_SurfaceDirty && (_Surface.SampleWidth > 0))
                return;

            _Surface.BuildFromProject(Project);
            _SurfaceDirty = false;
        }

        /// <summary>
        /// Sampled field surface used for rendering and camera fitting.
        /// </summary>
        public FieldSurfaceSampler FieldSurface => _Surface;

        /// <summary>
        /// Returns the current viewer viewport size in pixels.
        /// </summary>
        public (int Width, int Height) GetViewportSize
            (
            )
        {
            return GetRenderDimensions();
        }

        /// <summary>
        /// Discards cached frame bitmaps and requests a redraw.
        /// </summary>
        public void InvalidateRenderedFrame
            (
            )
        {
            InvalidateFrameCaches();
            MarkInteractiveViewDirty();
            InvalidateVisual();
        }

        /// <summary>
        /// Coalesces rendered-frame rebuilds at <see cref="INTERACTIVE_VIEW_REFRESH_MS"/> while retaining the last drawn frame.
        /// </summary>
        public void ScheduleInteractiveRenderedFrameRefresh
            (
            )
        {
            DisplaySettings PreviousDisplay = _LastKnownDisplayForToggleLog ?? SnapshotDisplaySettings(_Display);
            if (DisplaySettings != null)
                _Display = DisplaySettings;

            // Partial-opacity 3D uses the fast monolithic path while display sliders change.
            if (ViewMode == ViewMode.ThreeD)
            {
                if (UsesLayered3DOpacity(_Display))
                    BeginLayered3DInteractionDefer();

                bool DecorationOnlyToggle = IsDecorationOnlyDisplayToggle(PreviousDisplay, _Display);
                if (!DecorationOnlyToggle)
                {
                    // intent: satellite-off still swaps the base layer; clear stale satellite tiles either way
                    InvalidateSatelliteBaseFrameCaches(ViewMode.ThreeD);
                }

                if (HaulThreeDRouteScrubIndex >= 0)
                {
                    HaulThreeDInstrumentation.LogDisplayToggle(
                        PreviousDisplay,
                        _Display,
                        HaulThreeDRouteScrubIndex,
                        _CommittedHaulThreeDRouteScrubIndex);

                    if (!PreviousDisplay.Contours && _Display.Contours)
                    {
                        // intent: only contour toggle-on must not reuse survey polylines cached before haul channel build
                        TryInvalidateHaulContourCacheUnderPrepareLock();
                    }
                }

                _LastSuccessful3DCacheKey = "";
                InvalidateInFlightInteractiveGeneration(ViewMode.ThreeD);
            }

            _LastKnownDisplayForToggleLog = SnapshotDisplaySettings(_Display);
            MarkInteractiveViewDirty();
            // intent: start the rebuild immediately so satellite/display toggles do not sit on a black frame
            TryStartPendingInteractiveFrameBuild();
            InvalidateVisual();
        }

        /// <summary>
        /// Coalesces slider-driven render-parameter changes without invalidating satellite base tiles.
        /// </summary>
        public void ScheduleInteractiveRenderParameterRefresh
            (
            )
        {
            if (DisplaySettings != null)
                _Display = DisplaySettings;

            if (ViewMode == ViewMode.ThreeD && UsesLayered3DOpacity(_Display))
                BeginLayered3DInteractionDefer();

            MarkInteractiveViewDirty();
            InvalidateVisual();
        }

        /// <summary>
        /// Returns true when a cached frame exists for the requested view mode and current camera state.
        /// </summary>
        public bool HasCachedFrameForMode
            (
            ViewMode TargetMode
            )
        {
            RenderSnapshot Snapshot = CaptureRenderSnapshot(TargetMode);
            if ((Snapshot.Width <= 0) || (Snapshot.Height <= 0))
                return false;

            string CacheKey = BuildFrameCacheKey(
                Snapshot.Width,
                Snapshot.Height,
                TargetMode,
                Snapshot);
            return TryGetCachedFrame(
                TargetMode,
                ResolveContentView(Snapshot.Project, Snapshot.ContentView, Snapshot.ViewMode),
                CacheKey,
                Snapshot.Width,
                Snapshot.Height) != null;
        }

        /// <summary>
        /// Returns true when all composite layer bitmaps are materialized for the current view state.
        /// </summary>
        public bool HasMaterializedCompositeFrameForCurrentView
            (
            )
        {
            if ((Project == null) || !Project.HasSurvey)
                return false;

            (int Width, int Height) Dimensions = GetRenderDimensions();
            if ((Width <= 0) || (Height <= 0))
                return false;

            RenderSnapshot Snapshot = CaptureRenderSnapshot(null);
            FieldContentView ContentView = ResolveContentView();
            string CacheKey = BuildFrameCacheKey(Dimensions.Width, Dimensions.Height, ViewMode, Snapshot);
            if (ViewMode == ViewMode.ThreeD)
            {
                return TryGetMaterializedOverlayBitmap(
                    ViewMode,
                    ContentView,
                    CacheKey,
                    Dimensions.Width,
                    Dimensions.Height,
                    _FrameMonolithicCaches3D) != null;
            }

            return TryGetMaterializedOverlayBitmap(
                ViewMode,
                ContentView,
                CacheKey,
                Dimensions.Width,
                Dimensions.Height,
                _FrameMonolithicCaches2D) != null;
        }

        /// <summary>
        /// When true, pointer and wheel input are ignored to keep cache keys stable during import.
        /// </summary>
        public bool IsImportInputBlocked => _ImportInputBlocked;

        /// <summary>
        /// Blocks or unblocks viewer pointer and wheel input during AGD import handoff.
        /// </summary>
        public void SetImportInputBlocked
            (
            bool Blocked
            )
        {
            if (_ImportInputBlocked == Blocked)
                return;

            _ImportInputBlocked = Blocked;
            ImportDiagnosticsLog.Write(
                "ImportInput",
                Blocked ? "BLOCKED" : "UNBLOCKED",
                $"viewport={GetRenderDimensions().Width}x{GetRenderDimensions().Height}");
        }

        /// <summary>
        /// Materializes cached pixel layers at the live view and reports whether all layers are drawable.
        /// </summary>
        public bool TryMaterializeCompositeForCurrentView
            (
            )
        {
            if ((Project == null) || !Project.HasSurvey)
                return false;

            ImportDiagnosticsLog.Write("Materialize", "START", $"suppress={SuppressSynchronousPrepare}");
            MaterializeCachedLayerBitmapsForCurrentView();
            bool Presented = TryPresentCachedFrame();
            bool Materialized = HasMaterializedCompositeFrameForCurrentView();
            ImportDiagnosticsLog.Write(
                "Materialize",
                Materialized ? "READY" : "INCOMPLETE",
                $"presented={Presented} viewport={GetRenderDimensions().Width}x{GetRenderDimensions().Height}");
            return Materialized;
        }

        /// <summary>
        /// Defers background prewarm until the first composite draw after import handoff completes.
        /// </summary>
        public void MarkImportHandoffPendingFirstCompositeDraw
            (
            )
        {
            _DeferBackgroundPrewarmUntilFirstCompositeDraw = true;
            ImportDiagnosticsLog.Write("Import", "DeferPrewarm", "until first composite draw");
        }

        /// <summary>
        /// Marks the surface sampler clean after import prepare so Render does not sync-rebuild it.
        /// </summary>
        public void MarkImportPrepareComplete
            (
            )
        {
            _SurfaceDirty = false;
        }

        /// <summary>
        /// Resets import handoff instrumentation counters used by regression tests.
        /// </summary>
        internal void TestResetImportInstrumentation
            (
            )
        {
            _ImportHandoffCompleteForTests = false;
            TestSyncFrameBuildCount = 0;
            TestSurfaceRebuildCount = 0;
            TestFirstRenderAfterHandoffObserved = false;
            TestPrepareLockUiTimeoutCount = 0;
        }

        /// <summary>
        /// Pauses background prewarm without invalidating completed cache entries.
        /// </summary>
        internal void TestRequestBackgroundPrewarmPause
            (
            string Reason
            )
        {
            _BackgroundPrewarm.RequestPause(Reason);
        }

        /// <summary>
        /// Resumes background prewarm after a test pause request.
        /// </summary>
        internal void TestReleaseBackgroundPrewarmPause
            (
            string Reason
            )
        {
            _BackgroundPrewarm.ReleasePause(Reason);
        }

        /// <summary>
        /// Returns the current background prewarm generation for regression tests.
        /// </summary>
        internal int TestBackgroundPrewarmGeneration => _BackgroundPrewarm.Generation;

        /// <summary>
        /// Holds the prepare lock on a worker thread for contention regression tests.
        /// </summary>
        internal Task TestHoldPrepareLockAsync
            (
            int HoldMs
            )
        {
            return Task.Run(() =>
            {
                lock (_PrepareLock)
                {
                    Thread.Sleep(HoldMs);
                }
            });
        }

        /// <summary>
        /// Schedules off-lock background work to verify diagnostics stay responsive during long builds.
        /// </summary>
        internal void TestScheduleLockedBackgroundPrewarm
            (
            int HoldMs
            )
        {
            RenderSnapshot Snapshot = CaptureRenderSnapshot(null);
            if ((Snapshot.Width <= 0) || (Snapshot.Height <= 0) || (Snapshot.Project == null) || !Snapshot.Project.HasSurvey)
                return;

            int PrewarmVersion = _BackgroundPrewarm.Generation;
            DisplaySettings Display = Snapshot.Display ?? _Display;
            _ = Task.Run(() =>
            {
                if (PrewarmVersion != _BackgroundPrewarm.Generation)
                    return;

                Thread.Sleep(HoldMs);
                BuildAndStoreFrame(
                    CloneSnapshotForContentView(Snapshot, FieldContentView.CutFill),
                    CommitTimeoutMs: 5000,
                    ConfigureBuildSurface: BuildSurface => BuildSurface.PrewarmDisplayCaches(
                        FieldContentView.CutFill,
                        Display,
                        null,
                        IncludeContours: Display.Contours));
            });
        }

        /// <summary>
        /// Builds and caches all frame layers for one content view on the UI thread (tests only).
        /// </summary>
        internal void TestBuildAndCacheContentView
            (
            FieldContentView ContentView
            )
        {
            RenderSnapshot Snapshot = CaptureRenderSnapshot(null);
            RenderSnapshot ViewSnapshot = CloneSnapshotForContentView(Snapshot, ContentView);
            BuildAndStoreFrame(
                ViewSnapshot,
                ConfigureBuildSurface: ViewSnapshot.Display == null
                    ? null
                    : BuildSurface => BuildSurface.PrewarmDisplayCaches(
                        ResolveContentView(ViewSnapshot.Project, ContentView),
                        ViewSnapshot.Display,
                        null,
                        IncludeContours: ViewSnapshot.Display.Contours,
                        Project: ViewSnapshot.Project));

            TestStoreSurfaceOverlayPacketForContentView(ViewSnapshot, ContentView);
        }

        /// <summary>
        /// Caches a surface-overlay layer for content-view isolation tests (monolithic 2D path).
        /// </summary>
        private void TestStoreSurfaceOverlayPacketForContentView
            (
            RenderSnapshot ViewSnapshot,
            FieldContentView ContentView
            )
        {
            FieldSurfaceSampler BuildSurface = new FieldSurfaceSampler();
            if (!PrepareIsolatedBuildSurface(ViewSnapshot, BuildSurface, null, out RenderSnapshot FrameSnapshot))
                return;

            if (ViewSnapshot.Display != null)
            {
                BuildSurface.PrewarmDisplayCaches(
                    ResolveContentView(FrameSnapshot.Project, ContentView),
                    ViewSnapshot.Display,
                    null,
                    IncludeContours: ViewSnapshot.Display.Contours,
                    Project: FrameSnapshot.Project);
            }

            string CacheKey = BuildFrameCacheKey(
                FrameSnapshot.Width,
                FrameSnapshot.Height,
                FrameSnapshot.ViewMode,
                FrameSnapshot);
            RenderedFramePacket? OverlayPacket = BuildLayerFrame(
                FrameSnapshot,
                FieldRenderPass.SurfaceOverlay,
                CacheKey,
                BuildSurface);
            if (OverlayPacket.HasValue)
                StoreTopoFramePixelCacheForMode(OverlayPacket.Value);
        }

        /// <summary>
        /// Returns a copy of the cached topo packet bytes for one content view (tests only).
        /// </summary>
        internal byte[]? TestCopyTopoPacketBytes
            (
            FieldContentView ContentView
            )
        {
            int Index = ContentViewCacheIndex(ContentView);
            if (Index < 0)
                return null;

            lock (_PrepareLock)
            {
                if (_FrameTopoPixelCaches2D[Index] is not RenderedFramePacket Packet)
                    return null;

                byte[] Copy = new byte[Packet.Pixels.Length];
                Buffer.BlockCopy(Packet.Pixels, 0, Copy, 0, Packet.Pixels.Length);
                return Copy;
            }
        }

        /// <summary>
        /// Returns a copy of the cached monolithic frame bytes for one content view (tests only).
        /// </summary>
        internal byte[]? TestCopyMonolithicPacketBytes
            (
            FieldContentView ContentView
            )
        {
            int Index = ContentViewCacheIndex(ContentView);
            if (Index < 0)
                return null;

            lock (_PrepareLock)
            {
                if (_FrameMonolithicPixelCaches2D[Index] is not RenderedFramePacket Packet)
                    return null;

                byte[] Copy = new byte[Packet.Pixels.Length];
                Buffer.BlockCopy(Packet.Pixels, 0, Copy, 0, Packet.Pixels.Length);
                return Copy;
            }
        }

        /// <summary>
        /// Returns a copy of the cached monolithic 3D frame bytes (tests only).
        /// </summary>
        /// <param name="ContentView">Content view slot to read.</param>
        internal byte[]? TestCopy3DMonolithicPacketBytes
            (
            FieldContentView ContentView = FieldContentView.Existing
            )
        {
            int Index = ContentViewCacheIndex(ContentView);
            if (Index < 0)
                return null;

            lock (_PrepareLock)
            {
                if (_FrameMonolithicPixelCaches3D[Index] is not RenderedFramePacket Packet)
                    return null;

                byte[] Copy = new byte[Packet.Pixels.Length];
                Buffer.BlockCopy(Packet.Pixels, 0, Copy, 0, Packet.Pixels.Length);
                return Copy;
            }
        }

        /// <summary>
        /// Builds and caches the monolithic 3D frame for the current view state (tests only).
        /// </summary>
        /// <returns>True when a monolithic packet was committed to the 3D cache.</returns>
        internal bool TestBuildAndCache3DFrame
            (
            )
        {
            RenderSnapshot Snapshot = CaptureRenderSnapshot(ViewMode.ThreeD);
            RenderedFramePacket? Packet = BuildAndStoreFrame(
                Snapshot,
                ConfigureBuildSurface: Snapshot.Display == null
                    ? null
                    : BuildSurface => BuildSurface.PrewarmDisplayCaches(
                        ResolveContentView(Snapshot.Project!, Snapshot.ContentView),
                        Snapshot.Display,
                        null,
                        IncludeContours: Snapshot.Display.Contours,
                        Project: Snapshot.Project));
            return Packet != null;
        }

        /// <summary>
        /// Resets test-only haul 3D performance counters.
        /// </summary>
        internal void TestResetPerformanceCounters
            (
            )
        {
            TestHaulThreeDBuildCount = 0;
            TestHaulThreeDCommittedSurfaceReuseCount = 0;
        }

        /// <summary>
        /// Clears only the haul-leveled channel on the shared surface to simulate accidental survey-only commits (tests only).
        /// </summary>
        internal void TestClearSharedHaulLeveledChannel
            (
            )
        {
            if (!Monitor.TryEnter(_PrepareLock, ViewerPrepareLock.UiAcquireTimeoutMs))
                return;

            try
            {
                _Surface.ClearHaulLeveledChannel();
            }
            finally
            {
                Monitor.Exit(_PrepareLock);
            }
        }

        /// <summary>
        /// Builds and caches the monolithic 2D frame for the current view state (tests only).
        /// </summary>
        /// <returns>True when a monolithic packet was committed to the 2D cache.</returns>
        internal bool TestBuildAndCache2DFrame
            (
            )
        {
            RenderSnapshot Snapshot = CaptureRenderSnapshot(ViewMode.TwoD);
            RenderedFramePacket? Packet = BuildAndStoreFrame(
                Snapshot,
                ConfigureBuildSurface: Snapshot.Display == null
                    ? null
                    : BuildSurface => BuildSurface.PrewarmDisplayCaches(
                        ResolveContentView(Snapshot.Project!, Snapshot.ContentView),
                        Snapshot.Display,
                        null,
                        IncludeContours: Snapshot.Display.Contours,
                        Project: Snapshot.Project));
            return Packet != null;
        }

        /// <summary>
        /// Seeds flat-map satellite tiles for the current 2D camera (tests only).
        /// </summary>
        internal void TestSeedSatelliteMapTiles
            (
            double CentreLat,
            double CentreLon,
            double ZoomFactor,
            SKColor TileColor
            )
        {
            (int Width, int Height) = GetRenderDimensions();
            double MetresPerPixel = FieldRenderer.EstimateMetresPerPixel(CentreLat, ZoomFactor);
            SatelliteMapViewport Layout = SatelliteMapLayout.Compute(
                CentreLat,
                CentreLon,
                Width,
                Height,
                MetresPerPixel);

            using SKBitmap TileBitmap = new SKBitmap(256, 256);
            TileBitmap.Erase(TileColor);
            using SKImage Image = SKImage.FromBitmap(TileBitmap);
            using SKData Data = Image.Encode(SKEncodedImageFormat.Png, 100);
            byte[] PngBytes = Data.ToArray();

            foreach (SatelliteTileRequest Tile in Layout.Tiles)
                _Satellite.SeedTile(Layout.Zoom, Tile.TileX, Tile.TileY, PngBytes);
        }

        /// <summary>
        /// Seeds plinth satellite tiles into the viewer tile cache (tests only).
        /// </summary>
        internal void TestSeedSatellitePlinthTiles
            (
            FieldSurfaceSampler Surface,
            SKColor TileColor
            )
        {
            RenderSnapshot Snapshot = CaptureRenderSnapshot(ViewMode.ThreeD);
            double OrbitLat = ResolveOrbitCentreLatitude(Snapshot.OrbitCentreLatitude);
            double OrbitLon = ResolveOrbitCentreLongitude(Snapshot.OrbitCentreLongitude);
            double FieldCentreLat = (Surface.MinLat + Surface.MaxLat) * FIELD_CENTRE_FRACTION;
            double FieldCentreLon = (Surface.MinLon + Surface.MaxLon) * FIELD_CENTRE_FRACTION;
            FieldCamera3D Camera = new FieldCamera3D(
                Surface,
                Snapshot.OrbitHeadingDeg,
                Snapshot.OrbitPitchDeg,
                Snapshot.OrbitDistanceM,
                Snapshot.Display?.VerticalExaggeration ?? DEFAULT_VERTICAL_EXAGGERATION,
                OrbitLat,
                OrbitLon,
                ResolveContentView(Snapshot.Project!, Snapshot.ContentView),
                GroundPlaneClearanceM: Field3DGeometryBuilder.ComputeFlatOverlayZLift(Surface));
            (int Width, int Height) = GetRenderDimensions();
            double MetresPerPixel3D = Camera.EstimateGroundMetresPerScreenPixel(
                SKRect.Create(0, 0, Width, Height)) * RenderingConstants.PLINTH_TILE_ZOOM_FACTOR;
            double PlinthDiagonalM = RenderingConstants.METRES_PER_MILE
                * PLINTH_DIAGONAL_SIDE_MULTIPLIER
                * Math.Sqrt(PLINTH_DIAGONAL_SIDE_MULTIPLIER);
            (int Zoom, IReadOnlyList<(int TileX, int TileY)> Tiles) = SatelliteMapLayout3D.ComputePlinthTiles(
                FieldCentreLat,
                FieldCentreLon,
                PlinthDiagonalM,
                MetresPerPixel3D);

            using SKBitmap TileBitmap = new SKBitmap(256, 256);
            TileBitmap.Erase(TileColor);
            using SKImage Image = SKImage.FromBitmap(TileBitmap);
            using SKData Data = Image.Encode(SKEncodedImageFormat.Png, 100);
            byte[] PngBytes = Data.ToArray();

            foreach ((int TileX, int TileY) in Tiles)
                _Satellite.SeedTile(Zoom, TileX, TileY, PngBytes);
        }

        /// <summary>
        /// Returns cached monolithic metadata for one content view (tests only).
        /// </summary>
        internal bool TestTryGetMonolithicCacheInfo
            (
            FieldContentView ContentView,
            out FieldContentView StoredContentView,
            out string CacheKey
            )
        {
            StoredContentView = FieldContentView.None;
            CacheKey = "";
            int Index = ContentViewCacheIndex(ContentView);
            if (Index < 0)
                return false;

            lock (_PrepareLock)
            {
                if (_FrameMonolithicPixelCaches2D[Index] is not RenderedFramePacket Packet)
                    return false;

                StoredContentView = Packet.ContentView;
                CacheKey = Packet.CacheKey;
                return true;
            }
        }

        /// <summary>
        /// Builds one content view without holding the prepare lock (tests concurrent corruption only).
        /// </summary>
        internal void TestBuildContentViewOutsidePrepareLock
            (
            FieldContentView ContentView
            )
        {
            RenderSnapshot Snapshot = CaptureRenderSnapshot(null);
            TestBuildPreparedContentViewSnapshot(CloneSnapshotForContentView(Snapshot, ContentView));
        }

        /// <summary>
        /// Builds a pre-captured content-view snapshot off the UI thread (tests only).
        /// </summary>
        private void TestBuildPreparedContentViewSnapshot
            (
            RenderSnapshot ViewSnapshot
            )
        {
            BuildAndStoreFrame(
                ViewSnapshot,
                ConfigureBuildSurface: ViewSnapshot.Display == null
                    ? null
                    : BuildSurface => BuildSurface.PrewarmDisplayCaches(
                        ResolveContentView(ViewSnapshot.Project, ViewSnapshot.ContentView),
                        ViewSnapshot.Display,
                        null,
                        IncludeContours: ViewSnapshot.Display.Contours,
                        Project: ViewSnapshot.Project));
        }

        /// <summary>
        /// Captures a render snapshot for one content view on the UI thread (tests only).
        /// </summary>
        internal void TestScheduleBackgroundContentViewBuild
            (
            FieldContentView ContentView
            )
        {
            _TestScheduledBackgroundSnapshot = CloneSnapshotForContentView(CaptureRenderSnapshot(null), ContentView);
        }

        /// <summary>
        /// Runs a snapshot scheduled by <see cref="TestScheduleBackgroundContentViewBuild"/> (tests only).
        /// </summary>
        internal void TestRunScheduledBackgroundContentViewBuild
            (
            )
        {
            if (_TestScheduledBackgroundSnapshot == null)
                return;

            TestBuildPreparedContentViewSnapshot(_TestScheduledBackgroundSnapshot);
        }

        /// <summary>Pre-captured snapshot for off-thread test builds.</summary>
        private RenderSnapshot? _TestScheduledBackgroundSnapshot;

        /// <summary>
        /// Marks import handoff complete so the next render is treated as the post-import frame.
        /// </summary>
        internal void TestMarkImportHandoffComplete
            (
            )
        {
            _ImportHandoffCompleteForTests = true;
        }

        /// <summary>
        /// Completes import handoff using the same contract as the main window view model.
        /// </summary>
        internal bool TestCompleteImportHandoff
            (
            )
        {
            bool HandoffComplete = ImportViewerHandoff.CompleteImport(
                ImportViewerHandoffTelemetry.Recorder,
                HasMaterializedCompositeFrameForCurrentView,
                () => TryMaterializeCompositeForCurrentView(),
                MarkImportPrepareComplete,
                () => SuppressSynchronousPrepare = false);

            if (HandoffComplete)
            {
                MarkImportHandoffPendingFirstCompositeDraw();
                _ImportHandoffCompleteForTests = true;
            }

            return HandoffComplete;
        }

        /// <summary>
        /// Simulates the first composite draw after handoff for harness prewarm scheduling.
        /// </summary>
        internal void TestNotifyFirstCompositeDrawAfterHandoff
            (
            )
        {
            MaybeScheduleDeferredBackgroundPrewarm();
        }

        /// <summary>
        /// Snapshot of cache and layer state for import handoff regression diagnostics.
        /// </summary>
        internal readonly struct ImportHandoffDiagnosticSnapshot
        {
            /// <summary>Live viewport width in pixels.</summary>
            public int ViewportWidth { get; init; }

            /// <summary>Live viewport height in pixels.</summary>
            public int ViewportHeight { get; init; }

            /// <summary>Cache key for the current view state.</summary>
            public string CurrentCacheKey { get; init; }

            /// <summary>Stored proposed-view cache key from the last prepare.</summary>
            public string StoredProposedCacheKey { get; init; }

            /// <summary>Whether stored and current cache keys match.</summary>
            public bool CacheKeysMatch { get; init; }

            /// <summary>Whether all composite layer bitmaps are materialized.</summary>
            public bool HasMaterializedComposite { get; init; }

            /// <summary>Whether the base layer bitmap is materialized.</summary>
            public bool HasBaseBitmap { get; init; }

            /// <summary>Whether the topo layer bitmap is materialized.</summary>
            public bool HasTopoBitmap { get; init; }

            /// <summary>Whether the decorations layer bitmap is materialized.</summary>
            public bool HasDecorationsBitmap { get; init; }

            /// <summary>Whether the base layer pixel packet exists.</summary>
            public bool HasBasePacket { get; init; }

            /// <summary>Whether the topo layer pixel packet exists.</summary>
            public bool HasTopoPacket { get; init; }

            /// <summary>Whether the decorations layer pixel packet exists.</summary>
            public bool HasDecorationsPacket { get; init; }

            /// <summary>Whether the surface sampler is marked dirty.</summary>
            public bool SurfaceDirty { get; init; }

            /// <summary>Whether synchronous prepare fallback is suppressed.</summary>
            public bool SuppressSynchronousPrepare { get; init; }
        }

        /// <summary>
        /// Captures cache and layer state for import handoff regression diagnostics.
        /// </summary>
        internal ImportHandoffDiagnosticSnapshot TestCollectImportHandoffDiagnostics
            (
            )
        {
            (int Width, int Height) Dimensions = GetRenderDimensions();
            RenderSnapshot Snapshot = CaptureRenderSnapshot(null);
            FieldContentView ContentView = ResolveContentView();
            string CurrentCacheKey = BuildFrameCacheKey(Dimensions.Width, Dimensions.Height, ViewMode, Snapshot);
            int ProposedIndex = ContentViewCacheIndex(FieldContentView.Proposed);

            string? StoredCacheKey = null;
            bool HasBaseBitmap = false;
            bool HasTopoBitmap = false;
            bool HasDecorationsBitmap = false;
            bool HasBasePacket = false;
            bool HasTopoPacket = false;
            bool HasDecorationsPacket = false;

            if (ProposedIndex >= 0)
            {
                if (TryEnterPrepareLockOnUi(ViewerPrepareLock.UiAcquireTimeoutMs))
                {
                    try
                    {
                        StoredCacheKey = _FrameCacheKeys2D[ProposedIndex];
                        HasBasePacket = HasCachedLayerPacket(_FramePixelCaches2D[ProposedIndex], Dimensions.Width, Dimensions.Height);
                        HasTopoPacket = HasCachedLayerPacket(_FrameTopoPixelCaches2D[ProposedIndex], Dimensions.Width, Dimensions.Height);
                        HasDecorationsPacket = HasCachedLayerPacket(_FrameDecorationsPixelCaches2D[ProposedIndex], Dimensions.Width, Dimensions.Height);
                        WriteableBitmap? BaseBitmap = _FrameCaches2D[ProposedIndex];
                        WriteableBitmap? TopoBitmap = _FrameTopoCaches2D[ProposedIndex];
                        WriteableBitmap? DecorationsBitmap = _FrameDecorationsCaches2D[ProposedIndex];
                        HasBaseBitmap = BaseBitmap != null &&
                            BaseBitmap.PixelSize.Width == Dimensions.Width &&
                            BaseBitmap.PixelSize.Height == Dimensions.Height;
                        HasTopoBitmap = TopoBitmap != null &&
                            TopoBitmap.PixelSize.Width == Dimensions.Width &&
                            TopoBitmap.PixelSize.Height == Dimensions.Height;
                        HasDecorationsBitmap = DecorationsBitmap != null &&
                            DecorationsBitmap.PixelSize.Width == Dimensions.Width &&
                            DecorationsBitmap.PixelSize.Height == Dimensions.Height;
                    }
                    finally
                    {
                        Monitor.Exit(_PrepareLock);
                    }
                }
            }

            return new ImportHandoffDiagnosticSnapshot
            {
                ViewportWidth = Dimensions.Width,
                ViewportHeight = Dimensions.Height,
                CurrentCacheKey = CurrentCacheKey,
                StoredProposedCacheKey = StoredCacheKey ?? "",
                CacheKeysMatch = string.Equals(StoredCacheKey, CurrentCacheKey, StringComparison.Ordinal),
                HasMaterializedComposite = HasMaterializedCompositeFrameForCurrentView(),
                HasBaseBitmap = HasBaseBitmap,
                HasTopoBitmap = HasTopoBitmap,
                HasDecorationsBitmap = HasDecorationsBitmap,
                HasBasePacket = HasBasePacket,
                HasTopoPacket = HasTopoPacket,
                HasDecorationsPacket = HasDecorationsPacket,
                SurfaceDirty = _SurfaceDirty,
                SuppressSynchronousPrepare = SuppressSynchronousPrepare
            };
        }

        /// <summary>
        /// Exercises the same post-handoff render decisions as <see cref="Render"/> without Avalonia drawing.
        /// </summary>
        internal bool TestSimulatePostHandoffRender
            (
            )
        {
            if ((Project == null) || !Project.HasSurvey)
                return false;

            (int Width, int Height) Dimensions = GetRenderDimensions();
            if ((Dimensions.Width <= 0) || (Dimensions.Height <= 0))
                return false;

            bool Suppress = SuppressSynchronousPrepare;
            if (_SurfaceDirty && !Suppress)
            {
                _Surface.BuildFromProject(Project);
                _SurfaceDirty = false;
                TestSurfaceRebuildCount++;
            }

            if (DisplaySettings != null)
                _Display = DisplaySettings;

            RenderSnapshot Snapshot = CaptureRenderSnapshot(ViewMode);
            string CacheKey = BuildFrameCacheKey(Dimensions.Width, Dimensions.Height, ViewMode, Snapshot);
            FieldContentView ContentView = ResolveContentView();

            if (HasMaterializedCompositeFrameForCurrentView())
            {
                TestRecordFirstRenderAfterHandoff(UsedSyncFallback: false);
                return false;
            }

            if (Suppress)
                return false;

            using (_BackgroundPrewarm.BeginUiPauseScope("test-sync-render"))
            {
                if (BuildAndStoreFrame(Snapshot) == null)
                    return false;
            }

            TestSyncFrameBuildCount++;
            ImportViewerHandoffTelemetry.Recorder.Record(
                _ImportHandoffCompleteForTests
                    ? ImportViewerHandoffEventKind.SyncFrameBuildAfterHandoff
                    : ImportViewerHandoffEventKind.SyncFrameBuildDuringSuppress);
            TestRecordFirstRenderAfterHandoff(UsedSyncFallback: true);
            return true;
        }

        /// <summary>
        /// Discards the cached frame bitmap for one view mode.
        /// </summary>
        public void InvalidateFrameCacheForViewMode
            (
            ViewMode Mode
            )
        {
            InvalidateFrameCacheForMode(Mode);
        }

        /// <summary>
        /// Cancels in-flight interactive workers for one view mode without discarding warm cached frames.
        /// </summary>
        /// <param name="Mode">View mode whose pending and in-flight workers should stop.</param>
        public void CancelInFlightInteractiveFrameBuilds
            (
            ViewMode Mode
            )
        {
            InvalidateBackgroundPrewarm("interactive-cancel");
            DismissViewportResizeProgress();
            if (Mode == ViewMode.TwoD)
            {
                Interlocked.Increment(ref _Interactive2DRenderGeneration);
                _PendingInteractive2DSnapshot = null;
                _PendingInteractive2DCacheKey = "";
                _InFlightInteractive2DCacheKey = "";
            }
            else
            {
                Interlocked.Increment(ref _Interactive3DRenderGeneration);
                _PendingInteractive3DSnapshot = null;
                _PendingInteractive3DCacheKey = "";
                _InFlightInteractive3DCacheKey = "";
            }
        }

        /// <summary>
        /// Returns true when haul content is rendered from prefetched PNG bitmaps in 2D.
        /// </summary>
        public bool UsesHaulBitmapTwoDRendering
        {
            get => IsHaulTwoDView();
        }

        /// <summary>
        /// Discards the cached frame bitmap for one view mode.
        /// </summary>
        private void InvalidateFrameCacheForMode
            (
            ViewMode Mode
            )
        {
            // Cancel in-flight opposite-mode prewarm so it cannot repopulate cleared slots.
            InvalidateBackgroundPrewarm("frame-cache-mode-invalidate");
            DismissViewportResizeProgress();
            if (Mode == ViewMode.TwoD)
            {
                ReleaseFrameCacheArray(_FrameCaches2D, _FramePixelCaches2D, _FrameCacheKeys2D, _FrameSatelliteGenerations2D, _FrameSatelliteTilesComplete2D);
                ReleaseTopoFrameCacheArray(_FrameTopoCaches2D, _FrameTopoPixelCaches2D);
                ReleaseTopoFrameCacheArray(_FrameDecorationsCaches2D, _FrameDecorationsPixelCaches2D);
                ReleaseTopoFrameCacheArray(_FrameMonolithicCaches2D, _FrameMonolithicPixelCaches2D);
                _LastSuccessful2DCacheKey = "";
                ClearPresentedFrameCamera();
                Interlocked.Increment(ref _Interactive2DRenderGeneration);
                _PendingInteractive2DSnapshot = null;
                _PendingInteractive2DCacheKey = "";
                _InFlightInteractive2DCacheKey = "";
            }
            else
            {
                ReleaseFrameCacheArray(_FrameCaches3D, _FramePixelCaches3D, _FrameCacheKeys3D, _FrameSatelliteGenerations3D, _FrameSatelliteTilesComplete3D);
                ReleaseTopoFrameCacheArray(_FrameTopoCaches3D, _FrameTopoPixelCaches3D);
                ReleaseTopoFrameCacheArray(_FrameDecorationsCaches3D, _FrameDecorationsPixelCaches3D);
                ReleaseTopoFrameCacheArray(_FrameMonolithicCaches3D, _FrameMonolithicPixelCaches3D);
                _LastSuccessful3DCacheKey = "";
                ClearPresentedFrameCamera();
                Interlocked.Increment(ref _Interactive3DRenderGeneration);
                _PendingInteractive3DSnapshot = null;
                _PendingInteractive3DCacheKey = "";
                _InFlightInteractive3DCacheKey = "";
            }

            MarkInteractiveViewDirty();
        }

        /// <summary>
        /// Returns true when 3D topo opacity requires separate surface and decoration layers.
        /// </summary>
        private static bool UsesLayered3DOpacity
            (
            DisplaySettings Display
            )
        {
            return Display.TopoCutFillOpacityPercent < TOPO_OPACITY_LAYERED_THRESHOLD_PERCENT;
        }

        /// <summary>
        /// Returns true when 3D frames should use the single-pass monolithic renderer.
        /// </summary>
        private bool ShouldUseMonolithic3DPath
            (
            DisplaySettings? DisplaySource = null
            )
        {
            DisplaySettings Display = DisplaySource ?? _Display;
            return !UsesLayered3DOpacity(Display) || _DeferLayered3DRebuild;
        }

        /// <summary>
        /// Uses the fast monolithic path while the 3D camera is changing at partial opacity.
        /// </summary>
        private void BeginLayered3DInteractionDefer
            (
            )
        {
            if ((ViewMode != ViewMode.ThreeD) || !UsesLayered3DOpacity(_Display))
                return;

            _DeferLayered3DRebuild = true;
        }

        /// <summary>
        /// Stops the wheel-zoom timer that ends partial-opacity defer without scheduling a rebuild.
        /// </summary>
        private void CancelLayered3DDeferReleaseTimer
            (
            )
        {
            _Layered3DDeferReleaseTimer?.Stop();
        }

        /// <summary>
        /// Rebuilds accurate opacity layers once 3D camera interaction settles.
        /// </summary>
        private void EndLayered3DInteractionDefer
            (
            )
        {
            if (!_DeferLayered3DRebuild)
                return;

            CancelLayered3DDeferReleaseTimer();
            _DeferLayered3DRebuild = false;

            // Full-opacity views already use the monolithic path; only partial opacity needs a layered rebuild.
            if (!UsesLayered3DOpacity(_Display))
                return;

            ScheduleInteractiveRenderedFrameRefresh();
        }

        /// <summary>
        /// Restarts the timer that ends partial-opacity defer after wheel zoom steps.
        /// </summary>
        private void ScheduleLayered3DDeferRelease
            (
            )
        {
            if ((ViewMode != ViewMode.ThreeD) || !UsesLayered3DOpacity(_Display))
                return;

            BeginLayered3DInteractionDefer();
            if (_Layered3DDeferReleaseTimer == null)
            {
                _Layered3DDeferReleaseTimer = new Avalonia.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(LAYERED_3D_DEFER_RELEASE_MS)
                };
                _Layered3DDeferReleaseTimer.Tick += (_, _) =>
                {
                    _Layered3DDeferReleaseTimer?.Stop();
                    EndLayered3DInteractionDefer();
                };
            }

            _Layered3DDeferReleaseTimer.Stop();
            _Layered3DDeferReleaseTimer.Start();
        }

        /// <summary>
        /// Returns true when a cached frame is still valid for the current satellite tile generation.
        /// </summary>
        private bool IsSatelliteFrameCacheValid
            (
            ViewMode Mode,
            int ContentViewIndex,
            bool SatelliteEnabled
            )
        {
            if (!SatelliteEnabled)
                return true;

            int StoredGeneration = Mode == ViewMode.TwoD
                ? _FrameSatelliteGenerations2D[ContentViewIndex]
                : _FrameSatelliteGenerations3D[ContentViewIndex];
            int CurrentGeneration = _Satellite.CacheGeneration;

            // Accept placeholder satellite frames until tile downloads bump generation.
            if (StoredGeneration <= 0)
                return CurrentGeneration <= 0;

            return StoredGeneration >= CurrentGeneration;
        }

        /// <summary>
        /// Runs an action on the UI thread, inlining when already on it.
        /// </summary>
        private static async Task RunOnUiThreadAsync
            (
            Action Action
            )
        {
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
                Action();
            else
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(Action);
        }

        /// <summary>
        /// Invalidates in-flight background prewarm after cache or project changes.
        /// </summary>
        private void InvalidateBackgroundPrewarm
            (
            string Reason
            )
        {
            _BackgroundPrewarm.Invalidate(Reason);
        }

        /// <summary>
        /// Waits at a prewarm checkpoint when UI interaction has requested a pause.
        /// </summary>
        private bool WaitAtBackgroundPrewarmCheckpoint
            (
            int WorkerGeneration,
            string Checkpoint
            )
        {
            return _BackgroundPrewarm.WaitAtCheckpoint(WorkerGeneration, Checkpoint);
        }

        /// <summary>
        /// Bumps the background prewarm generation so in-flight workers exit promptly.
        /// </summary>
        private void CancelBackgroundPrewarm
            (
            )
        {
            InvalidateBackgroundPrewarm("legacy-cancel");
        }

        /// <summary>
        /// Returns true when a matching frame exists in the pixel or bitmap cache.
        /// Does not materialize Avalonia bitmaps; safe from worker threads.
        /// </summary>
        private bool HasCachedFrame
            (
            ViewMode Mode,
            FieldContentView ContentView,
            string CacheKey,
            int Width,
            int Height,
            DisplaySettings? DisplaySource
            )
        {
            int Index = ContentViewCacheIndex(ContentView);
            if (Index < 0)
                return false;

            bool IsUiThread = Avalonia.Threading.Dispatcher.UIThread.CheckAccess();
            if (IsUiThread && !TryEnterPrepareLockOnUi(ViewerPrepareLock.UiAcquireTimeoutMs))
                return false;

            if (!IsUiThread)
                Monitor.Enter(_PrepareLock);

            try
            {
                string[] Keys = Mode == ViewMode.TwoD ? _FrameCacheKeys2D : _FrameCacheKeys3D;
                RenderedFramePacket?[] PixelCaches = Mode == ViewMode.TwoD ? _FramePixelCaches2D : _FramePixelCaches3D;
                RenderedFramePacket?[] TopoPixelCaches = Mode == ViewMode.TwoD ? _FrameTopoPixelCaches2D : _FrameTopoPixelCaches3D;
                RenderedFramePacket?[] DecorationsPixelCaches = Mode == ViewMode.TwoD ? _FrameDecorationsPixelCaches2D : _FrameDecorationsPixelCaches3D;
                WriteableBitmap?[] Caches = Mode == ViewMode.TwoD ? _FrameCaches2D : _FrameCaches3D;
                DisplaySettings Display = DisplaySource ?? _Display;
                if (Keys[Index] != CacheKey ||
                    !IsSatelliteFrameCacheValid(Mode, Index, Display.Satellite))
                {
                    return false;
                }

                if (Mode == ViewMode.ThreeD)
                {
                    if (_FrameMonolithicPixelCaches3D[Index] is RenderedFramePacket Packet &&
                        Math.Abs(Packet.TopoOverlayOpacityPercent - Display.TopoCutFillOpacityPercent) > TOPO_OPACITY_CACHE_TOLERANCE)
                    {
                        return false;
                    }

                    return HasCachedLayerPacket(_FrameMonolithicPixelCaches3D[Index], Width, Height);
                }

                if (!HasCachedLayerPacket(PixelCaches[Index], Width, Height))
                    return false;

                if (!HasCachedLayerPacket(TopoPixelCaches[Index], Width, Height))
                    return false;

                return HasCachedLayerPacket(DecorationsPixelCaches[Index], Width, Height);
            }
            finally
            {
                Monitor.Exit(_PrepareLock);
            }
        }

        /// <summary>
        /// Returns true when a cached layer packet matches the requested dimensions.
        /// </summary>
        private static bool HasCachedLayerPacket
            (
            RenderedFramePacket? Packet,
            int Width,
            int Height
            )
        {
            return Packet is RenderedFramePacket LayerPacket
                && LayerPacket.Width == Width
                && LayerPacket.Height == Height;
        }

        /// <summary>True when initial 3D camera fit is queued for next prepare.</summary>
        private bool _PendingInitial3DCameraFit;

        /// <summary>
        /// Queues a north-east camera fit on the next 3D frame prepare (worker thread).
        /// </summary>
        public void QueueInitial3DCameraFit
            (
            )
        {
            _PendingInitial3DCameraFit = true;
        }

        /// <summary>
        /// Returns a stable array index for a field content view frame cache slot.
        /// </summary>
        /// <param name="View">Content view whose cache slot is requested.</param>
        /// <returns>Enum ordinal when supported; otherwise -1.</returns>
        private static int ContentViewCacheIndex
            (
            FieldContentView View
            )
        {
            // intent: slots align with FieldContentView ordinals (None=0 … Haul=4)
            int Index = (int)View;
            return (Index >= 0 && Index < FRAME_CACHE_SLOT_COUNT) ? Index : -1;
        }

        /// <summary>
        /// Returns a finite size so the viewer fills its cell.
        /// </summary>
        /// <param name="AvailableSize">Size offered by the layout system.</param>
        /// <returns>The finite part of <paramref name="AvailableSize"/>.</returns>
        protected override Size MeasureOverride
            (
            Size AvailableSize
            )
        {
            // A star row can offer infinite space on an early pass. An infinite desired height
            // keeps this viewer at the old size when the features palette opens under it.
            double Width = double.IsFinite(AvailableSize.Width) ? AvailableSize.Width : 0;
            double Height = double.IsFinite(AvailableSize.Height) ? AvailableSize.Height : 0;
            return new Size(Math.Max(0, Width), Math.Max(0, Height));
        }

        /// <summary>Last size assigned by the layout system.</summary>
        private Size _LastArrangedSize;

        /// <summary>True while a resize refresh is already posted to the UI thread.</summary>
        private bool _ViewportResizeRefreshPosted;

        /// <summary>True while a viewport-size cache miss should show rebuild progress.</summary>
        private bool _ReportViewportResizeProgress;

        /// <summary>
        /// Identifies the resize rebuild allowed to move the progress bar.
        /// A finished build's trailing 100% is ignored once this changes.
        /// </summary>
        private int _ViewportResizeProgressBuildId;

        /// <summary>Pixel size of the frame currently drawn. Used when that frame is letterboxed into a new viewport.</summary>
        private Size _PresentedFrameSourceSize;

        /// <summary>
        /// View identity of the frame on screen, excluding pixel size.
        /// A shorter viewport keeps this value so the existing picture is scaled instead of rebuilt.
        /// </summary>
        private string _PresentedViewIdentity = "";

        /// <summary>Destination of the frame currently drawn, in control pixels.</summary>
        private Rect _PresentedFrameDestRect;

        /// <summary>
        /// Arranges the control and redraws when the viewport size changes.
        /// </summary>
        /// <param name="FinalSize">Final arranged size.</param>
        /// <returns>The same size passed in.</returns>
        protected override Size ArrangeOverride
            (
            Size FinalSize
            )
        {
            bool ResizeRefresh = false;
            if ((FinalSize.Width > MIN_VIEWPORT_DIMENSION) && (FinalSize.Height > MIN_VIEWPORT_DIMENSION))
            {
                bool HadSize = (_LastArrangedSize.Width > MIN_VIEWPORT_DIMENSION) &&
                    (_LastArrangedSize.Height > MIN_VIEWPORT_DIMENSION);
                ResizeRefresh = HadSize &&
                    ((Math.Abs(FinalSize.Width - _LastArrangedSize.Width) > 0.5) ||
                     (Math.Abs(FinalSize.Height - _LastArrangedSize.Height) > 0.5));
                _LastArrangedSize = FinalSize;
            }

            if (ResizeRefresh && !_ViewportResizeRefreshPosted)
            {
                // Layout does not always invalidate a custom render, so the old tall frame stays scaled into the shorter view.
                _ViewportResizeRefreshPosted = true;
                Avalonia.Threading.Dispatcher.UIThread.Post(
                    RefreshAfterViewportResize,
                    Avalonia.Threading.DispatcherPriority.Render);
            }

            return FinalSize;
        }

        /// <summary>
        /// Redraws the current field picture after the viewport size changes.
        /// </summary>
        private void RefreshAfterViewportResize
            (
            )
        {
            _ViewportResizeRefreshPosted = false;
            if ((Project == null) || !Project.HasSurvey)
                return;

            // Opening the palette or removing a feature row changes the pixel size, not the survey or design.
            InvalidateVisual();
        }

        /// <summary>
        /// Builds a progress reporter for a viewport-size cache miss, or null for an ordinary pan or zoom rebuild.
        /// </summary>
        /// <param name="BuildId">Id of the build allowed to move the bar. Zero when no bar is shown.</param>
        /// <returns>A reporter that updates the field-rebuild progress bar, or null.</returns>
        private IProgress<int>? CreateViewportResizeProgress
            (
            out int BuildId
            )
        {
            BuildId = 0;
            if (!_ReportViewportResizeProgress || SuppressSynchronousPrepare)
                return null;

            BuildId = RetireViewportResizeProgressBuild();
            int CapturedBuildId = BuildId;
            return new Progress<int>(Percent =>
            {
                // A completed build posts 100% before its finish callback. Ignore that once the bar has moved on.
                if (!_ReportViewportResizeProgress || (CapturedBuildId != _ViewportResizeProgressBuildId))
                    return;

                int Shown = Math.Clamp(Percent, 0, 99);
                ReportFrameCacheRebuildProgress(Busy: true, Shown);
            });
        }

        /// <summary>
        /// Hides the resize progress bar and drops any percent still queued for the build that was showing it.
        /// </summary>
        private void DismissViewportResizeProgress
            (
            )
        {
            if (!_ReportViewportResizeProgress)
                return;

            _ReportViewportResizeProgress = false;
            RetireViewportResizeProgressBuild();
            ReportFrameCacheRebuildProgress(Busy: false, Percent: 0);
        }

        /// <summary>
        /// Advances the resize-progress build id so queued percents from the previous build are ignored.
        /// </summary>
        /// <returns>The id later builds and progress callbacks must match.</returns>
        private int RetireViewportResizeProgressBuild
            (
            )
        {
            _ViewportResizeProgressBuildId++;
            if (_ViewportResizeProgressBuildId == 0)
                _ViewportResizeProgressBuildId = 1;

            return _ViewportResizeProgressBuildId;
        }

        /// <summary>
        /// Returns true when a later interactive build is for a different pixel size than the one just finished.
        /// </summary>
        /// <param name="Mode">View mode whose interactive build just finished.</param>
        /// <returns>True when the progress bar should stay up for that later size.</returns>
        private bool HasPendingViewportSizeChange
            (
            ViewMode Mode
            )
        {
            RenderSnapshot? Pending = Mode == ViewMode.TwoD
                ? _PendingInteractive2DSnapshot
                : _PendingInteractive3DSnapshot;
            if (Pending == null)
                return false;

            (int Width, int Height) Viewport = GetRenderDimensions();
            return (Pending.Width != Viewport.Width) || (Pending.Height != Viewport.Height);
        }

        /// <summary>
        /// Hides the rebuild progress bar once the frame for the current viewport has been presented.
        /// </summary>
        /// <param name="Mode">View mode whose interactive build just finished.</param>
        /// <param name="BuildId">Id returned when that build was started. Zero when it was not tracking progress.</param>
        private void FinishViewportResizeProgressIfIdle
            (
            ViewMode Mode,
            int BuildId
            )
        {
            if ((BuildId != 0) && ((BuildId != _ViewportResizeProgressBuildId) || !_ReportViewportResizeProgress))
                return;

            if ((BuildId == 0) && (!_ReportViewportResizeProgress || (_ViewportResizeProgressBuildId != 0)))
                return;

            if (HasPendingViewportSizeChange(Mode))
            {
                // The viewport changed again. Drop this build's trailing 100% and let the next size report from zero.
                int OwnerId = _ViewportResizeProgressBuildId;
                if (BuildId != 0)
                    OwnerId = RetireViewportResizeProgressBuild();

                ReportFrameCacheRebuildProgress(Busy: true, Percent: 0);
                TryStartPendingInteractiveFrameBuild();
                // A follow-up that did not arm progress must not leave the bar at the reset percent.
                if (_ViewportResizeProgressBuildId == OwnerId)
                    DismissViewportResizeProgress();

                return;
            }

            DismissViewportResizeProgress();
        }

        /// <summary>
        /// Raises <see cref="FrameCacheRebuildProgressChanged"/> on the UI thread.
        /// </summary>
        /// <param name="Busy">True while the replacement frame is still rendering.</param>
        /// <param name="Percent">Progress from 0 to 100.</param>
        private void ReportFrameCacheRebuildProgress
            (
            bool Busy,
            int Percent
            )
        {
            Action<bool, int>? Handler = FrameCacheRebuildProgressChanged;
            if (Handler == null)
                return;

            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            {
                Handler(Busy, Percent);
                return;
            }

            Avalonia.Threading.Dispatcher.UIThread.Post(() => Handler(Busy, Percent));
        }

        /// <summary>
        /// Rebuilds the surface mesh when project or display bindings change.
        /// </summary>
        /// <param name="Change">Description of the property change.</param>
        protected override void OnPropertyChanged
            (
            AvaloniaPropertyChangedEventArgs Change
            )
        {
            base.OnPropertyChanged(Change);

            if (Change.Property == ProjectProperty)
            {
                // Rebuild elevation mesh when project changes — not when toggling 2D/3D or scalar view.
                _SurfaceDirty = true;
                if (!ReferenceEquals(Change.NewValue, Change.OldValue))
                    InvalidateFrameCaches();
            }
        }

        /// <summary>
        /// Clears cached frames and the elevation mesh after the project becomes empty.
        /// Must run on the UI thread.
        /// </summary>
        public void ResetForEmptyProject
            (
            )
        {
            if (TryEnterPrepareLockOnUi(ViewerPrepareLock.UiRenderAcquireTimeoutMs))
            {
                try
                {
                    _Surface.BuildFromProject(Project);
                    _SurfaceDirty = false;
                }
                finally
                {
                    Monitor.Exit(_PrepareLock);
                }
            }

            InvalidateFrameCaches();
            ClearStale3DFrames();
            _PresentedFrame = null;
            InvalidateVisual();
        }

        /// <summary>
        /// Drops retained 3D fallback bitmaps used while a new frame is rendering.
        /// </summary>
        private void ClearStale3DFrames
            (
            )
        {
            _Stale2DMonolithicFrame = null;
            _Stale3DMonolithicFrame = null;
            _Stale3DBaseFrame = null;
            _Stale3DTopoFrame = null;
            _Stale3DDecorationsFrame = null;
        }

        /// <summary>
        /// Publishes the cached frame for the current view/camera state to <see cref="_PresentedFrame"/>.
        /// </summary>
        /// <returns>True when a matching cached frame was found.</returns>
        public bool TryPresentCachedFrame
            (
            )
        {
            if ((Project == null) || !Project.HasSurvey)
                return false;

            (int Width, int Height) Dimensions = GetRenderDimensions();
            RenderSnapshot Snapshot = CaptureRenderSnapshot(null);
            FieldContentView ContentView = ResolveContentView();
            string CacheKey = BuildFrameCacheKey(Dimensions.Width, Dimensions.Height, ViewMode, Snapshot);
            WriteableBitmap? CachedMonolithic = TryGetCachedMonolithicFrame(
                ViewMode,
                ContentView,
                CacheKey,
                Dimensions.Width,
                Dimensions.Height);
            if (CachedMonolithic == null)
                return false;

            _PresentedFrame = CachedMonolithic;
            RememberPresentedViewIdentity(Dimensions.Width, Dimensions.Height, ViewMode, Snapshot);
            return true;
        }

        /// <summary>
        /// Publishes a cached monolithic frame for a specific cache key (e.g. after an async build completes).
        /// </summary>
        private bool TryPresentCachedFrameForKey
            (
            ViewMode Mode,
            FieldContentView ContentView,
            string CacheKey,
            int Width,
            int Height,
            RenderSnapshot Snapshot
            )
        {
            WriteableBitmap? CachedMonolithic = TryGetCachedMonolithicFrame(
                Mode,
                ContentView,
                CacheKey,
                Width,
                Height);
            if (CachedMonolithic == null)
                return false;

            _PresentedFrame = CachedMonolithic;
            RememberStale3DFrames(Mode, CachedMonolithic, null, null, null);
            RememberPresentedFrameCamera(Snapshot);
            RememberPresentedViewIdentity(Width, Height, Mode, Snapshot);

            return true;
        }

        /// <summary>
        /// Materializes cached pixel layers into Avalonia bitmaps for the current view state.
        /// Must run on the UI thread before the first composite draw after a worker-thread render.
        /// </summary>
        public void MaterializeCachedLayerBitmapsForCurrentView
            (
            )
        {
            if ((Project == null) || !Project.HasSurvey)
                return;

            (int Width, int Height) Dimensions = GetRenderDimensions();
            RenderSnapshot Snapshot = CaptureRenderSnapshot(null);
            FieldContentView ContentView = ResolveContentView();
            string CacheKey = BuildFrameCacheKey(Dimensions.Width, Dimensions.Height, ViewMode, Snapshot);
            MaterializeCachedLayerBitmaps(ViewMode, ContentView, CacheKey, Dimensions.Width, Dimensions.Height);
        }

        /// <summary>
        /// Builds and materializes composite frames at the live viewport before import handoff completes.
        /// </summary>
        public async Task EnsureImportHandoffReadyAsync
            (
            )
        {
            ImportDiagnosticsLog.Write("EnsureHandoff", "START");
            WriteImportDiagnostics("ensure-start");
            if ((Project == null) || !Project.HasSurvey)
            {
                ImportDiagnosticsLog.Write("EnsureHandoff", "SKIP", "no survey");
                return;
            }

            if (HasMaterializedCompositeFrameForCurrentView())
            {
                ImportDiagnosticsLog.Write("EnsureHandoff", "SKIP", "already materialized");
                return;
            }

            using (_BackgroundPrewarm.BeginUiPauseScope("ensure-handoff"))
            {
                RenderSnapshot Snapshot = CaptureRenderSnapshot(null);
                if ((Snapshot.Width <= 0) || (Snapshot.Height <= 0))
                {
                    ImportDiagnosticsLog.Write("EnsureHandoff", "SKIP", $"invalid snapshot {Snapshot.Width}x{Snapshot.Height}");
                    return;
                }

                FieldContentView ContentView = ResolveContentView(Snapshot.Project, Snapshot.ContentView, Snapshot.ViewMode);
                string CacheKey = BuildFrameCacheKey(
                    Snapshot.Width,
                    Snapshot.Height,
                    Snapshot.ViewMode,
                    Snapshot);
                ImportDiagnosticsLog.Write(
                    "EnsureHandoff",
                    "Snapshot",
                    $"mode={Snapshot.ViewMode} content={ContentView} size={Snapshot.Width}x{Snapshot.Height} key={CacheKey}");

                if (HasCachedFrame(
                    Snapshot.ViewMode,
                    ContentView,
                    CacheKey,
                    Snapshot.Width,
                    Snapshot.Height,
                    Snapshot.Display))
                {
                    ImportDiagnosticsLog.Write("EnsureHandoff", "MaterializeCached", CacheKey);
                    await RunOnUiThreadAsync(() =>
                    {
                        TryMaterializeCompositeForCurrentView();
                        InvalidateVisual();
                        WriteImportDiagnostics("ensure-materialized-cached");
                    }).ConfigureAwait(true);
                    return;
                }

                ImportDiagnosticsLog.Write("EnsureHandoff", "WorkerBuild START", CacheKey);
                using (ImportDiagnosticsLog.Time("EnsureHandoff", "WorkerBuildAndStoreFrame", CacheKey))
                {
                    await Task.Run(() =>
                    {
                        BuildAndStoreFrame(
                            Snapshot,
                            CommitTimeoutMs: 5000);
                    }).ConfigureAwait(false);
                }

                ImportDiagnosticsLog.Write("EnsureHandoff", "UiMaterialize START");
                await RunOnUiThreadAsync(() =>
                {
                    TryMaterializeCompositeForCurrentView();
                    InvalidateVisual();
                    WriteImportDiagnostics("ensure-ui-materialized");
                    if (!HasMaterializedCompositeFrameForCurrentView())
                    {
                        ImportDiagnosticsLog.Write("EnsureHandoff", "VERIFY_FAIL", "composite still not materialized after UI pass");
                    }
                }).ConfigureAwait(true);

                ImportDiagnosticsLog.Write("EnsureHandoff", "END");
            }
        }

        /// <summary>
        /// Schedules deferred background prewarm after the first composite draw when requested.
        /// </summary>
        private void MaybeScheduleDeferredBackgroundPrewarm
            (
            )
        {
            if (!_DeferBackgroundPrewarmUntilFirstCompositeDraw)
                return;

            _DeferBackgroundPrewarmUntilFirstCompositeDraw = false;
            ImportDiagnosticsLog.Write("Import", "ScheduleDeferredPrewarm", "first composite draw");
            ScheduleBackgroundPrewarmForCurrentView();
        }

        /// <summary>
        /// Materializes cached pixel layers into Avalonia bitmaps for the given cache key.
        /// </summary>
        private void MaterializeCachedLayerBitmaps
            (
            ViewMode Mode,
            FieldContentView ContentView,
            string CacheKey,
            int Width,
            int Height
            )
        {
            TryGetCachedMonolithicFrame(Mode, ContentView, CacheKey, Width, Height);
        }

        /// <summary>
        /// Marks the view dirty and ensures the coalesced refresh timer is running.
        /// </summary>
        private void MarkInteractiveViewDirty
            (
            )
        {
            if ((Project == null) || !Project.HasSurvey || !ShouldPerformInteractiveRender() || _ImportInputBlocked)
                return;

            if (IsHaulTwoDView())
            {
                // intent: haul 2D composites prefetched PNGs live; monolithic frame workers only contend for prepare lock
                _InteractiveViewNeedsRefresh = false;
                InvalidateVisual();
                return;
            }

            (int Width, int Height) Dimensions = GetRenderDimensions();
            RenderSnapshot Snapshot = CaptureRenderSnapshot(ViewMode);
            string CacheKey = BuildFrameCacheKey(Dimensions.Width, Dimensions.Height, ViewMode, Snapshot);
            if (ViewMode == ViewMode.TwoD)
            {
                _PendingInteractive2DSnapshot = Snapshot;
                _PendingInteractive2DCacheKey = CacheKey;
            }
            else
            {
                _PendingInteractive3DSnapshot = Snapshot;
                _PendingInteractive3DCacheKey = CacheKey;
            }

            _InteractiveViewNeedsRefresh = true;
            EnsureInteractiveViewRefreshTimer();
        }

        /// <summary>
        /// Starts the fixed-interval refresh timer when it is not already running.
        /// </summary>
        private void EnsureInteractiveViewRefreshTimer
            (
            )
        {
            TimeSpan Interval = TimeSpan.FromMilliseconds(
                ViewMode == ViewMode.ThreeD ? INTERACTIVE_3D_VIEW_REFRESH_MS : INTERACTIVE_VIEW_REFRESH_MS);
            if (_InteractiveViewRefreshTimer != null)
            {
                // Setting the interval restarts the wait, so set it only when the view mode has changed it.
                if (_InteractiveViewRefreshTimer.Interval != Interval)
                    _InteractiveViewRefreshTimer.Interval = Interval;

                return;
            }

            Avalonia.Threading.DispatcherTimer Timer = new Avalonia.Threading.DispatcherTimer
            {
                Interval = Interval
            };
            Timer.Tick += OnInteractiveViewRefreshTick;
            Timer.Start();
            _InteractiveViewRefreshTimer = Timer;
        }

        /// <summary>
        /// Stops the coalesced refresh timer and clears pending refresh state.
        /// </summary>
        private void StopInteractiveViewRefreshTimer
            (
            )
        {
            if (_InteractiveViewRefreshTimer == null)
                return;

            _InteractiveViewRefreshTimer.Tick -= OnInteractiveViewRefreshTick;
            _InteractiveViewRefreshTimer.Stop();
            _InteractiveViewRefreshTimer = null;
            _InteractiveViewNeedsRefresh = false;
        }

        /// <summary>
        /// Coalesced refresh tick: redraw and optionally start one background frame build.
        /// </summary>
        private void OnInteractiveViewRefreshTick
            (
            object? Sender,
            EventArgs Args
            )
        {
            if (!_InteractiveViewNeedsRefresh)
                return;

            // A 3D frame is still being made. It redraws the view when it is done, and the next tick starts the latest one.
            if ((ViewMode == ViewMode.ThreeD) && !string.IsNullOrEmpty(_InFlightInteractive3DCacheKey))
                return;

            _InteractiveViewNeedsRefresh = false;
            TryStartPendingInteractiveFrameBuild();
            InvalidateVisual();
        }

        /// <summary>
        /// Starts a background rebuild for the latest pending view when none is in flight.
        /// </summary>
        private void TryStartPendingInteractiveFrameBuild
            (
            )
        {
            if (ViewMode == ViewMode.TwoD)
            {
                RenderSnapshot? PendingSnapshot = _PendingInteractive2DSnapshot;
                string PendingCacheKey = _PendingInteractive2DCacheKey;
                if (PendingSnapshot == null || string.IsNullOrEmpty(PendingCacheKey))
                    return;

                FieldContentView PendingContentView = ResolveContentView(
                    PendingSnapshot.Project,
                    PendingSnapshot.ContentView,
                    PendingSnapshot.ViewMode);
                int PendingContentViewIndex = ContentViewCacheIndex(PendingContentView);
                if (string.Equals(PendingCacheKey, _LastSuccessful2DCacheKey, StringComparison.Ordinal) &&
                    PendingContentViewIndex >= 0 &&
                    IsSatelliteFrameCacheValid(ViewMode.TwoD, PendingContentViewIndex, _Display.Satellite) &&
                    IsInteractiveMonolithicCacheCurrent(ViewMode.TwoD, PendingContentView, PendingCacheKey))
                {
                    return;
                }

                StartInteractive2DFrameBuild(PendingSnapshot, PendingCacheKey);
                return;
            }

            RenderSnapshot? Pending3DSnapshot = _PendingInteractive3DSnapshot;
            string Pending3DCacheKey = _PendingInteractive3DCacheKey;
            if (Pending3DSnapshot == null || string.IsNullOrEmpty(Pending3DCacheKey))
                return;

            FieldContentView Pending3DContentView = ResolveContentView(
                Pending3DSnapshot.Project,
                Pending3DSnapshot.ContentView,
                Pending3DSnapshot.ViewMode);
            int Pending3DContentViewIndex = ContentViewCacheIndex(Pending3DContentView);
            if (string.Equals(Pending3DCacheKey, _LastSuccessful3DCacheKey, StringComparison.Ordinal) &&
                Pending3DContentViewIndex >= 0 &&
                IsSatelliteFrameCacheValid(ViewMode.ThreeD, Pending3DContentViewIndex, _Display.Satellite) &&
                IsInteractiveMonolithicCacheCurrent(ViewMode.ThreeD, Pending3DContentView, Pending3DCacheKey))
            {
                return;
            }

            StartInteractive3DFrameBuild(Pending3DSnapshot, Pending3DCacheKey);
        }

        /// <summary>
        /// Starts one background rebuild for the current 2D view.
        /// </summary>
        private void StartInteractive2DFrameBuild
            (
            RenderSnapshot Snapshot,
            string CacheKey
            )
        {
            if (ViewMode != ViewMode.TwoD)
                return;

            if (string.Equals(_InFlightInteractive2DCacheKey, CacheKey, StringComparison.Ordinal))
                return;

            if (!string.IsNullOrEmpty(_InFlightInteractive2DCacheKey))
                return;

            _InFlightInteractive2DCacheKey = CacheKey;
            int Generation = Interlocked.Increment(ref _Interactive2DRenderGeneration);
            FieldContentView ContentView = ResolveContentView(Snapshot.Project, Snapshot.ContentView, Snapshot.ViewMode);
            IProgress<int>? Progress = CreateViewportResizeProgress(out int BuildId);
            _ = Task.Run(() =>
            {
                if (Generation != _Interactive2DRenderGeneration)
                    return;

                BuildAndStoreFrame(Snapshot, Progress, CommitTimeoutMs: 5000, InteractiveGeneration: Generation);
            }).ContinueWith(
                _ =>
                {
                    if (string.Equals(_InFlightInteractive2DCacheKey, CacheKey, StringComparison.Ordinal))
                        _InFlightInteractive2DCacheKey = "";

                    // A superseded build must still clear the bar. Its renderer posts 100% before this callback.
                    return RunOnUiThreadAsync(() =>
                    {
                        if (Generation != _Interactive2DRenderGeneration)
                        {
                            TrySchedulePendingInteractive2DBuild();
                            FinishViewportResizeProgressIfIdle(ViewMode.TwoD, BuildId);
                            return;
                        }

                        MaterializeCachedLayerBitmaps(
                            Snapshot.ViewMode,
                            ContentView,
                            CacheKey,
                            Snapshot.Width,
                            Snapshot.Height);
                        _LastSuccessful2DCacheKey = CacheKey;
                        TryPresentCachedFrameForKey(
                            Snapshot.ViewMode,
                            ContentView,
                            CacheKey,
                            Snapshot.Width,
                            Snapshot.Height,
                            Snapshot);
                        InvalidateVisual();
                        TrySchedulePendingInteractive2DBuild();
                        FinishViewportResizeProgressIfIdle(ViewMode.TwoD, BuildId);
                    });
                },
                TaskScheduler.Default);
        }

        /// <summary>
        /// Starts one coalesced rebuild when wheel/pan moved again while a prior build was in flight.
        /// </summary>
        private void TrySchedulePendingInteractive2DBuild
            (
            )
        {
            RenderSnapshot? PendingSnapshot = _PendingInteractive2DSnapshot;
            string PendingCacheKey = _PendingInteractive2DCacheKey;
            if (PendingSnapshot == null || string.IsNullOrEmpty(PendingCacheKey))
                return;

            if (string.Equals(PendingCacheKey, _LastSuccessful2DCacheKey, StringComparison.Ordinal))
            {
                FieldContentView PendingContentView = ResolveContentView(
                    PendingSnapshot.Project,
                    PendingSnapshot.ContentView,
                    PendingSnapshot.ViewMode);
                int PendingContentViewIndex = ContentViewCacheIndex(PendingContentView);
                if (PendingContentViewIndex >= 0 &&
                    IsSatelliteFrameCacheValid(ViewMode.TwoD, PendingContentViewIndex, _Display.Satellite))
                {
                    return;
                }
            }

            MarkInteractiveViewDirty();
        }

        /// <summary>
        /// Starts one background rebuild for the current 3D view.
        /// </summary>
        private void StartInteractive3DFrameBuild
            (
            RenderSnapshot Snapshot,
            string CacheKey
            )
        {
            if (ViewMode != ViewMode.ThreeD)
                return;

            if (string.Equals(_InFlightInteractive3DCacheKey, CacheKey, StringComparison.Ordinal))
                return;

            if (!string.IsNullOrEmpty(_InFlightInteractive3DCacheKey))
                return;

            _InFlightInteractive3DCacheKey = CacheKey;
            int Generation = Interlocked.Increment(ref _Interactive3DRenderGeneration);
            FieldContentView ContentView = ResolveContentView(Snapshot.Project, Snapshot.ContentView, Snapshot.ViewMode);
            IProgress<int>? Progress = CreateViewportResizeProgress(out int BuildId);
            _ = Task.Run(() =>
            {
                if (Generation != _Interactive3DRenderGeneration)
                    return;

                BuildAndStoreFrame(
                    Snapshot,
                    Progress,
                    CommitTimeoutMs: 5000,
                    InteractiveGeneration: Generation);
            }).ContinueWith(
                _ =>
                {
                    if (string.Equals(_InFlightInteractive3DCacheKey, CacheKey, StringComparison.Ordinal))
                        _InFlightInteractive3DCacheKey = "";

                    // A superseded build must still clear the bar. Its renderer posts 100% before this callback.
                    return RunOnUiThreadAsync(() =>
                    {
                        if (Generation != _Interactive3DRenderGeneration)
                        {
                            TrySchedulePendingInteractive3DBuild();
                            FinishViewportResizeProgressIfIdle(ViewMode.ThreeD, BuildId);
                            return;
                        }

                        MaterializeCachedLayerBitmaps(
                            Snapshot.ViewMode,
                            ContentView,
                            CacheKey,
                            Snapshot.Width,
                            Snapshot.Height);
                        _LastSuccessful3DCacheKey = CacheKey;
                        TryPresentCachedFrameForKey(
                            Snapshot.ViewMode,
                            ContentView,
                            CacheKey,
                            Snapshot.Width,
                            Snapshot.Height,
                            Snapshot);
                        InvalidateVisual();
                        TrySchedulePendingInteractive3DBuild();
                        FinishViewportResizeProgressIfIdle(ViewMode.ThreeD, BuildId);
                    });
                },
                TaskScheduler.Default);
        }

        /// <summary>
        /// Starts one coalesced 3D rebuild when orbit moved again while a prior build was in flight.
        /// </summary>
        private void TrySchedulePendingInteractive3DBuild
            (
            )
        {
            RenderSnapshot? PendingSnapshot = _PendingInteractive3DSnapshot;
            string PendingCacheKey = _PendingInteractive3DCacheKey;
            if (PendingSnapshot == null || string.IsNullOrEmpty(PendingCacheKey))
                return;

            FieldContentView PendingContentView = ResolveContentView(
                PendingSnapshot.Project,
                PendingSnapshot.ContentView,
                PendingSnapshot.ViewMode);
            if (string.Equals(PendingCacheKey, _LastSuccessful3DCacheKey, StringComparison.Ordinal) &&
                IsInteractiveMonolithicCacheCurrent(ViewMode.ThreeD, PendingContentView, PendingCacheKey))
            {
                return;
            }

            MarkInteractiveViewDirty();
        }

        /// <summary>
        /// Bumps the interactive generation so an in-flight worker discards its result without starting a parallel build.
        /// </summary>
        /// <param name="Mode">View mode whose worker generation should advance.</param>
        private void InvalidateInFlightInteractiveGeneration
            (
            ViewMode Mode
            )
        {
            if (Mode == ViewMode.TwoD)
                Interlocked.Increment(ref _Interactive2DRenderGeneration);
            else
                Interlocked.Increment(ref _Interactive3DRenderGeneration);
        }

        /// <summary>
        /// Returns the generation counter for interactive workers in the requested view mode.
        /// </summary>
        /// <param name="Mode">Active view mode.</param>
        private int ResolveInteractiveRenderGeneration
            (
            ViewMode Mode
            )
        {
            return Mode == ViewMode.TwoD
                ? _Interactive2DRenderGeneration
                : _Interactive3DRenderGeneration;
        }

        /// <summary>
        /// Returns true when only decoration overlays changed between two display snapshots.
        /// </summary>
        /// <param name="Previous">Display settings before the refresh.</param>
        /// <param name="Current">Display settings after the refresh.</param>
        private static bool IsDecorationOnlyDisplayToggle
            (
            DisplaySettings Previous,
            DisplaySettings Current
            )
        {
            return Previous.Satellite == Current.Satellite &&
                Previous.Contours == Current.Contours &&
                Previous.Hillshade == Current.Hillshade &&
                Previous.SurveyPoints == Current.SurveyPoints &&
                Previous.DesignOverlay == Current.DesignOverlay &&
                Math.Abs(Previous.VerticalExaggeration - Current.VerticalExaggeration) <= 0.0001 &&
                Math.Abs(Previous.TopoCutFillOpacityPercent - Current.TopoCutFillOpacityPercent) <= 0.0001;
        }

        /// <summary>
        /// Clones display settings for diagnostics and toggle-delta comparisons.
        /// </summary>
        /// <param name="Source">Display settings to copy.</param>
        private static DisplaySettings SnapshotDisplaySettings
            (
            DisplaySettings Source
            )
        {
            return new DisplaySettings
            {
                SurveyPoints = Source.SurveyPoints,
                Contours = Source.Contours,
                Hillshade = Source.Hillshade,
                Benchmarks = Source.Benchmarks,
                HaulFlow = Source.HaulFlow,
                Water = Source.Water,
                DesignOverlay = Source.DesignOverlay,
                Satellite = Source.Satellite,
                VerticalExaggeration = Source.VerticalExaggeration,
                TopoCutFillOpacityPercent = Source.TopoCutFillOpacityPercent,
            };
        }

        /// <summary>
        /// Returns true when a monolithic cached frame matches the current display settings, including topo opacity.
        /// </summary>
        /// <param name="Mode">Active view mode.</param>
        /// <param name="ContentView">Scalar content view being rendered.</param>
        /// <param name="CacheKey">Frame cache fingerprint.</param>
        private bool IsInteractiveMonolithicCacheCurrent
            (
            ViewMode Mode,
            FieldContentView ContentView,
            string CacheKey
            )
        {
            (int Width, int Height) Dimensions = GetRenderDimensions();
            return TryGetCachedMonolithicFrame(Mode, ContentView, CacheKey, Dimensions.Width, Dimensions.Height) != null;
        }

        /// <summary>
        /// Draws the last successfully presented 3D frame while a new one renders.
        /// </summary>
        private bool TryDrawStale3DFrame
            (
            DrawingContext Context,
            int Width,
            int Height
            )
        {
            WriteableBitmap? MonolithicFrame = _Stale3DMonolithicFrame;
            if ((MonolithicFrame != null) &&
                (MonolithicFrame.PixelSize.Width == Width) &&
                (MonolithicFrame.PixelSize.Height == Height))
            {
                Context.DrawImage(MonolithicFrame, new Rect(0, 0, Width, Height));
                DrawViewCubeOverlay(Context, Width, Height);
                return true;
            }

            WriteableBitmap? BaseFrame = _Stale3DBaseFrame;
            WriteableBitmap? TopoFrame = _Stale3DTopoFrame;
            WriteableBitmap? DecorationsFrame = _Stale3DDecorationsFrame;
            if ((BaseFrame == null) ||
                (TopoFrame == null) ||
                (DecorationsFrame == null) ||
                (BaseFrame.PixelSize.Width != Width) ||
                (BaseFrame.PixelSize.Height != Height))
            {
                return false;
            }

            double Opacity = Math.Clamp(_Display.TopoCutFillOpacityPercent, MIN_OPACITY_UNIT, OPACITY_PERCENT_TO_UNIT) / OPACITY_PERCENT_TO_UNIT;
            Context.DrawImage(BaseFrame, new Rect(0, 0, Width, Height));
            if (Opacity > MIN_OPACITY_UNIT)
            {
                using (Context.PushOpacity(Opacity))
                    Context.DrawImage(TopoFrame, new Rect(0, 0, Width, Height));
            }

            Context.DrawImage(DecorationsFrame, new Rect(0, 0, Width, Height));
            DrawViewCubeOverlay(Context, Width, Height);
            return true;
        }

        /// <summary>
        /// Retains the last drawn 3D bitmaps so cache invalidation does not flash black.
        /// </summary>
        private void RememberStale3DFrames
            (
            ViewMode Mode,
            WriteableBitmap? MonolithicFrame,
            WriteableBitmap? BaseFrame,
            WriteableBitmap? TopoFrame,
            WriteableBitmap? DecorationsFrame
            )
        {
            if (ViewMode == ViewMode.ThreeD)
            {
                _Stale3DMonolithicFrame = MonolithicFrame;
                if (MonolithicFrame != null)
                {
                    _Stale3DBaseFrame = null;
                    _Stale3DTopoFrame = null;
                    _Stale3DDecorationsFrame = null;
                    return;
                }

                _Stale3DBaseFrame = BaseFrame;
                _Stale3DTopoFrame = TopoFrame;
                _Stale3DDecorationsFrame = DecorationsFrame;
                return;
            }

            if (MonolithicFrame != null)
            {
                _Stale2DMonolithicFrame = MonolithicFrame;
                _Stale3DBaseFrame = null;
                _Stale3DTopoFrame = null;
                _Stale3DDecorationsFrame = null;
                return;
            }

            _Stale2DMonolithicFrame = null;
            _Stale3DBaseFrame = BaseFrame;
            _Stale3DTopoFrame = TopoFrame;
            _Stale3DDecorationsFrame = DecorationsFrame;
        }

        /// <summary>
        /// Draws the last successfully presented 2D composite while a new frame is blocked on the prepare lock.
        /// </summary>
        private bool TryDrawStale2DFrame
            (
            DrawingContext Context,
            int Width,
            int Height
            )
        {
            WriteableBitmap? MonolithicFrame = _Stale2DMonolithicFrame;
            if ((MonolithicFrame != null) &&
                (MonolithicFrame.PixelSize.Width == Width) &&
                (MonolithicFrame.PixelSize.Height == Height))
            {
                Context.DrawImage(MonolithicFrame, new Rect(0, 0, Width, Height));
                return true;
            }

            WriteableBitmap? BaseFrame = _Stale3DBaseFrame;
            WriteableBitmap? TopoFrame = _Stale3DTopoFrame;
            WriteableBitmap? DecorationsFrame = _Stale3DDecorationsFrame;
            if ((BaseFrame == null) ||
                (TopoFrame == null) ||
                (DecorationsFrame == null) ||
                (BaseFrame.PixelSize.Width != Width) ||
                (BaseFrame.PixelSize.Height != Height))
            {
                return false;
            }

            double Opacity = Math.Clamp(_Display.TopoCutFillOpacityPercent, MIN_OPACITY_UNIT, OPACITY_PERCENT_TO_UNIT) / OPACITY_PERCENT_TO_UNIT;
            Context.DrawImage(BaseFrame, new Rect(0, 0, Width, Height));
            if (Opacity > MIN_OPACITY_UNIT)
            {
                using (Context.PushOpacity(Opacity))
                    Context.DrawImage(TopoFrame, new Rect(0, 0, Width, Height));
            }

            Context.DrawImage(DecorationsFrame, new Rect(0, 0, Width, Height));
            return true;
        }

        /// <summary>
        /// Returns the pixel width and height used for rendering and cache keys.
        /// </summary>
        /// <summary>
        /// Returns true when this viewer should perform interactive surface and frame work.
        /// </summary>
        private bool ShouldPerformInteractiveRender
            (
            )
        {
            if (!IsPresentationActive)
                return false;

            int Width = (int)Bounds.Width;
            int Height = (int)Bounds.Height;
            if ((Width <= MIN_INTERACTIVE_VIEWPORT_DIMENSION) || (Height <= MIN_INTERACTIVE_VIEWPORT_DIMENSION))
                return false;

            return true;
        }

        /// <summary>
        /// Renders a placeholder frame for hidden or collapsed viewer instances.
        /// </summary>
        private void DrawInactiveViewerPlaceholder
            (
            DrawingContext Context,
            int Width,
            int Height,
            Stopwatch RenderWatch,
            string Reason
            )
        {
            if (_PresentedFrame != null)
                DrawPresentedFrameFitted(Context, _PresentedFrame, Width, Height);
            else
            {
                RememberIdentityFrameMapping(Width, Height);
                Context.FillRectangle(Brushes.Black, new Rect(0, 0, Width, Height));
            }

            ImportDiagnosticsLog.WriteRender(
                "inactive-skip",
                RenderWatch.ElapsedMilliseconds,
                $"{Width}x{Height} reason={Reason} active={IsPresentationActive} bounds={Bounds.Width:0}x{Bounds.Height:0}");
        }

        private (int Width, int Height) GetRenderDimensions
            (
            )
        {
            int Width = Math.Max(MIN_VIEWPORT_DIMENSION, (int)Bounds.Width);
            int Height = Math.Max(MIN_VIEWPORT_DIMENSION, (int)Bounds.Height);
            if (((Width <= MIN_VIEWPORT_DIMENSION) || (Height <= MIN_VIEWPORT_DIMENSION))
                && (_LastArrangedSize.Width > MIN_VIEWPORT_DIMENSION)
                && (_LastArrangedSize.Height > MIN_VIEWPORT_DIMENSION))
            {
                Width = Math.Max(MIN_VIEWPORT_DIMENSION, (int)_LastArrangedSize.Width);
                Height = Math.Max(MIN_VIEWPORT_DIMENSION, (int)_LastArrangedSize.Height);
            }

            return (Width, Height);
        }

        /// <summary>
        /// Records that the frame on screen fills the viewport one pixel to one pixel.
        /// </summary>
        /// <param name="Width">Viewport width in pixels.</param>
        /// <param name="Height">Viewport height in pixels.</param>
        private void RememberIdentityFrameMapping
            (
            int Width,
            int Height
            )
        {
            _PresentedFrameSourceSize = new Size(Width, Height);
            _PresentedFrameDestRect = new Rect(0, 0, Width, Height);
        }

        /// <summary>
        /// True when the picture on screen was rendered for a different pixel size and is letterboxed.
        /// </summary>
        /// <param name="ViewportWidth">Current viewport width in pixels.</param>
        /// <param name="ViewportHeight">Current viewport height in pixels.</param>
        /// <returns>True when clicks must be mapped through the letterboxed frame.</returns>
        private bool IsPresentedFrameFitted
            (
            int ViewportWidth,
            int ViewportHeight
            )
        {
            if ((_PresentedFrameSourceSize.Width <= 1) || (_PresentedFrameSourceSize.Height <= 1))
                return false;

            if ((_PresentedFrameDestRect.Width <= 1) || (_PresentedFrameDestRect.Height <= 1))
                return false;

            return (Math.Abs(_PresentedFrameSourceSize.Width - ViewportWidth) > 1.0) ||
                (Math.Abs(_PresentedFrameSourceSize.Height - ViewportHeight) > 1.0);
        }

        /// <summary>
        /// True when the picture on screen was rendered for a different pixel size than the current viewport.
        /// </summary>
        /// <returns>True when clicks must be mapped through the letterboxed frame.</returns>
        private bool IsPresentedFrameFittedForCurrentViewport
            (
            )
        {
            (int Width, int Height) = GetRenderDimensions();
            return IsPresentedFrameFitted(Width, Height);
        }

        /// <summary>
        /// Draws a field frame without stretching it when the viewport aspect has changed.
        /// </summary>
        /// <param name="Context">Drawing context for the control.</param>
        /// <param name="Frame">Frame bitmap to draw.</param>
        /// <param name="ViewportWidth">Viewport width in pixels.</param>
        /// <param name="ViewportHeight">Viewport height in pixels.</param>
        private void DrawPresentedFrameFitted
            (
            DrawingContext Context,
            WriteableBitmap Frame,
            int ViewportWidth,
            int ViewportHeight
            )
        {
            int FrameWidth = Frame.PixelSize.Width;
            int FrameHeight = Frame.PixelSize.Height;
            if ((FrameWidth == ViewportWidth) && (FrameHeight == ViewportHeight))
            {
                RememberIdentityFrameMapping(ViewportWidth, ViewportHeight);
                Context.DrawImage(Frame, _PresentedFrameDestRect);
                return;
            }

            // Uniform scale keeps clicks lined up with the picture until a frame exists for this size.
            double Scale = Math.Min(
                ViewportWidth / (double)FrameWidth,
                ViewportHeight / (double)FrameHeight);
            double DestWidth = FrameWidth * Scale;
            double DestHeight = FrameHeight * Scale;
            double OriginX = (ViewportWidth - DestWidth) * 0.5;
            double OriginY = (ViewportHeight - DestHeight) * 0.5;
            _PresentedFrameSourceSize = new Size(FrameWidth, FrameHeight);
            _PresentedFrameDestRect = new Rect(OriginX, OriginY, DestWidth, DestHeight);
            Context.FillRectangle(Brushes.Black, new Rect(0, 0, ViewportWidth, ViewportHeight));
            Context.DrawImage(Frame, _PresentedFrameDestRect);
        }

        /// <summary>
        /// Converts a control-space pointer into the pixel space of the frame on screen.
        /// </summary>
        /// <param name="X">Pointer X in control pixels.</param>
        /// <param name="Y">Pointer Y in control pixels.</param>
        /// <param name="FrameX">Output X in the frame's pixel space.</param>
        /// <param name="FrameY">Output Y in the frame's pixel space.</param>
        /// <returns>False when the pointer is in the letterbox, outside the picture.</returns>
        private bool TryMapViewportPointToPresentedFrame
            (
            double X,
            double Y,
            out float FrameX,
            out float FrameY
            )
        {
            FrameX = (float)X;
            FrameY = (float)Y;
            if (!IsPresentedFrameFittedForCurrentViewport())
                return true;

            if (!_PresentedFrameDestRect.Contains(new Point(X, Y)))
                return false;

            double ScaleX = _PresentedFrameSourceSize.Width / _PresentedFrameDestRect.Width;
            double ScaleY = _PresentedFrameSourceSize.Height / _PresentedFrameDestRect.Height;
            FrameX = (float)((X - _PresentedFrameDestRect.X) * ScaleX);
            FrameY = (float)((Y - _PresentedFrameDestRect.Y) * ScaleY);
            return true;
        }

        /// <summary>
        /// Converts a point in the on-screen frame's pixel space into control pixels.
        /// </summary>
        /// <param name="FrameX">X in the frame's pixel space.</param>
        /// <param name="FrameY">Y in the frame's pixel space.</param>
        /// <param name="ViewX">Output X in control pixels.</param>
        /// <param name="ViewY">Output Y in control pixels.</param>
        private void MapPresentedFramePointToViewport
            (
            float FrameX,
            float FrameY,
            out float ViewX,
            out float ViewY
            )
        {
            if (!IsPresentedFrameFittedForCurrentViewport())
            {
                ViewX = FrameX;
                ViewY = FrameY;
                return;
            }

            double ScaleX = _PresentedFrameDestRect.Width / _PresentedFrameSourceSize.Width;
            double ScaleY = _PresentedFrameDestRect.Height / _PresentedFrameSourceSize.Height;
            ViewX = (float)(_PresentedFrameDestRect.X + (FrameX * ScaleX));
            ViewY = (float)(_PresentedFrameDestRect.Y + (FrameY * ScaleY));
        }

        /// <summary>
        /// Rebuilds the surface mesh and pre-renders the active view on a worker thread.
        /// </summary>
        /// <returns>True when an existing cached frame was reused without re-rendering.</returns>
        public async Task<bool> PrepareViewAsync
            (
            IProgress<int>? Progress = null,
            ViewMode? TargetMode = null
            )
        {
            Progress?.Report(0);
            RenderSnapshot Snapshot = CaptureRenderSnapshot(TargetMode);
            if (Snapshot.Width <= 0 || Snapshot.Height <= 0)
            {
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                return false;
            }

            string CacheKey = BuildFrameCacheKey(
                Snapshot.Width,
                Snapshot.Height,
                Snapshot.ViewMode,
                Snapshot);
            FieldContentView ContentView = ResolveContentView(Snapshot.Project, Snapshot.ContentView, Snapshot.ViewMode);
            if (ContentView == FieldContentView.Haul && Snapshot.ViewMode == ViewMode.TwoD)
            {
                await RunOnUiThreadAsync(() =>
                {
                    Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                    InvalidateVisual();
                });
                return false;
            }

            if (!Snapshot.ApplyInitial3DCameraFit
                && HasCachedFrame(Snapshot.ViewMode, ContentView, CacheKey, Snapshot.Width, Snapshot.Height, Snapshot.Display))
            {
                if (ImportDiagnosticsLog.ShouldLog() && IsHaulThreeDRenderSnapshot(Snapshot))
                {
                    ImportDiagnosticsLog.WriteHaulThreeDSurface(
                        "PrepareCacheHit",
                        $"pin={Snapshot.HaulThreeDRouteScrubIndex} liveScrub={Snapshot.HaulRouteScrubIndex} " +
                        $"committed={_CommittedHaulThreeDRouteScrubIndex} surfaceDirty={_SurfaceDirty} " +
                        $"sampleWidth={_Surface.SampleWidth} key={CacheKey}");
                }

                await RunOnUiThreadAsync(() =>
                {
                    Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                    TryPresentCachedFrame();
                    InvalidateVisual();
                });
                return true;
            }

            Progress?.Report(PROGRESS_PREPARE_START_PERCENT);
            bool HasSurvey = Snapshot.Project?.HasSurvey ?? false;
            ClearPresentedFrameReference();
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            {
                CancelBackgroundPrewarm();
                InvalidateFrameCaches();
            }
            else
            {
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                {
                    CancelBackgroundPrewarm();
                    InvalidateFrameCaches();
                });
            }

            InvalidateVisual();

            PreparedFrameBuild? Build = null;
            await Task.Run(() =>
            {
                Build = RenderPreparedFrameSnapshot(Snapshot, Progress);
            }).ConfigureAwait(false);

            await RunOnUiThreadAsync(() =>
            {
                if (Snapshot.ApplyInitial3DCameraFit && (Snapshot.Project != null))
                {
                    Camera3DState Camera = Snapshot.Project.ViewerState.Camera3D;
                    OrbitHeadingDeg = Camera.OrbitHeadingDeg;
                    OrbitPitchDeg = Camera.OrbitPitchDeg;
                    OrbitDistanceM = Camera.DistanceM;
                    OrbitCentreLatitude = Camera.OrbitCentreLat;
                    OrbitCentreLongitude = Camera.OrbitCentreLon;
                }

                if (!HasSurvey)
                {
                    _PresentedFrame = null;
                }
                else if (Build != null)
                {
                    FieldContentView PresentContentView = ResolveContentView(
                        Build.Snapshot.Project,
                        Build.Snapshot.ContentView,
                        Build.Snapshot.ViewMode);
                    MaterializeCachedLayerBitmaps(
                        Build.Snapshot.ViewMode,
                        PresentContentView,
                        Build.CacheKey,
                        Build.Snapshot.Width,
                        Build.Snapshot.Height);
                    TryPresentCachedFrameForKey(
                        Build.Snapshot.ViewMode,
                        PresentContentView,
                        Build.CacheKey,
                        Build.Snapshot.Width,
                        Build.Snapshot.Height,
                        Build.Snapshot);
                }
                else
                {
                    RenderSnapshot PresentSnapshot = CaptureRenderSnapshot(Snapshot.ViewMode);
                    FieldContentView PresentContentView = ResolveContentView(
                        PresentSnapshot.Project,
                        PresentSnapshot.ContentView,
                        PresentSnapshot.ViewMode);
                    string PresentCacheKey = BuildFrameCacheKey(
                        PresentSnapshot.Width,
                        PresentSnapshot.Height,
                        PresentSnapshot.ViewMode,
                        PresentSnapshot);
                    MaterializeCachedLayerBitmaps(
                        PresentSnapshot.ViewMode,
                        PresentContentView,
                        PresentCacheKey,
                        PresentSnapshot.Width,
                        PresentSnapshot.Height);
                    TryPresentCachedFrame();
                }

                InvalidateVisual();
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);

                if (HasSurvey)
                    ScheduleUnifiedBackgroundPrewarm(Snapshot);
            });

            return false;
        }

        /// <summary>
        /// Progressive prepare for import: surface, quick preview frame, then full-quality finish.
        /// </summary>
        /// <param name="Progress">Optional 0–100 progress reporter.</param>
        /// <param name="OnEarlyDisplayReady">Called on the UI thread once a preview frame is available.</param>
        /// <param name="TargetMode">Target view mode; defaults to the bound view mode.</param>
        public async Task PrepareViewProgressiveAsync
            (
            IProgress<int>? Progress = null,
            Action? OnEarlyDisplayReady = null,
            ViewMode? TargetMode = null
            )
        {
            ImportDiagnosticsLog.Write("Prepare", "START", $"targetMode={TargetMode?.ToString() ?? ViewMode.ToString()}");
            Progress?.Report(0);
            RenderSnapshot Snapshot = CaptureRenderSnapshot(TargetMode);
            ImportDiagnosticsLog.WriteViewport("PrepareSnapshot", Snapshot.Width, Snapshot.Height, $"mode={Snapshot.ViewMode}");
            if ((Snapshot.Width <= 0) || (Snapshot.Height <= 0))
            {
                ImportDiagnosticsLog.Write("Prepare", "SKIP", "invalid dimensions");
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                OnEarlyDisplayReady?.Invoke();
                return;
            }

            FieldContentView ContentView = ResolveContentView(Snapshot.Project, Snapshot.ContentView, Snapshot.ViewMode);
            string CacheKey = BuildFrameCacheKey(
                Snapshot.Width,
                Snapshot.Height,
                Snapshot.ViewMode,
                Snapshot);
            if (HasCachedFrame(Snapshot.ViewMode, ContentView, CacheKey, Snapshot.Width, Snapshot.Height, Snapshot.Display))
            {
                ImportDiagnosticsLog.Write("Prepare", "CacheHit", CacheKey);
                await RunOnUiThreadAsync(() =>
                {
                    MaterializeCachedLayerBitmaps(
                        Snapshot.ViewMode,
                        ContentView,
                        CacheKey,
                        Snapshot.Width,
                        Snapshot.Height);
                    Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                    TryPresentCachedFrame();
                    InvalidateVisual();
                    OnEarlyDisplayReady?.Invoke();
                });
                return;
            }

            CancelBackgroundPrewarm();
            Progress?.Report(PROGRESS_INITIAL_FIT_PERCENT);
            ImportViewerHandoffTelemetry.Recorder.Record(ImportViewerHandoffEventKind.SurfaceBuildStarted);
            ImportDiagnosticsLog.Write("Prepare", "SurfaceBuild START");
            using (ImportDiagnosticsLog.Time("Prepare", "SurfaceBuild"))
            {
                await Task.Run(() =>
                {
                    Progress?.Report(PROGRESS_PREPARE_START_PERCENT);
                    FieldSurfaceSampler BuildSurface = new FieldSurfaceSampler();
                    BuildSurface.BuildFromProject(
                        Snapshot.Project,
                        Progress: ProgressMapper.Subrange(Progress, PROGRESS_PROGRESSIVE_SURFACE_START_PERCENT, PROGRESS_PROGRESSIVE_SURFACE_END_PERCENT));
                    TryCommitIsolatedSurface(BuildSurface, 5000);
                }).ConfigureAwait(true);
            }

            RenderSnapshot PreviewSnapshot = Snapshot;
            FieldContentView PreviewContentView = ContentView;
            string PreviewCacheKey = CacheKey;
            await RunOnUiThreadAsync(() =>
            {
                PreviewSnapshot = CaptureRenderSnapshot(TargetMode);
                PreviewContentView = ResolveContentView(PreviewSnapshot.Project, PreviewSnapshot.ContentView);
                PreviewCacheKey = BuildFrameCacheKey(
                    PreviewSnapshot.Width,
                    PreviewSnapshot.Height,
                    PreviewSnapshot.ViewMode,
                    PreviewSnapshot);
                ImportDiagnosticsLog.WriteViewport(
                    "PreparePreviewSnapshot",
                    PreviewSnapshot.Width,
                    PreviewSnapshot.Height,
                    $"key={PreviewCacheKey}");
            }).ConfigureAwait(true);

            ImportDiagnosticsLog.Write("Prepare", "PreviewBuild START", PreviewCacheKey);
            using (ImportDiagnosticsLog.Time("Prepare", "PreviewBuild", PreviewCacheKey))
            {
                await Task.Run(() =>
            {
                RenderedFramePacket? PreviewPacket = BuildAndStoreFrame(
                    PreviewSnapshot,
                    ProgressMapper.Subrange(Progress, PROGRESS_PROGRESSIVE_PREVIEW_START_PERCENT, PROGRESS_PROGRESSIVE_PREVIEW_END_PERCENT),
                    CommitTimeoutMs: 5000,
                    ConfigureBuildSurface: BuildSurface =>
                    {
                        if (PreviewSnapshot.Display == null)
                            return;

                        BuildSurface.PrewarmDisplayCaches(
                            PreviewContentView,
                            PreviewSnapshot.Display,
                            ProgressMapper.Subrange(Progress, PROGRESS_PROGRESSIVE_PREWARM_START_PERCENT, PROGRESS_PROGRESSIVE_PREWARM_END_PERCENT),
                            PlanViewColorMapBuilder.PreviewSupersampleFactor,
                            IncludeContours: false);
                    });
                if (PreviewPacket.HasValue)
                {
                    ImportViewerHandoffTelemetry.Recorder.Record(
                        ImportViewerHandoffEventKind.PreviewFrameStored,
                        PreviewCacheKey,
                        PreviewSnapshot.Width,
                        PreviewSnapshot.Height);
                }
            }).ConfigureAwait(true);
            }

            await RunOnUiThreadAsync(() =>
            {
                ImportDiagnosticsLog.Write("Prepare", "PreviewMaterialize UI");
                MaterializeCachedLayerBitmaps(
                    PreviewSnapshot.ViewMode,
                    PreviewContentView,
                    PreviewCacheKey,
                    PreviewSnapshot.Width,
                    PreviewSnapshot.Height);
                ImportViewerHandoffTelemetry.Recorder.Record(
                    ImportViewerHandoffEventKind.PreviewMaterialized,
                    PreviewCacheKey,
                    PreviewSnapshot.Width,
                    PreviewSnapshot.Height);
                OnEarlyDisplayReady?.Invoke();
                TryPresentCachedFrame();
                InvalidateVisual();
            }).ConfigureAwait(true);

            ImportDiagnosticsLog.Write("Prepare", "FullQualityBuild START", PreviewCacheKey);
            using (ImportDiagnosticsLog.Time("Prepare", "FullQualityBuild", PreviewCacheKey))
            {
                await Task.Run(() =>
            {
                BuildAndStoreFrame(
                    PreviewSnapshot,
                    ProgressMapper.Subrange(Progress, PROGRESS_PROGRESSIVE_FULL_START_PERCENT, PROGRESS_PROGRESSIVE_FULL_END_PERCENT),
                    CommitTimeoutMs: 5000,
                    ConfigureBuildSurface: BuildSurface =>
                    {
                        if (PreviewSnapshot.Display == null)
                            return;

                        if (PreviewSnapshot.Project?.HasDesign ?? false)
                        {
                            BuildSurface.PrewarmDisplayCaches(
                                FieldContentView.Existing,
                                PreviewSnapshot.Display,
                                ProgressMapper.Subrange(Progress, PROGRESS_PROGRESSIVE_UPGRADE_START_PERCENT, PROGRESS_PROGRESSIVE_UPGRADE_END_PERCENT));
                        }

                        BuildSurface.UpgradeDisplayCacheQuality(
                            PreviewContentView,
                            PreviewSnapshot.Display,
                            ProgressMapper.Subrange(Progress, PROGRESS_PROGRESSIVE_QUALITY_START_PERCENT, PROGRESS_PROGRESSIVE_QUALITY_END_PERCENT),
                            PreviewSnapshot.Project);
                    });
            }).ConfigureAwait(true);
            }

            await RunOnUiThreadAsync(() =>
            {
                ImportDiagnosticsLog.Write("Prepare", "FullQualityMaterialize UI");
                MaterializeCachedLayerBitmaps(
                    PreviewSnapshot.ViewMode,
                    PreviewContentView,
                    PreviewCacheKey,
                    PreviewSnapshot.Width,
                    PreviewSnapshot.Height);
                _SurfaceDirty = false;
                Progress?.Report(PROGRESS_PROGRESSIVE_ALMOST_DONE_PERCENT);
                TryPresentCachedFrame();
                InvalidateVisual();
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                WriteImportDiagnostics("prepare-complete");
            }).ConfigureAwait(true);
            ImportDiagnosticsLog.Write("Prepare", "END");
        }

        /// <summary>
        /// Queues opposite-mode and alternate content-view prewarm after import handoff completes.
        /// </summary>
        public void ScheduleBackgroundPrewarmForCurrentView
            (
            )
        {
            RenderSnapshot Snapshot = CaptureRenderSnapshot(null);
            if ((Snapshot.Width <= 0) || (Snapshot.Height <= 0) || (Snapshot.Project == null) || !Snapshot.Project.HasSurvey)
                return;

            Avalonia.Threading.Dispatcher.UIThread.Post(
                () => ScheduleUnifiedBackgroundPrewarm(Snapshot),
                Avalonia.Threading.DispatcherPriority.ApplicationIdle);
        }

        /// <summary>
        /// Schedules opposite-mode background prewarm shortly after prepare completes so the next 2D/3D toggle is instant.
        /// Alternate content views (Existing/CutFill) are built on demand because CutFill can hold the prepare lock for many seconds.
        /// </summary>
        private void ScheduleUnifiedBackgroundPrewarm
            (
            RenderSnapshot CompletedSnapshot
            )
        {
            int PrewarmVersion = _BackgroundPrewarm.Generation;
            _ = Task.Run(async () =>
            {
                await Task.Delay(OPPOSITE_MODE_PREWARM_DELAY_MS).ConfigureAwait(false);

                if (PrewarmVersion != _BackgroundPrewarm.Generation)
                    return;

                if (!WaitAtBackgroundPrewarmCheckpoint(PrewarmVersion, "opposite-mode-idle"))
                    return;

                RunOppositeModePrewarmWorker(CompletedSnapshot, PrewarmVersion);
            });
        }

        /// <summary>
        /// Captures render inputs from the UI thread before background preparation.
        /// </summary>
        private RenderSnapshot CaptureRenderSnapshot
            (
            ViewMode? TargetMode
            )
        {
            ProjectDocument? ProjectSource = Project;
            ViewerState? Viewer = ProjectSource?.ViewerState;
            ViewMode Mode = TargetMode ?? Viewer?.ViewMode ?? ViewMode;
            FieldContentView ActiveContentView = Viewer?.FieldContentView ?? ContentView;
            DisplaySettings Display = Viewer?.Display ?? DisplaySettings ?? _Display;
            bool ApplyInitial3DCameraFit = _PendingInitial3DCameraFit && Mode == ViewMode.ThreeD;
            if (ApplyInitial3DCameraFit)
                _PendingInitial3DCameraFit = false;

            (int Width, int Height) Dimensions = GetRenderDimensions();

            return new RenderSnapshot
            {
                Project = ProjectSource,
                ViewMode = Mode,
                ContentView = ActiveContentView,
                Display = Display,
                CentreLatitude = Viewer?.Camera2D.CentreLat ?? CentreLatitude,
                CentreLongitude = Viewer?.Camera2D.CentreLon ?? CentreLongitude,
                ZoomFactor = Viewer?.Camera2D.Zoom ?? ZoomFactor,
                // Control properties are the live interaction state during orbit drags.
                OrbitHeadingDeg = OrbitHeadingDeg,
                OrbitPitchDeg = OrbitPitchDeg,
                OrbitDistanceM = OrbitDistanceM,
                OrbitCentreLatitude = ResolveOrbitCentreLatitude(),
                OrbitCentreLongitude = ResolveOrbitCentreLongitude(),
                Width = Dimensions.Width,
                Height = Dimensions.Height,
                SurfaceDirty = _SurfaceDirty,
                SurfaceSampleWidth = _SurfaceDirty ? 0 : _Surface.SampleWidth,
                ApplyInitial3DCameraFit = ApplyInitial3DCameraFit,
                ToolDataSession = ToolDataSession,
                HaulThreeDRouteScrubIndex = HaulThreeDRouteScrubIndex,
                HaulRouteScrubIndex = HaulRouteScrubIndex,
            };
        }

        /// <summary>
        /// Returns true when the snapshot targets haul content in pinned 3D mode.
        /// </summary>
        /// <param name="Snapshot">Frozen render state captured on the UI thread.</param>
        /// <returns>True when haul 3D overlay rules apply.</returns>
        private static bool IsHaulThreeDRenderSnapshot
            (
            RenderSnapshot Snapshot
            )
        {
            return Snapshot.ContentView == FieldContentView.Haul &&
                   Snapshot.ViewMode == ViewMode.ThreeD &&
                   Snapshot.HaulThreeDRouteScrubIndex >= 0 &&
                   Snapshot.Project?.HaulData != null;
        }

        /// <summary>
        /// Returns the committed shared surface when haul 3D already built the pinned scrub index.
        /// </summary>
        /// <param name="Snapshot">Frozen render state captured on the UI thread.</param>
        /// <param name="DisplaySurface">Committed viewer surface with leveled haul elevations.</param>
        /// <returns>True when the shared surface matches the pinned haul 3D scrub index.</returns>
        private bool TryGetHaulThreeDCommittedSharedSurface
            (
            RenderSnapshot Snapshot,
            out FieldSurfaceSampler DisplaySurface
            )
        {
            DisplaySurface = null!;
            if (!IsHaulThreeDRenderSnapshot(Snapshot))
                return false;

            if (ViewerFrameCacheKey.NeedsSurfaceRebuild(Snapshot.SurfaceDirty, Snapshot.SurfaceSampleWidth))
            {
                HaulThreeDInstrumentation.LogCommittedSurfaceReuseRejected(
                    "surfaceDirty",
                    $"pin={Snapshot.HaulThreeDRouteScrubIndex} surfaceDirty={Snapshot.SurfaceDirty} " +
                    $"sampleWidth={Snapshot.SurfaceSampleWidth}");
                return false;
            }

            if (_CommittedHaulThreeDRouteScrubIndex != Snapshot.HaulThreeDRouteScrubIndex)
            {
                HaulThreeDInstrumentation.LogCommittedSurfaceReuseRejected(
                    "pinMismatch",
                    $"pin={Snapshot.HaulThreeDRouteScrubIndex} committed={_CommittedHaulThreeDRouteScrubIndex}");
                return false;
            }

            // intent: background frame builds can wait longer than UI cache reads during commit contention
            if (!Monitor.TryEnter(_PrepareLock, ViewerPrepareLock.BackgroundFrameBuildAcquireTimeoutMs))
            {
                HaulThreeDInstrumentation.LogCommittedSurfaceReuseRejected(
                    "prepareLockTimeout",
                    $"pin={Snapshot.HaulThreeDRouteScrubIndex} committed={_CommittedHaulThreeDRouteScrubIndex} " +
                    $"timeoutMs={ViewerPrepareLock.BackgroundFrameBuildAcquireTimeoutMs}");
                return false;
            }

            try
            {
                if (_Surface.SampleWidth <= 0 || !_Surface.HaulLeveledIsBuilt)
                {
                    HaulThreeDInstrumentation.LogCommittedSurfaceReuseRejected(
                        "haulChannelMissing",
                        $"pin={Snapshot.HaulThreeDRouteScrubIndex} sampleWidth={_Surface.SampleWidth} " +
                        $"haulBuilt={_Surface.HaulLeveledIsBuilt}");
                    return false;
                }

                DisplaySurface = _Surface;
                if (ImportDiagnosticsLog.ShouldLog())
                {
                    ImportDiagnosticsLog.WriteHaulThreeDSurface(
                        "CommittedSurfaceReuse",
                        $"pin={Snapshot.HaulThreeDRouteScrubIndex} committed={_CommittedHaulThreeDRouteScrubIndex} " +
                        $"surfaceDirty={Snapshot.SurfaceDirty} sampleWidth={_Surface.SampleWidth}");
                }

                return true;
            }
            finally
            {
                Monitor.Exit(_PrepareLock);
            }
        }

        /// <summary>
        /// Clears cached haul contour polylines when contours are toggled on after haul channel build.
        /// </summary>
        private void TryInvalidateHaulContourCacheUnderPrepareLock
            (
            )
        {
            if (!Monitor.TryEnter(_PrepareLock, ViewerPrepareLock.UiAcquireTimeoutMs))
                return;

            try
            {
                if (_Surface.SampleWidth > 0)
                    _Surface.InvalidateContourCacheForView(FieldContentView.Haul);
            }
            finally
            {
                Monitor.Exit(_PrepareLock);
            }
        }

        /// <summary>
        /// Returns true when display caches required for the frame view mode are warm on a sampler.
        /// </summary>
        /// <param name="Sampler">Surface sampler holding display caches.</param>
        /// <param name="ContentView">Active scalar field view.</param>
        /// <param name="Display">Display toggles controlling which caches are required.</param>
        /// <param name="Mode">Target 2D or 3D view mode.</param>
        /// <param name="UseMonolithicThreeD">True when 3D uses the single-pass monolithic renderer.</param>
        /// <param name="Project">Project used to suppress contours on near-flat proposed designs.</param>
        /// <returns>True when required decoration caches are ready.</returns>
        private static bool AreDisplayCachesWarmForFrame
            (
            FieldSurfaceSampler Sampler,
            FieldContentView ContentView,
            DisplaySettings Display,
            ViewMode Mode,
            bool UseMonolithicThreeD,
            ProjectDocument? Project
            )
        {
            if (Mode == ViewMode.ThreeD && UseMonolithicThreeD)
            {
                return Sampler.AreThreeDMonolithicDisplayCachesWarm(ContentView, Display, Project);
            }

            return Sampler.AreDisplayCachesWarm(ContentView, Display, Project: Project);
        }

        /// <summary>
        /// Precomputes display caches required for the frame view mode on a sampler.
        /// </summary>
        /// <param name="Sampler">Surface sampler receiving display caches.</param>
        /// <param name="ContentView">Active scalar field view.</param>
        /// <param name="Display">Display toggles controlling which caches to warm.</param>
        /// <param name="Mode">Target 2D or 3D view mode.</param>
        /// <param name="UseMonolithicThreeD">True when 3D uses the single-pass monolithic renderer.</param>
        /// <param name="Progress">Optional 0–100 progress reporter.</param>
        /// <param name="Project">Project used to suppress contours on near-flat proposed designs.</param>
        private static void PrewarmDisplayCachesForFrame
            (
            FieldSurfaceSampler Sampler,
            FieldContentView ContentView,
            DisplaySettings Display,
            ViewMode Mode,
            bool UseMonolithicThreeD,
            IProgress<int>? Progress,
            ProjectDocument? Project
            )
        {
            if (Mode == ViewMode.ThreeD && UseMonolithicThreeD)
            {
                Sampler.PrewarmThreeDMonolithicDisplayCaches(ContentView, Display, Progress, Project);
                return;
            }

            Sampler.PrewarmDisplayCaches(ContentView, Display, Progress, Project: Project);
        }

        /// <summary>
        /// Prewarms haul 3D display caches on a surface sampler with a built haul-leveled channel.
        /// </summary>
        /// <param name="Snapshot">Frozen render state captured on the UI thread.</param>
        /// <param name="Sampler">Surface sampler receiving cache prewarm.</param>
        /// <param name="SurfaceRebuilt">True when the elevation mesh was rebuilt before this build.</param>
        /// <param name="Progress">Optional 0–100 progress reporter.</param>
        /// <param name="DisplayCachesUpdated">True when display caches were rebuilt on the sampler.</param>
        private void ApplyHaulThreeDDisplayCaches
            (
            RenderSnapshot Snapshot,
            FieldSurfaceSampler Sampler,
            bool SurfaceRebuilt,
            IProgress<int>? Progress,
            out bool DisplayCachesUpdated
            )
        {
            DisplayCachesUpdated = false;
            if (!IsHaulThreeDRenderSnapshot(Snapshot))
                return;

            ProjectDocument Project = Snapshot.Project!;
            DisplaySettings Display = Snapshot.Display ?? _Display;
            IProgress<int>? PrewarmProgress = SurfaceRebuilt
                ? ProgressMapper.Subrange(Progress, PROGRESS_PREWARM_START_WITH_SURFACE_PERCENT, PROGRESS_PREWARM_END_WITH_SURFACE_PERCENT)
                : ProgressMapper.Subrange(Progress, PROGRESS_PREWARM_START_PERCENT, PROGRESS_PREWARM_END_PERCENT);
            if (Snapshot.ViewMode == ViewMode.ThreeD)
            {
                // 3D mesh shading needs hillshade factors; skip slow plan-view colour/contour prewarm.
                if (Display.Hillshade)
                {
                    Progress?.Report(SurfaceRebuilt ? PROGRESS_PREWARM_START_WITH_SURFACE_PERCENT : PROGRESS_PREWARM_START_PERCENT + 3);
                    Sampler.PrewarmMeshHillshadeCache(FieldContentView.Haul, PrewarmProgress);
                    DisplayCachesUpdated = true;
                }
                else if (SurfaceRebuilt)
                {
                    Progress?.Report(PROGRESS_PREWARM_END_WITH_SURFACE_PERCENT);
                }
            }
            else if (!Sampler.AreDisplayCachesWarm(FieldContentView.Haul, Display, Project: Project))
            {
                Progress?.Report(SurfaceRebuilt ? PROGRESS_PREWARM_START_WITH_SURFACE_PERCENT : PROGRESS_PREWARM_START_PERCENT + 3);
                Sampler.PrewarmDisplayCaches(FieldContentView.Haul, Display, PrewarmProgress, Project: Project);
                DisplayCachesUpdated = true;
            }
        }

        /// <summary>
        /// Builds the dedicated haul-leveled channel once per 3D entry and prewarms haul 3D display caches.
        /// </summary>
        /// <param name="Snapshot">Frozen render state captured on the UI thread.</param>
        /// <param name="Sampler">Isolated surface sampler under construction.</param>
        /// <param name="Progress">Optional 0–100 progress reporter.</param>
        /// <param name="DisplayCachesUpdated">True when display caches were rebuilt on the sampler.</param>
        /// <returns>True when the haul-leveled channel was built on the sampler.</returns>
        private bool ApplyHaulThreeDBuildSurface
            (
            RenderSnapshot Snapshot,
            FieldSurfaceSampler Sampler,
            IProgress<int>? Progress,
            out bool DisplayCachesUpdated
            )
        {
            DisplayCachesUpdated = false;
            if (!IsHaulThreeDRenderSnapshot(Snapshot))
                return false;

            ProjectDocument Project = Snapshot.Project!;
            HaulData HaulData = Project.HaulData!;
            int RouteScrubIndex = Snapshot.HaulThreeDRouteScrubIndex;
            bool SurfaceRebuilt = ViewerFrameCacheKey.NeedsSurfaceRebuild(
                Snapshot.SurfaceDirty,
                Snapshot.SurfaceSampleWidth);
            // intent: one haul 3D surface per pinned index; rebuild only when pin changes or channel missing
            bool NeedsHaulBuild = SurfaceRebuilt ||
                                  _CommittedHaulThreeDRouteScrubIndex != RouteScrubIndex ||
                                  !Sampler.HaulLeveledIsBuilt;
            if (!Sampler.HaulLeveledIsBuilt &&
                !SurfaceRebuilt &&
                _CommittedHaulThreeDRouteScrubIndex == RouteScrubIndex &&
                TryCopySharedSurfaceScalars(Sampler, ViewerPrepareLock.BackgroundFrameBuildAcquireTimeoutMs) &&
                Sampler.HaulLeveledIsBuilt)
            {
                // intent: lock contention during commit must not trigger a second full haul overlay build
                NeedsHaulBuild = false;
            }
            bool HaulChannelBuilt = false;
            HaulThreeDOverlayDiagnosticsCollector? OverlayDiagnosticsCollector = null;
            if (ImportDiagnosticsLog.ShouldLog())
            {
                ImportDiagnosticsLog.WriteHaulThreeDSurface(
                    "ApplyBuildSurface.Start",
                    $"pin={RouteScrubIndex} committed={_CommittedHaulThreeDRouteScrubIndex} " +
                    $"surfaceRebuilt={SurfaceRebuilt} needsBuild={NeedsHaulBuild} " +
                    $"surfaceDirty={Snapshot.SurfaceDirty} sampleWidth={Snapshot.SurfaceSampleWidth}");
                if (NeedsHaulBuild)
                    OverlayDiagnosticsCollector = new HaulThreeDOverlayDiagnosticsCollector();
            }

            if (NeedsHaulBuild)
            {
                if (OverlayDiagnosticsCollector != null)
                    OverlayDiagnosticsCollector.Begin(Sampler);

                HaulSurfaceBuilder.BuildHaulLeveledChannelForScrubIndex(
                    HaulData,
                    Project,
                    RouteScrubIndex,
                    Sampler,
                    OverlayDiagnosticsCollector);
                Project.TopoGeometryDirty.MarkHaulDirty();
                HaulChannelBuilt = true;
                DisplayCachesUpdated = true;
                TestHaulThreeDBuildCount++;

                if (OverlayDiagnosticsCollector != null)
                {
                    HaulThreeDOverlayDiagnosticsSnapshot OverlaySnapshot =
                        HaulThreeDOverlayDiagnostics.CompleteCapture(
                            OverlayDiagnosticsCollector,
                            HaulData,
                            Project,
                            RouteScrubIndex,
                            Sampler);
                    ImportDiagnosticsLog.WriteHaulThreeDOverlay(OverlaySnapshot);
                }

                HaulThreeDInstrumentation.LogScalarChannelHealth(
                    "ApplyBuildSurface.Built",
                    Sampler,
                    RouteScrubIndex);
            }
            else if (ImportDiagnosticsLog.ShouldLog())
            {
                ImportDiagnosticsLog.WriteHaulThreeDSurface(
                    "ApplyBuildSurface.Skipped",
                    $"pin={RouteScrubIndex} committed={_CommittedHaulThreeDRouteScrubIndex}");
                HaulThreeDInstrumentation.LogScalarChannelHealth(
                    "ApplyBuildSurface.Skipped",
                    Sampler,
                    RouteScrubIndex);
            }

            ApplyHaulThreeDDisplayCaches(
                Snapshot,
                Sampler,
                SurfaceRebuilt,
                Progress,
                out bool DisplayCachesPrewarmed);
            DisplayCachesUpdated |= DisplayCachesPrewarmed;

            return HaulChannelBuilt;
        }

        /// <summary>
        /// Rebuilds the elevation mesh, commits frame packets, and returns the build metadata for UI presentation.
        /// </summary>
        /// <param name="Snapshot">Frozen render state captured on the UI thread.</param>
        /// <param name="Progress">Optional 0–100 progress reporter.</param>
        /// <param name="BackgroundPrewarmGeneration">Optional background prewarm generation gate.</param>
        /// <returns>Committed build metadata when a frame was stored; otherwise null.</returns>
        private PreparedFrameBuild? RenderPreparedFrameSnapshot
            (
            RenderSnapshot Snapshot,
            IProgress<int>? Progress = null,
            int? BackgroundPrewarmGeneration = null
            )
        {
            const int WorkerCommitTimeoutMs = 5000;

            PreparedFrameBuild? Build = BuildFramePacketsOffLock(
                Snapshot,
                Progress,
                BackgroundPrewarmGeneration,
                ConfigureBuildSurface: null);
            if (Build == null)
                return null;

            if (!TryCommitPreparedFrameBuild(Build, WorkerCommitTimeoutMs))
                return null;

            Progress?.Report(PROGRESS_PROGRESSIVE_ALMOST_DONE_PERCENT);
            return Build;
        }

        /// <summary>
        /// Returns a snapshot copy with orbit camera fields taken from project viewer state.
        /// </summary>
        static private RenderSnapshot WithOrbitCamera
            (
            RenderSnapshot Source,
            Camera3DState Camera
            )
        {
            return new RenderSnapshot
            {
                Project = Source.Project,
                ViewMode = Source.ViewMode,
                ContentView = Source.ContentView,
                Display = Source.Display,
                CentreLatitude = Source.CentreLatitude,
                CentreLongitude = Source.CentreLongitude,
                ZoomFactor = Source.ZoomFactor,
                OrbitHeadingDeg = Camera.OrbitHeadingDeg,
                OrbitPitchDeg = Camera.OrbitPitchDeg,
                OrbitDistanceM = Camera.DistanceM,
                OrbitCentreLatitude = Camera.OrbitCentreLat,
                OrbitCentreLongitude = Camera.OrbitCentreLon,
                Width = Source.Width,
                Height = Source.Height,
                SurfaceDirty = Source.SurfaceDirty,
                SurfaceSampleWidth = Source.SurfaceSampleWidth,
                ApplyInitial3DCameraFit = false,
                ToolDataSession = Source.ToolDataSession,
                HaulThreeDRouteScrubIndex = Source.HaulThreeDRouteScrubIndex,
            };
        }

        /// <summary>
        /// Discards cached 2D and 3D frame bitmaps.
        /// </summary>
        private void InvalidateFrameCaches
            (
            )
        {
            DismissViewportResizeProgress();
            _BackgroundPrewarm.Invalidate("frame-cache-invalidate");
            ClearPresentedFrameReference();
            ReleaseFrameCacheArray(_FrameCaches2D, _FramePixelCaches2D, _FrameCacheKeys2D, _FrameSatelliteGenerations2D, _FrameSatelliteTilesComplete2D);
            ReleaseTopoFrameCacheArray(_FrameTopoCaches2D, _FrameTopoPixelCaches2D);
            ReleaseTopoFrameCacheArray(_FrameDecorationsCaches2D, _FrameDecorationsPixelCaches2D);
            ReleaseTopoFrameCacheArray(_FrameMonolithicCaches2D, _FrameMonolithicPixelCaches2D);
            ReleaseFrameCacheArray(_FrameCaches3D, _FramePixelCaches3D, _FrameCacheKeys3D, _FrameSatelliteGenerations3D, _FrameSatelliteTilesComplete3D);
            ReleaseTopoFrameCacheArray(_FrameTopoCaches3D, _FrameTopoPixelCaches3D);
            ReleaseTopoFrameCacheArray(_FrameDecorationsCaches3D, _FrameDecorationsPixelCaches3D);
            ReleaseTopoFrameCacheArray(_FrameMonolithicCaches3D, _FrameMonolithicPixelCaches3D);
            _Stale2DMonolithicFrame = null;
            _Stale3DMonolithicFrame = null;
            _LastSuccessful3DCacheKey = "";
            ClearPresentedFrameCamera();
            Interlocked.Increment(ref _Interactive3DRenderGeneration);
            Interlocked.Increment(ref _Interactive2DRenderGeneration);
            _PendingInteractive2DSnapshot = null;
            _PendingInteractive2DCacheKey = "";
            _PendingInteractive3DSnapshot = null;
            _PendingInteractive3DCacheKey = "";
            _InFlightInteractive2DCacheKey = "";
            _InFlightInteractive3DCacheKey = "";
            _LastSuccessful2DCacheKey = "";
            StopInteractiveViewRefreshTimer();
        }

        /// <summary>
        /// Drops the displayed frame reference before cache slots are recycled.
        /// </summary>
        private void ClearPresentedFrameReference
            (
            )
        {
            _PresentedFrame = null;
        }

        /// <summary>
        /// Records the camera used to build the frame currently on screen.
        /// </summary>
        /// <param name="Source">Render snapshot captured when the frame was presented.</param>
        private void RememberPresentedFrameCamera
            (
            RenderSnapshot Source
            )
        {
            _PresentedFrameCameraSnapshot = new RenderSnapshot
            {
                ViewMode = Source.ViewMode,
                CentreLatitude = Source.CentreLatitude,
                CentreLongitude = Source.CentreLongitude,
                ZoomFactor = Source.ZoomFactor,
                OrbitHeadingDeg = Source.OrbitHeadingDeg,
                OrbitPitchDeg = Source.OrbitPitchDeg,
                OrbitDistanceM = Source.OrbitDistanceM,
                OrbitCentreLatitude = Source.OrbitCentreLatitude,
                OrbitCentreLongitude = Source.OrbitCentreLongitude,
            };
        }

        /// <summary>
        /// Clears the stored presented-frame camera when caches are invalidated.
        /// </summary>
        private void ClearPresentedFrameCamera
            (
            )
        {
            _PresentedFrameCameraSnapshot = null;
            _PresentedViewIdentity = "";
        }

        /// <summary>
        /// Records the view identity of the frame now on screen, ignoring pixel size.
        /// </summary>
        /// <param name="Width">Frame width in pixels.</param>
        /// <param name="Height">Frame height in pixels.</param>
        /// <param name="Mode">View mode the frame was built for.</param>
        /// <param name="Snapshot">Camera and display state captured with the frame.</param>
        private void RememberPresentedViewIdentity
            (
            int Width,
            int Height,
            ViewMode Mode,
            RenderSnapshot Snapshot
            )
        {
            _PresentedViewIdentity = ViewerFrameCacheKey.BuildViewIdentity(
                CreateViewerFrameState(Width, Height, Mode, Snapshot));
        }

        /// <summary>
        /// Draws the current field picture when only the viewport size changed.
        /// </summary>
        /// <param name="Context">Drawing context for the control.</param>
        /// <param name="Width">Viewport width in pixels.</param>
        /// <param name="Height">Viewport height in pixels.</param>
        /// <param name="Snapshot">Current camera and display state.</param>
        /// <returns>True when the existing picture was drawn and no frame rebuild is required.</returns>
        private bool TryReuseFrameWhenGeometryUnchanged
            (
            DrawingContext Context,
            int Width,
            int Height,
            RenderSnapshot Snapshot
            )
        {
            WriteableBitmap? Frame = _PresentedFrame;
            if ((Frame == null) || string.IsNullOrEmpty(_PresentedViewIdentity))
                return false;

            string Identity = ViewerFrameCacheKey.BuildViewIdentity(
                CreateViewerFrameState(Width, Height, ViewMode, Snapshot));
            if (!string.Equals(Identity, _PresentedViewIdentity, StringComparison.Ordinal))
                return false;

            // Same pixel size with a cache miss means the picture itself is stale, so a rebuild is still required.
            if ((Frame.PixelSize.Width == Width) && (Frame.PixelSize.Height == Height))
                return false;

            DrawPresentedFrameFitted(Context, Frame, Width, Height);
            if (ViewMode == ViewMode.ThreeD)
                DrawViewCubeOverlay(Context, Width, Height);

            return true;
        }

        /// <summary>
        /// Clears rendered frame caches for one view mode when new satellite tiles arrive.
        /// Does not evict downloaded tiles from <see cref="SatelliteTileService"/>.
        /// </summary>
        /// <param name="Mode">View mode whose composited frames should be rebuilt.</param>
        private void InvalidateSatelliteBaseFrameCaches
            (
            ViewMode Mode
            )
        {
            if (!TryEnterPrepareLockOnUi(ViewerPrepareLock.UiAcquireTimeoutMs))
                return;

            try
            {
                if (Mode == ViewMode.TwoD)
                {
                    for (int I = 0; I < _FrameCaches2D.Length; I++)
                    {
                        _FrameCaches2D[I] = null;
                        _FramePixelCaches2D[I] = null;
                        _FrameMonolithicCaches2D[I] = null;
                        _FrameMonolithicPixelCaches2D[I] = null;
                        _FrameSatelliteGenerations2D[I] = 0;
                        _FrameSatelliteTilesComplete2D[I] = false;
                    }
                }
                else
                {
                    for (int I = 0; I < _FrameCaches3D.Length; I++)
                    {
                        _FrameCaches3D[I] = null;
                        _FramePixelCaches3D[I] = null;
                        _FrameMonolithicCaches3D[I] = null;
                        _FrameMonolithicPixelCaches3D[I] = null;
                        _FrameSatelliteGenerations3D[I] = 0;
                        _FrameSatelliteTilesComplete3D[I] = false;
                    }
                }
            }
            finally
            {
                Monitor.Exit(_PrepareLock);
            }
        }

        /// <summary>
        /// Disposes cached frame bitmaps and clears their slot metadata.
        /// </summary>
        private static void ReleaseFrameCacheArray
            (
            WriteableBitmap?[] Caches,
            RenderedFramePacket?[] PixelCaches,
            string[] Keys,
            int[] SatelliteGenerations,
            bool[] SatelliteTilesComplete
            )
        {
            for (int I = 0; I < Caches.Length; I++)
            {
                // Do not Dispose() Avalonia bitmaps here: they may still be referenced by an
                // in-flight Render pass. Recycling the slot is enough; GC reclaims unused bitmaps.
                Caches[I] = null;
                PixelCaches[I] = null;
                Keys[I] = "";
                SatelliteGenerations[I] = 0;
                SatelliteTilesComplete[I] = false;
            }
        }

        /// <summary>
        /// Disposes cached topo overlay bitmaps.
        /// </summary>
        private static void ReleaseTopoFrameCacheArray
            (
            WriteableBitmap?[] Caches,
            RenderedFramePacket?[] PixelCaches
            )
        {
            for (int I = 0; I < Caches.Length; I++)
            {
                Caches[I] = null;
                PixelCaches[I] = null;
            }
        }

        /// <summary>
        /// Pre-renders alternate field content views on a background thread.
        /// </summary>
        /// <summary>
        /// Pre-renders uncached alternate content views on the unified prewarm worker.
        /// </summary>
        private void RunAlternateContentViewPrewarmWorker
            (
            RenderSnapshot CompletedSnapshot,
            int PrewarmVersion
            )
        {
            if ((CompletedSnapshot.Project == null) || (CompletedSnapshot.Display == null) || !CompletedSnapshot.Project.HasSurvey)
                return;

            FieldContentView[] AlternateViews = CompletedSnapshot.Project.HasDesign
                ? new[] { FieldContentView.Existing, FieldContentView.Proposed, FieldContentView.CutFill }
                : new[] { FieldContentView.Existing };

            DisplaySettings Display = CompletedSnapshot.Display;
            bool ScheduledRedraw = false;
            foreach (FieldContentView AlternateView in AlternateViews)
            {
                if (AlternateView == CompletedSnapshot.ContentView)
                    continue;

                RenderSnapshot AlternateSnapshot = CloneSnapshotForContentView(CompletedSnapshot, AlternateView);
                string CacheKey = BuildFrameCacheKey(
                    AlternateSnapshot.Width,
                    AlternateSnapshot.Height,
                    AlternateSnapshot.ViewMode,
                    AlternateSnapshot);
                FieldContentView ResolvedView = ResolveContentView(AlternateSnapshot.Project, AlternateView);
                if (HasCachedFrame(
                    AlternateSnapshot.ViewMode,
                    ResolvedView,
                    CacheKey,
                    AlternateSnapshot.Width,
                    AlternateSnapshot.Height,
                    AlternateSnapshot.Display))
                {
                    continue;
                }

                if (!WaitAtBackgroundPrewarmCheckpoint(PrewarmVersion, $"alternate-{AlternateView}-build"))
                    return;

                if (PrewarmVersion != _BackgroundPrewarm.Generation)
                    return;

                BuildAndStoreFrame(
                    AlternateSnapshot,
                    null,
                    PrewarmVersion,
                    CommitTimeoutMs: 5000,
                    ConfigureBuildSurface: BuildSurface =>
                    {
                        BuildSurface.PrewarmDisplayCaches(
                            AlternateView,
                            Display,
                            null,
                            IncludeContours: Display.Contours,
                            Project: AlternateSnapshot.Project);
                    });

                ScheduledRedraw = true;
            }

            if (ScheduledRedraw)
                Avalonia.Threading.Dispatcher.UIThread.Post(InvalidateVisual);
        }

        /// <summary>
        /// Pre-renders the opposite view mode on a background thread so the next toggle is instant.
        /// </summary>
        /// <summary>
        /// Pre-renders the opposite view mode on the unified prewarm worker when needed.
        /// </summary>
        /// <returns>False when the worker should exit due to invalidation.</returns>
        private bool RunOppositeModePrewarmWorker
            (
            RenderSnapshot CompletedSnapshot,
            int PrewarmVersion
            )
        {
            if (CompletedSnapshot.ContentView == FieldContentView.Haul)
            {
                // intent: haul 2D uses prefetched bitmaps; opposite-mode monolithic prewarm only contends for prepare lock
                return true;
            }

            ViewMode OtherMode = CompletedSnapshot.ViewMode == ViewMode.TwoD ? ViewMode.ThreeD : ViewMode.TwoD;
            RenderSnapshot OtherSnapshot = CloneSnapshotForViewMode(CompletedSnapshot, OtherMode);
            if ((OtherSnapshot.Width <= 0) || (OtherSnapshot.Height <= 0))
                return true;

            string CacheKey = BuildFrameCacheKey(
                OtherSnapshot.Width,
                OtherSnapshot.Height,
                OtherMode,
                OtherSnapshot);
            FieldContentView OtherContentView = ResolveContentView(OtherSnapshot.Project, OtherSnapshot.ContentView);
            if (HasCachedFrame(OtherMode, OtherContentView, CacheKey, OtherSnapshot.Width, OtherSnapshot.Height, OtherSnapshot.Display))
                return true;

            if (!WaitAtBackgroundPrewarmCheckpoint(PrewarmVersion, "opposite-mode-build"))
                return false;

            PreparedFrameBuild? Build = RenderPreparedFrameSnapshot(OtherSnapshot, null, PrewarmVersion);
            if (PrewarmVersion != _BackgroundPrewarm.Generation)
                return false;

            if (Build != null)
                Avalonia.Threading.Dispatcher.UIThread.Post(InvalidateVisual);

            return true;
        }

        /// <summary>
        /// Copies a render snapshot with a different view mode.
        /// </summary>
        private static RenderSnapshot CloneSnapshotForViewMode
            (
            RenderSnapshot Source,
            ViewMode Mode
            )
        {
            return new RenderSnapshot
            {
                Project = Source.Project,
                ViewMode = Mode,
                ContentView = Source.ContentView,
                Display = Source.Display,
                CentreLatitude = Source.CentreLatitude,
                CentreLongitude = Source.CentreLongitude,
                ZoomFactor = Source.ZoomFactor,
                OrbitHeadingDeg = Source.OrbitHeadingDeg,
                OrbitPitchDeg = Source.OrbitPitchDeg,
                OrbitDistanceM = Source.OrbitDistanceM,
                OrbitCentreLatitude = Source.OrbitCentreLatitude,
                OrbitCentreLongitude = Source.OrbitCentreLongitude,
                Width = Source.Width,
                Height = Source.Height,
                SurfaceDirty = false,
                SurfaceSampleWidth = Source.SurfaceSampleWidth,
                ApplyInitial3DCameraFit = false,
                ToolDataSession = Source.ToolDataSession,
            };
        }

        /// <summary>
        /// Copies scalar samples from the shared surface under a brief prepare lock.
        /// </summary>
        private bool TryCopySharedSurfaceScalars
            (
            FieldSurfaceSampler Destination,
            int TimeoutMs
            )
        {
            if (!Monitor.TryEnter(_PrepareLock, TimeoutMs))
                return false;

            try
            {
                if (_Surface.SampleWidth <= 0)
                    return false;

                Destination.CopyScalarsFrom(_Surface);
                return true;
            }
            finally
            {
                Monitor.Exit(_PrepareLock);
            }
        }

        /// <summary>
        /// Returns the shared surface when display caches are warm and scalars were not rebuilt.
        /// </summary>
        private bool TryGetWarmSharedDisplaySurface
            (
            RenderSnapshot Snapshot,
            FieldContentView ContentView,
            DisplaySettings Display,
            int TimeoutMs,
            out FieldSurfaceSampler DisplaySurface
            )
        {
            DisplaySurface = null!;
            if (ViewerFrameCacheKey.NeedsSurfaceRebuild(Snapshot.SurfaceDirty, Snapshot.SurfaceSampleWidth))
                return false;

            if (!Monitor.TryEnter(_PrepareLock, TimeoutMs))
                return false;

            try
            {
                if (_Surface.SampleWidth <= 0
                    || !AreDisplayCachesWarmForFrame(
                        _Surface,
                        ContentView,
                        Display,
                        Snapshot.ViewMode,
                        ShouldUseMonolithic3DPath(Display),
                        Snapshot.Project))
                    return false;

                DisplaySurface = _Surface;
                return true;
            }
            finally
            {
                Monitor.Exit(_PrepareLock);
            }
        }

        /// <summary>
        /// Builds elevation samples and display caches on an isolated surface (no prepare lock).
        /// </summary>
        private bool PrepareIsolatedBuildSurface
            (
            RenderSnapshot Snapshot,
            FieldSurfaceSampler BuildSurface,
            IProgress<int>? Progress,
            out RenderSnapshot FrameSnapshot
            )
        {
            FrameSnapshot = Snapshot;
            if ((Snapshot.Project == null) || !Snapshot.Project.HasSurvey)
                return false;

            if (Snapshot.ApplyInitial3DCameraFit)
            {
                Progress?.Report(PROGRESS_INITIAL_FIT_PERCENT);
                Camera3DState Camera = Snapshot.Project.ViewerState.Camera3D;
                OrbitViewFitter.ApplyInitialOrientation(Camera);

                if (ViewerFrameCacheKey.NeedsSurfaceRebuild(Snapshot.SurfaceDirty, Snapshot.SurfaceSampleWidth))
                {
                    BuildSurface.BuildFromProject(
                        Snapshot.Project,
                        Progress: ProgressMapper.Subrange(Progress, PROGRESS_INITIAL_FIT_PERCENT, PROGRESS_INITIAL_FIT_SURFACE_END_PERCENT));
                }
                else if (!TryCopySharedSurfaceScalars(BuildSurface, ViewerPrepareLock.UiAcquireTimeoutMs))
                {
                    BuildSurface.BuildFromProject(Snapshot.Project);
                }

                if (BuildSurface.SampleWidth > 0)
                {
                    OrbitViewFitter.FitToField(
                        Snapshot.Project,
                        BuildSurface,
                        Camera,
                        Snapshot.Display?.VerticalExaggeration ?? DEFAULT_VERTICAL_EXAGGERATION,
                        Snapshot.Width,
                        Snapshot.Height);
                }

                FrameSnapshot = WithOrbitCamera(Snapshot, Camera);
                Progress?.Report(PROGRESS_INITIAL_FIT_COMPLETE_PERCENT);
            }

            bool NeedsSurfaceBuild = ViewerFrameCacheKey.NeedsSurfaceRebuild(
                FrameSnapshot.SurfaceDirty,
                FrameSnapshot.SurfaceSampleWidth);
            if (NeedsSurfaceBuild)
            {
                Progress?.Report(PROGRESS_SURFACE_BUILD_START_PERCENT);
                BuildSurface.BuildFromProject(
                    FrameSnapshot.Project,
                    Progress: ProgressMapper.Subrange(Progress, PROGRESS_SURFACE_BUILD_START_PERCENT, PROGRESS_SURFACE_BUILD_END_PERCENT));
            }
            else if (BuildSurface.SampleWidth <= 0)
            {
                int CopyTimeoutMs = IsHaulThreeDRenderSnapshot(FrameSnapshot)
                    ? ViewerPrepareLock.BackgroundFrameBuildAcquireTimeoutMs
                    : ViewerPrepareLock.UiRenderAcquireTimeoutMs;
                if (!TryCopySharedSurfaceScalars(BuildSurface, CopyTimeoutMs))
                {
                    // Fall back to a fresh build when the prepare lock is busy during view transitions.
                    BuildSurface.BuildFromProject(FrameSnapshot.Project, Progress: Progress);
                }
            }

            return BuildSurface.SampleWidth > 0;
        }

        /// <summary>
        /// Renders frame packets on an isolated surface without touching viewer caches.
        /// </summary>
        private PreparedFrameBuild? BuildFramePacketsOffLock
            (
            RenderSnapshot Snapshot,
            IProgress<int>? Progress = null,
            int? BackgroundPrewarmGeneration = null,
            Action<FieldSurfaceSampler>? ConfigureBuildSurface = null
            )
        {
            if ((Snapshot.Project == null) || !Snapshot.Project.HasSurvey)
                return null;

            if (Snapshot.ContentView == FieldContentView.Haul && Snapshot.ViewMode == ViewMode.TwoD)
            {
                // intent: haul 2D never uses monolithic frame caches; skip worker builds that hold prepare lock
                return null;
            }

            if (BackgroundPrewarmGeneration.HasValue &&
                !WaitAtBackgroundPrewarmCheckpoint(BackgroundPrewarmGeneration.Value, "frame-build-start"))
            {
                return null;
            }

            FieldSurfaceSampler BuildSurface = new FieldSurfaceSampler();
            if (!PrepareIsolatedBuildSurface(Snapshot, BuildSurface, Progress, out RenderSnapshot FrameSnapshot))
            {
                if ((Snapshot.Project != null) && !Snapshot.Project.HasSurvey)
                {
                    BuildSurface.BuildFromProject(Snapshot.Project, Progress: Progress);
                }

                return null;
            }

            bool SurfaceRebuilt = ViewerFrameCacheKey.NeedsSurfaceRebuild(
                FrameSnapshot.SurfaceDirty,
                FrameSnapshot.SurfaceSampleWidth);
            FieldSurfaceSampler RenderSurface = BuildSurface;
            bool DisplayCachesUpdatedOnBuildSurface = false;
            bool HaulThreeDChannelBuilt = false;
            bool SharedDisplaySurfaceUsed = false;
            if (IsHaulThreeDRenderSnapshot(Snapshot))
            {
                if (TryGetHaulThreeDCommittedSharedSurface(FrameSnapshot, out FieldSurfaceSampler CommittedHaulSurface))
                {
                    RenderSurface = CommittedHaulSurface;
                    SharedDisplaySurfaceUsed = true;
                    TestHaulThreeDCommittedSurfaceReuseCount++;

                    ApplyHaulThreeDDisplayCaches(
                        FrameSnapshot,
                        RenderSurface,
                        SurfaceRebuilt,
                        Progress,
                        out DisplayCachesUpdatedOnBuildSurface);
                }
                else
                {
                    if (ImportDiagnosticsLog.ShouldLog())
                    {
                        ImportDiagnosticsLog.WriteHaulThreeDSurface(
                            "FrameBuild.BuildPath",
                            $"pin={FrameSnapshot.HaulThreeDRouteScrubIndex} liveScrub={FrameSnapshot.HaulRouteScrubIndex} " +
                            $"committed={_CommittedHaulThreeDRouteScrubIndex} surfaceRebuilt={SurfaceRebuilt}");
                    }

                    HaulThreeDChannelBuilt = ApplyHaulThreeDBuildSurface(
                        FrameSnapshot,
                        BuildSurface,
                        Progress,
                        out DisplayCachesUpdatedOnBuildSurface);
                    RenderSurface = BuildSurface;
                }
            }
            else if (ConfigureBuildSurface != null)
            {
                ConfigureBuildSurface.Invoke(BuildSurface);
                DisplayCachesUpdatedOnBuildSurface = true;
            }

            if (ConfigureBuildSurface == null && !IsHaulThreeDRenderSnapshot(Snapshot) && FrameSnapshot.Display != null)
            {
                FieldContentView ContentView = ResolveContentView(FrameSnapshot.Project, FrameSnapshot.ContentView);
                if (!SurfaceRebuilt &&
                    TryGetWarmSharedDisplaySurface(
                        FrameSnapshot,
                        ContentView,
                        FrameSnapshot.Display,
                        ViewerPrepareLock.UiAcquireTimeoutMs,
                        out FieldSurfaceSampler SharedDisplaySurface))
                {
                    RenderSurface = SharedDisplaySurface;
                    SharedDisplaySurfaceUsed = true;
                }

                if (!SharedDisplaySurfaceUsed
                    && !AreDisplayCachesWarmForFrame(
                        RenderSurface,
                        ContentView,
                        FrameSnapshot.Display,
                        FrameSnapshot.ViewMode,
                        ShouldUseMonolithic3DPath(FrameSnapshot.Display),
                        FrameSnapshot.Project))
                {
                    IProgress<int>? PrewarmProgress = SurfaceRebuilt
                        ? ProgressMapper.Subrange(Progress, PROGRESS_PREWARM_START_WITH_SURFACE_PERCENT, PROGRESS_PREWARM_END_WITH_SURFACE_PERCENT)
                        : ProgressMapper.Subrange(Progress, PROGRESS_PREWARM_START_PERCENT, PROGRESS_PREWARM_END_PERCENT);
                    Progress?.Report(SurfaceRebuilt ? PROGRESS_PREWARM_START_WITH_SURFACE_PERCENT : PROGRESS_PREWARM_START_PERCENT + 3);
                    PrewarmDisplayCachesForFrame(
                        RenderSurface,
                        ContentView,
                        FrameSnapshot.Display,
                        FrameSnapshot.ViewMode,
                        ShouldUseMonolithic3DPath(FrameSnapshot.Display),
                        PrewarmProgress,
                        FrameSnapshot.Project);
                    DisplayCachesUpdatedOnBuildSurface = ReferenceEquals(RenderSurface, BuildSurface);
                }
            }

            // intent: committed haul 3D reuses _Surface in place; never publish plain isolated scalars over it
            bool ShouldReplaceSharedSurface = SurfaceRebuilt ||
                                              HaulThreeDChannelBuilt ||
                                              (DisplayCachesUpdatedOnBuildSurface && !SharedDisplaySurfaceUsed);
            if (IsHaulThreeDRenderSnapshot(Snapshot) &&
                !HaulThreeDChannelBuilt &&
                !BuildSurface.HaulLeveledIsBuilt)
            {
                // intent: decoration toggles must not replace the committed haul-leveled channel with survey-only scalars
                ShouldReplaceSharedSurface = false;
            }

            Stopwatch BuildWatch = Stopwatch.StartNew();
            Progress?.Report(SurfaceRebuilt ? PROGRESS_FRAME_START_WITH_SURFACE_PERCENT : PROGRESS_FRAME_START_PERCENT);
            string CacheKey = BuildFrameCacheKey(
                FrameSnapshot.Width,
                FrameSnapshot.Height,
                FrameSnapshot.ViewMode,
                FrameSnapshot);
            ImportDiagnosticsLog.Write(
                "FrameBuild",
                "START",
                $"{FrameSnapshot.ViewMode} {FrameSnapshot.Width}x{FrameSnapshot.Height} content={ResolveContentView(FrameSnapshot.Project, FrameSnapshot.ContentView, FrameSnapshot.ViewMode)} key={CacheKey}");

            PreparedFrameBuild Result;
            if (FrameSnapshot.ViewMode == ViewMode.ThreeD &&
                !ShouldUseMonolithic3DPath(FrameSnapshot.Display))
            {
                // Layered 3D path retained for partial topo opacity during settled orbit views.
                RenderedFramePacket? BasePacket = BuildLayerFrame(
                    FrameSnapshot,
                    FieldRenderPass.Base,
                    CacheKey,
                    RenderSurface,
                    ProgressMapper.Subrange(Progress, 0, PROGRESS_2D_BASE_LAYER_END_PERCENT));
                RenderedFramePacket? TopoPacket = BuildLayerFrame(
                    FrameSnapshot,
                    FieldRenderPass.SurfaceOverlay,
                    CacheKey,
                    RenderSurface,
                    ProgressMapper.Subrange(Progress, PROGRESS_2D_BASE_LAYER_END_PERCENT, PROGRESS_2D_TOPO_LAYER_END_PERCENT));
                RenderedFramePacket? DecorationsPacket = BuildLayerFrame(
                    FrameSnapshot,
                    FieldRenderPass.Decorations,
                    CacheKey,
                    RenderSurface,
                    ProgressMapper.Subrange(Progress, PROGRESS_2D_TOPO_LAYER_END_PERCENT, PROGRESS_COMPLETE_PERCENT));
                Result = new PreparedFrameBuild
                {
                    Snapshot = FrameSnapshot,
                    CacheKey = CacheKey,
                    BasePacket = BasePacket,
                    TopoPacket = TopoPacket,
                    DecorationsPacket = DecorationsPacket,
                    BuildSurface = BuildSurface,
                    ShouldReplaceSharedSurface = ShouldReplaceSharedSurface,
                    HaulThreeDChannelBuilt = HaulThreeDChannelBuilt
                };
            }
            else
            {
                if (BackgroundPrewarmGeneration.HasValue &&
                    !WaitAtBackgroundPrewarmCheckpoint(BackgroundPrewarmGeneration.Value, "frame-monolithic"))
                {
                    return null;
                }

                RenderedFramePacket? MonolithicPacket = BuildLayerFrame(
                    FrameSnapshot,
                    FieldRenderPass.Monolithic,
                    CacheKey,
                    RenderSurface,
                    Progress);
                Result = new PreparedFrameBuild
                {
                    Snapshot = FrameSnapshot,
                    CacheKey = CacheKey,
                    MonolithicPacket = MonolithicPacket,
                    BuildSurface = BuildSurface,
                    ShouldReplaceSharedSurface = ShouldReplaceSharedSurface,
                    HaulThreeDChannelBuilt = HaulThreeDChannelBuilt
                };
            }

            ImportDiagnosticsLog.Write(
                "FrameBuild",
                "END",
                $"{BuildWatch.ElapsedMilliseconds}ms {FrameSnapshot.Width}x{FrameSnapshot.Height} key={CacheKey}");
            if (IsHaulThreeDRenderSnapshot(FrameSnapshot))
            {
                HaulThreeDInstrumentation.LogFrameBuildSummary(
                    BuildWatch.ElapsedMilliseconds,
                    CacheKey,
                    SharedDisplaySurfaceUsed,
                    !SharedDisplaySurfaceUsed,
                    HaulThreeDChannelBuilt,
                    ShouldReplaceSharedSurface,
                    RenderSurface,
                    FrameSnapshot.HaulThreeDRouteScrubIndex,
                    _CommittedHaulThreeDRouteScrubIndex);
            }

            Progress?.Report(PROGRESS_COMPLETE_PERCENT);
            return Result;
        }

        /// <summary>
        /// Publishes isolated frame packets and surface state under a brief prepare lock.
        /// </summary>
        private bool TryCommitPreparedFrameBuild
            (
            PreparedFrameBuild? Build,
            int TimeoutMs
            )
        {
            if (Build == null)
                return false;

            if (!Monitor.TryEnter(_PrepareLock, TimeoutMs))
            {
                ImportDiagnosticsLog.Write("PrepareLock", "CommitWaitTimeout", $"timeout={TimeoutMs}ms key={Build.CacheKey}");
                return false;
            }

            try
            {
                CommitPreparedFrameBuildCore(Build);
                return true;
            }
            finally
            {
                Monitor.Exit(_PrepareLock);
            }
        }

        /// <summary>
        /// Publishes isolated frame packets. Caller must hold <see cref="_PrepareLock"/>.
        /// </summary>
        private void CommitPreparedFrameBuildCore
            (
            PreparedFrameBuild Build
            )
        {
            if (Build.BuildSurface != null && Build.BuildSurface.SampleWidth > 0 &&
                (Build.ShouldReplaceSharedSurface || Build.HaulThreeDChannelBuilt))
            {
                bool PinnedHaulThreeD = Build.Snapshot.HaulThreeDRouteScrubIndex >= 0 &&
                                        Build.Snapshot.ViewMode == ViewMode.ThreeD &&
                                        Build.Snapshot.ContentView == FieldContentView.Haul;
                if (PinnedHaulThreeD &&
                    !Build.HaulThreeDChannelBuilt &&
                    !Build.BuildSurface.HaulLeveledIsBuilt)
                {
                    // intent: decoration-only frame builds must not wipe the committed haul-leveled shared surface
                }
                else
                {
                    _Surface.ReplaceFrom(Build.BuildSurface);
                    _SurfaceDirty = false;
                    if (Build.HaulThreeDChannelBuilt)
                        _CommittedHaulThreeDRouteScrubIndex = Build.Snapshot.HaulThreeDRouteScrubIndex;
                }
            }

            if (Build.MonolithicPacket.HasValue)
            {
                StoreMonolithicFramePixelCacheForMode(Build.MonolithicPacket.Value);
                return;
            }

            CommitTwoDFrameLayerCaches(Build.BasePacket, Build.TopoPacket, Build.DecorationsPacket);
        }

        /// <summary>
        /// Copies a render snapshot with a different field content view.
        /// </summary>
        private static RenderSnapshot CloneSnapshotForContentView
            (
            RenderSnapshot Source,
            FieldContentView ContentView
            )
        {
            return new RenderSnapshot
            {
                Project = Source.Project,
                ViewMode = Source.ViewMode,
                ContentView = ContentView,
                Display = Source.Display,
                CentreLatitude = Source.CentreLatitude,
                CentreLongitude = Source.CentreLongitude,
                ZoomFactor = Source.ZoomFactor,
                OrbitHeadingDeg = Source.OrbitHeadingDeg,
                OrbitPitchDeg = Source.OrbitPitchDeg,
                OrbitDistanceM = Source.OrbitDistanceM,
                OrbitCentreLatitude = Source.OrbitCentreLatitude,
                OrbitCentreLongitude = Source.OrbitCentreLongitude,
                Width = Source.Width,
                Height = Source.Height,
                SurfaceDirty = false,
                SurfaceSampleWidth = Source.SurfaceSampleWidth,
                ApplyInitial3DCameraFit = false,
                ToolDataSession = Source.ToolDataSession,
            };
        }

        /// <summary>
        /// Renders one frame layer and returns pixel data for UI-thread cache commit.
        /// </summary>
        private bool TryBuild2DLayerPacketsViaVulkanBatch
            (
            RenderSnapshot Snapshot,
            FieldSurfaceSampler Surface,
            string CacheKey,
            IProgress<int>? Progress,
            out RenderedFramePacket? BasePacket,
            out RenderedFramePacket? TopoPacket,
            out RenderedFramePacket? DecorationsPacket
            )
        {
            BasePacket = null;
            TopoPacket = null;
            DecorationsPacket = null;
            if ((Snapshot.Project == null) || !Snapshot.Project.HasSurvey)
                return false;

            if (FieldRenderer.SuppressVulkanFor2D || !GraphicsRuntime.ShouldUseVulkanFor2D())
                return false;

            DisplaySettings Display = Snapshot.Display ?? _Display;
            FieldContentView ContentView = ResolveContentView(Snapshot.Project, Snapshot.ContentView, Snapshot.ViewMode);
            double MetresPerPixel = FieldRenderer.EstimateMetresPerPixel(Snapshot.CentreLatitude, Snapshot.ZoomFactor);
            SKRect Viewport = SKRect.Create(0, 0, Snapshot.Width, Snapshot.Height);

            if (!VulkanFieldRenderer.TryRenderAll2DLayers(
                    Viewport,
                    Snapshot.Project,
                    Surface,
                    ContentView,
                    Display,
                    Snapshot.CentreLatitude,
                    Snapshot.CentreLongitude,
                    MetresPerPixel,
                    Display.Satellite ? _Satellite : null,
                    Progress,
                    out byte[]? BasePixels,
                    out byte[]? SurfacePixels,
                    out byte[]? DecorationsPixels,
                    out int SatellitePlaceholdersDrawn,
                    out bool SatelliteTilesComplete,
                    out _))
            {
                return false;
            }

            if (BasePixels == null || SurfacePixels == null || DecorationsPixels == null)
                return false;

            BasePacket = new RenderedFramePacket(
                BasePixels,
                Snapshot.Width,
                Snapshot.Height,
                ViewMode.TwoD,
                ContentView,
                CacheKey,
                Display.Satellite,
                Display.TopoCutFillOpacityPercent,
                SatelliteTilesComplete);
            TopoPacket = new RenderedFramePacket(
                SurfacePixels,
                Snapshot.Width,
                Snapshot.Height,
                ViewMode.TwoD,
                ContentView,
                CacheKey,
                Display.Satellite,
                Display.TopoCutFillOpacityPercent,
                SatelliteTilesComplete);
            DecorationsPacket = new RenderedFramePacket(
                DecorationsPixels,
                Snapshot.Width,
                Snapshot.Height,
                ViewMode.TwoD,
                ContentView,
                CacheKey,
                Display.Satellite,
                Display.TopoCutFillOpacityPercent,
                SatelliteTilesComplete);
            Progress?.Report(PROGRESS_COMPLETE_PERCENT);
            return true;
        }

        /// <summary>
        /// Renders one frame layer and returns pixel data for UI-thread cache commit.
        /// </summary>
        private RenderedFramePacket? BuildLayerFrame
            (
            RenderSnapshot Snapshot,
            FieldRenderPass Pass,
            string CacheKey,
            FieldSurfaceSampler Surface,
            IProgress<int>? Progress = null
            )
        {
            if ((Snapshot.Project == null) || !Snapshot.Project.HasSurvey)
                return null;

            DisplaySettings Display = Snapshot.Display ?? _Display;
            bool SatelliteTilesComplete = true;
            Progress?.Report(0);
            using SKBitmap FrameBitmap = new SKBitmap(Snapshot.Width, Snapshot.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using SKCanvas Canvas = new SKCanvas(FrameBitmap);
            SKRect Viewport = SKRect.Create(0, 0, Snapshot.Width, Snapshot.Height);
            FieldContentView ContentView = ResolveContentView(Snapshot.Project, Snapshot.ContentView, Snapshot.ViewMode);
            // intent: haul 3D renders the dedicated haul-leveled channel keyed by pinned scrub index
            int HaulThreeDGeometryScrubIndex = Snapshot.ContentView == FieldContentView.Haul
                && Snapshot.ViewMode == ViewMode.ThreeD
                && Snapshot.HaulThreeDRouteScrubIndex >= 0
                ? Snapshot.HaulThreeDRouteScrubIndex
                : -1;

            ApplyMapToolRenderOverlayFromSnapshot(Snapshot);
            // intent: haul 3D pins a frame index; water and haul-flow caches must use that pin, not live 2D scrub
            FieldRenderer.ActiveHaulRouteScrubIndex = Snapshot.ContentView == FieldContentView.Haul
                ? Snapshot.ViewMode == ViewMode.ThreeD && Snapshot.HaulThreeDRouteScrubIndex >= 0
                    ? Snapshot.HaulThreeDRouteScrubIndex
                    : Math.Max(0, Snapshot.HaulRouteScrubIndex)
                : 0;

            if (Snapshot.ViewMode == ViewMode.TwoD)
            {
                PlanViewCamera.ResolveOrbitParameters(
                    Snapshot.CentreLatitude,
                    Snapshot.CentreLongitude,
                    Snapshot.ZoomFactor,
                    Snapshot.Height,
                    out double HeadingDeg,
                    out double PitchDeg,
                    out double DistanceM,
                    out double OrbitLat,
                    out double OrbitLon);

                FieldRenderPass EffectivePass = Pass == FieldRenderPass.Monolithic
                    ? FieldRenderPass.Monolithic
                    : Pass;

                FieldRenderer.Draw3D(
                    Canvas,
                    Viewport,
                    Snapshot.Project,
                    Surface,
                    ContentView,
                    Display,
                    HeadingDeg,
                    PitchDeg,
                    DistanceM,
                    Display.VerticalExaggeration,
                    OrbitLat,
                    OrbitLon,
                    Display.Satellite ? _Satellite : null,
                    EffectivePass,
                    UsePlanViewSatellite: true,
                    Progress,
                    RequestedContentView: Snapshot.ContentView,
                    HaulRouteScrubIndex: HaulThreeDGeometryScrubIndex);

                SatelliteTilesComplete = !Display.Satellite
                    || (EffectivePass is FieldRenderPass.Base or FieldRenderPass.Monolithic
                        && AreVisibleSatelliteTilesCached(Snapshot, Surface));
            }
            else if (ShouldUseMonolithic3DPath(Display) || Pass == FieldRenderPass.Monolithic)
            {
                double OrbitLat = ResolveOrbitCentreLatitude(Snapshot.OrbitCentreLatitude);
                double OrbitLon = ResolveOrbitCentreLongitude(Snapshot.OrbitCentreLongitude);
                FieldRenderer.Draw3D(
                    Canvas,
                    Viewport,
                    Snapshot.Project,
                    Surface,
                    ContentView,
                    Display,
                    Snapshot.OrbitHeadingDeg,
                    Snapshot.OrbitPitchDeg,
                    Snapshot.OrbitDistanceM,
                    Display.VerticalExaggeration,
                    OrbitLat,
                    OrbitLon,
                    Display.Satellite ? _Satellite : null,
                    Pass,
                    UsePlanViewSatellite: false,
                    Progress,
                    RequestedContentView: Snapshot.ContentView,
                    HaulRouteScrubIndex: HaulThreeDGeometryScrubIndex);

                if (Pass is FieldRenderPass.Base or FieldRenderPass.Monolithic)
                {
                    SatelliteTilesComplete = !Display.Satellite
                        || AreVisibleSatelliteTilesCached(Snapshot, Surface);
                }
            }
            else
            {
                double OrbitLat = ResolveOrbitCentreLatitude(Snapshot.OrbitCentreLatitude);
                double OrbitLon = ResolveOrbitCentreLongitude(Snapshot.OrbitCentreLongitude);
                FieldRenderer.Draw3D(
                    Canvas,
                    Viewport,
                    Snapshot.Project,
                    Surface,
                    ContentView,
                    Display,
                    Snapshot.OrbitHeadingDeg,
                    Snapshot.OrbitPitchDeg,
                    Snapshot.OrbitDistanceM,
                    Display.VerticalExaggeration,
                    OrbitLat,
                    OrbitLon,
                    Display.Satellite ? _Satellite : null,
                    Pass,
                    UsePlanViewSatellite: false,
                    Progress,
                    RequestedContentView: Snapshot.ContentView,
                    HaulRouteScrubIndex: HaulThreeDGeometryScrubIndex);

                if (Pass == FieldRenderPass.Base)
                {
                    SatelliteTilesComplete = !Display.Satellite
                        || AreVisibleSatelliteTilesCached(Snapshot, Surface);
                }
            }

            Canvas.Flush();

            Progress?.Report(FRAME_PIXEL_COPY_PROGRESS_PERCENT);
            byte[] Pixels = CopySkiaPixelsToBuffer(FrameBitmap, Snapshot.Width, Snapshot.Height);
            Progress?.Report(PROGRESS_COMPLETE_PERCENT);
            return new RenderedFramePacket(
                Pixels,
                Snapshot.Width,
                Snapshot.Height,
                Snapshot.ViewMode,
                ContentView,
                CacheKey,
                Display.Satellite,
                Display.TopoCutFillOpacityPercent,
                SatelliteTilesComplete);
        }

        /// <summary>
        /// Returns true when every satellite tile for the active view is present in the tile cache.
        /// </summary>
        private bool AreVisibleSatelliteTilesCached
            (
            RenderSnapshot Snapshot,
            FieldSurfaceSampler Surface
            )
        {
            if ((Snapshot.Project == null) || (Surface.SampleWidth <= 0))
                return false;

            double HeadingDeg;
            double PitchDeg;
            double DistanceM;
            double OrbitLat;
            double OrbitLon;
            if (Snapshot.ViewMode == ViewMode.TwoD)
            {
                double MetresPerPixel = FieldRenderer.EstimateMetresPerPixel(Snapshot.CentreLatitude, Snapshot.ZoomFactor);
                SatelliteMapViewport Layout = SatelliteMapLayout.Compute(
                    Snapshot.CentreLatitude,
                    Snapshot.CentreLongitude,
                    Snapshot.Width,
                    Snapshot.Height,
                    MetresPerPixel);
                foreach (SatelliteTileRequest Tile in Layout.Tiles)
                {
                    if (!_Satellite.IsCached(Layout.Zoom, Tile.TileX, Tile.TileY))
                        return false;
                }

                return true;
            }

            OrbitLat = ResolveOrbitCentreLatitude(Snapshot.OrbitCentreLatitude);
            OrbitLon = ResolveOrbitCentreLongitude(Snapshot.OrbitCentreLongitude);
            HeadingDeg = Snapshot.OrbitHeadingDeg;
            PitchDeg = Snapshot.OrbitPitchDeg;
            DistanceM = Snapshot.OrbitDistanceM;

            double FieldCentreLat = (Surface.MinLat + Surface.MaxLat) * FIELD_CENTRE_FRACTION;
            double FieldCentreLon = (Surface.MinLon + Surface.MaxLon) * FIELD_CENTRE_FRACTION;
            FieldCamera3D Camera = new FieldCamera3D(
                Surface,
                HeadingDeg,
                PitchDeg,
                DistanceM,
                Snapshot.Display?.VerticalExaggeration ?? DEFAULT_VERTICAL_EXAGGERATION,
                OrbitLat,
                OrbitLon,
                ResolveContentView(Snapshot.Project, Snapshot.ContentView, Snapshot.ViewMode),
                GroundPlaneClearanceM: Field3DGeometryBuilder.ComputeFlatOverlayZLift(Surface));
            double MetresPerPixel3D = Camera.EstimateGroundMetresPerScreenPixel(
                SKRect.Create(0, 0, Snapshot.Width, Snapshot.Height)) * RenderingConstants.PLINTH_TILE_ZOOM_FACTOR;
            const double PlinthHalfSpanM = RenderingConstants.METRES_PER_MILE;
            double PlinthDiagonalM = PlinthHalfSpanM * PLINTH_DIAGONAL_SIDE_MULTIPLIER * Math.Sqrt(PLINTH_DIAGONAL_SIDE_MULTIPLIER);
            (int Zoom, IReadOnlyList<(int TileX, int TileY)> TileIndices) = SatelliteMapLayout3D.ComputePlinthTiles(
                FieldCentreLat,
                FieldCentreLon,
                PlinthDiagonalM,
                MetresPerPixel3D);
            foreach ((int TileX, int TileY) in TileIndices)
            {
                if (!_Satellite.IsCached(Zoom, TileX, TileY))
                    return false;
            }

            return TileIndices.Count > 0;
        }

        /// <summary>
        /// Renders base and surface layers, commits under a brief prepare lock, and returns the base packet.
        /// </summary>
        /// <param name="Snapshot">Frozen render state.</param>
        private RenderedFramePacket? BuildAndStoreFrame
            (
            RenderSnapshot Snapshot,
            IProgress<int>? Progress = null,
            int? BackgroundPrewarmGeneration = null,
            int CommitTimeoutMs = ViewerPrepareLock.UiRenderAcquireTimeoutMs,
            Action<FieldSurfaceSampler>? ConfigureBuildSurface = null,
            int? InteractiveGeneration = null
            )
        {
            if (InteractiveGeneration.HasValue &&
                InteractiveGeneration.Value != ResolveInteractiveRenderGeneration(Snapshot.ViewMode))
            {
                return null;
            }

            PreparedFrameBuild? Build = BuildFramePacketsOffLock(
                Snapshot,
                Progress,
                BackgroundPrewarmGeneration,
                ConfigureBuildSurface);
            if (Build == null)
                return null;

            if (InteractiveGeneration.HasValue &&
                InteractiveGeneration.Value != ResolveInteractiveRenderGeneration(Snapshot.ViewMode))
            {
                return null;
            }

            if (!TryCommitPreparedFrameBuild(Build, CommitTimeoutMs))
                return null;

            return Build.BasePacket ?? Build.MonolithicPacket;
        }

        /// <summary>
        /// Publishes an isolated surface under a brief prepare lock.
        /// </summary>
        private bool TryCommitIsolatedSurface
            (
            FieldSurfaceSampler BuildSurface,
            int TimeoutMs
            )
        {
            if (BuildSurface.SampleWidth <= 0)
                return false;

            if (!Monitor.TryEnter(_PrepareLock, TimeoutMs))
                return false;

            try
            {
                _Surface.ReplaceFrom(BuildSurface);
                _SurfaceDirty = false;
                return true;
            }
            finally
            {
                Monitor.Exit(_PrepareLock);
            }
        }

        /// <summary>
        /// Stores all 2D frame layers atomically so cache keys never advance ahead of topo pixels.
        /// Caller must hold <see cref="_PrepareLock"/>.
        /// </summary>
        private void CommitTwoDFrameLayerCaches
            (
            RenderedFramePacket? BasePacket,
            RenderedFramePacket? TopoPacket,
            RenderedFramePacket? DecorationsPacket
            )
        {
            if (!BasePacket.HasValue || !TopoPacket.HasValue || !DecorationsPacket.HasValue)
                return;

            RenderedFramePacket Base = BasePacket.Value;
            int Index = ContentViewCacheIndex(Base.ContentView);
            if (Index < 0)
                return;

            _FrameCaches2D[Index] = null;
            _FramePixelCaches2D[Index] = Base;
            _FrameCacheKeys2D[Index] = Base.CacheKey;
            _FrameSatelliteGenerations2D[Index] = Base.ShowSatellite ? _Satellite.CacheGeneration : 0;
            _FrameSatelliteTilesComplete2D[Index] = !Base.ShowSatellite || Base.SatelliteTilesComplete;
            _FrameTopoCaches2D[Index] = null;
            _FrameTopoPixelCaches2D[Index] = TopoPacket.Value;
            _FrameDecorationsCaches2D[Index] = null;
            _FrameDecorationsPixelCaches2D[Index] = DecorationsPacket.Value;
        }

        /// <summary>
        /// Stores rendered monolithic 3D pixels in the frame cache.
        /// </summary>
        private void StoreMonolithicFramePixelCacheForMode
            (
            RenderedFramePacket Packet
            )
        {
            int Index = ContentViewCacheIndex(Packet.ContentView);
            if (Index < 0)
                return;

            lock (_PrepareLock)
            {
                if (Packet.Mode == ViewMode.TwoD)
                {
                    _FrameMonolithicCaches2D[Index] = null;
                    _FrameMonolithicPixelCaches2D[Index] = Packet;
                    _FrameCacheKeys2D[Index] = Packet.CacheKey;
                    _FrameSatelliteGenerations2D[Index] = Packet.ShowSatellite ? _Satellite.CacheGeneration : 0;
                    _FrameSatelliteTilesComplete2D[Index] = !Packet.ShowSatellite || Packet.SatelliteTilesComplete;
                }
                else
                {
                    _FrameMonolithicCaches3D[Index] = null;
                    _FrameMonolithicPixelCaches3D[Index] = Packet;
                    _FrameCacheKeys3D[Index] = Packet.CacheKey;
                    _FrameSatelliteGenerations3D[Index] = Packet.ShowSatellite ? _Satellite.CacheGeneration : 0;
                    _FrameSatelliteTilesComplete3D[Index] = !Packet.ShowSatellite || Packet.SatelliteTilesComplete;
                }
            }
        }

        /// <summary>
        /// Stores rendered pixels in the frame cache. Safe to call from worker threads.
        /// </summary>
        private void StoreFramePixelCacheForMode
            (
            RenderedFramePacket Packet
            )
        {
            int Index = ContentViewCacheIndex(Packet.ContentView);
            if (Index < 0)
                return;

            lock (_PrepareLock)
            {
                if (Packet.Mode == ViewMode.TwoD)
                {
                    _FrameCaches2D[Index] = null;
                    _FramePixelCaches2D[Index] = Packet;
                    _FrameCacheKeys2D[Index] = Packet.CacheKey;
                    _FrameSatelliteGenerations2D[Index] = Packet.ShowSatellite ? _Satellite.CacheGeneration : 0;
                    _FrameSatelliteTilesComplete2D[Index] = !Packet.ShowSatellite || Packet.SatelliteTilesComplete;
                }
                else
                {
                    _FrameCaches3D[Index] = null;
                    _FramePixelCaches3D[Index] = Packet;
                    _FrameCacheKeys3D[Index] = Packet.CacheKey;
                    _FrameSatelliteGenerations3D[Index] = Packet.ShowSatellite ? _Satellite.CacheGeneration : 0;
                    _FrameSatelliteTilesComplete3D[Index] = !Packet.ShowSatellite || Packet.SatelliteTilesComplete;
                }
            }
        }

        /// <summary>
        /// Stores rendered topo overlay pixels in the frame cache.
        /// </summary>
        private void StoreTopoFramePixelCacheForMode
            (
            RenderedFramePacket Packet
            )
        {
            int Index = ContentViewCacheIndex(Packet.ContentView);
            if (Index < 0)
                return;

            lock (_PrepareLock)
            {
                if (Packet.Mode == ViewMode.TwoD)
                {
                    _FrameTopoCaches2D[Index] = null;
                    _FrameTopoPixelCaches2D[Index] = Packet;
                }
                else
                {
                    _FrameTopoCaches3D[Index] = null;
                    _FrameTopoPixelCaches3D[Index] = Packet;
                }
            }
        }

        /// <summary>
        /// Stores rendered decoration overlay pixels in the frame cache.
        /// </summary>
        private void StoreDecorationsFramePixelCacheForMode
            (
            RenderedFramePacket Packet
            )
        {
            int Index = ContentViewCacheIndex(Packet.ContentView);
            if (Index < 0)
                return;

            lock (_PrepareLock)
            {
                if (Packet.Mode == ViewMode.TwoD)
                {
                    _FrameDecorationsCaches2D[Index] = null;
                    _FrameDecorationsPixelCaches2D[Index] = Packet;
                }
                else
                {
                    _FrameDecorationsCaches3D[Index] = null;
                    _FrameDecorationsPixelCaches3D[Index] = Packet;
                }
            }
        }

        /// <summary>
        /// Stores a rendered frame in the cache for a specific view mode and content view.
        /// </summary>
        private void StoreFrameCacheForMode
            (
            ViewMode Mode,
            FieldContentView ContentView,
            string CacheKey,
            WriteableBitmap Frame,
            bool ShowSatellite
            )
        {
            int Index = ContentViewCacheIndex(ContentView);
            if (Index < 0)
                return;

            if (Mode == ViewMode.TwoD)
            {
                _FrameCaches2D[Index] = Frame;
                _FramePixelCaches2D[Index] = null;
                _FrameCacheKeys2D[Index] = CacheKey;
                _FrameSatelliteGenerations2D[Index] = ShowSatellite ? _Satellite.CacheGeneration : 0;
                _FrameSatelliteTilesComplete2D[Index] = !ShowSatellite;
            }
            else
            {
                _FrameCaches3D[Index] = Frame;
                _FramePixelCaches3D[Index] = null;
                _FrameCacheKeys3D[Index] = CacheKey;
                _FrameSatelliteGenerations3D[Index] = ShowSatellite ? _Satellite.CacheGeneration : 0;
                _FrameSatelliteTilesComplete3D[Index] = !ShowSatellite;
            }
        }

        /// <summary>
        /// Pixel buffer and metadata for one rendered viewer frame.
        /// </summary>
        private readonly struct RenderedFramePacket
        {
            /// <summary>Creates a rendered frame packet with pixel data and cache metadata.</summary>
            public RenderedFramePacket
                (
                byte[] Pixels,
                int Width,
                int Height,
                ViewMode Mode,
                FieldContentView ContentView,
                string CacheKey,
                bool ShowSatellite,
                double TopoOverlayOpacityPercent = FULL_TOPO_OPACITY_PERCENT,
                bool SatelliteTilesComplete = true
                )
            {
                this.Pixels = Pixels;
                this.Width = Width;
                this.Height = Height;
                this.Mode = Mode;
                this.ContentView = ContentView;
                this.CacheKey = CacheKey;
                this.ShowSatellite = ShowSatellite;
                this.TopoOverlayOpacityPercent = TopoOverlayOpacityPercent;
                this.SatelliteTilesComplete = SatelliteTilesComplete;
            }

            /// <summary>RGBA pixel bytes row-major.</summary>
            public byte[] Pixels { get; }
            /// <summary>Frame width in pixels.</summary>
            public int Width { get; }
            /// <summary>Frame height in pixels.</summary>
            public int Height { get; }
            /// <summary>View mode (2D or 3D) for this frame.</summary>
            public ViewMode Mode { get; }
            /// <summary>Active field content view when rendered.</summary>
            public FieldContentView ContentView { get; }
            /// <summary>Fingerprint string used for frame cache lookup.</summary>
            public string CacheKey { get; }
            /// <summary>Whether satellite imagery was enabled for this frame.</summary>
            public bool ShowSatellite { get; }
            /// <summary>Topo/cut-fill overlay opacity when rendered.</summary>
            public double TopoOverlayOpacityPercent { get; }
            /// <summary>True when all required satellite tiles were loaded.</summary>
            public bool SatelliteTilesComplete { get; }
        }

        /// <summary>
        /// Immutable render inputs captured on the UI thread for background work.
        /// </summary>
        private sealed class RenderSnapshot
        {
            /// <summary>Project document captured for background render.</summary>
            public ProjectDocument? Project { get; init; }
            /// <summary>Active view mode at capture time.</summary>
            public ViewMode ViewMode { get; init; }
            /// <summary>Field content view at capture time.</summary>
            public FieldContentView ContentView { get; init; }
            /// <summary>Display settings at capture time.</summary>
            public DisplaySettings? Display { get; init; }
            /// <summary>2D view centre latitude at capture time.</summary>
            public double CentreLatitude { get; init; }
            /// <summary>2D view centre longitude at capture time.</summary>
            public double CentreLongitude { get; init; }
            /// <summary>2D zoom factor at capture time.</summary>
            public double ZoomFactor { get; init; }
            /// <summary>3D orbit heading at capture time.</summary>
            public double OrbitHeadingDeg { get; init; }
            /// <summary>3D orbit pitch at capture time.</summary>
            public double OrbitPitchDeg { get; init; }
            /// <summary>3D orbit distance at capture time.</summary>
            public double OrbitDistanceM { get; init; }
            /// <summary>3D orbit pivot latitude at capture time.</summary>
            public double OrbitCentreLatitude { get; init; }
            /// <summary>3D orbit pivot longitude at capture time.</summary>
            public double OrbitCentreLongitude { get; init; }
            /// <summary>Viewport width at capture time.</summary>
            public int Width { get; init; }
            /// <summary>Viewport height at capture time.</summary>
            public int Height { get; init; }
            /// <summary>Whether surface was dirty at capture time.</summary>
            public bool SurfaceDirty { get; init; }
            /// <summary>Surface sample width at capture time (0 when unknown or dirty).</summary>
            public int SurfaceSampleWidth { get; init; }
            /// <summary>Whether initial 3D fit should run on this prepare.</summary>
            public bool ApplyInitial3DCameraFit { get; init; }
            /// <summary>Session tool data captured on the UI thread for background decoration rendering.</summary>
            public ToolDataSession? ToolDataSession { get; init; }

            /// <summary>Pinned haul route scrub index for haul 3D surface builds, or -1 when unset.</summary>
            public int HaulThreeDRouteScrubIndex { get; init; } = -1;

            /// <summary>Live haul route scrub index for haul 2D water layer resolution.</summary>
            public int HaulRouteScrubIndex { get; init; }
        }

        /// <summary>
        /// Frame packets built off the prepare lock, pending a short cache commit.
        /// </summary>
        private sealed class PreparedFrameBuild
        {
            /// <summary>Snapshot used for the build (may differ after 3D camera fit).</summary>
            public RenderSnapshot Snapshot { get; init; } = null!;
            /// <summary>Cache fingerprint for the built frame.</summary>
            public string CacheKey { get; init; } = "";
            /// <summary>2D base layer pixels when built.</summary>
            public RenderedFramePacket? BasePacket { get; init; }
            /// <summary>2D topo overlay pixels when built.</summary>
            public RenderedFramePacket? TopoPacket { get; init; }
            /// <summary>2D decorations overlay pixels when built.</summary>
            public RenderedFramePacket? DecorationsPacket { get; init; }
            /// <summary>3D monolithic frame pixels when built.</summary>
            public RenderedFramePacket? MonolithicPacket { get; init; }
            /// <summary>Isolated surface state to publish on commit.</summary>
            public FieldSurfaceSampler? BuildSurface { get; init; }
            /// <summary>When false, commit only publishes frame pixels and leaves shared display caches intact.</summary>
            public bool ShouldReplaceSharedSurface { get; init; } = true;
            /// <summary>True when leveled haul elevations were stamped during this build.</summary>
            public bool HaulThreeDChannelBuilt { get; init; }
        }

        /// <summary>
        /// Renders the field view into a Skia bitmap and draws it to the Avalonia surface.
        /// </summary>
        /// <param name="Context">Drawing context for the control.</param>
        public override void Render
            (
            DrawingContext Context
            )
        {
            Stopwatch RenderWatch = Stopwatch.StartNew();
            int Width;
            int Height;
            (Width, Height) = GetRenderDimensions();
            bool Suppress = SuppressSynchronousPrepare;
            bool HasTopo = (Project != null) && Project.HasSurvey;

            if (!HasTopo)
            {
                Context.FillRectangle(Brushes.Black, new Rect(0, 0, Width, Height));
                ImportDiagnosticsLog.WriteRender("empty", RenderWatch.ElapsedMilliseconds, $"{Width}x{Height}");
                return;
            }

            if (!ShouldPerformInteractiveRender())
            {
                DrawInactiveViewerPlaceholder(Context, Width, Height, RenderWatch, "hidden-viewer");
                return;
            }

            if (ResolveContentView() == FieldContentView.Haul && IsHaulTwoDView())
            {
                HaulFramePresenter.Draw(
                        Context,
                        Project,
                        DisplaySettings ?? _Display,
                        _Satellite,
                        HaulFieldBoundaryPngBytes,
                        ResolveHaulFieldBoundaryPlacement(),
                        HaulFramePngBytes,
                        HaulRouteOverlayPngBytes,
                        HaulRouteOverlayPlacement,
                        HaulFrameKind,
                        ResolveHaulFramePlacement(),
                        CentreLatitude,
                        CentreLongitude,
                        ZoomFactor,
                        Width,
                        Height,
                        HaulRouteScrubIndex);
                    RememberIdentityFrameMapping(Width, Height);
                    DrawMapToolOverlay(Context, Width, Height);
                DrawFieldFeatureOverlay(Context, Width, Height);
                    ImportDiagnosticsLog.WriteRender(
                        "haul-bitmap",
                        RenderWatch.ElapsedMilliseconds,
                        $"{Width}x{Height} bytes={HaulFramePngBytes?.Length ?? 0} kind={HaulFrameKind}");
                return;
            }

            if (_SurfaceDirty && !Suppress)
            {
                ImportDiagnosticsLog.Write("Render", "SyncSurfaceRebuild START");
                Stopwatch SurfaceWatch = Stopwatch.StartNew();
                FieldSurfaceSampler BuildSurface = new FieldSurfaceSampler();
                BuildSurface.BuildFromProject(Project);
                RenderSnapshot SyncSnapshot = CaptureRenderSnapshot(ViewMode);
                bool HaulThreeDChannelBuilt = false;
                if (IsHaulThreeDRenderSnapshot(SyncSnapshot))
                {
                    // intent: sync rebuild must build the dedicated haul-leveled channel, not plain survey Existing
                    HaulThreeDChannelBuilt = ApplyHaulThreeDBuildSurface(
                        SyncSnapshot,
                        BuildSurface,
                        Progress: null,
                        out _);
                }

                int BuiltSampleWidth = BuildSurface.SampleWidth;
                int BuiltSampleHeight = BuildSurface.SampleHeight;
                if (TryCommitIsolatedSurface(BuildSurface, ViewerPrepareLock.UiRenderAcquireTimeoutMs))
                {
                    TestSurfaceRebuildCount++;
                    if (HaulThreeDChannelBuilt)
                        _CommittedHaulThreeDRouteScrubIndex = SyncSnapshot.HaulThreeDRouteScrubIndex;
                }

                SurfaceToolDiagnostics.LogViewerSurfaceRebuild(
                    Project?.DesignGrid,
                    BuiltSampleWidth,
                    BuiltSampleHeight);
                ImportDiagnosticsLog.WriteRender(
                    "sync-surface-rebuild",
                    SurfaceWatch.ElapsedMilliseconds,
                    $"{Width}x{Height}");
            }

            if (DisplaySettings != null)
                _Display = DisplaySettings;

            FieldContentView ContentView = ResolveContentView();
            RenderSnapshot Snapshot = CaptureRenderSnapshot(ViewMode);
            string CacheKey = BuildFrameCacheKey(Width, Height, ViewMode, Snapshot);
            if (TryDrawCompositeCachedFrames(Context, ViewMode, ContentView, CacheKey, Width, Height))
            {
                if (ViewMode == ViewMode.ThreeD)
                    _LastSuccessful3DCacheKey = CacheKey;
                else
                    _LastSuccessful2DCacheKey = CacheKey;

                RememberPresentedFrameCamera(Snapshot);
                RememberPresentedViewIdentity(Width, Height, ViewMode, Snapshot);
                RememberIdentityFrameMapping(Width, Height);
                MaybeScheduleDeferredBackgroundPrewarm();
                TestRecordFirstRenderAfterHandoff(UsedSyncFallback: false);
                ImportDiagnosticsLog.WriteRender(
                    "composite-hit",
                    RenderWatch.ElapsedMilliseconds,
                    $"{Width}x{Height} mode={ViewMode} content={ContentView} suppress={Suppress} key={CacheKey}");
                DrawMapToolOverlay(Context, Width, Height);
                DrawFieldFeatureOverlay(Context, Width, Height);
                return;
            }

            if (TryReuseFrameWhenGeometryUnchanged(Context, Width, Height, Snapshot))
            {
                DrawMapToolOverlay(Context, Width, Height);
                DrawFieldFeatureOverlay(Context, Width, Height);
                ImportDiagnosticsLog.WriteRender(
                    "geometry-unchanged",
                    RenderWatch.ElapsedMilliseconds,
                    $"{Width}x{Height} mode={ViewMode}");
                return;
            }

            if (Suppress)
            {
                // During async preparation keep the UI thread free: never sync-build frames here.
                bool DrewFrame = false;
                if (_PresentedFrame != null)
                {
                    DrawPresentedFrameFitted(Context, _PresentedFrame, Width, Height);
                    DrewFrame = true;
                }
                else if (ViewMode == ViewMode.ThreeD)
                {
                    DrewFrame = TryDrawStale3DFrame(Context, Width, Height);
                }
                else
                {
                    DrewFrame = TryDrawStale2DFrame(Context, Width, Height);
                }

                if (DrewFrame && (_PresentedFrame == null))
                    RememberIdentityFrameMapping(Width, Height);

                if (!DrewFrame)
                {
                    RememberIdentityFrameMapping(Width, Height);
                    Context.FillRectangle(Brushes.Black, new Rect(0, 0, Width, Height));
                }

                if (ViewMode == ViewMode.ThreeD)
                    DrawViewCubeOverlay(Context, Width, Height);

                DrawMapToolOverlay(Context, Width, Height);
                DrawFieldFeatureOverlay(Context, Width, Height);

                ImportDiagnosticsLog.WriteRender(
                    "suppress-stale",
                    RenderWatch.ElapsedMilliseconds,
                    $"{Width}x{Height} presented={_PresentedFrame != null} surfaceDirty={_SurfaceDirty} key={CacheKey}");
                return;
            }

            MarkInteractiveViewDirty();

            bool DrewInteractiveFrame = ViewMode == ViewMode.TwoD
                ? TryDrawStale2DFrame(Context, Width, Height)
                : TryDrawStale3DFrame(Context, Width, Height);
            if (DrewInteractiveFrame)
                RememberIdentityFrameMapping(Width, Height);
            else if (_PresentedFrame != null)
            {
                DrawPresentedFrameFitted(Context, _PresentedFrame, Width, Height);
                DrewInteractiveFrame = true;
            }

            if (!DrewInteractiveFrame)
            {
                RememberIdentityFrameMapping(Width, Height);
                Context.FillRectangle(Brushes.Black, new Rect(0, 0, Width, Height));
            }

            if (ViewMode == ViewMode.ThreeD)
                DrawViewCubeOverlay(Context, Width, Height);

            DrawMapToolOverlay(Context, Width, Height);
                DrawFieldFeatureOverlay(Context, Width, Height);

            ImportDiagnosticsLog.WriteRender(
                "interactive-async",
                RenderWatch.ElapsedMilliseconds,
                $"{Width}x{Height} mode={ViewMode} key={CacheKey} inFlight2D={_InFlightInteractive2DCacheKey} inFlight3D={_InFlightInteractive3DCacheKey}");
            return;
        }

        /// <summary>
        /// Records the first post-handoff render milestone for regression tests.
        /// </summary>
        private void TestRecordFirstRenderAfterHandoff
            (
            bool UsedSyncFallback
            )
        {
            if (!_ImportHandoffCompleteForTests || TestFirstRenderAfterHandoffObserved)
                return;

            TestFirstRenderAfterHandoffObserved = true;
            ImportViewerHandoffTelemetry.Recorder.Record(
                ImportViewerHandoffEventKind.FirstRenderAfterHandoff,
                Detail: UsedSyncFallback ? "sync-fallback" : "composite");
        }

        /// <summary>
        /// Draws the interactive view cube on top of the cached 3D frame.
        /// </summary>
        private void DrawViewCubeOverlay
            (
            DrawingContext Context,
            int Width,
            int Height
            )
        {
            if (ViewMode != ViewMode.ThreeD)
                return;

            SKRect Viewport = SKRect.Create(0, 0, Width, Height);
            SKRect WidgetBounds = ViewCubeRenderer.GetBounds(Viewport);
            int OverlayWidth = Math.Max(1, (int)Math.Ceiling(WidgetBounds.Width));
            int OverlayHeight = Math.Max(1, (int)Math.Ceiling(WidgetBounds.Height));

            using SKBitmap OverlayBitmap = new SKBitmap(OverlayWidth, OverlayHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
            using SKCanvas OverlayCanvas = new SKCanvas(OverlayBitmap);
            OverlayCanvas.Clear(SKColors.Transparent);
            ViewCubeRenderer.Draw(
                OverlayCanvas,
                SKRect.Create(0, 0, OverlayWidth, OverlayHeight),
                OrbitHeadingDeg,
                OrbitPitchDeg,
                _ViewCubeHover);
            OverlayCanvas.Flush();

            WriteableBitmap AvaloniaOverlay = CopySkiaToWriteableBitmap(OverlayBitmap, OverlayWidth, OverlayHeight);
            Context.DrawImage(AvaloniaOverlay, new Rect(WidgetBounds.Left, WidgetBounds.Top, OverlayWidth, OverlayHeight));
        }

        /// <summary>
        /// Draws cached base and topo layers with the current surface opacity.
        /// </summary>
        private bool TryDrawCompositeCachedFrames
            (
            DrawingContext Context,
            ViewMode Mode,
            FieldContentView ContentView,
            string CacheKey,
            int Width,
            int Height
            )
        {
            if (Mode == ViewMode.ThreeD)
            {
                WriteableBitmap? MonolithicFrame = TryGetCachedMonolithicFrame(Mode, ContentView, CacheKey, Width, Height);
                if (MonolithicFrame != null)
                {
                    _PresentedFrame = MonolithicFrame;
                    Context.DrawImage(MonolithicFrame, new Rect(0, 0, Width, Height));
                    DrawViewCubeOverlay(Context, Width, Height);
                    RememberStale3DFrames(Mode, MonolithicFrame, null, null, null);
                    return true;
                }

                return TryDrawLayered3DComposite(Context, ContentView, CacheKey, Width, Height);
            }

            WriteableBitmap? PlanMonolithicFrame = TryGetCachedMonolithicFrame(Mode, ContentView, CacheKey, Width, Height);
            if (PlanMonolithicFrame != null)
            {
                _PresentedFrame = PlanMonolithicFrame;
                Context.DrawImage(PlanMonolithicFrame, new Rect(0, 0, Width, Height));
                RememberStale3DFrames(Mode, PlanMonolithicFrame, null, null, null);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Draws cached 3D base, topo, and decoration layers with the current surface opacity.
        /// </summary>
        /// <param name="Context">Drawing context for the control.</param>
        /// <param name="ContentView">Scalar content view being rendered.</param>
        /// <param name="CacheKey">Frame cache fingerprint.</param>
        /// <param name="Width">Viewport width in pixels.</param>
        /// <param name="Height">Viewport height in pixels.</param>
        /// <returns>True when all layered frames were drawn.</returns>
        private bool TryDrawLayered3DComposite
            (
            DrawingContext Context,
            FieldContentView ContentView,
            string CacheKey,
            int Width,
            int Height
            )
        {
            WriteableBitmap? BaseFrame = TryGetCachedFrame(ViewMode.ThreeD, ContentView, CacheKey, Width, Height);
            WriteableBitmap? TopoFrame = TryGetCachedTopoFrame(ViewMode.ThreeD, ContentView, CacheKey, Width, Height);
            WriteableBitmap? DecorationsFrame = TryGetCachedDecorationsFrame(ViewMode.ThreeD, ContentView, CacheKey, Width, Height);
            if ((BaseFrame == null) || (TopoFrame == null) || (DecorationsFrame == null))
                return false;

            _PresentedFrame = BaseFrame;
            double Opacity = Math.Clamp(_Display.TopoCutFillOpacityPercent, MIN_OPACITY_UNIT, OPACITY_PERCENT_TO_UNIT) / OPACITY_PERCENT_TO_UNIT;
            Context.DrawImage(BaseFrame, new Rect(0, 0, Width, Height));
            if (Opacity > MIN_OPACITY_UNIT)
            {
                using (Context.PushOpacity(Opacity))
                    Context.DrawImage(TopoFrame, new Rect(0, 0, Width, Height));
            }

            Context.DrawImage(DecorationsFrame, new Rect(0, 0, Width, Height));
            DrawViewCubeOverlay(Context, Width, Height);
            RememberStale3DFrames(ViewMode.ThreeD, null, BaseFrame, TopoFrame, DecorationsFrame);
            return true;
        }

        /// <summary>
        /// Legacy layered 2D composite draw retained for stale layered caches during migration.
        /// </summary>
        private bool TryDrawLegacyLayered2DComposite
            (
            DrawingContext Context,
            FieldContentView ContentView,
            string CacheKey,
            int Width,
            int Height
            )
        {
            WriteableBitmap? BaseFrame = TryGetCachedFrame(ViewMode.TwoD, ContentView, CacheKey, Width, Height);
            WriteableBitmap? TopoFrame = TryGetCachedTopoFrame(ViewMode.TwoD, ContentView, CacheKey, Width, Height);
            WriteableBitmap? DecorationsFrame = TryGetCachedDecorationsFrame(ViewMode.TwoD, ContentView, CacheKey, Width, Height);
            if ((BaseFrame == null) || (TopoFrame == null) || (DecorationsFrame == null))
                return false;

            _PresentedFrame = BaseFrame;
            double Opacity = Math.Clamp(_Display.TopoCutFillOpacityPercent, MIN_OPACITY_UNIT, OPACITY_PERCENT_TO_UNIT) / OPACITY_PERCENT_TO_UNIT;
            Context.DrawImage(BaseFrame, new Rect(0, 0, Width, Height));
            if (Opacity > MIN_OPACITY_UNIT)
            {
                using (Context.PushOpacity(Opacity))
                    Context.DrawImage(TopoFrame, new Rect(0, 0, Width, Height));
            }

            Context.DrawImage(DecorationsFrame, new Rect(0, 0, Width, Height));
            RememberStale3DFrames(ViewMode.TwoD, null, BaseFrame, TopoFrame, DecorationsFrame);
            return true;
        }

        /// <summary>
        /// Builds a cache fingerprint for the active view mode and camera state.
        /// </summary>
        private string BuildFrameCacheKey
            (
            int Width,
            int Height,
            ViewMode Mode,
            RenderSnapshot? Snapshot
            )
        {
            return ViewerFrameCacheKey.Build(CreateViewerFrameState(Width, Height, Mode, Snapshot));
        }

        /// <summary>
        /// Captures cache inputs for the requested view mode.
        /// </summary>
        private ViewerFrameState CreateViewerFrameState
            (
            int Width,
            int Height,
            ViewMode Mode,
            RenderSnapshot? Snapshot
            )
        {
            DisplaySettings DisplaySource = Snapshot?.Display ?? _Display;
            ProjectDocument? ProjectSource = Snapshot?.Project ?? Project;
            FieldContentView View = Snapshot != null
                ? ResolveContentView(Snapshot.Project, Snapshot.ContentView, Snapshot.ViewMode)
                : ResolveContentView();
            int HaulRouteScrubIndex = Snapshot is { ContentView: FieldContentView.Haul }
                ? Math.Max(0, Mode == ViewMode.ThreeD && Snapshot.HaulThreeDRouteScrubIndex >= 0
                    ? Snapshot.HaulThreeDRouteScrubIndex
                    : Snapshot.HaulRouteScrubIndex)
                : -1;

            double OrbitLat = Snapshot != null
                ? ResolveOrbitCentreLatitude(Snapshot.OrbitCentreLatitude)
                : ResolveOrbitCentreLatitude();
            double OrbitLon = Snapshot != null
                ? ResolveOrbitCentreLongitude(Snapshot.OrbitCentreLongitude)
                : ResolveOrbitCentreLongitude();

            return new ViewerFrameState
            {
                ViewMode = Mode,
                Width = Width,
                Height = Height,
                ContentView = View,
                Display = DisplaySource,
                ProjectKey = ProjectSource?.FilePath ?? "",
                CentreLat = Snapshot?.CentreLatitude ?? CentreLatitude,
                CentreLon = Snapshot?.CentreLongitude ?? CentreLongitude,
                ZoomFactor = Snapshot?.ZoomFactor ?? ZoomFactor,
                OrbitHeadingDeg = Snapshot?.OrbitHeadingDeg ?? OrbitHeadingDeg,
                OrbitPitchDeg = Snapshot?.OrbitPitchDeg ?? OrbitPitchDeg,
                OrbitDistanceM = Snapshot?.OrbitDistanceM ?? OrbitDistanceM,
                OrbitCentreLat = OrbitLat,
                OrbitCentreLon = OrbitLon,
                HaulRouteScrubIndex = HaulRouteScrubIndex,
            };
        }

        /// <summary>
        /// Returns a cached frame bitmap when the fingerprint matches the current view state.
        /// </summary>
        private WriteableBitmap? TryGetCachedFrame
            (
            ViewMode Mode,
            FieldContentView ContentView,
            string CacheKey,
            int Width,
            int Height,
            bool AllowMaterialize = true
            )
        {
            return TryGetCachedOverlayFrame(
                Mode,
                ContentView,
                CacheKey,
                Width,
                Height,
                Mode == ViewMode.TwoD ? _FrameCaches2D : _FrameCaches3D,
                Mode == ViewMode.TwoD ? _FramePixelCaches2D : _FramePixelCaches3D,
                AllowMaterialize);
        }

        /// <summary>
        /// Returns a cached monolithic 3D frame bitmap when the fingerprint matches the current view state.
        /// </summary>
        private WriteableBitmap? TryGetCachedMonolithicFrame
            (
            ViewMode Mode,
            FieldContentView ContentView,
            string CacheKey,
            int Width,
            int Height,
            bool AllowMaterialize = true
            )
        {
            int Index = ContentViewCacheIndex(ContentView);
            if (Index < 0)
                return null;

            WriteableBitmap?[] MonolithicCaches = Mode == ViewMode.TwoD ? _FrameMonolithicCaches2D : _FrameMonolithicCaches3D;
            RenderedFramePacket?[] MonolithicPixelCaches = Mode == ViewMode.TwoD ? _FrameMonolithicPixelCaches2D : _FrameMonolithicPixelCaches3D;

            if (TryEnterPrepareLockOnUi(ViewerPrepareLock.UiAcquireTimeoutMs))
            {
                try
                {
                    if (MonolithicPixelCaches[Index] is RenderedFramePacket Packet &&
                        Math.Abs(Packet.TopoOverlayOpacityPercent - _Display.TopoCutFillOpacityPercent) > TOPO_OPACITY_CACHE_TOLERANCE)
                    {
                        return null;
                    }
                }
                finally
                {
                    Monitor.Exit(_PrepareLock);
                }
            }

            return TryGetCachedOverlayFrame(
                Mode,
                ContentView,
                CacheKey,
                Width,
                Height,
                MonolithicCaches,
                MonolithicPixelCaches,
                AllowMaterialize);
        }

        /// <summary>
        /// Returns a cached topo overlay bitmap when the fingerprint matches the current view state.
        /// </summary>
        private WriteableBitmap? TryGetCachedTopoFrame
            (
            ViewMode Mode,
            FieldContentView ContentView,
            string CacheKey,
            int Width,
            int Height,
            bool AllowMaterialize = true
            )
        {
            return TryGetCachedOverlayFrame(
                Mode,
                ContentView,
                CacheKey,
                Width,
                Height,
                Mode == ViewMode.TwoD ? _FrameTopoCaches2D : _FrameTopoCaches3D,
                Mode == ViewMode.TwoD ? _FrameTopoPixelCaches2D : _FrameTopoPixelCaches3D,
                AllowMaterialize);
        }

        /// <summary>
        /// Returns a cached decorations overlay bitmap when the fingerprint matches the current view state.
        /// </summary>
        private WriteableBitmap? TryGetCachedDecorationsFrame
            (
            ViewMode Mode,
            FieldContentView ContentView,
            string CacheKey,
            int Width,
            int Height,
            bool AllowMaterialize = true
            )
        {
            return TryGetCachedOverlayFrame(
                Mode,
                ContentView,
                CacheKey,
                Width,
                Height,
                Mode == ViewMode.TwoD ? _FrameDecorationsCaches2D : _FrameDecorationsCaches3D,
                Mode == ViewMode.TwoD ? _FrameDecorationsPixelCaches2D : _FrameDecorationsPixelCaches3D,
                AllowMaterialize);
        }

        /// <summary>
        /// Returns a cached overlay bitmap when already materialized; never creates one.
        /// </summary>
        private WriteableBitmap? TryGetMaterializedOverlayBitmap
            (
            ViewMode Mode,
            FieldContentView ContentView,
            string CacheKey,
            int Width,
            int Height,
            WriteableBitmap?[] Caches
            )
        {
            int Index = ContentViewCacheIndex(ContentView);
            if (Index < 0)
                return null;

            if (!TryEnterPrepareLockOnUi(ViewerPrepareLock.UiAcquireTimeoutMs))
                return null;

            try
            {
                string[] Keys = Mode == ViewMode.TwoD ? _FrameCacheKeys2D : _FrameCacheKeys3D;
                if (Keys[Index] != CacheKey ||
                    !IsSatelliteFrameCacheValid(Mode, Index, _Display.Satellite))
                {
                    return null;
                }

                WriteableBitmap? CachedBitmap = Caches[Index];
                if ((CachedBitmap != null) &&
                    (CachedBitmap.PixelSize.Width == Width) &&
                    (CachedBitmap.PixelSize.Height == Height))
                {
                    return CachedBitmap;
                }
            }
            finally
            {
                Monitor.Exit(_PrepareLock);
            }

            return null;
        }

        /// <summary>
        /// Returns a cached overlay bitmap from the supplied cache slots.
        /// </summary>
        private WriteableBitmap? TryGetCachedOverlayFrame
            (
            ViewMode Mode,
            FieldContentView ContentView,
            string CacheKey,
            int Width,
            int Height,
            WriteableBitmap?[] Caches,
            RenderedFramePacket?[] PixelCaches,
            bool AllowMaterialize = true
            )
        {
            int Index = ContentViewCacheIndex(ContentView);
            if (Index < 0)
                return null;

            if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
                return null;

            RenderedFramePacket? PixelPacket = null;

            if (!TryEnterPrepareLockOnUi(ViewerPrepareLock.UiAcquireTimeoutMs))
                return null;

            try
            {
                string[] Keys = Mode == ViewMode.TwoD ? _FrameCacheKeys2D : _FrameCacheKeys3D;
                if (Keys[Index] != CacheKey ||
                    !IsSatelliteFrameCacheValid(Mode, Index, _Display.Satellite))
                {
                    return null;
                }

                WriteableBitmap? CachedBitmap = Caches[Index];
                if ((CachedBitmap != null) &&
                    (CachedBitmap.PixelSize.Width == Width) &&
                    (CachedBitmap.PixelSize.Height == Height))
                {
                    return CachedBitmap;
                }

                if (AllowMaterialize &&
                    PixelCaches[Index] is RenderedFramePacket Packet &&
                    Packet.Width == Width &&
                    Packet.Height == Height)
                {
                    PixelPacket = Packet;
                }
            }
            finally
            {
                Monitor.Exit(_PrepareLock);
            }

            if (!PixelPacket.HasValue)
                return null;

            RenderedFramePacket PacketToMaterialize = PixelPacket.Value;
            WriteableBitmap Materialized;
            try
            {
                Materialized = CreateWriteableBitmapFromBgra(PacketToMaterialize.Pixels, Width, Height);
            }
            catch (Exception)
            {
                if (TryEnterPrepareLockOnUi(ViewerPrepareLock.UiAcquireTimeoutMs))
                {
                    try
                    {
                        PixelCaches[Index] = null;
                        Caches[Index] = null;
                    }
                    finally
                    {
                        Monitor.Exit(_PrepareLock);
                    }
                }

                return null;
            }

            if (!TryEnterPrepareLockOnUi(ViewerPrepareLock.UiAcquireTimeoutMs))
                return null;

            try
            {
                string[] Keys = Mode == ViewMode.TwoD ? _FrameCacheKeys2D : _FrameCacheKeys3D;
                if (Keys[Index] != CacheKey ||
                    !IsSatelliteFrameCacheValid(Mode, Index, _Display.Satellite))
                {
                    return null;
                }

                if (PixelCaches[Index] is not RenderedFramePacket CurrentPacket ||
                    CurrentPacket.Width != Width ||
                    CurrentPacket.Height != Height ||
                    !ReferenceEquals(CurrentPacket.Pixels, PacketToMaterialize.Pixels))
                {
                    return null;
                }

                WriteableBitmap? Existing = Caches[Index];
                if ((Existing != null) &&
                    (Existing.PixelSize.Width == Width) &&
                    (Existing.PixelSize.Height == Height))
                {
                    return Existing;
                }

                Caches[Index] = Materialized;
                return Materialized;
            }
            finally
            {
                Monitor.Exit(_PrepareLock);
            }
        }

        /// <summary>
        /// Stores a rendered frame in the cache for the active view mode.
        /// </summary>
        private void StoreFrameCache
            (
            string CacheKey,
            WriteableBitmap Frame
            )
        {
            StoreFrameCacheForMode(ViewMode, ResolveContentView(), CacheKey, Frame, _Display.Satellite);
        }

        /// <summary>
        /// Copies a Skia bitmap into a new Avalonia writeable bitmap.
        /// </summary>
        private static WriteableBitmap CopySkiaToWriteableBitmap
            (
            SKBitmap FrameBitmap,
            int Width,
            int Height
            )
        {
            return CreateWriteableBitmapFromBgra(CopySkiaPixelsToBuffer(FrameBitmap, Width, Height), Width, Height);
        }

        /// <summary>
        /// Copies BGRA8888 pixels from a Skia bitmap into a managed buffer.
        /// </summary>
        private static byte[] CopySkiaPixelsToBuffer
            (
            SKBitmap FrameBitmap,
            int Width,
            int Height
            )
        {
            byte[] Buffer = new byte[Width * Height * BYTES_PER_PIXEL];
            using SKPixmap Pixmap = FrameBitmap.PeekPixels();
            IntPtr SrcPixels = Pixmap.GetPixels();
            if (SrcPixels == IntPtr.Zero)
                return Buffer;

            int BytesPerRow = Math.Min(Pixmap.RowBytes, Width * BYTES_PER_PIXEL);
            if (Pixmap.RowBytes == Width * BYTES_PER_PIXEL)
            {
                Marshal.Copy(SrcPixels, Buffer, 0, Buffer.Length);
                return Buffer;
            }

            for (int Row = 0; Row < Height; Row++)
            {
                Marshal.Copy(
                    SrcPixels + (Row * Pixmap.RowBytes),
                    Buffer,
                    Row * Width * BYTES_PER_PIXEL,
                    BytesPerRow);
            }

            return Buffer;
        }

        /// <summary>
        /// Creates an Avalonia writeable bitmap from a BGRA8888 premultiplied buffer.
        /// </summary>
        private static WriteableBitmap CreateWriteableBitmapFromBgra
            (
            byte[] Pixels,
            int Width,
            int Height
            )
        {
            PixelSize PixelSize = new PixelSize(Width, Height);
            WriteableBitmap AvaloniaFrame = new WriteableBitmap(
                PixelSize,
                new Vector(BITMAP_DPI, BITMAP_DPI),
                PixelFormat.Bgra8888,
                AlphaFormat.Premul);
            using (ILockedFramebuffer Locked = AvaloniaFrame.Lock())
            {
                int BytesPerRow = Math.Min(Width * BYTES_PER_PIXEL, Locked.RowBytes);
                int TotalBytes = BytesPerRow * Height;
                if (Locked.RowBytes == Width * BYTES_PER_PIXEL)
                {
                    Marshal.Copy(Pixels, 0, Locked.Address, Math.Min(Pixels.Length, TotalBytes));
                }
                else
                {
                    for (int Row = 0; Row < Height; Row++)
                    {
                        Marshal.Copy(
                            Pixels,
                            Row * Width * BYTES_PER_PIXEL,
                            Locked.Address + (Row * Locked.RowBytes),
                            BytesPerRow);
                    }
                }
            }

            return AvaloniaFrame;
        }

        /// <summary>
        /// Resolves the effective 3D orbit pivot latitude.
        /// </summary>
        /// <param name="ExplicitLatitude">Bound orbit latitude, or NaN to infer from the surface.</param>
        /// <returns>Orbit pivot latitude in decimal degrees.</returns>
        private double ResolveOrbitCentreLatitude
            (
            double ExplicitLatitude = double.NaN
            )
        {
            if (!double.IsNaN(ExplicitLatitude))
                return ExplicitLatitude;
            if (!double.IsNaN(OrbitCentreLatitude))
                return OrbitCentreLatitude;
            if (_Surface.SampleWidth > 0)
                return (_Surface.MinLat + _Surface.MaxLat) * FIELD_CENTRE_FRACTION;
            return CentreLatitude;
        }

        /// <summary>
        /// Resolves the effective 3D orbit pivot longitude.
        /// </summary>
        /// <param name="ExplicitLongitude">Bound orbit longitude, or NaN to infer from the surface.</param>
        /// <returns>Orbit pivot longitude in decimal degrees.</returns>
        private double ResolveOrbitCentreLongitude
            (
            double ExplicitLongitude = double.NaN
            )
        {
            if (!double.IsNaN(ExplicitLongitude))
                return ExplicitLongitude;
            if (!double.IsNaN(OrbitCentreLongitude))
                return OrbitCentreLongitude;
            if (_Surface.SampleWidth > 0)
                return (_Surface.MinLon + _Surface.MaxLon) * FIELD_CENTRE_FRACTION;
            return CentreLongitude;
        }

        /// <summary>
        /// Returns geographic bounds for the haul field boundary bitmap when available.
        /// </summary>
        private FieldBounds? ResolveHaulFieldBoundaryPlacement
            (
            )
        {
            if (HaulFieldBoundaryPngBytes is not { Length: > 0 })
                return null;

            if (HaulFieldBoundaryMaxLat <= HaulFieldBoundaryMinLat ||
                HaulFieldBoundaryMaxLon <= HaulFieldBoundaryMinLon)
            {
                return null;
            }

            return new FieldBounds
            {
                MinLat = HaulFieldBoundaryMinLat,
                MaxLat = HaulFieldBoundaryMaxLat,
                MinLon = HaulFieldBoundaryMinLon,
                MaxLon = HaulFieldBoundaryMaxLon
            };
        }

        /// <summary>
        /// Returns geographic bounds for the active haul route sprite when placement is available.
        /// </summary>
        private FieldBounds? ResolveHaulFramePlacement
            (
            )
        {
            if (!HasHaulFramePlacement || HaulFramePngBytes is not { Length: > 0 })
                return null;

            return new FieldBounds
            {
                MinLat = HaulFrameMinLat,
                MaxLat = HaulFrameMaxLat,
                MinLon = HaulFrameMinLon,
                MaxLon = HaulFrameMaxLon
            };
        }

        /// <summary>
        /// True when haul scrub bitmaps should be drawn (haul content view in 2D mode).
        /// </summary>
        /// <returns>Whether the haul 2D presenter path is active.</returns>
        private bool IsHaulTwoDView
            (
            )
        {
            return ResolveContentView() == FieldContentView.Haul && ViewMode == ViewMode.TwoD;
        }

        /// <summary>
        /// Resolves the effective content view, inferring from project data when unset.
        /// </summary>
        /// <returns>The content layer to draw.</returns>
        private FieldContentView ResolveContentView
            (
            )
        {
            return ResolveContentView(Project, ContentView, ViewMode);
        }

        /// <summary>
        /// Resolves the effective content view from explicit project and view inputs.
        /// </summary>
        /// <param name="ProjectSource">Project document being rendered.</param>
        /// <param name="RequestedView">Requested content view from bindings.</param>
        /// <param name="Mode">Active view mode when resolving haul 3D content view.</param>
        /// <returns>The content layer to draw.</returns>
        private static FieldContentView ResolveContentView
            (
            ProjectDocument? ProjectSource,
            FieldContentView RequestedView,
            ViewMode? Mode = null
            )
        {
            if (RequestedView != FieldContentView.None)
                return RequestedView;
            if ((ProjectSource != null) && ProjectSource.HasDesign)
                return FieldContentView.Proposed;
            if ((ProjectSource != null) && ProjectSource.HasSurvey)
                return FieldContentView.Existing;
            return FieldContentView.None;
        }

        /// <summary>
        /// Begins a drag gesture when the left or right mouse button is pressed.
        /// </summary>
        private void OnPointerPressed
            (
            object? Sender,
            PointerPressedEventArgs Args
            )
        {
            Point Position = Args.GetPosition(this);
            PointerPointProperties Props = Args.GetCurrentPoint(this).Properties;
            string Button = Props.IsLeftButtonPressed ? "left"
                : Props.IsRightButtonPressed ? "right"
                : Props.IsMiddleButtonPressed ? "middle"
                : "other";
            bool OverHaulScrub = ResolveContentView() == FieldContentView.Haul &&
                                 IsPointerOverHaulScrubChrome?.Invoke(Position) == true;
            ImportDiagnosticsLog.WritePointer(
                "Pressed",
                Position.X,
                Position.Y,
                Button,
                $"mode={ViewMode} suppress={SuppressSynchronousPrepare} importBlocked={_ImportInputBlocked} " +
                $"source={DescribePointerSource(Args.Source)} handled={Args.Handled} " +
                $"capture={DescribePointerCapture(Args.Pointer)} haulScrub={OverHaulScrub} content={ResolveContentView()}");

            if (_ImportInputBlocked)
            {
                Args.Handled = true;
                return;
            }

            if (OverHaulScrub)
            {
                ImportDiagnosticsLog.WriteHaulScrub(
                    "Viewer.SkipPan",
                    $"pressed x={Position.X:0.##} y={Position.Y:0.##} button={Button}");
                return;
            }

            if (Props.IsLeftButtonPressed && (ViewMode == ViewMode.ThreeD))
            {
                if (HitTestCompass(Position))
                {
                    StartOrientationAnimation(NORTH_UP_HEADING_DEG, OrbitPitchDeg);
                    Args.Handled = true;
                    return;
                }

                ViewCubeHit Hit = HitTestViewCube(Position);
                if (Hit.IsHit)
                {
                    StartViewCubeAnimation(Hit);
                    Args.Handled = true;
                    return;
                }
            }

            if (Props.IsLeftButtonPressed)
            {
                // The second press finishes the well, road, or reference points. The first press already placed the point.
                if (TryCommitFeatureAddOnDoubleClick(Args.ClickCount))
                {
                    Args.Handled = true;
                    return;
                }

                // Feature placement owns the click while it is active, so the sidebar tools do not also add a point.
                bool SuppressMapTool = IsFieldFeatureEditActive();
                bool FeatureOwnsPress = SuppressMapTool && (TryBeginFieldFeaturePress(Position) || _FeatureAddArmed);
                if (!SuppressMapTool)
                    TryArmMapToolPointer(Position);

                if (FeatureOwnsPress)
                {
                    // A click that adds a road vertex must not pan. Panning starts a full field redraw.
                    Args.Pointer.Capture(this);
                    Args.Handled = true;
                    return;
                }

                StopViewCubeAnimation();
                if (ViewMode == ViewMode.ThreeD)
                    BeginLayered3DInteractionDefer();

                _IsDragging = true;
                _LastPointer = Args.GetPosition(this);
                Args.Pointer.Capture(this);
            }
            else if (Props.IsRightButtonPressed)
            {
                if (_ImportInputBlocked ||
                    (ResolveContentView() == FieldContentView.Haul && IsPointerOverHaulScrubChrome?.Invoke(Position) == true))
                {
                    Args.Handled = true;
                    return;
                }

                _PendingRightPress = ViewMode == ViewMode.ThreeD;
                _RightPressOrigin = Position;
                BeginPivotMenuPress(Position);
                _LastPointer = Position;

                if (ViewMode == ViewMode.ThreeD)
                    BeginLayered3DInteractionDefer();
                else
                    Args.Pointer.Capture(this);
            }
        }

        /// <summary>
        /// Pans, orbits, or shifts the 3D orbit pivot while the user drags.
        /// </summary>
        private void OnPointerMoved
            (
            object? Sender,
            PointerEventArgs Args
            )
        {
            if (!_IsDragging && !_IsRightDragging && !_PendingRightPress && !_IsFeatureVertexDragging)
            {
                Point HoverPosition = Args.GetPosition(this);
                if (_ImportInputBlocked)
                {
                    Args.Handled = true;
                    return;
                }

                ImportDiagnosticsLog.WritePointerMoveThrottled(HoverPosition.X, HoverPosition.Y, $"mode={ViewMode}");
                UpdateViewCubeHover(HoverPosition);
                UpdatePolygonPointerPreview((float)HoverPosition.X, (float)HoverPosition.Y);
                UpdateRoadPointerPreview(HoverPosition, Args.KeyModifiers.HasFlag(KeyModifiers.Shift));
                UpdateWellPointerPreview(HoverPosition);
                UpdateReferencePointerPreview(HoverPosition);
                UpdatePointerStatusPosition((float)HoverPosition.X, (float)HoverPosition.Y);
                return;
            }

            Point Current = Args.GetPosition(this);
            if (_IsFeatureVertexDragging)
            {
                MoveFieldFeatureVertex(Current);
                Args.Handled = true;
                return;
            }

            bool BlockNavigation = false;
            if (IsFieldFeatureEditActive())
            {
                TryAdvanceFieldFeatureAddGesture(Current, out BlockNavigation);
            }
            else if (TryAdvanceMapToolPointerGesture(Current, out BlockNavigation) && BlockNavigation)
            {
                Args.Handled = true;
                return;
            }

            if (BlockNavigation)
            {
                Args.Handled = true;
                return;
            }

            double Dx = Current.X - _LastPointer.X;
            double Dy = Current.Y - _LastPointer.Y;
            _LastPointer = Current;

            if (_PendingRightPress)
            {
                double OriginDx = Current.X - _RightPressOrigin.X;
                double OriginDy = Current.Y - _RightPressOrigin.Y;
                if ((OriginDx * OriginDx) + (OriginDy * OriginDy) <=
                    CLICK_MOVEMENT_PX * CLICK_MOVEMENT_PX)
                {
                    return;
                }

                // intent: movement exceeded click threshold — treat as 3D orbit-pivot pan
                _PendingRightPress = false;
                _IsRightDragging = true;
                Args.Pointer.Capture(this);
            }

            if (ImportDiagnosticsLog.ShouldLog() &&
                ResolveContentView() == FieldContentView.Haul &&
                (_IsDragging || _IsRightDragging))
            {
                ImportDiagnosticsLog.WriteHaulScrubPointer(
                    "Viewer.DragMove",
                    Current.X,
                    Current.Y,
                    $"dx={Dx:0.##} dy={Dy:0.##} capture={DescribePointerCapture(Args.Pointer)}");
            }

            if (_IsRightDragging && (ViewMode == ViewMode.ThreeD))
            {
                Pan3DOrbitCentre(Dx, Dy);
            }
            else if (_IsDragging)
            {
                if (ViewMode == ViewMode.TwoD)
                    Pan2D(Dx, Dy);
                else
                {
                    OrbitHeadingDeg = (OrbitHeadingDeg + (Dx * ORBIT_HEADING_SENSITIVITY) + DEGREES_IN_FULL_CIRCLE) % DEGREES_IN_FULL_CIRCLE;
                    OrbitPitchDeg = Math.Clamp(OrbitPitchDeg + (Dy * ORBIT_PITCH_SENSITIVITY), FieldCamera3D.MinimumOrbitPitchDeg, MAX_ORBIT_PITCH_DEG);
                }
            }

            UpdatePointerStatusPosition((float)Current.X, (float)Current.Y);
            RaiseViewCameraChanged();
            if (ResolveContentView() == FieldContentView.Haul)
                InvalidateVisual();
            else
                MarkInteractiveViewDirty();
        }

        /// <summary>
        /// Ends the active drag gesture and releases pointer capture.
        /// </summary>
        private void OnPointerReleased
            (
            object? Sender,
            PointerReleasedEventArgs Args
            )
        {
            Point Position = Args.GetPosition(this);
            if (TryCompleteFieldFeaturePointer(Position, Args.KeyModifiers.HasFlag(KeyModifiers.Shift)))
            {
                _IsDragging = false;
                _IsRightDragging = false;
                _PendingRightPress = false;
                Args.Pointer.Capture(null);
                Args.Handled = true;
                if (ViewMode == ViewMode.ThreeD)
                    EndLayered3DInteractionDefer();
                return;
            }

            if (TryCompleteMapToolPointer(Position))
            {
                _IsDragging = false;
                _IsRightDragging = false;
                _PendingRightPress = false;
                Args.Pointer.Capture(null);
                Args.Handled = true;
                if (ViewMode == ViewMode.ThreeD)
                    EndLayered3DInteractionDefer();
                return;
            }

            ImportDiagnosticsLog.WritePointer(
                "Released",
                Position.X,
                Position.Y,
                Detail: $"dragging={_IsDragging} rightDrag={_IsRightDragging} mode={ViewMode} importBlocked={_ImportInputBlocked}");
            if (_ImportInputBlocked)
            {
                Args.Handled = true;
                return;
            }

            _IsDragging = false;
            _IsRightDragging = false;
            _PendingRightPress = false;
            Args.Pointer.Capture(null);
            if (ViewMode == ViewMode.ThreeD)
                EndLayered3DInteractionDefer();
            if (Args.InitialPressMouseButton == MouseButton.Right)
                Args.Handled = TryOpenPivotMenu(Position);
        }

        /// <summary>
        /// Describes an input event source for diagnostic logging.
        /// </summary>
        private static string DescribePointerSource
            (
            object? Source
            )
        {
            if (Source is not Control Control)
                return Source?.GetType().Name ?? "null";

            string Name = string.IsNullOrEmpty(Control.Name) ? string.Empty : $"#{Control.Name}";
            return $"{Control.GetType().Name}{Name}";
        }

        /// <summary>
        /// Describes the current pointer capture target for diagnostic logging.
        /// </summary>
        private static string DescribePointerCapture
            (
            IPointer Pointer
            )
        {
            if (Pointer.Captured is not Control Captured)
                return Pointer.Captured?.GetType().Name ?? "none";

            string Name = string.IsNullOrEmpty(Captured.Name) ? string.Empty : $"#{Captured.Name}";
            return $"{Captured.GetType().Name}{Name}";
        }

        /// <summary>
        /// Shifts the 3D orbit pivot in ground space (right-drag pan).
        /// </summary>
        private void Pan3DOrbitCentre
            (
            double Dx,
            double Dy
            )
        {
            int Width = Math.Max(MIN_VIEWPORT_DIMENSION, (int)Bounds.Width);
            int Height = Math.Max(MIN_VIEWPORT_DIMENSION, (int)Bounds.Height);
            SKRect Viewport = SKRect.Create(0, 0, Width, Height);

            FieldCamera3D Camera = new FieldCamera3D(
                _Surface,
                OrbitHeadingDeg,
                OrbitPitchDeg,
                OrbitDistanceM,
                _Display.VerticalExaggeration,
                ResolveOrbitCentreLatitude(),
                ResolveOrbitCentreLongitude(),
                ResolveContentView());

            (double DeltaLat, double DeltaLon) = Camera.ComputeScreenPanLatLonDelta(Dx, Dy, Viewport);
            OrbitCentreLatitude = ResolveOrbitCentreLatitude() + DeltaLat;
            OrbitCentreLongitude = ResolveOrbitCentreLongitude() + DeltaLon;
        }

        /// <summary>
        /// Applies zoom in 2D mode or dolly in 3D mode from the mouse wheel.
        /// </summary>
        /// <param name="Sender">Event source.</param>
        /// <param name="Args">Wheel delta details.</param>
        private void OnPointerWheelChanged
            (
            object? Sender,
            PointerWheelEventArgs Args
            )
        {
            double Delta = Args.Delta.Y;
            Point Position = Args.GetPosition(this);
            bool OverHaulScrub = ResolveContentView() == FieldContentView.Haul &&
                                 IsPointerOverHaulScrubChrome?.Invoke(Position) == true;
            if (_ImportInputBlocked)
            {
                ImportDiagnosticsLog.WritePointer(
                    "WheelBlocked",
                    Position.X,
                    Position.Y,
                    Detail: $"delta={Delta:0.##} mode={ViewMode}");
                Args.Handled = true;
                return;
            }

            if (OverHaulScrub)
            {
                ImportDiagnosticsLog.WriteHaulScrub(
                    "Viewer.SkipWheel",
                    $"x={Position.X:0.##} y={Position.Y:0.##} delta={Delta:0.##}");
                Args.Handled = true;
                return;
            }

            ImportDiagnosticsLog.WritePointer(
                "Wheel",
                Position.X,
                Position.Y,
                Detail: $"delta={Delta:0.##} mode={ViewMode}");
            if (ViewMode == ViewMode.TwoD)
            {
                double Factor = (Delta > 0) ? WHEEL_ZOOM_IN_FACTOR : WHEEL_ZOOM_OUT_FACTOR;
                Zoom2DAtPoint(Position.X, Position.Y, Factor);
            }
            else
            {
                OrbitDistanceM = Math.Clamp(
                    OrbitDistanceM * ((Delta > 0) ? ORBIT_WHEEL_ZOOM_IN_FACTOR : ORBIT_WHEEL_ZOOM_OUT_FACTOR),
                    MIN_ORBIT_DISTANCE_M,
                    MAX_ORBIT_DISTANCE_M);
                ScheduleLayered3DDeferRelease();
            }

            RaiseViewCameraChanged();
            if (ResolveContentView() == FieldContentView.Haul)
                InvalidateVisual();
            else
            {
                MarkInteractiveViewDirty();
                TryStartPendingInteractiveFrameBuild();
                InvalidateVisual();
            }

            // Keep the wheel on the map. An open palette must not scroll instead of zooming.
            Args.Handled = true;
        }

        /// <summary>
        /// Zooms the 2D map toward the supplied viewport point, anchoring on the field when outside bounds.
        /// </summary>
        /// <param name="PointerX">Pointer X in viewport pixels.</param>
        /// <param name="PointerY">Pointer Y in viewport pixels.</param>
        /// <param name="Factor">Zoom multiplier.</param>
        private void Zoom2DAtPoint
            (
            double PointerX,
            double PointerY,
            double Factor
            )
        {
            double OldZoom = ZoomFactor;
            double NewZoom = Math.Clamp(OldZoom * Factor, SatelliteMapLayout.MIN_ZOOM_FACTOR, SatelliteMapLayout.MAX_ZOOM_FACTOR);
            if (Math.Abs(NewZoom - OldZoom) < double.Epsilon)
                return;

            MapViewport Viewport = new MapViewport
            {
                Width = (float)Bounds.Width,
                Height = (float)Bounds.Height
            };
            if (Viewport.Width <= 0 || Viewport.Height <= 0)
            {
                ZoomFactor = NewZoom;
                return;
            }

            double AnchorLat;
            double AnchorLon;
            bool HaveAnchor;
            if (IsPresentedFrameFitted((int)Viewport.Width, (int)Viewport.Height))
            {
                // The picture is still the previous frame, letterboxed. Anchor on that picture, not the stretched viewport.
                HaveAnchor = TryPickLatLon((float)PointerX, (float)PointerY, out AnchorLat, out AnchorLon);
            }
            else
            {
                double OldMetresPerPixel = FieldRenderer.EstimateMetresPerPixel(CentreLatitude, OldZoom);
                HaveAnchor = MapProjection.ScreenToLatLon(
                    (float)PointerX,
                    (float)PointerY,
                    CentreLatitude,
                    CentreLongitude,
                    OldMetresPerPixel,
                    Viewport,
                    out AnchorLat,
                    out AnchorLon);
            }

            if (!HaveAnchor)
            {
                ZoomFactor = NewZoom;
                return;
            }

            if (Project != null && FieldBounds.TryFromProject(Project, out FieldBounds FieldExtent))
                (AnchorLat, AnchorLon) = FieldExtent.ClosestPoint(AnchorLat, AnchorLon);

            ZoomFactor = NewZoom;

            double NewMetresPerPixel = FieldRenderer.EstimateMetresPerPixel(CentreLatitude, NewZoom);
            MapProjection.LatLonToScreen(
                AnchorLat,
                AnchorLon,
                CentreLatitude,
                CentreLongitude,
                NewMetresPerPixel,
                Viewport,
                out float AnchorScreenX,
                out float AnchorScreenY);

            double DeltaScreenX = PointerX - AnchorScreenX;
            double DeltaScreenY = PointerY - AnchorScreenY;
            double MetresPerDegreeLon = METRES_PER_DEGREE_LATITUDE * Math.Cos(CentreLatitude * Math.PI / 180.0);
            CentreLongitude -= DeltaScreenX * NewMetresPerPixel / MetresPerDegreeLon;
            CentreLatitude += DeltaScreenY * NewMetresPerPixel / METRES_PER_DEGREE_LATITUDE;
        }

        /// <summary>
        /// Converts pointer delta in pixels to a geographic pan in decimal degrees.
        /// </summary>
        /// <param name="Dx">Horizontal pointer movement in pixels.</param>
        /// <param name="Dy">Vertical pointer movement in pixels.</param>
        private void Pan2D
            (
            double Dx,
            double Dy
            )
        {
            double MetresPerPixel = FieldRenderer.EstimateMetresPerPixel(CentreLatitude, ZoomFactor);
            double MetresPerDegreeLon = METRES_PER_DEGREE_LATITUDE * Math.Cos(CentreLatitude * Math.PI / 180.0);
            CentreLongitude -= Dx * MetresPerPixel / MetresPerDegreeLon;
            CentreLatitude += Dy * MetresPerPixel / METRES_PER_DEGREE_LATITUDE;
        }

        /// <summary>
        /// Notifies listeners that the view camera changed after user interaction.
        /// </summary>
        private void RaiseViewCameraChanged
            (
            )
        {
            // Snapshot the delegate so raises remain stable if a handler unsubscribes mid-invoke.
            EventHandler? Handler = ViewCentreChanged;
            Handler?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Publishes geographic coordinates for the pointer position to status bar listeners.
        /// </summary>
        /// <param name="ScreenX">Horizontal pointer coordinate in control pixels.</param>
        /// <param name="ScreenY">Vertical pointer coordinate in control pixels.</param>
        private void UpdatePointerStatusPosition
            (
            float ScreenX,
            float ScreenY
            )
        {
            if (!TryPickLatLon(ScreenX, ScreenY, out double Lat, out double Lon))
                return;

            Action<double, double>? Handler = PointerPositionChanged;
            Handler?.Invoke(Lat, Lon);
        }

        /// <summary>
        /// Notifies listeners that the pointer left the control.
        /// </summary>
        private void RaisePointerLeftView
            (
            )
        {
            EventHandler? Handler = PointerLeftView;
            Handler?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Hit-tests the view cube at a pointer position in control coordinates.
        /// </summary>
        private ViewCubeHit HitTestViewCube
            (
            Point Position
            )
        {
            int Width = Math.Max(MIN_VIEWPORT_DIMENSION, (int)Bounds.Width);
            int Height = Math.Max(MIN_VIEWPORT_DIMENSION, (int)Bounds.Height);
            SKRect Viewport = SKRect.Create(0, 0, Width, Height);
            return ViewCubeRenderer.HitTest(Viewport, OrbitHeadingDeg, OrbitPitchDeg, (float)Position.X, (float)Position.Y);
        }

        /// <summary>
        /// Updates hover highlighting for the view cube.
        /// </summary>
        private void UpdateViewCubeHover
            (
            Point Position
            )
        {
            if (ViewMode != ViewMode.ThreeD)
            {
                if (_ViewCubeHover.IsHit)
                {
                    _ViewCubeHover = ViewCubeHit.None;
                    InvalidateVisual();
                }

                return;
            }

            ViewCubeHit Hit = HitTestViewCube(Position);
            if ((Hit.Kind == _ViewCubeHover.Kind) && (Hit.Index == _ViewCubeHover.Index))
                return;

            _ViewCubeHover = Hit;
            InvalidateVisual();
        }

        /// <summary>
        /// Smoothly animates the orbit camera to the orientation for a view-cube hit.
        /// </summary>
        private void StartViewCubeAnimation
            (
            ViewCubeHit Hit
            )
        {
            (double TargetHeadingDeg, double TargetPitchDeg) = ViewCubeRenderer.ResolveTargetOrientation(Hit, OrbitHeadingDeg);
            StartOrientationAnimation(TargetHeadingDeg, TargetPitchDeg);
        }

        /// <summary>
        /// Smoothly animates the orbit camera to a target heading and pitch.
        /// </summary>
        private void StartOrientationAnimation
            (
            double TargetHeadingDeg,
            double TargetPitchDeg
            )
        {
            _ViewCubeAnimStartHeadingDeg = OrbitHeadingDeg;
            _ViewCubeAnimStartPitchDeg = OrbitPitchDeg;
            _ViewCubeAnimTargetHeadingDeg = TargetHeadingDeg;
            _ViewCubeAnimTargetPitchDeg = TargetPitchDeg;
            _ViewCubeAnimStartTicks = Environment.TickCount64;
            BeginLayered3DInteractionDefer();

            if (_ViewCubeAnimTimer == null)
            {
                _ViewCubeAnimTimer = new Avalonia.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(1000.0 / VIEW_CUBE_ANIMATION_FPS)
                };
                _ViewCubeAnimTimer.Tick += OnViewCubeAnimationTick;
            }

            if (!_ViewCubeAnimTimer.IsEnabled)
                _ViewCubeAnimTimer.Start();

            InvalidateVisual();
        }

        /// <summary>
        /// Hit-tests the top-right compass at a pointer position.
        /// </summary>
        private bool HitTestCompass
            (
            Point Position
            )
        {
            if (ViewMode != ViewMode.ThreeD)
                return false;

            int Width = Math.Max(MIN_VIEWPORT_DIMENSION, (int)Bounds.Width);
            int Height = Math.Max(MIN_VIEWPORT_DIMENSION, (int)Bounds.Height);
            SKRect Viewport = SKRect.Create(0, 0, Width, Height);
            return ViewCompassRenderer.HitTest(Viewport, (float)Position.X, (float)Position.Y);
        }

        /// <summary>
        /// Stops an in-progress view-cube camera animation.
        /// </summary>
        private void StopViewCubeAnimation
            (
            )
        {
            _ViewCubeAnimTimer?.Stop();
        }

        /// <summary>
        /// Advances the view-cube camera animation by one frame.
        /// </summary>
        private void OnViewCubeAnimationTick
            (
            object? Sender,
            EventArgs Args
            )
        {
            double ElapsedMs = Environment.TickCount64 - _ViewCubeAnimStartTicks;
            double LinearT = Math.Clamp(ElapsedMs / VIEW_CUBE_ANIMATION_MS, MIN_OPACITY_UNIT, ANIMATION_EASE_IN_FACTOR);
            double T = ANIMATION_EASE_IN_FACTOR - ((ANIMATION_EASE_IN_FACTOR - LinearT) * (ANIMATION_EASE_IN_FACTOR - LinearT));

            OrbitHeadingDeg = LerpHeadingDegrees(_ViewCubeAnimStartHeadingDeg, _ViewCubeAnimTargetHeadingDeg, T);
            OrbitPitchDeg = _ViewCubeAnimStartPitchDeg + ((_ViewCubeAnimTargetPitchDeg - _ViewCubeAnimStartPitchDeg) * T);
            RaiseViewCameraChanged();
            InvalidateVisual();

            if (LinearT >= ANIMATION_EASE_IN_FACTOR)
            {
                OrbitHeadingDeg = _ViewCubeAnimTargetHeadingDeg;
                OrbitPitchDeg = _ViewCubeAnimTargetPitchDeg;
                _ViewCubeAnimTimer?.Stop();
                EndLayered3DInteractionDefer();
            }
        }

        /// <summary>
        /// Interpolates heading along the shortest arc on a 360-degree circle.
        /// </summary>
        private static double LerpHeadingDegrees
            (
            double FromDeg,
            double ToDeg,
            double T
            )
        {
            double Delta = ((ToDeg - FromDeg + LERP_HEADING_WRAP_OFFSET_DEG) % DEGREES_IN_FULL_CIRCLE) - LERP_HEADING_HALF_CIRCLE_DEG;
            double Value = FromDeg + (Delta * T);
            return (Value + DEGREES_IN_FULL_CIRCLE) % DEGREES_IN_FULL_CIRCLE;
        }

        /// <summary>
        /// Centres and zooms the 2D view to fit the current project field bounds.
        /// </summary>
        public void FitToField
            (
            )
        {
            if (!FieldBounds.TryFromProject(Project, out FieldBounds Field))
                return;

            int Width = Math.Max(MIN_VIEWPORT_DIMENSION, (int)Bounds.Width);
            int Height = Math.Max(MIN_VIEWPORT_DIMENSION, (int)Bounds.Height);
            MapViewFitResult Fit = MapViewFitter.Fit(Field, Width, Height);

            CentreLatitude = Fit.CentreLat;
            CentreLongitude = Fit.CentreLon;
            ZoomFactor = Fit.ZoomFactor;
            OrbitCentreLatitude = Fit.CentreLat;
            OrbitCentreLongitude = Fit.CentreLon;
            RaiseViewCameraChanged();
            InvalidateVisual();
        }
    }
}
