using Avalonia;
using Avalonia.Input;
using Avalonia.Media;

using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Rendering;

using SkiaSharp;

namespace AgGradeDesigner.Controls
{
    /// <summary>
    /// Drawing, dragging and turning slice lines on the map, in 2D and 3D.
    /// </summary>
    public partial class FieldViewerControl
    {
        private const double SLICE_GRAB_PX = 8.0;
        private const double SLICE_HANDLE_GRAB_PX = 14.0;
        private const double SLICE_HANDLE_RADIUS_PX = 7.0;
        private const double SLICE_POINT_RADIUS_PX = 5.0;
        private const double SLICE_LABEL_INSET_PX = 14.0;
        private const int SLICE_SEGMENTS = 128;
        private const int SLICE_LABEL_CLEAR = 10;

        // Handles sit a little inside the ends, so they stay clear of the edge of the map.
        private const double SLICE_HANDLE_AT = 0.03;
        private const double SLICE_PICK_STEP_M = 50.0;
        private const int SLICE_PICK_ROUNDS = 8;
        private const double SLICE_PICK_MIN_AREA = 1e-6;
        private const double SLICE_STRAIGHT_DEG = 20.0;

        private static readonly IBrush SliceBrush = new SolidColorBrush(Color.FromRgb(255, 92, 200));
        private static readonly IPen SliceCasingPen = new Pen(new SolidColorBrush(Color.FromArgb(200, 20, 20, 20)), 5.0);
        private static readonly IPen SelectedSlicePen = new Pen(SliceBrush, 2.5);
        private static readonly IPen OtherSlicePen = new Pen(Brushes.White, 1.5);
        private static readonly IPen DraftSlicePen = new Pen(SliceBrush, 2.0, new DashStyle(new[] { 4.0, 3.0 }, 0.0));

        private enum SliceGrab
        {
            None,
            Line,
            StartHandle,
            EndHandle,
            Drawing
        }

        private SliceGrab _SliceGrab;
        private Point _SlicePressPoint;
        private (double X, double Y) _SlicePressGround;
        private (double Latitude, double Longitude) _SliceFixedPoint;
        private StandardCursorType? _SliceCursor;

        /// <summary>Slice lines shared with the Slice panel. Null until the main window sets it.</summary>
        public SliceEditSession? SliceSession { get; set; }

        /// <summary>
        /// Takes a press that picks a point, or that lands on a slice line.
        /// </summary>
        /// <param name="Position">Pointer position.</param>
        /// <returns>True when the press must not move the map.</returns>
        private bool TryBeginSlicePress
            (
            Point Position
            )
        {
            _SliceGrab = SliceGrab.None;
            if (TryBeginDirectionPress(Position))
                return true;

            if (!CanUseSlices())
                return false;

            SliceEditSession Session = PointerLines!;
            _SlicePressPoint = Position;
            if (Session.IsDrawing)
            {
                _SliceGrab = SliceGrab.Drawing;
                if (Session.FirstPoint == null && TryPickSliceGround(Position, out double Latitude, out double Longitude))
                    Session.PickPoint(Latitude, Longitude);
                return true;
            }

            SliceGrab Grab = HitSlice(Position, out SliceLine? Line);
            if (Grab == SliceGrab.None || !TryPickSliceGround(Position, out double PressLatitude, out double PressLongitude))
                return false;

            Session.Select(Line!.Id);
            Session.BeginDrag();
            _SlicePressGround = Session.Geometry!.ToMetres(PressLatitude, PressLongitude);
            _SliceFixedPoint = SlicePoint(Line.Ends, WithSliceCamera(() => SliceHandleAt(Line.Ends, AtStart: Grab != SliceGrab.StartHandle)));
            _SliceGrab = Grab;
            return true;
        }

