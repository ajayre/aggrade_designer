using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Rendering;

namespace AgGradeDesigner.Controls
{
    /// <summary>
    /// Well, road, reference-point, and exclusion placement on the field viewer. Clicks add points and polyline vertices
    /// the same way as the sidebar tools, but this code does not call those tools.
    /// </summary>
    public partial class FieldViewerControl
    {
        /// <summary>Pointer movement at or below this distance is a click, not a pan.</summary>
        private const double FEATURE_CLICK_DRAG_THRESHOLD_PX = 5.0;

        /// <summary>Second press of a double-click. It finishes well, road, or reference-point placement.</summary>
        private const int FEATURE_DOUBLE_CLICK_COUNT = 2;

        /// <summary>Screen distance that selects a vertex for dragging.</summary>
        private const double FEATURE_VERTEX_HIT_RADIUS_PX = 12.0;

        /// <summary>Pointer distance at which a well or road point snaps onto a reference point.</summary>
        private const double REFERENCE_SNAP_RADIUS_PX = 10.0;

        /// <summary>Radius of a committed or newly placed well marker.</summary>
        private const double FEATURE_WELL_RADIUS_PX = 6.0;

        /// <summary>The pad circle's radius is half its diameter.</summary>
        private const double PAD_RADIUS_OF_DIAMETER = 0.5;

        /// <summary>Radius of a centreline vertex that can be dragged.</summary>
        private const double FEATURE_HANDLE_RADIUS_PX = 7.0;

        /// <summary>Fill for a well or road vertex that has been saved.</summary>
        private static readonly IBrush FeatureFillBrush = new SolidColorBrush(Color.FromRgb(61, 181, 74));

        /// <summary>Fill for a well or road vertex while it is being created or edited.</summary>
        private static readonly IBrush FeatureEditFillBrush = new SolidColorBrush(Color.FromRgb(242, 148, 36));

        /// <summary>Stroke around wells and vertices.</summary>
        private static readonly IPen FeatureOutlinePen = new Pen(Brushes.White, 1.5);

        /// <summary>Centreline of a saved road.</summary>
        private static readonly IPen FeatureRoadPen = new Pen(FeatureFillBrush, 2.5);

        /// <summary>Centreline of a road that is being created or edited.</summary>
        private static readonly IPen FeatureEditRoadPen = new Pen(FeatureEditFillBrush, 2.5);

        /// <summary>Darker grey for the toe, the outer dashed pair.</summary>
        private const byte FEATURE_TOE_GREY = 96;

        /// <summary>Lighter grey for the road-bed edges, drawn inside the toes.</summary>
        private const byte FEATURE_BED_GREY = 176;

        /// <summary>Stroke width of the dashed guide lines.</summary>
        private const double FEATURE_GUIDE_THICKNESS = 1.5;

        /// <summary>Dash length of a guide line, in pixels.</summary>
        private const double FEATURE_GUIDE_DASH_ON = 6.0;

        /// <summary>Gap length of a guide line, in pixels.</summary>
        private const double FEATURE_GUIDE_DASH_OFF = 4.0;

        /// <summary>Dash pattern shared by the toe and the 2× blade-width lines.</summary>
        private static readonly double[] FeatureGuideDash = new double[] { FEATURE_GUIDE_DASH_ON, FEATURE_GUIDE_DASH_OFF };

        /// <summary>Dashed toe of a road, both while it is being drawn and after it is saved.</summary>
        private static readonly IPen FeatureToePen = new Pen(
            new SolidColorBrush(Color.FromRgb(FEATURE_TOE_GREY, FEATURE_TOE_GREY, FEATURE_TOE_GREY)),
            FEATURE_GUIDE_THICKNESS,
            new DashStyle(FeatureGuideDash, 0));

        /// <summary>Dashed edges of the road bed. Both sides move when the bed width changes.</summary>
        private static readonly IPen FeatureBedPen = new Pen(
            new SolidColorBrush(Color.FromRgb(FEATURE_BED_GREY, FEATURE_BED_GREY, FEATURE_BED_GREY)),
            FEATURE_GUIDE_THICKNESS,
            new DashStyle(FeatureGuideDash, 0));

        /// <summary>True while an add click is waiting to see whether the pointer pans instead.</summary>
        private bool _FeatureAddArmed;

        /// <summary>True when the add gesture moved far enough to pan instead of placing a point.</summary>
        private bool _FeatureAddExceeded;

        /// <summary>Pointer position where an add gesture started.</summary>
        private Point _FeaturePressPoint;

        /// <summary>True while a vertex of the feature being edited is being dragged.</summary>
        private bool _IsFeatureVertexDragging;

        /// <summary>Index of the vertex being dragged.</summary>
        private int _FeatureDragVertexIndex = -1;

        /// <summary>True when <see cref="_FeatureDragVertexIndex"/> refers to an unsaved well, not a road vertex.</summary>
        private bool _FeatureDragIsDraftWell;

        /// <summary>True when <see cref="_FeatureDragVertexIndex"/> refers to an unsaved reference point.</summary>
        private bool _FeatureDragIsDraftReference;

        /// <summary>True while a proposed road segment is following the pointer.</summary>
        private bool _HasRoadPreview;

        /// <summary>True after the pointer has moved over the field, so Shift can update the segment without another move.</summary>
        private bool _HasRoadHover;

        /// <summary>Last pointer position over the field, in control pixels.</summary>
        private Point _RoadHoverPosition;

        /// <summary>True when Shift is holding the next road segment on a 15° step.</summary>
        private bool _RoadSegmentSnapHeld;

        /// <summary>Window that hears Shift while a road point is being placed. The map itself may not have keyboard focus.</summary>
        private TopLevel? _RoadSnapTopLevel;

        /// <summary>Shift handler subscribed on <see cref="_RoadSnapTopLevel"/>.</summary>
        private EventHandler<KeyEventArgs>? _RoadSegmentSnapKeyHandler;

        /// <summary>Latitude of the proposed next road vertex, in decimal degrees.</summary>
        private double _RoadPreviewLatitude;

        /// <summary>Longitude of the proposed next road vertex, in decimal degrees.</summary>
        private double _RoadPreviewLongitude;

        /// <summary>Pointer position in control pixels while the first road point is being chosen.</summary>
        private Point _RoadPreviewScreen;

        /// <summary>True while a proposed well pad is following the pointer.</summary>
        private bool _HasWellPreview;

        /// <summary>Pointer position in control pixels while the next well pad is being chosen.</summary>
        private Point _WellPreviewScreen;

        /// <summary>True while a proposed reference-point X is following the pointer.</summary>
        private bool _HasReferencePreview;

        /// <summary>Pointer position in control pixels while the next reference point is being chosen.</summary>
        private Point _ReferencePreviewScreen;

        /// <summary>Half-width of a reference-point X, matching a benchmark triangle.</summary>
        private const double REFERENCE_CROSS_HALF_PX = 8.0;

        /// <summary>Stroke width of the gold or orange reference-point X.</summary>
        private const double REFERENCE_CROSS_THICKNESS = 1.5;

        /// <summary>White stroke drawn under the X so it reads like a benchmark outline.</summary>
        private const double REFERENCE_CROSS_OUTLINE_THICKNESS = 4.5;

        /// <summary>Horizontal gap between a reference-point X and its name, matching benchmarks.</summary>
        private const double REFERENCE_LABEL_OFFSET_X = 6.0;

        /// <summary>How far the name baseline sits above the X centre, matching benchmarks.</summary>
        private const double REFERENCE_LABEL_OFFSET_Y = 4.0;

        /// <summary>Name size in pixels, matching benchmark labels.</summary>
        private const double REFERENCE_LABEL_FONT_SIZE = 11.0;

        /// <summary>White halo around the name so it stays readable on the field and on satellite imagery.</summary>
        private const double REFERENCE_LABEL_HALO_PX = 1.0;

        /// <summary>Benchmark gold used for a saved reference-point X.</summary>
        private const byte REFERENCE_GOLD_RED = 212;

        /// <summary>Benchmark gold used for a saved reference-point X.</summary>
        private const byte REFERENCE_GOLD_GREEN = 160;

        /// <summary>Benchmark gold used for a saved reference-point X.</summary>
        private const byte REFERENCE_GOLD_BLUE = 23;

        /// <summary>Dark name colour used on a light field, matching benchmark labels.</summary>
        private const byte REFERENCE_LABEL_DARK = 30;

        /// <summary>Fill for a saved reference-point X. Same gold as a benchmark triangle.</summary>
        private static readonly IBrush ReferenceFillBrush = new SolidColorBrush(
            Color.FromRgb(REFERENCE_GOLD_RED, REFERENCE_GOLD_GREEN, REFERENCE_GOLD_BLUE));

        /// <summary>Gold stroke of a saved reference-point X.</summary>
        private static readonly IPen ReferenceCrossPen = new Pen(ReferenceFillBrush, REFERENCE_CROSS_THICKNESS);

        /// <summary>Orange stroke of a reference point that is being created or edited.</summary>
        private static readonly IPen ReferenceEditCrossPen = new Pen(FeatureEditFillBrush, REFERENCE_CROSS_THICKNESS);

        /// <summary>White outline drawn under a reference-point X.</summary>
        private static readonly IPen ReferenceCrossOutlinePen = new Pen(Brushes.White, REFERENCE_CROSS_OUTLINE_THICKNESS);

        /// <summary>Name colour on a light field.</summary>
        private static readonly IBrush ReferenceLabelBrush = new SolidColorBrush(
            Color.FromRgb(REFERENCE_LABEL_DARK, REFERENCE_LABEL_DARK, REFERENCE_LABEL_DARK));

        /// <summary>Shared well and road edit session. Null until the main window assigns it.</summary>
        public FeatureEditSession? FeatureEditSession { get; set; }

        /// <summary>
        /// Commits the open well, road, or reference-point add, the same as Save in the Features panel.
        /// A double-click while adding calls this after the point from the first click is already placed.
        /// </summary>
        public Action? RequestCommitFieldFeatures { get; set; }

        /// <summary>
        /// True while a feature edit should receive clicks instead of the sidebar map tools.
        /// </summary>
        /// <returns>True when an add or edit session is open.</returns>
        private bool IsFieldFeatureEditActive
            (
            )
        {
            return (FeatureEditSession != null) && FeatureEditSession.IsActive;
        }

        /// <summary>
        /// Arms a placement click, or starts a vertex drag when the press hits a point already placed.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        /// <returns>True when the press is a vertex drag and must not pan the map.</returns>
        private bool TryBeginFieldFeaturePress
            (
            Point Position
            )
        {
            _FeatureAddArmed = false;
            _FeatureAddExceeded = false;
            _IsFeatureVertexDragging = false;
            _FeatureDragVertexIndex = -1;
            _FeatureDragIsDraftWell = false;
            _FeatureDragIsDraftReference = false;

            if (!CanUseFieldFeaturePointer())
                return false;

            FeatureEditSession Session = FeatureEditSession!;
            if ((Session.Mode == FeatureEditMode.EditWell) ||
                (Session.Mode == FeatureEditMode.EditRoad) ||
                (Session.Mode == FeatureEditMode.EditExclusion) ||
                (Session.Mode == FeatureEditMode.EditExit) ||
                (Session.Mode == FeatureEditMode.EditPivot) ||
                (Session.Mode == FeatureEditMode.EditReferencePoint))
            {
                if (!TryHitEditableVertex(Position, out int Index))
                    return false;

                // Dragging a vertex replaces pan for this gesture.
                BeginFeaturePointDrag(Index, DraftWell: false);
                return true;
            }

            if (Session.Mode == FeatureEditMode.AddWells)
            {
                // A press on a well already clicked moves that well. Empty ground still places or pans.
                if (TryHitDraftWell(Position, out int WellIndex))
                {
                    BeginFeaturePointDrag(WellIndex, DraftWell: true);
                    return true;
                }
            }
            else if (Session.Mode == FeatureEditMode.AddReferencePoints)
            {
                // A press on a point already clicked moves that point. Empty ground still places it.
                if (TryHitDraftReference(Position, out int PointIndex))
                {
                    BeginFeaturePointDrag(PointIndex, DraftReference: true);
                    return true;
                }
            }
            else if ((Session.Mode == FeatureEditMode.AddRoad) || (Session.Mode == FeatureEditMode.AddExclusion) || (Session.Mode == FeatureEditMode.AddExit) || (Session.Mode == FeatureEditMode.AddPivot))
            {
                if (TryHitEditableVertex(Position, out int VertexIndex))
                {
                    BeginFeaturePointDrag(VertexIndex, DraftWell: false);
                    return true;
                }
            }

            if ((Session.Mode == FeatureEditMode.AddWells) ||
                Session.IsAddingRoad ||
                (Session.Mode == FeatureEditMode.AddExclusion) ||
                (Session.Mode == FeatureEditMode.AddExit) ||
                (Session.Mode == FeatureEditMode.AddPivot) ||
                (Session.Mode == FeatureEditMode.AddReferencePoints))
            {
                _FeatureAddArmed = true;
                _FeaturePressPoint = Position;
            }

            return false;
        }

        /// <summary>
        /// Starts a drag that moves one placed point and does not pan the map.
        /// </summary>
        /// <param name="Index">Index of the well, reference point, or road vertex.</param>
        /// <param name="DraftWell">True when <paramref name="Index"/> is an unsaved well.</param>
        /// <param name="DraftReference">True when <paramref name="Index"/> is an unsaved reference point.</param>
        private void BeginFeaturePointDrag
            (
            int Index,
            bool DraftWell = false,
            bool DraftReference = false
            )
        {
            _IsFeatureVertexDragging = true;
            _FeatureDragVertexIndex = Index;
            _FeatureDragIsDraftWell = DraftWell;
            _FeatureDragIsDraftReference = DraftReference;
        }

        /// <summary>
        /// Keeps a short add press from panning, then lets a longer drag pan the map.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        /// <param name="BlockNavigation">True when the gesture is still a click and must not pan.</param>
        /// <returns>True when the caller should stop processing the move.</returns>
        private bool TryAdvanceFieldFeatureAddGesture
            (
            Point Position,
            out bool BlockNavigation
            )
        {
            BlockNavigation = false;
            if (!_FeatureAddArmed)
                return false;

            double Dx = Position.X - _FeaturePressPoint.X;
            double Dy = Position.Y - _FeaturePressPoint.Y;
            if ((Math.Abs(Dx) <= FEATURE_CLICK_DRAG_THRESHOLD_PX) &&
                (Math.Abs(Dy) <= FEATURE_CLICK_DRAG_THRESHOLD_PX))
            {
                // Same click-versus-pan rule as the point and polyline tools.
                BlockNavigation = true;
                return false;
            }

            _FeatureAddExceeded = true;
            return false;
        }

        /// <summary>
        /// Places a point on click, or finishes a vertex drag.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        /// <param name="AngleSnap">True when Shift is held and the new road segment should use 15° steps.</param>
        /// <returns>True when the feature editor consumed the release.</returns>
        private bool TryCompleteFieldFeaturePointer
            (
            Point Position,
            bool AngleSnap
            )
        {
            if (_IsFeatureVertexDragging)
            {
                MoveFieldFeatureVertex(Position);
                _IsFeatureVertexDragging = false;
                _FeatureDragVertexIndex = -1;
                _FeatureDragIsDraftWell = false;
                _FeatureDragIsDraftReference = false;
                return true;
            }

            if (_FeatureAddArmed && !_FeatureAddExceeded)
            {
                PlaceFieldFeature(Position, AngleSnap);
                _FeatureAddArmed = false;
                return true;
            }

            _FeatureAddArmed = false;
            return false;
        }

        /// <summary>
        /// Moves the dragged vertex to the pointer when it is inside the field.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        private void MoveFieldFeatureVertex
            (
            Point Position
            )
        {
            if ((FeatureEditSession == null) || (_FeatureDragVertexIndex < 0))
                return;

            // A road vertex may sit outside the field. The drawn road is clipped to the boundary.
            // An exclusion may hang over the edge, like trees that stand along it.
            bool AllowOutside = !_FeatureDragIsDraftWell &&
                !_FeatureDragIsDraftReference &&
                ((FeatureEditSession.Mode == FeatureEditMode.AddRoad) ||
                    (FeatureEditSession.Mode == FeatureEditMode.EditRoad) ||
                    FeatureEditSession.IsMarkingExit ||
                    FeatureEditSession.IsDrawingExclusion);
            if (!TryPickWellOrRoadLatLon(Position, PreviewPick: false, AllowOutside, out double Latitude, out double Longitude))
                return;

            if (_FeatureDragIsDraftWell)
                FeatureEditSession.TryMoveDraftWell(_FeatureDragVertexIndex, Latitude, Longitude);
            else if (_FeatureDragIsDraftReference)
                FeatureEditSession.TryMoveDraftReference(_FeatureDragVertexIndex, Latitude, Longitude);
            else
                FeatureEditSession.TryMoveEditableVertex(_FeatureDragVertexIndex, Latitude, Longitude);

            InvalidateVisual();
        }