        /// <summary>
        /// Moves the slice being dragged, or shows the one being drawn.
        /// </summary>
        /// <param name="Position">Pointer position.</param>
        /// <param name="LeftDown">True while the left button is down.</param>
        /// <returns>True when the move belongs to a slice.</returns>
        private bool TryMoveSlice
            (
            Point Position,
            bool LeftDown
            )
        {
            if (TryMoveDirectionArrow(Position, out bool IsMine))
                return IsMine;

            if (!CanUseSlices())
            {
                _SliceGrab = SliceGrab.None;
                SetSliceCursor(null);
                return false;
            }

            SliceEditSession Session = PointerLines!;
            if (_SliceGrab != SliceGrab.None && !LeftDown)
            {
                // The button came up somewhere the map could not see.
                Session.FinishDrag();
                _SliceGrab = SliceGrab.None;
            }

            if (_SliceGrab is SliceGrab.None or SliceGrab.Drawing)
            {
                if (_IsDragging || _IsRightDragging)
                    return false;

                if (Session.IsDrawing && TryPickSliceGround(Position, out double HoverLatitude, out double HoverLongitude))
                    Session.HoverPoint(HoverLatitude, HoverLongitude);
                UpdateSliceCursor(Position);
                return _SliceGrab == SliceGrab.Drawing;
            }

            if (!TryPickSliceGround(Position, out double Latitude, out double Longitude))
                return true;

            if (_SliceGrab == SliceGrab.Line)
            {
                (double X, double Y) Ground = Session.Geometry!.ToMetres(Latitude, Longitude);
                Session.DragSideways(Session.Geometry.SidewaysDistance(
                    Session.Selected!.Ends,
                    _SlicePressGround.X,
                    _SlicePressGround.Y,
                    Ground.X,
                    Ground.Y));
            }
            else
            {
                Session.DragEnd(_SliceFixedPoint.Latitude, _SliceFixedPoint.Longitude, Latitude, Longitude);
            }

            return true;
        }

        /// <summary>
        /// Ends a drag, or picks the second point of a new line.
        /// </summary>
        /// <param name="Position">Pointer position.</param>
        /// <returns>True when the release belongs to a slice.</returns>
        private bool TryCompleteSlicePointer
            (
            Point Position
            )
        {
            if (TryCompleteDirectionPress(Position))
                return true;

            SliceGrab Grab = _SliceGrab;
            _SliceGrab = SliceGrab.None;
            if (Grab == SliceGrab.None || PointerLines == null)
                return false;

            if (Grab != SliceGrab.Drawing)
            {
                PointerLines.FinishDrag();
                return true;
            }

            // The first press picks the first point, so its own release only counts when the line was drawn in one stroke.
            // Any later click is the second point.
            double Dx = Position.X - _SlicePressPoint.X;
            double Dy = Position.Y - _SlicePressPoint.Y;
            bool Stroke = (Dx * Dx) + (Dy * Dy) > FEATURE_CLICK_DRAG_THRESHOLD_PX * FEATURE_CLICK_DRAG_THRESHOLD_PX;
            if (PointerLines.FirstPoint is (double Latitude, double Longitude) &&
                TryPickSliceGround(Position, out double PickedLatitude, out double PickedLongitude) &&
                (Stroke || !IsSliceFirstPointAt(Latitude, Longitude)))
                PointerLines.PickPoint(PickedLatitude, PickedLongitude);

            return true;
        }

        /// <summary>
        /// Tells whether the first point was picked by the press that is now being released.
        /// </summary>
        /// <param name="Latitude">Latitude of the first point.</param>
        /// <param name="Longitude">Longitude of the first point.</param>
        /// <returns>True when the press is on the first point.</returns>
        private bool IsSliceFirstPointAt
            (
            double Latitude,
            double Longitude
            )
        {
            return WithSliceCamera(() => TryProjectSlicePlace(Latitude, Longitude, out Point First) &&
                Distance(First, _SlicePressPoint) <= FEATURE_CLICK_DRAG_THRESHOLD_PX);
        }

        /// <summary>
        /// Draws the slice lines over the field.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Width">Map width in pixels.</param>
        /// <param name="Height">Map height in pixels.</param>
        private void DrawSlices
            (
            DrawingContext Context,
            int Width,
            int Height
            )
        {
            if (SliceSession is not { IsOpen: true, Geometry: not null } Session || Project == null || !Project.HasSurvey)
                return;

            foreach (SliceLine Line in Session.Lines)
            {
                if (!ReferenceEquals(Line, Session.Selected))
                    DrawSlice(Context, Line.Ends, Line.Name, OtherSlicePen, Width, Height);
            }

            if (Session.Selected is SliceLine Selected)
                DrawSlice(Context, Selected.Ends, Selected.Name, SelectedSlicePen, Width, Height);

            DrawLineTool(Context, Session, SliceBrush, DraftSlicePen, Width, Height);
        }