        /// <summary>
        /// Adds a well centre or a road vertex at the click.
        /// A road segment after the first point follows the Shift snap when it is held.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        /// <param name="AngleSnap">True when Shift is held and the new road segment should use 15° steps.</param>
        private void PlaceFieldFeature
            (
            Point Position,
            bool AngleSnap
            )
        {
            if (FeatureEditSession == null)
                return;

            bool AllowOutside = FeatureEditSession.IsAddingRoad || FeatureEditSession.IsDrawingExclusion || FeatureEditSession.IsMarkingExit;
            if (!TryPickWellOrRoadLatLon(Position, PreviewPick: false, AllowOutside, out double Latitude, out double Longitude, out Point Screen))
                return;

            // Shift locks the click to the same ray the preview is showing.
            if (!TryApplyRoadSegmentSnap(AngleSnap, Position, Screen, PreviewPick: false, ref Latitude, ref Longitude, ref Screen))
                return;

            if (FeatureEditSession.Mode == FeatureEditMode.AddWells)
                FeatureEditSession.AddWellAt(Latitude, Longitude);
            else if (FeatureEditSession.Mode == FeatureEditMode.AddReferencePoints)
                FeatureEditSession.AddReferenceAt(Latitude, Longitude);
            else if (FeatureEditSession.Mode == FeatureEditMode.AddRoad)
                FeatureEditSession.AppendRoadVertex(Latitude, Longitude);
            else if (FeatureEditSession.Mode == FeatureEditMode.AddEdgeRoad)
                FeatureEditSession.AddEdgeRoadClick(Latitude, Longitude);
            else if (FeatureEditSession.Mode == FeatureEditMode.AddExclusion)
                FeatureEditSession.AppendExclusionVertex(Latitude, Longitude);
            else if (FeatureEditSession.Mode == FeatureEditMode.AddExit)
                FeatureEditSession.AddExitClick(Latitude, Longitude);
            else if (FeatureEditSession.Mode == FeatureEditMode.AddPivot)
                FeatureEditSession.PlacePivotAt(Latitude, Longitude);

            InvalidateVisual();
        }

        /// <summary>
        /// Moves the road preview to the pointer. Before the first click that is two circles.
        /// After the first click it is the next straight segment. Shift snaps that segment to 15° steps.
        /// Overlay only: the field picture is not rebuilt.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        /// <param name="AngleSnap">True when Shift is held and the new road segment should use 15° steps.</param>
        private void UpdateRoadPointerPreview
            (
            Point Position,
            bool AngleSnap
            )
        {
            _RoadHoverPosition = Position;
            _HasRoadHover = true;
            _RoadSegmentSnapHeld = AngleSnap;

            FeatureEditSession? Session = FeatureEditSession;
            // The pivot follows the pointer only until it is placed.
            bool IsNewPivot = (Session != null) && (Session.Mode == FeatureEditMode.AddPivot) && !Session.IsPivotPlaced;
            bool WantPreview = (Session != null) &&
                (Session.IsAddingRoad || (Session.Mode == FeatureEditMode.AddExclusion) || (Session.Mode == FeatureEditMode.AddExit) || IsNewPivot) &&
                !_IsFeatureVertexDragging &&
                CanUseFieldFeaturePointer();
            if (!WantPreview)
            {
                ClearRoadPreview();
                return;
            }

            if (!TryPickWellOrRoadLatLon(Position, PreviewPick: true, AllowOutside: !IsNewPivot, out double Latitude, out double Longitude, out Point Screen))
            {
                ClearRoadPreview();
                return;
            }

            // The snapped point could not be placed on the map. Hide the segment.
            if (!TryApplyRoadSegmentSnap(AngleSnap, Position, Screen, PreviewPick: true, ref Latitude, ref Longitude, ref Screen))
            {
                ClearRoadPreview();
                return;
            }

            if (_HasRoadPreview &&
                (Latitude == _RoadPreviewLatitude) &&
                (Longitude == _RoadPreviewLongitude) &&
                (_RoadPreviewScreen == Screen))
                return;

            _HasRoadPreview = true;
            _RoadPreviewLatitude = Latitude;
            _RoadPreviewLongitude = Longitude;
            _RoadPreviewScreen = Screen;
            InvalidateVisual();
        }

        /// <summary>
        /// Snaps the proposed next road point onto a 15° ray when Shift is held.
        /// The ray starts at the last vertex already placed. A reference point under the pointer is kept.
        /// </summary>
        /// <param name="AngleSnap">True when Shift is held.</param>
        /// <param name="Pointer">Pointer position in control pixels.</param>
        /// <param name="PickedScreen">Screen position after reference-point snap, or the pointer when there was none.</param>
        /// <param name="PreviewPick">True to use the cached preview pick.</param>
        /// <param name="Latitude">Latitude in decimal degrees. Replaced when the point snaps.</param>
        /// <param name="Longitude">Longitude in decimal degrees. Replaced when the point snaps.</param>
        /// <param name="Screen">Screen position. Replaced when the point snaps.</param>
        /// <returns>False when the snapped point cannot be placed on the map.</returns>
        private bool TryApplyRoadSegmentSnap
            (
            bool AngleSnap,
            Point Pointer,
            Point PickedScreen,
            bool PreviewPick,
            ref double Latitude,
            ref double Longitude,
            ref Point Screen
            )
        {
            if (!AngleSnap)
                return true;

            FeatureEditSession? Session = FeatureEditSession;
            if (Session == null)
                return true;

            // The aimed segment runs from the last placed vertex to the pointer.
            bool AddingNextPoint = ((Session.Mode == FeatureEditMode.AddRoad) || (Session.Mode == FeatureEditMode.AddExclusion)) &&
                !_IsFeatureVertexDragging &&
                (Session.EditableVertices.Count >= 1);
            if (!AddingNextPoint)
                return true;

            // The pointer is on a reference point. That snap is the location the user is aiming at.
            if (PickedScreen != Pointer)
                return true;

            DraftVertex Origin = Session.EditableVertices[Session.EditableVertices.Count - 1];
            if (!TryProjectRoadPreviewPoint(Origin.Latitude, Origin.Longitude, out Point OriginScreen))
                return true;

            if (!RoadSegmentSnap.TrySnapScreenPoint(
                OriginScreen.X,
                OriginScreen.Y,
                Pointer.X,
                Pointer.Y,
                out double SnappedX,
                out double SnappedY))
                return true;

            bool Picked = PreviewPick
                ? TryPickRoadPreviewLatLon((float)SnappedX, (float)SnappedY, out double SnapLatitude, out double SnapLongitude)
                : TryPickLatLon((float)SnappedX, (float)SnappedY, out SnapLatitude, out SnapLongitude);
            // Outside the field is allowed. The road is clipped to the boundary when it is drawn and hauled.
            if (!Picked)
                return false;

            Latitude = SnapLatitude;
            Longitude = SnapLongitude;
            Screen = new Point(SnappedX, SnappedY);
            return true;
        }

        /// <summary>
        /// Hears Shift even when the features panel has keyboard focus, and redraws the segment in place.
        /// </summary>
        /// <param name="Args">Visual-tree attachment arguments.</param>
        protected override void OnAttachedToVisualTree
            (
            VisualTreeAttachmentEventArgs Args
            )
        {
            base.OnAttachedToVisualTree(Args);
            _RoadSnapTopLevel = TopLevel.GetTopLevel(this);
            if (_RoadSnapTopLevel == null)
                return;

            _RoadSegmentSnapKeyHandler = OnRoadSegmentSnapKey;
            _RoadSnapTopLevel.AddHandler(
                InputElement.KeyDownEvent,
                _RoadSegmentSnapKeyHandler,
                RoutingStrategies.Tunnel,
                handledEventsToo: true);
            _RoadSnapTopLevel.AddHandler(
                InputElement.KeyUpEvent,
                _RoadSegmentSnapKeyHandler,
                RoutingStrategies.Tunnel,
                handledEventsToo: true);
        }

        /// <summary>
        /// Drops the Shift listener when the viewer leaves the window.
        /// </summary>
        /// <param name="Args">Visual-tree detachment arguments.</param>
        protected override void OnDetachedFromVisualTree
            (
            VisualTreeAttachmentEventArgs Args
            )
        {
            if ((_RoadSnapTopLevel != null) && (_RoadSegmentSnapKeyHandler != null))
            {
                _RoadSnapTopLevel.RemoveHandler(InputElement.KeyDownEvent, _RoadSegmentSnapKeyHandler);
                _RoadSnapTopLevel.RemoveHandler(InputElement.KeyUpEvent, _RoadSegmentSnapKeyHandler);
            }

            _RoadSnapTopLevel = null;
            _RoadSegmentSnapKeyHandler = null;
            base.OnDetachedFromVisualTree(Args);
        }

        /// <summary>
        /// Turns the 15° road snap on and off as Shift is pressed, without waiting for the pointer to move.
        /// </summary>
        /// <param name="Sender">Window that received the key.</param>
        /// <param name="Args">Key event arguments.</param>
        private void OnRoadSegmentSnapKey
            (
            object? Sender,
            KeyEventArgs Args
            )
        {
            if ((Args.Key != Key.LeftShift) && (Args.Key != Key.RightShift))
                return;

            if (!_HasRoadHover)
                return;

            bool Snap = Args.RoutedEvent == InputElement.KeyDownEvent;
            if (Snap == _RoadSegmentSnapHeld)
                return;

            _RoadSegmentSnapHeld = Snap;
            UpdateRoadPointerPreview(_RoadHoverPosition, Snap);
        }

        /// <summary>
        /// Drops the proposed segment when the pointer leaves the field or road placement stops.
        /// </summary>
        private void ClearRoadPreview
            (
            )
        {
            if (!_HasRoadPreview)
                return;

            _HasRoadPreview = false;
            InvalidateVisual();
        }

        /// <summary>
        /// Moves the next well pad circle to the pointer. Overlay only: the field picture is not rebuilt.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        private void UpdateWellPointerPreview
            (
            Point Position
            )
        {
            FeatureEditSession? Session = FeatureEditSession;
            bool WantPreview = (Session != null) &&
                (Session.Mode == FeatureEditMode.AddWells) &&
                !_IsFeatureVertexDragging &&
                CanUseFieldFeaturePointer();
            if (!WantPreview)
            {
                ClearWellPreview();
                return;
            }

            if (!TryPickWellOrRoadLatLon(Position, PreviewPick: true, AllowOutside: false, out _, out _, out Point Screen))
            {
                ClearWellPreview();
                return;
            }

            if (_HasWellPreview && (_WellPreviewScreen == Screen))
                return;

            _HasWellPreview = true;
            _WellPreviewScreen = Screen;
            InvalidateVisual();
        }

        /// <summary>
        /// Drops the proposed pad when the pointer leaves the field or well placement stops.
        /// </summary>
        private void ClearWellPreview
            (
            )
        {
            if (!_HasWellPreview)
                return;

            _HasWellPreview = false;
            InvalidateVisual();
        }

        /// <summary>
        /// Moves the next reference-point X to the pointer. There is no pad circle.
        /// Overlay only: the field picture is not rebuilt.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        private void UpdateReferencePointerPreview
            (
            Point Position
            )
        {
            FeatureEditSession? Session = FeatureEditSession;
            bool WantPreview = (Session != null) &&
                (Session.Mode == FeatureEditMode.AddReferencePoints) &&
                !_IsFeatureVertexDragging &&
                CanUseFieldFeaturePointer();
            if (!WantPreview)
            {
                ClearReferencePreview();
                return;
            }

            EnsureSurfaceBuiltForFit();
            if (!TryPickRoadPreviewLatLon((float)Position.X, (float)Position.Y, out double Latitude, out double Longitude) ||
                !_Surface.IsInsideValidRegion(Latitude, Longitude))
            {
                ClearReferencePreview();
                return;
            }

            if (_HasReferencePreview && (_ReferencePreviewScreen == Position))
                return;

            _HasReferencePreview = true;
            _ReferencePreviewScreen = Position;
            InvalidateVisual();
        }

        /// <summary>
        /// Drops the proposed X when the pointer leaves the field or placement stops.
        /// </summary>
        private void ClearReferencePreview
            (
            )
        {
            if (!_HasReferencePreview)
                return;

            _HasReferencePreview = false;
            InvalidateVisual();
        }

        /// <summary>
        /// Converts a screen point to a field location inside the rendered survey.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <returns>True when the point is inside the field in 2D.</returns>
        private bool TryPickFeatureLatLon
            (
            Point Position,
            out double Latitude,
            out double Longitude
            )
        {
            Latitude = 0.0;
            Longitude = 0.0;
            if (!CanUseFieldFeaturePointer() || (Project == null))
                return false;

            EnsureSurfaceBuiltForFit();
            if (!TryPickLatLon((float)Position.X, (float)Position.Y, out Latitude, out Longitude))
                return false;

            // Keep new and dragged points on the surveyed field.
            return _Surface.IsInsideValidRegion(Latitude, Longitude);
        }

        /// <summary>
        /// Picks a well or road location, snapping it onto a reference point when the pointer is close.
        /// Reference-point placement keeps the raw pointer. A snapped point uses the reference point's own coordinates.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        /// <param name="PreviewPick">True to use the cached preview pick, which does not rescan the elevation grid.</param>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <param name="AllowOutside">True when a road point may lie outside the field. Wells stay inside.</param>
        /// <returns>True when the location can be used.</returns>
        private bool TryPickWellOrRoadLatLon
            (
            Point Position,
            bool PreviewPick,
            bool AllowOutside,
            out double Latitude,
            out double Longitude
            )
        {
            return TryPickWellOrRoadLatLon(Position, PreviewPick, AllowOutside, out Latitude, out Longitude, out _);
        }

        /// <summary>
        /// Picks a well or road location and the screen point it should be drawn at.
        /// A snap draws at the reference point. Otherwise the drawing stays on the pointer.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        /// <param name="PreviewPick">True to use the cached preview pick, which does not rescan the elevation grid.</param>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <param name="Screen">Screen position of the snapped reference point, or the pointer when there is no snap.</param>
        /// <param name="AllowOutside">True when a road point may lie outside the field. Wells stay inside.</param>
        /// <returns>True when the location can be used.</returns>
        private bool TryPickWellOrRoadLatLon
            (
            Point Position,
            bool PreviewPick,
            bool AllowOutside,
            out double Latitude,
            out double Longitude,
            out Point Screen
            )
        {
            Latitude = 0.0;
            Longitude = 0.0;
            Screen = Position;
            if (!SnapsWellOrRoadPointer())
                return TryPickFeatureLatLon(Position, out Latitude, out Longitude);

            EnsureSurfaceBuiltForFit();
            // The pointer can be a few pixels off the symbol. The stored point is still the reference location.
            if (TrySnapToReferencePoint(Position, out double SnapLatitude, out double SnapLongitude, out Point SnapScreen) &&
                _Surface.IsInsideValidRegion(SnapLatitude, SnapLongitude))
            {
                Latitude = SnapLatitude;
                Longitude = SnapLongitude;
                Screen = SnapScreen;
                return true;
            }

            bool Picked = PreviewPick
                ? TryPickRoadPreviewLatLon((float)Position.X, (float)Position.Y, out Latitude, out Longitude)
                : TryPickLatLon((float)Position.X, (float)Position.Y, out Latitude, out Longitude);
            if (!Picked)
                return false;

            if (AllowOutside)
                return true;

            return _Surface.IsInsideValidRegion(Latitude, Longitude);
        }

        /// <summary>
        /// True when the open edit is placing or moving a well, a road, or an exclusion, not a reference point.
        /// </summary>
        /// <returns>True when the pointer should snap to reference points.</returns>
        private bool SnapsWellOrRoadPointer
            (
            )
        {
            if ((FeatureEditSession == null) || _FeatureDragIsDraftReference)
                return false;

            FeatureEditMode Mode = FeatureEditSession.Mode;
            return (Mode == FeatureEditMode.AddWells) ||
                (Mode == FeatureEditMode.AddRoad) ||
                (Mode == FeatureEditMode.AddEdgeRoad) ||
                (Mode == FeatureEditMode.EditWell) ||
                (Mode == FeatureEditMode.EditRoad) ||
                FeatureEditSession.IsMarkingExit ||
                FeatureEditSession.IsPlacingPivot ||
                FeatureEditSession.IsDrawingExclusion;
        }

        /// <summary>
        /// Finds the saved reference point closest to the pointer, within the snap radius.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        /// <param name="Latitude">Latitude of that reference point, in decimal degrees.</param>
        /// <param name="Longitude">Longitude of that reference point, in decimal degrees.</param>
        /// <param name="Screen">Screen position of that reference point.</param>
        /// <returns>True when a reference point is within <see cref="REFERENCE_SNAP_RADIUS_PX"/>.</returns>
        private bool TrySnapToReferencePoint
            (
            Point Position,
            out double Latitude,
            out double Longitude,
            out Point Screen
            )
        {
            Latitude = 0.0;
            Longitude = 0.0;
            Screen = default;
            // A hidden point does not pull the pointer, because the user cannot see why it jumped.
            if ((Project == null) || !Project.ViewerState.Display.Features)
                return false;

            IReadOnlyList<ReferencePointFeature> Points = Project.Features.ReferencePoints;
            double BestDistanceSq = REFERENCE_SNAP_RADIUS_PX * REFERENCE_SNAP_RADIUS_PX;
            bool Found = false;
            for (int Index = 0; Index < Points.Count; Index++)
            {
                ReferencePointFeature PointOnField = Points[Index];
                if (!TryProjectFeature(PointOnField.Latitude, PointOnField.Longitude, out Point Drawn))
                    continue;

                double Dx = Position.X - Drawn.X;
                double Dy = Position.Y - Drawn.Y;
                double DistanceSq = (Dx * Dx) + (Dy * Dy);
                // A closer point replaces the current one. A point exactly on the radius still snaps.
                if (DistanceSq > BestDistanceSq)
                    continue;

                BestDistanceSq = DistanceSq;
                Latitude = PointOnField.Latitude;
                Longitude = PointOnField.Longitude;
                Screen = Drawn;
                Found = true;
            }

            return Found;
        }