        /// <summary>
        /// Draws the handles of the selected line, or the line being drawn.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Session">Lines being changed.</param>
        /// <param name="Brush">Colour of the handles.</param>
        /// <param name="DraftPen">Line to draw the new line with.</param>
        /// <param name="Width">Map width in pixels.</param>
        /// <param name="Height">Map height in pixels.</param>
        private void DrawLineTool
            (
            DrawingContext Context,
            SliceEditSession Session,
            IBrush Brush,
            IPen DraftPen,
            int Width,
            int Height
            )
        {
            if (Session.Selected is SliceLine Selected && Selected.Kind == SliceKind.Custom && !Session.IsDrawing)
            {
                foreach (bool AtStart in new[] { true, false })
                {
                    if (TryProjectSlicePoint(Selected.Ends, SliceHandleAt(Selected.Ends, AtStart), out Point Handle))
                        Context.DrawEllipse(Brush, FeatureOutlinePen, Handle, SLICE_HANDLE_RADIUS_PX, SLICE_HANDLE_RADIUS_PX);
                }
            }

            if (Session.Preview is SliceEnds Preview)
                DrawSlice(Context, Preview, null, DraftPen, Width, Height);

            if (Session.FirstPoint is (double Latitude, double Longitude) && TryProjectSlicePlace(Latitude, Longitude, out Point First))
                Context.DrawEllipse(Brush, FeatureOutlinePen, First, SLICE_POINT_RADIUS_PX, SLICE_POINT_RADIUS_PX);
        }

        /// <summary>
        /// Draws one line and its name. The line lies on the ground and stops at the edge of the field.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Ends">Ends of the line.</param>
        /// <param name="Name">Name to draw, or null.</param>
        /// <param name="Pen">Line to draw with.</param>
        /// <param name="Width">Map width in pixels.</param>
        /// <param name="Height">Map height in pixels.</param>
        /// <param name="CasingPen">Dark line under it, or null for the usual one.</param>
        private void DrawSlice
            (
            DrawingContext Context,
            SliceEnds Ends,
            string? Name,
            IPen Pen,
            int Width,
            int Height,
            IPen? CasingPen = null
            )
        {
            List<Point?> Path = ProjectSlice(Ends);
            foreach (IPen Stroke in new[] { CasingPen ?? SliceCasingPen, Pen })
            {
                StreamGeometry Shape = new StreamGeometry();
                using (StreamGeometryContext Figure = Shape.Open())
                {
                    bool Down = false;
                    foreach (Point? At in Path)
                    {
                        if (At is Point Place)
                        {
                            if (Down)
                                Figure.LineTo(Place);
                            else
                                Figure.BeginFigure(Place, false);
                        }
                        else if (Down)
                        {
                            Figure.EndFigure(false);
                        }

                        Down = At != null;
                    }

                    if (Down)
                        Figure.EndFigure(false);
                }

                Context.DrawGeometry(null, Stroke, Shape);
            }

            if (Name == null)
                return;

            // The name goes at the top or left end of the part on screen, clear of the handles.
            Rect Screen = new Rect(0, 0, Width, Height).Deflate(SLICE_LABEL_INSET_PX);
            Point? Top = null;
            foreach (Point? At in Path.Skip(SLICE_LABEL_CLEAR).SkipLast(SLICE_LABEL_CLEAR))
            {
                if (At is Point Place && Screen.Contains(Place) && (Top == null || Place.Y + (Place.X * 0.01) < Top.Value.Y + (Top.Value.X * 0.01)))
                    Top = Place;
            }

            if (Top is Point Corner)
            {
                Point TextAt = new Point(Corner.X + 6.0, Corner.Y + 4.0);
                FormattedText Halo = CreateReferenceLabel(Name, Brushes.White);
                foreach ((double X, double Y) in new[] { (-1.0, 0.0), (1.0, 0.0), (0.0, -1.0), (0.0, 1.0) })
                    Context.DrawText(Halo, new Point(TextAt.X + X, TextAt.Y + Y));
                Context.DrawText(CreateReferenceLabel(Name, ReferenceLabelBrush), TextAt);
            }
        }

        /// <summary>
        /// Tells whether a slice line or the ridge can take the pointer.
        /// </summary>
        /// <returns>True while the Slice panel is open, or the ridge is drawn or edited, on a field.</returns>
        private bool CanUseSlices
            (
            )
        {
            return PointerLines is { IsOpen: true, Geometry: not null } && Project != null && Project.HasSurvey;
        }

        /// <summary>
        /// Finds the slice line or handle under the pointer. The selected line comes first.
        /// </summary>
        /// <param name="Position">Pointer position.</param>
        /// <param name="Hit">Line under the pointer.</param>
        /// <returns>What was hit.</returns>
        private SliceGrab HitSlice
            (
            Point Position,
            out SliceLine? Hit
            )
        {
            (SliceGrab Grab, SliceLine? Line) Found = WithSliceCamera<(SliceGrab, SliceLine?)>(() =>
            {
                SliceEditSession Session = PointerLines!;
                SliceLine? Selected = Session.Selected;
                if (Selected?.Kind == SliceKind.Custom)
                {
                    if (TryProjectSlicePoint(Selected.Ends, SliceHandleAt(Selected.Ends, AtStart: true), out Point Start) && Distance(Start, Position) <= SLICE_HANDLE_GRAB_PX)
                        return (SliceGrab.StartHandle, Selected);
                    if (TryProjectSlicePoint(Selected.Ends, SliceHandleAt(Selected.Ends, AtStart: false), out Point End) && Distance(End, Position) <= SLICE_HANDLE_GRAB_PX)
                        return (SliceGrab.EndHandle, Selected);
                }

                foreach (SliceLine Line in Session.Lines.OrderBy(Line => ReferenceEquals(Line, Selected) ? 0 : 1))
                {
                    List<Point?> Path = ProjectSlice(Line.Ends);
                    for (int Index = 1; Index < Path.Count; Index++)
                    {
                        if (Path[Index - 1] is Point A && Path[Index] is Point B && DistanceToSegment(Position, A, B) <= SLICE_GRAB_PX)
                            return (SliceGrab.Line, Line);
                    }
                }

                return (SliceGrab.None, null);
            });
            Hit = Found.Line;
            return Found.Grab;
        }

        /// <summary>
        /// Shows what the pointer would do.
        /// </summary>
        /// <param name="Position">Pointer position.</param>
        private void UpdateSliceCursor
            (
            Point Position
            )
        {
            if (PointerLines!.IsDrawing)
            {
                SetSliceCursor(StandardCursorType.Cross);
                return;
            }

            SliceGrab Grab = PointerLines.Lines.Count == 0 ? SliceGrab.None : HitSlice(Position, out _);
            SetSliceCursor(Grab switch
            {
                SliceGrab.None => null,
                SliceGrab.Line => MoveCursor(Position),
                _ => StandardCursorType.Hand
            });
        }

        /// <summary>
        /// Picks the arrows for moving the line under the pointer.
        /// </summary>
        /// <param name="Position">Pointer position.</param>
        /// <returns>Cursor.</returns>
        private StandardCursorType MoveCursor
            (
            Point Position
            )
        {
            HitSlice(Position, out SliceLine? Line);
            if (ViewMode != ViewMode.TwoD || Line == null)
                return StandardCursorType.SizeAll;

            double FromNorth = SliceGeometry.BearingDeg(Line.Ends);
            if (FromNorth < SLICE_STRAIGHT_DEG || FromNorth > 180.0 - SLICE_STRAIGHT_DEG)
                return StandardCursorType.SizeWestEast;

            return Math.Abs(FromNorth - 90.0) < SLICE_STRAIGHT_DEG ? StandardCursorType.SizeNorthSouth : StandardCursorType.SizeAll;
        }

        /// <summary>
        /// Changes the cursor when it is different.
        /// </summary>
        /// <param name="Type">Cursor, or null for the normal one.</param>
        private void SetSliceCursor
            (
            StandardCursorType? Type
            )
        {
            if (_SliceCursor == Type)
                return;

            _SliceCursor = Type;
            Cursor = Type == null ? null : new Cursor(Type.Value);
        }

        /// <summary>
        /// Projects a line in short steps, so it follows the ground in 3D. Must run inside a drawing or <see cref="WithSliceCamera{T}"/>.
        /// </summary>
        /// <param name="Ends">Ends of the line.</param>
        /// <returns>Screen places. Null where the line has no ground.</returns>
        private List<Point?> ProjectSlice
            (
            SliceEnds Ends
            )
        {
            List<Point?> Path = new List<Point?>(SLICE_SEGMENTS + 1);
            for (int Index = 0; Index <= SLICE_SEGMENTS; Index++)
                Path.Add(TryProjectSlicePoint(Ends, Index / (double)SLICE_SEGMENTS, out Point At) ? At : null);

            return Path;
        }