        /// <summary>
        /// True when feature clicks are accepted: 2D, a survey is loaded, and an edit is open.
        /// </summary>
        /// <returns>True when the pointer may place or drag a feature.</returns>
        private bool CanUseFieldFeaturePointer
            (
            )
        {
            return IsFieldFeatureEditActive() &&
                (ViewMode == ViewMode.TwoD) &&
                (Project != null) &&
                Project.HasSurvey;
        }

        /// <summary>
        /// Finds the editable vertex closest to the pointer.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        /// <param name="Index">Index into the session's editable vertices.</param>
        /// <returns>True when a vertex is within the hit radius.</returns>
        private bool TryHitEditableVertex
            (
            Point Position,
            out int Index
            )
        {
            Index = -1;
            if ((FeatureEditSession == null) || (FeatureEditSession.EditableVertices.Count == 0))
                return false;

            double BestDistanceSq = FEATURE_VERTEX_HIT_RADIUS_PX * FEATURE_VERTEX_HIT_RADIUS_PX;
            IReadOnlyList<DraftVertex> Vertices = FeatureEditSession.EditableVertices;
            for (int VertexIndex = 0; VertexIndex < Vertices.Count; VertexIndex++)
            {
                if (!TryProjectFeature(Vertices[VertexIndex].Latitude, Vertices[VertexIndex].Longitude, out Point Drawn))
                    continue;

                double Dx = Position.X - Drawn.X;
                double Dy = Position.Y - Drawn.Y;
                double DistanceSq = (Dx * Dx) + (Dy * Dy);
                if (DistanceSq > BestDistanceSq)
                    continue;

                BestDistanceSq = DistanceSq;
                Index = VertexIndex;
            }

            return Index >= 0;
        }

        /// <summary>
        /// Finds the unsaved well closest to the pointer.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        /// <param name="Index">Index into the session's draft wells.</param>
        /// <returns>True when a well is within the hit radius.</returns>
        private bool TryHitDraftWell
            (
            Point Position,
            out int Index
            )
        {
            Index = -1;
            if ((FeatureEditSession == null) || (FeatureEditSession.DraftWells.Count == 0))
                return false;

            double BestDistanceSq = FEATURE_VERTEX_HIT_RADIUS_PX * FEATURE_VERTEX_HIT_RADIUS_PX;
            IReadOnlyList<WellDraft> Wells = FeatureEditSession.DraftWells;
            for (int WellIndex = 0; WellIndex < Wells.Count; WellIndex++)
            {
                if (!TryProjectFeature(Wells[WellIndex].Latitude, Wells[WellIndex].Longitude, out Point Drawn))
                    continue;

                double Dx = Position.X - Drawn.X;
                double Dy = Position.Y - Drawn.Y;
                double DistanceSq = (Dx * Dx) + (Dy * Dy);
                if (DistanceSq > BestDistanceSq)
                    continue;

                BestDistanceSq = DistanceSq;
                Index = WellIndex;
            }

            return Index >= 0;
        }

        /// <summary>
        /// Finds the unsaved reference point closest to the pointer.
        /// </summary>
        /// <param name="Position">Pointer position in control coordinates.</param>
        /// <param name="Index">Index into the session's draft reference points.</param>
        /// <returns>True when a point is within the hit radius.</returns>
        private bool TryHitDraftReference
            (
            Point Position,
            out int Index
            )
        {
            Index = -1;
            if ((FeatureEditSession == null) || (FeatureEditSession.DraftReferencePoints.Count == 0))
                return false;

            double BestDistanceSq = FEATURE_VERTEX_HIT_RADIUS_PX * FEATURE_VERTEX_HIT_RADIUS_PX;
            IReadOnlyList<ReferencePointDraft> Points = FeatureEditSession.DraftReferencePoints;
            for (int PointIndex = 0; PointIndex < Points.Count; PointIndex++)
            {
                if (!TryProjectFeature(Points[PointIndex].Latitude, Points[PointIndex].Longitude, out Point Drawn))
                    continue;

                double Dx = Position.X - Drawn.X;
                double Dy = Position.Y - Drawn.Y;
                double DistanceSq = (Dx * Dx) + (Dy * Dy);
                if (DistanceSq > BestDistanceSq)
                    continue;

                BestDistanceSq = DistanceSq;
                Index = PointIndex;
            }

            return Index >= 0;
        }

        /// <summary>
        /// Finishes adding wells, a road, or reference points when the second press of a double-click arrives.
        /// The first press already placed the point, so this press does not place another one.
        /// </summary>
        /// <param name="ClickCount">Press count from the pointer event. Two is a double-click.</param>
        /// <returns>True when the press was consumed as the finish click.</returns>
        private bool TryCommitFeatureAddOnDoubleClick
            (
            int ClickCount
            )
        {
            if (ClickCount < FEATURE_DOUBLE_CLICK_COUNT)
                return false;

            FeatureEditSession? Session = FeatureEditSession;
            if (Session == null)
                return false;

            if ((Session.Mode != FeatureEditMode.AddWells) &&
                !Session.IsAddingRoad &&
                (Session.Mode != FeatureEditMode.AddExclusion) &&
                (Session.Mode != FeatureEditMode.AddExit) &&
                (Session.Mode != FeatureEditMode.AddPivot) &&
                (Session.Mode != FeatureEditMode.AddReferencePoints))
                return false;

            // Drop the gesture so the second press cannot add a duplicate point or start a drag.
            _FeatureAddArmed = false;
            _FeatureAddExceeded = false;
            _IsFeatureVertexDragging = false;
            _FeatureDragVertexIndex = -1;
            _FeatureDragIsDraftWell = false;
            _FeatureDragIsDraftReference = false;
            ClearRoadPreview();
            ClearWellPreview();
            ClearReferencePreview();
            RequestCommitFieldFeatures?.Invoke();
            return true;
        }

        /// <summary>True while features are being drawn, when every point is projected with the same camera.</summary>
        private bool _IsDrawingFeatureOverlay;

        /// <summary>Camera for the feature drawing in progress, or null until its first point is projected.</summary>
        private FieldCamera3D? _FeatureOverlayCamera;

        /// <summary>
        /// Draws the features with one camera for the whole drawing.
        /// Making a camera reads every surface sample, which is too slow to do for each road point.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Width">Viewport width in pixels.</param>
        /// <param name="Height">Viewport height in pixels.</param>
        private void DrawFieldFeatureOverlay
            (
            DrawingContext Context,
            int Width,
            int Height
            )
        {
            _FeatureOverlayCamera = null;
            _IsDrawingFeatureOverlay = true;
            try
            {
                DrawFieldFeatures(Context, Width, Height);
                DrawRidge(Context, Width, Height);
                DrawSlices(Context, Width, Height);
                if (_FeatureOverlayCamera is FieldCamera3D Drawn)
                    ForgetOldRoadPickCamera(Drawn);
            }
            finally
            {
                _IsDrawingFeatureOverlay = false;
                _FeatureOverlayCamera = null;
            }
        }