        /// <summary>
        /// Finds where the handle at one end of a line goes. It sits on the last ground the line crosses.
        /// </summary>
        /// <param name="Ends">Ends of the line.</param>
        /// <param name="AtStart">True for the handle at the start.</param>
        /// <returns>Share of the length, 0 to 1.</returns>
        private double SliceHandleAt
            (
            SliceEnds Ends,
            bool AtStart
            )
        {
            double At = SLICE_HANDLE_AT;
            while (At < 0.5 && !TryProjectSlicePoint(Ends, AtStart ? At : 1.0 - At, out _))
                At += SLICE_HANDLE_AT * 0.5;

            return AtStart ? At : 1.0 - At;
        }

        /// <summary>
        /// Projects a place on the map. The 2D haul picture has a scale of its own.
        /// </summary>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <param name="Screen">Screen place.</param>
        /// <returns>True when the place can be drawn.</returns>
        private bool TryProjectSlicePlace
            (
            double Latitude,
            double Longitude,
            out Point Screen
            )
        {
            if (!IsHaulTwoDView())
                return TryProjectFeature(Latitude, Longitude, out Screen);

            (int Width, int Height) = GetRenderDimensions();
            Screen = PivotToScreen(Latitude, Longitude, 0.0, 0.0, Width, Height);
            return Width > 0 && Height > 0;
        }

        /// <summary>
        /// Projects one place on a line.
        /// </summary>
        /// <param name="Ends">Ends of the line.</param>
        /// <param name="Along">Share of the length, 0 to 1.</param>
        /// <param name="Screen">Screen place.</param>
        /// <returns>False when there is no ground there.</returns>
        private bool TryProjectSlicePoint
            (
            SliceEnds Ends,
            double Along,
            out Point Screen
            )
        {
            (double Latitude, double Longitude) = SlicePoint(Ends, Along);
            Screen = default;
            // The 2D map is seen from almost straight above, so a place without a height would be drawn a little off the line.
            if (!IsHaulTwoDView() && !double.IsFinite(ResolveToolFeatureDisplayElevation(Latitude, Longitude)))
                return false;

            return TryProjectSlicePlace(Latitude, Longitude, out Screen);
        }

        /// <summary>
        /// Finds the ground under the pointer. This works in 3D too, because it searches with the same projection the lines are drawn with.
        /// </summary>
        /// <param name="Position">Pointer position.</param>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <returns>False when the ground is seen edge on.</returns>
        private bool TryPickSliceGround
            (
            Point Position,
            out double Latitude,
            out double Longitude
            )
        {
            if (IsHaulTwoDView())
            {
                (int Width, int Height) = GetRenderDimensions();
                return MapProjection.ScreenToLatLon(
                    (float)Position.X,
                    (float)Position.Y,
                    CentreLatitude,
                    CentreLongitude,
                    FieldRenderer.EstimateMetresPerPixel(CentreLatitude, ZoomFactor),
                    new MapViewport { Width = Width, Height = Height },
                    out Latitude,
                    out Longitude);
            }

            SliceGeometry Field = DirectionArrow?.Field ?? PointerLines!.Geometry!;
            (double Latitude, double Longitude)? Found = WithSliceCamera<(double, double)?>(() =>
            {
                double HeightM = _Surface.ResolveMinElevation(ResolveContentView());
                if (!TryProjectSlicePlace(Field.MiddleLatitude, Field.MiddleLongitude, out Point Now) ||
                    !TryProjectSliceHeight(Field, 0.0, 0.0, HeightM, out Point Middle) ||
                    !TryProjectSliceHeight(Field, SLICE_PICK_STEP_M, 0.0, HeightM, out Point East) ||
                    !TryProjectSliceHeight(Field, 0.0, SLICE_PICK_STEP_M, HeightM, out Point North))
                    return null;

                // The view has no perspective, so one step east and one north describe all of it. Only the ground height is left to search for.
                Vector EastPx = (East - Middle) / SLICE_PICK_STEP_M;
                Vector NorthPx = (North - Middle) / SLICE_PICK_STEP_M;
                double Area = (EastPx.X * NorthPx.Y) - (EastPx.Y * NorthPx.X);
                if (Math.Abs(Area) < SLICE_PICK_MIN_AREA)
                    return null;

                double X = 0.0;
                double Y = 0.0;
                for (int Round = 0; Round < SLICE_PICK_ROUNDS; Round++)
                {
                    Vector Miss = Position - Now;
                    X += ((Miss.X * NorthPx.Y) - (Miss.Y * NorthPx.X)) / Area;
                    Y += ((EastPx.X * Miss.Y) - (EastPx.Y * Miss.X)) / Area;
                    (double Latitude, double Longitude) Place = Field.ToLatLon(X, Y);
                    if (!TryProjectSlicePlace(Place.Latitude, Place.Longitude, out Now))
                        return null;
                    if (Distance(Position, Now) < 0.1)
                        break;
                }

                return Field.ToLatLon(X, Y);
            });
            (Latitude, Longitude) = Found ?? default;
            return Found != null;
        }

        /// <summary>
        /// Projects a place at a given height, instead of on the ground. Needs the camera of a projection already made.
        /// </summary>
        /// <param name="Field">Field the metres are measured on.</param>
        /// <param name="X">Metres east of the middle of the field.</param>
        /// <param name="Y">Metres north of the middle of the field.</param>
        /// <param name="HeightM">Height in metres.</param>
        /// <param name="Screen">Screen place.</param>
        /// <returns>True when there is a camera.</returns>
        private bool TryProjectSliceHeight
            (
            SliceGeometry Field,
            double X,
            double Y,
            double HeightM,
            out Point Screen
            )
        {
            Screen = default;
            if (_FeatureOverlayCamera is not FieldCamera3D Camera)
                return false;

            bool Fitted = IsPresentedFrameFittedForCurrentViewport();
            (int Width, int Height) = Fitted
                ? ((int)_PresentedFrameSourceSize.Width, (int)_PresentedFrameSourceSize.Height)
                : GetRenderDimensions();
            (double Latitude, double Longitude) = Field.ToLatLon(X, Y);
            Camera.Project(
                Latitude,
                Longitude,
                HeightM,
                SKRect.Create(0, 0, Width, Height),
                FlatPlane: false,
                out float ScreenX,
                out float ScreenY,
                out _);
            if (Fitted)
                MapPresentedFramePointToViewport(ScreenX, ScreenY, out ScreenX, out ScreenY);
            Screen = new Point(ScreenX, ScreenY);
            return true;
        }

        /// <summary>
        /// Does some projecting with one camera. Making a camera reads the whole surface.
        /// </summary>
        /// <typeparam name="T">Type of the result.</typeparam>
        /// <param name="Work">What to do.</param>
        /// <returns>Result of the work.</returns>
        private T WithSliceCamera<T>
            (
            Func<T> Work
            )
        {
            if (_IsDrawingFeatureOverlay)
                return Work();

            _FeatureOverlayCamera = null;
            _IsDrawingFeatureOverlay = true;
            try
            {
                return Work();
            }
            finally
            {
                _IsDrawingFeatureOverlay = false;
                _FeatureOverlayCamera = null;
            }
        }

        /// <summary>
        /// Finds a place on a line.
        /// </summary>
        /// <param name="Ends">Ends of the line.</param>
        /// <param name="Along">Share of the length, 0 to 1.</param>
        /// <returns>Latitude and longitude in decimal degrees.</returns>
        private static (double Latitude, double Longitude) SlicePoint
            (
            SliceEnds Ends,
            double Along
            )
        {
            return (
                Ends.StartLatitude + ((Ends.EndLatitude - Ends.StartLatitude) * Along),
                Ends.StartLongitude + ((Ends.EndLongitude - Ends.StartLongitude) * Along));
        }

        /// <summary>
        /// Measures between two screen places.
        /// </summary>
        /// <param name="A">First place.</param>
        /// <param name="B">Second place.</param>
        /// <returns>Pixels.</returns>
        private static double Distance
            (
            Point A,
            Point B
            )
        {
            return Math.Sqrt(((A.X - B.X) * (A.X - B.X)) + ((A.Y - B.Y) * (A.Y - B.Y)));
        }

        /// <summary>
        /// Measures from a place to the nearest part of a line on the screen.
        /// </summary>
        /// <param name="Place">Place to measure from.</param>
        /// <param name="A">Start of the line.</param>
        /// <param name="B">End of the line.</param>
        /// <returns>Pixels.</returns>
        private static double DistanceToSegment
            (
            Point Place,
            Point A,
            Point B
            )
        {
            Vector Run = B - A;
            double LengthSq = (Run.X * Run.X) + (Run.Y * Run.Y);
            double Along = LengthSq <= 0.0
                ? 0.0
                : Math.Clamp((((Place.X - A.X) * Run.X) + ((Place.Y - A.Y) * Run.Y)) / LengthSq, 0.0, 1.0);
            return Distance(Place, A + (Run * Along));
        }
    }
}