        /// <summary>
        /// Draws committed wells, roads, and reference points, plus the unsaved draft, above the field.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Width">Viewport width in pixels.</param>
        /// <param name="Height">Viewport height in pixels.</param>
        private void DrawFieldFeatures
            (
            DrawingContext Context,
            int Width,
            int Height
            )
        {
            if ((Width <= 0) || (Height <= 0) || (Project == null) || !Project.HasSurvey)
                return;

            FieldFeatureSet Features = Project.Features;
            DrawPivot(Context, FeatureEditSession, Project.ViewerState.Display.Features);
            DrawFieldExits(Context, Features, FeatureEditSession, Project.ViewerState.Display.Features);
            // The Features toggle hides every saved feature. A draft always shows, so it can be placed.
            bool ShowSaved = Project.ViewerState.Display.Features;
            FeatureEditSession? Session = FeatureEditSession;
            if ((Session != null) &&
                Session.ShowRoadReach &&
                (ViewMode == ViewMode.TwoD) &&
                (Session.IsAddingRoad || (Session.Mode == FeatureEditMode.EditRoad)))
            {
                EnsureRoadCheck();
                DrawRoadReach(Context, Session);
            }

            bool HasDraft = (Session != null) && Session.HasDraftGeometry;
            bool PreviewingRoadStart = (Session != null) &&
                (Session.Mode == FeatureEditMode.AddRoad) &&
                (Session.EditableVertices.Count == 0) &&
                _HasRoadPreview;
            bool PreviewingWellPad = (Session != null) &&
                (Session.Mode == FeatureEditMode.AddWells) &&
                _HasWellPreview;
            bool PreviewingReference = (Session != null) &&
                (Session.Mode == FeatureEditMode.AddReferencePoints) &&
                _HasReferencePreview;
            bool PreviewingExclusionStart = (Session != null) &&
                (Session.Mode == FeatureEditMode.AddExclusion) &&
                (Session.EditableVertices.Count == 0) &&
                _HasRoadPreview;
            if ((Features.Wells.Count == 0) &&
                (Features.Roads.Count == 0) &&
                (Features.ReferencePoints.Count == 0) &&
                (Features.Exclusions.Count == 0) &&
                !HasDraft &&
                !PreviewingRoadStart &&
                !PreviewingWellPad &&
                !PreviewingReference &&
                !PreviewingExclusionStart)
                return;

            string? EditingId = Session?.EditingFeatureId;
            FeatureEditMode Mode = Session?.Mode ?? FeatureEditMode.None;
            // Roads and wells go over the areas, so a road that runs into one can still be seen.
            DrawExclusions(Context, Features, Session, ShowSaved);
            if ((Features.Roads.Count > 0) || ((Session != null) && Session.IsAddingRoad))
                EnsureRoadCheck();

            for (int Index = 0; ShowSaved && (Index < Features.Roads.Count); Index++)
            {
                RoadFeature Road = Features.Roads[Index];
                if ((Mode == FeatureEditMode.EditRoad) && string.Equals(Road.Id, EditingId, StringComparison.Ordinal))
                    continue;

                DrawFeaturePolyline(
                    Context,
                    Road.Vertices,
                    Road.BedWidthM,
                    Road.HeightM,
                    Road.SideSlope,
                    DrawHandles: false,
                    FeatureRoadPen,
                    FeatureFillBrush);
                DrawRoadName(Context, Road.Vertices, Road.Name);
            }

            if ((Session != null) &&
                ((Mode == FeatureEditMode.AddRoad) || (Mode == FeatureEditMode.EditRoad)) &&
                (Session.EditableVertices.Count > 0))
            {
                // The pointer is not a placed vertex. It extends the corridor so the next segment can be seen.
                IReadOnlyList<DraftVertex> DrawnVertices = Session.EditableVertices;
                int MarkedVertexCount = Session.EditableVertices.Count;
                if ((Mode == FeatureEditMode.AddRoad) && _HasRoadPreview)
                {
                    List<DraftVertex> WithPreview = new List<DraftVertex>(MarkedVertexCount + 1);
                    WithPreview.AddRange(Session.EditableVertices);
                    WithPreview.Add(new DraftVertex(_RoadPreviewLatitude, _RoadPreviewLongitude));
                    DrawnVertices = WithPreview;
                }

                // The name goes under the vertices, so it never hides one that has to be dragged.
                DrawRoadName(Context, DraftCentreline(DrawnVertices), Session.RoadName);

                // Unsaved roads stay orange until Save writes them.
                DrawDraftPolyline(
                    Context,
                    DrawnVertices,
                    MarkedVertexCount,
                    Session.RoadBedWidthM,
                    Session.RoadHeightM,
                    Session.RoadSideSlope,
                    DrawHandles: Mode == FeatureEditMode.EditRoad,
                    FeatureEditRoadPen,
                    FeatureEditFillBrush);
            }

            if ((Session != null) && (Mode == FeatureEditMode.AddEdgeRoad))
                DrawEdgeRoadDraft(Context, Session);

            for (int Index = 0; ShowSaved && (Index < Features.Wells.Count); Index++)
            {
                WellFeature Well = Features.Wells[Index];
                if ((Mode == FeatureEditMode.EditWell) && string.Equals(Well.Id, EditingId, StringComparison.Ordinal))
                    continue;

                DrawFeatureWell(Context, Well.Latitude, Well.Longitude, Well.PadDiameterM, FEATURE_WELL_RADIUS_PX, FeatureFillBrush);
            }

            if ((Session != null) && (Mode == FeatureEditMode.AddWells))
            {
                for (int Index = 0; Index < Session.DraftWells.Count; Index++)
                {
                    WellDraft Draft = Session.DraftWells[Index];
                    DrawFeatureWell(Context, Draft.Latitude, Draft.Longitude, Draft.PadDiameterM, FEATURE_WELL_RADIUS_PX, FeatureEditFillBrush);
                }
            }

            if ((Session != null) && (Mode == FeatureEditMode.EditWell) && (Session.EditableVertices.Count == 1))
            {
                DraftVertex Vertex = Session.EditableVertices[0];
                DrawFeatureWell(
                    Context,
                    Vertex.Latitude,
                    Vertex.Longitude,
                    Session.EditingWellPadDiameterM,
                    FEATURE_HANDLE_RADIUS_PX,
                    FeatureEditFillBrush);
            }

            // Circles only until the first click. The straight corridor takes over after that.
            if (PreviewingRoadStart && (Session != null))
                DrawRoadStartCircles(Context, Session);

            // The next pad follows the pointer until the click places the well.
            if (PreviewingWellPad && (Session != null))
                DrawDashedGroundCircle(
                    Context,
                    _WellPreviewScreen,
                    Session.EditingWellPadDiameterM * PAD_RADIUS_OF_DIAMETER,
                    FeatureBedPen);

            // The first corner follows the pointer until the click places it.
            if (PreviewingExclusionStart)
                DrawFeatureHandle(Context, _RoadPreviewScreen, FeatureEditFillBrush);

            DrawReferencePoints(Context, Features, Session, Mode, EditingId, PreviewingReference, ShowSaved);
        }

        /// <summary>
        /// Draws reference points as benchmark markers with an X instead of a triangle, and the name beside the X.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Features">Committed features.</param>
        /// <param name="Session">Open edit session, or null.</param>
        /// <param name="Mode">Current feature edit mode.</param>
        /// <param name="EditingId">Id of the feature being edited, or null.</param>
        /// <param name="Previewing">True when an X should follow the pointer before the next click.</param>
        /// <param name="ShowSaved">False when saved features are hidden. A draft always shows.</param>
        private void DrawReferencePoints
            (
            DrawingContext Context,
            FieldFeatureSet Features,
            FeatureEditSession? Session,
            FeatureEditMode Mode,
            string? EditingId,
            bool Previewing,
            bool ShowSaved
            )
        {
            for (int Index = 0; ShowSaved && (Index < Features.ReferencePoints.Count); Index++)
            {
                ReferencePointFeature Point = Features.ReferencePoints[Index];
                if ((Mode == FeatureEditMode.EditReferencePoint) && string.Equals(Point.Id, EditingId, StringComparison.Ordinal))
                    continue;

                DrawReferenceCross(Context, Point.Latitude, Point.Longitude, Point.Name, ReferenceCrossPen);
            }

            if ((Session != null) && (Mode == FeatureEditMode.AddReferencePoints))
            {
                for (int Index = 0; Index < Session.DraftReferencePoints.Count; Index++)
                {
                    ReferencePointDraft Draft = Session.DraftReferencePoints[Index];
                    DrawReferenceCross(Context, Draft.Latitude, Draft.Longitude, Draft.Name, ReferenceEditCrossPen);
                }
            }

            if ((Session != null) && (Mode == FeatureEditMode.EditReferencePoint) && (Session.EditableVertices.Count == 1))
            {
                DraftVertex Vertex = Session.EditableVertices[0];
                DrawReferenceCross(
                    Context,
                    Vertex.Latitude,
                    Vertex.Longitude,
                    Session.EditingReferenceName,
                    ReferenceEditCrossPen);
            }

            if (Previewing)
                DrawReferenceCrossAt(Context, _ReferencePreviewScreen, null, ReferenceEditCrossPen);
        }

        /// <summary>
        /// Draws one reference-point X and its name at a field location.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <param name="Name">Name drawn to the right of the X. Empty draws the X only.</param>
        /// <param name="CrossPen">Gold for a saved point, orange while it is being created or edited.</param>
        private void DrawReferenceCross
            (
            DrawingContext Context,
            double Latitude,
            double Longitude,
            string Name,
            IPen CrossPen
            )
        {
            if (!TryProjectFeature(Latitude, Longitude, out Point Centre))
                return;

            DrawReferenceCrossAt(Context, Centre, Name, CrossPen);
        }

        /// <summary>
        /// Draws one reference-point X and its name at a screen position.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Centre">X centre in control pixels.</param>
        /// <param name="Name">Name drawn to the right of the X. Null or empty draws the X only.</param>
        /// <param name="CrossPen">Gold for a saved point, orange while it is being created or edited.</param>
        private void DrawReferenceCrossAt
            (
            DrawingContext Context,
            Point Centre,
            string? Name,
            IPen CrossPen
            )
        {
            Point TopLeft = new Point(Centre.X - REFERENCE_CROSS_HALF_PX, Centre.Y - REFERENCE_CROSS_HALF_PX);
            Point TopRight = new Point(Centre.X + REFERENCE_CROSS_HALF_PX, Centre.Y - REFERENCE_CROSS_HALF_PX);
            Point BottomLeft = new Point(Centre.X - REFERENCE_CROSS_HALF_PX, Centre.Y + REFERENCE_CROSS_HALF_PX);
            Point BottomRight = new Point(Centre.X + REFERENCE_CROSS_HALF_PX, Centre.Y + REFERENCE_CROSS_HALF_PX);
            // The white stroke is wider, so it remains as an outline around the coloured X.
            Context.DrawLine(ReferenceCrossOutlinePen, TopLeft, BottomRight);
            Context.DrawLine(ReferenceCrossOutlinePen, TopRight, BottomLeft);
            Context.DrawLine(CrossPen, TopLeft, BottomRight);
            Context.DrawLine(CrossPen, TopRight, BottomLeft);

            if (string.IsNullOrWhiteSpace(Name))
                return;

            double TextX = Centre.X + REFERENCE_LABEL_OFFSET_X;
            double TextY = Centre.Y - REFERENCE_LABEL_OFFSET_Y - REFERENCE_LABEL_FONT_SIZE;
            FormattedText Halo = CreateReferenceLabel(Name, Brushes.White);
            Context.DrawText(Halo, new Point(TextX - REFERENCE_LABEL_HALO_PX, TextY));
            Context.DrawText(Halo, new Point(TextX + REFERENCE_LABEL_HALO_PX, TextY));
            Context.DrawText(Halo, new Point(TextX, TextY - REFERENCE_LABEL_HALO_PX));
            Context.DrawText(Halo, new Point(TextX, TextY + REFERENCE_LABEL_HALO_PX));
            Context.DrawText(CreateReferenceLabel(Name, ReferenceLabelBrush), new Point(TextX, TextY));
        }

        /// <summary>
        /// Builds the name drawn beside a reference-point X.
        /// </summary>
        /// <param name="Name">Name text.</param>
        /// <param name="Brush">Fill for the glyphs.</param>
        /// <returns>Text laid out at the benchmark label size.</returns>
        static private FormattedText CreateReferenceLabel
            (
            string Name,
            IBrush Brush
            )
        {
            return new FormattedText(
                Name,
                System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                Typeface.Default,
                REFERENCE_LABEL_FONT_SIZE,
                Brush);
        }

        /// <summary>
        /// Draws the 2× blade-width circle and the toe circle around the pointer before the first road point.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Session">Road being added. Its bed, height, and slope set the toe circle.</param>
        private void DrawRoadStartCircles
            (
            DrawingContext Context,
            FeatureEditSession Session
            )
        {
            if (Project == null)
                return;

            double BladeRadiusM = RoadCrossSection.BladePairOffsetM(Project.HaulSettings.BladeWidthMm);
            double ToeRadiusM = RoadCrossSection.ToeOffsetM(Session.RoadBedWidthM, Session.RoadHeightM, Session.RoadSideSlope);
            DrawDashedGroundCircle(Context, _RoadPreviewScreen, BladeRadiusM, FeatureBedPen);
            DrawDashedGroundCircle(Context, _RoadPreviewScreen, ToeRadiusM, FeatureToePen);
        }

        /// <summary>
        /// Strokes a circle whose radius is a ground distance, centred on a control point.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Centre">Circle centre in control pixels.</param>
        /// <param name="RadiusM">Radius in metres.</param>
        /// <param name="Pen">Dashed stroke.</param>
        private void DrawDashedGroundCircle
            (
            DrawingContext Context,
            Point Centre,
            double RadiusM,
            IPen Pen
            )
        {
            if (!TryGroundRadiusToScreen(RadiusM, out double RadiusPx))
                return;

            // Seen from an angle, a circle that lies on the ground is an oval.
            double PitchRad = _FeatureOverlayCamera?.PitchRad ?? (Project!.ViewerState.Camera3D.OrbitPitchDeg * Math.PI / 180.0);
            double Flat = ViewMode == ViewMode.ThreeD ? Math.Abs(Math.Sin(PitchRad)) : 1.0;
            Context.DrawEllipse(null, Pen, Centre, RadiusPx, RadiusPx * Flat);
        }

        /// <summary>
        /// Converts a ground radius into control pixels at the current view scale, including letterboxing.
        /// </summary>
        /// <param name="RadiusM">Radius in metres.</param>
        /// <param name="RadiusPx">Radius in control pixels.</param>
        /// <returns>True when the radius is large enough to draw.</returns>
        private bool TryGroundRadiusToScreen
            (
            double RadiusM,
            out double RadiusPx
            )
        {
            RadiusPx = 0.0;
            if (RadiusM <= 0.0)
                return false;

            bool Fitted = IsPresentedFrameFittedForCurrentViewport();
            int Width;
            int Height;
            RenderSnapshot? CameraOverride = null;
            double LetterboxScale = 1.0;
            if (Fitted)
            {
                Width = (int)_PresentedFrameSourceSize.Width;
                Height = (int)_PresentedFrameSourceSize.Height;
                CameraOverride = _PresentedFrameCameraSnapshot;
                if (_PresentedFrameSourceSize.Width > 0.0)
                    LetterboxScale = _PresentedFrameDestRect.Width / _PresentedFrameSourceSize.Width;
            }
            else
            {
                (Width, Height) = GetRenderDimensions();
            }

            if ((Width <= 0) || (Height <= 0) || (LetterboxScale <= 0.0))
                return false;

            if (!TryGetRoadPreviewMetresPerPixel(Width, Height, CameraOverride, out double MetresPerPixel, out _, out _))
                return false;

            if (MetresPerPixel <= 0.0)
                return false;

            // The scale is in frame pixels. Letterboxing shows that frame smaller or larger on the control.
            RadiusPx = (RadiusM / MetresPerPixel) * LetterboxScale;
            return RadiusPx > 0.0;
        }

        /// <summary>
        /// Draws a committed centreline, with the bed edges and the toes beside it.
        /// The bed and the centreline stop at the field boundary. A point placed outside is not drawn until the road is edited.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Vertices">Centreline vertices.</param>
        /// <param name="BedWidthM">Full road bed width in metres.</param>
        /// <param name="HeightM">Embankment height in metres.</param>
        /// <param name="SideSlope">Horizontal run per one vertical.</param>
        /// <param name="DrawHandles">True when each vertex gets a drag handle.</param>
        /// <param name="RoadPen">Stroke for the centreline.</param>
        /// <param name="PointBrush">Fill for vertex markers.</param>
        private void DrawFeaturePolyline
            (
            DrawingContext Context,
            IReadOnlyList<FeatureVertex> Vertices,
            double BedWidthM,
            double HeightM,
            double SideSlope,
            bool DrawHandles,
            IPen RoadPen,
            IBrush PointBrush
            )
        {
            // The saved line is the road haul will build: the part inside the field, ending on the boundary.
            List<List<FeatureVertex>> Pieces = RoadFieldClip.Clip(Vertices, _Surface.BoundaryLatLon);
            for (int PieceIndex = 0; PieceIndex < Pieces.Count; PieceIndex++)
            {
                DrawRoadGuides(Context, Pieces[PieceIndex], BedWidthM, HeightM, SideSlope);
                DrawCheckedCentreline(Context, Pieces[PieceIndex], BedWidthM, HeightM, SideSlope, RoadPen);
            }

            if (!DrawHandles)
                return;

            for (int Index = 0; Index < Vertices.Count; Index++)
            {
                if (TryProjectFeature(Vertices[Index].Latitude, Vertices[Index].Longitude, out Point Screen))
                    DrawFeatureHandle(Context, Screen, PointBrush);
            }
        }

        /// <summary>
        /// Draws an unsaved or in-progress centreline, with the bed edges and the toes beside it.
        /// The bed stops at the field boundary. The centreline still runs out to a point placed outside, so that point can be seen and dragged.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Vertices">Draft vertices, including the pointer when a segment is proposed.</param>
        /// <param name="MarkedVertexCount">How many leading vertices are placed points. The pointer is not marked.</param>
        /// <param name="BedWidthM">Full road bed width in metres.</param>
        /// <param name="HeightM">Embankment height in metres.</param>
        /// <param name="SideSlope">Horizontal run per one vertical.</param>
        /// <param name="DrawHandles">True when each vertex gets a drag handle.</param>
        /// <param name="RoadPen">Stroke for the centreline.</param>
        /// <param name="PointBrush">Fill for vertex markers.</param>
        private void DrawDraftPolyline
            (
            DrawingContext Context,
            IReadOnlyList<DraftVertex> Vertices,
            int MarkedVertexCount,
            double BedWidthM,
            double HeightM,
            double SideSlope,
            bool DrawHandles,
            IPen RoadPen,
            IBrush PointBrush
            )
        {
            List<FeatureVertex> Centre = DraftCentreline(Vertices);
            List<List<FeatureVertex>> Pieces = RoadFieldClip.Clip(Centre, _Surface.BoundaryLatLon);
            for (int PieceIndex = 0; PieceIndex < Pieces.Count; PieceIndex++)
                DrawRoadGuides(Context, Pieces[PieceIndex], BedWidthM, HeightM, SideSlope);

            // The part outside the field keeps the draft colour. The part haul would build is drawn over it.
            DrawCentreline(Context, Centre, RoadPen);
            for (int PieceIndex = 0; PieceIndex < Pieces.Count; PieceIndex++)
                DrawCheckedCentreline(Context, Pieces[PieceIndex], BedWidthM, HeightM, SideSlope, RoadPen);

            for (int Index = 0; Index < Vertices.Count; Index++)
            {
                if (!TryProjectFeature(Vertices[Index].Latitude, Vertices[Index].Longitude, out Point Screen))
                    continue;

                // The pointer extends the lines but is not a vertex until the user clicks.
                if (Index < MarkedVertexCount)
                {
                    if (DrawHandles)
                        DrawFeatureHandle(Context, Screen, PointBrush);
                    else
                        DrawFeatureMarker(Context, Screen, FEATURE_WELL_RADIUS_PX, PointBrush);
                }
            }
        }

        /// <summary>
        /// Strokes a centreline in screen space. A vertex that cannot be projected breaks the stroke.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Vertices">Centreline vertices.</param>
        /// <param name="RoadPen">Stroke for the centreline.</param>
        private void DrawCentreline
            (
            DrawingContext Context,
            IReadOnlyList<FeatureVertex> Vertices,
            IPen RoadPen
            )
        {
            Point? Previous = null;
            for (int Index = 0; Index < Vertices.Count; Index++)
            {
                if (!TryProjectFeature(Vertices[Index].Latitude, Vertices[Index].Longitude, out Point Screen))
                {
                    Previous = null;
                    continue;
                }

                if (Previous.HasValue)
                    Context.DrawLine(RoadPen, Previous.Value, Screen);

                Previous = Screen;
            }
        }

        /// <summary>
        /// Draws the two dashed pairs. The lighter pair is the road bed and the darker pair is the toe.
        /// Both include half the bed, so changing the bed width moves both. The centreline is drawn on top.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Vertices">Centreline vertices.</param>
        /// <param name="BedWidthM">Full road bed width in metres.</param>
        /// <param name="HeightM">Embankment height in metres.</param>
        /// <param name="SideSlope">Horizontal run per one vertical.</param>
        private void DrawRoadGuides
            (
            DrawingContext Context,
            IReadOnlyList<FeatureVertex> Vertices,
            double BedWidthM,
            double HeightM,
            double SideSlope
            )
        {
            if (Vertices.Count < FieldFeatureSet.MIN_ROAD_VERTICES)
                return;

            DrawOffsetPair(Context, Vertices, RoadCrossSection.BedEdgeOffsetM(BedWidthM), FeatureBedPen);
            DrawOffsetPair(Context, Vertices, RoadCrossSection.ToeOffsetM(BedWidthM, HeightM, SideSlope), FeatureToePen);
        }

        /// <summary>
        /// Draws one dashed pair, the same ground distance to the left and right of the centreline.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Vertices">Centreline vertices.</param>
        /// <param name="OffsetM">Distance from the centreline in metres.</param>
        /// <param name="Pen">Dashed stroke for this pair.</param>
        private void DrawOffsetPair
            (
            DrawingContext Context,
            IReadOnlyList<FeatureVertex> Vertices,
            double OffsetM,
            IPen Pen
            )
        {
            if (OffsetM <= 0.0)
                return;

            // The offset of a centreline that ends on the boundary still sticks out past the field. Clip that too.
            DrawClippedGuide(Context, RoadPlanOffset.Offset(Vertices, OffsetM), Pen);
            DrawClippedGuide(Context, RoadPlanOffset.Offset(Vertices, -OffsetM), Pen);
        }

        /// <summary>
        /// Strokes a guide line after removing the part that lies outside the field.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Vertices">Guide vertices, which may cross the boundary.</param>
        /// <param name="Pen">Dashed stroke.</param>
        private void DrawClippedGuide
            (
            DrawingContext Context,
            IReadOnlyList<FeatureVertex> Vertices,
            IPen Pen
            )
        {
            List<List<FeatureVertex>> Pieces = RoadFieldClip.Clip(Vertices, _Surface.BoundaryLatLon);
            for (int PieceIndex = 0; PieceIndex < Pieces.Count; PieceIndex++)
                DrawGuidePolyline(Context, Pieces[PieceIndex], Pen);
        }

        /// <summary>
        /// Strokes a geographic polyline in screen space. A vertex that cannot be projected breaks the stroke.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Vertices">Geographic vertices.</param>
        /// <param name="Pen">Stroke for the polyline.</param>
        private void DrawGuidePolyline
            (
            DrawingContext Context,
            IReadOnlyList<FeatureVertex> Vertices,
            IPen Pen
            )
        {
            Point? Previous = null;
            for (int Index = 0; Index < Vertices.Count; Index++)
            {
                if (!TryProjectFeature(Vertices[Index].Latitude, Vertices[Index].Longitude, out Point Screen))
                {
                    Previous = null;
                    continue;
                }

                if (Previous.HasValue)
                    Context.DrawLine(Pen, Previous.Value, Screen);

                Previous = Screen;
            }
        }

        /// <summary>
        /// Copies draft vertices into centreline positions so the same offset can be used while drawing.
        /// </summary>
        /// <param name="Vertices">Draft vertices.</param>
        /// <returns>Centreline positions in the same order.</returns>
        private static List<FeatureVertex> DraftCentreline
            (
            IReadOnlyList<DraftVertex> Vertices
            )
        {
            List<FeatureVertex> Centre = new List<FeatureVertex>(Vertices.Count);
            for (int Index = 0; Index < Vertices.Count; Index++)
                Centre.Add(new FeatureVertex(Vertices[Index].Latitude, Vertices[Index].Longitude));

            return Centre;
        }

        /// <summary>
        /// Draws one well marker and the dashed pad circle at that well's diameter.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Latitude">Pad centre latitude in decimal degrees.</param>
        /// <param name="Longitude">Pad centre longitude in decimal degrees.</param>
        /// <param name="PadDiameterM">Pad diameter in metres.</param>
        /// <param name="Radius">Marker radius in pixels.</param>
        /// <param name="Fill">Fill for the marker. Orange while editing, green once saved.</param>
        private void DrawFeatureWell
            (
            DrawingContext Context,
            double Latitude,
            double Longitude,
            double PadDiameterM,
            double Radius,
            IBrush Fill
            )
        {
            if (!TryProjectFeature(Latitude, Longitude, out Point Screen))
                return;

            DrawDashedGroundCircle(Context, Screen, PadDiameterM * PAD_RADIUS_OF_DIAMETER, FeatureBedPen);
            DrawFeatureMarker(Context, Screen, Radius, Fill);
        }

        /// <summary>
        /// Draws a filled circle with a white outline.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Screen">Screen position in pixels.</param>
        /// <param name="Radius">Radius in pixels.</param>
        /// <param name="Fill">Fill for the marker.</param>
        private static void DrawFeatureMarker
            (
            DrawingContext Context,
            Point Screen,
            double Radius,
            IBrush Fill
            )
        {
            Context.DrawEllipse(Fill, FeatureOutlinePen, Screen, Radius, Radius);
        }

        /// <summary>
        /// Draws a larger handle so a vertex that can be dragged is visible.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Screen">Screen position in pixels.</param>
        /// <param name="Fill">Fill for the handle. Orange while the vertex is being edited.</param>
        private static void DrawFeatureHandle
            (
            DrawingContext Context,
            Point Screen,
            IBrush Fill
            )
        {
            Context.DrawEllipse(Fill, FeatureOutlinePen, Screen, FEATURE_HANDLE_RADIUS_PX, FEATURE_HANDLE_RADIUS_PX);
        }

        /// <summary>
        /// Projects a geographic position into the current view.
        /// Drawing a feature and finding it under the pointer both use this, so a press lands on what is shown.
        /// </summary>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <param name="Screen">Screen position in pixels.</param>
        /// <returns>True when the projection succeeds.</returns>
        private bool TryProjectFeature
            (
            double Latitude,
            double Longitude,
            out Point Screen
            )
        {
            // The cut/fill map is flat, and its numbers are depths, not heights.
            bool IsFlatMap = ResolveContentView() == FieldContentView.CutFill;
            if (!ProjectToolPointToScreen(Latitude, Longitude, out float ScreenX, out float ScreenY, IsFlatMap))
            {
                Screen = default;
                return false;
            }

            Screen = new Point(ScreenX, ScreenY);
            return true;
        }
    }
}
