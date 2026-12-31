using Avalonia;
using Avalonia.Media;

using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Rendering;

namespace AgGradeDesigner.Controls
{
    /// <summary>
    /// Drawing the center pivot on the ground.
    /// </summary>
    public partial class FieldViewerControl
    {
        private const double PIVOT_POINT_RADIUS_PX = 6.0;

        /// <summary>Fewest and most places round the circle or along the arm.</summary>
        private const int PIVOT_FEWEST_STEPS = 72;
        private const int PIVOT_MOST_STEPS = 1000;

        private static readonly IBrush PivotBrush = new SolidColorBrush(Color.FromRgb(245, 245, 245));
        private static readonly IBrush PivotEditBrush = new SolidColorBrush(Color.FromRgb(242, 148, 36));
        private static readonly IPen PivotReachDarkPen = new Pen(new SolidColorBrush(Color.FromRgb(20, 20, 20)), 3.0);
        private static readonly IPen PivotReachLightPen = new Pen(PivotBrush, 1.5);
        private static readonly IPen PivotEditReachPen = new Pen(PivotEditBrush, 1.5);

        /// <summary>See-through white between the sides of the arm, so it can be found when zoomed out.</summary>
        private static readonly IBrush PivotArmBrush = new SolidColorBrush(Color.FromArgb(110, 245, 245, 245));

        /// <summary>Dashes on a dark line, so they show on any color of ground.</summary>
        private static readonly DashStyle PivotDash = new DashStyle(new[] { 4.0, 3.0 }, 0.0);
        private static readonly IPen PivotSideDarkPen = new Pen(new SolidColorBrush(Color.FromRgb(20, 20, 20)), 2.5);
        private static readonly IPen PivotSidePen = new Pen(PivotBrush, 1.5, PivotDash);
        private static readonly IPen PivotEditSidePen = new Pen(PivotEditBrush, 1.5, PivotDash);

        /// <summary>
        /// Draws the pivot: a circle for the reach of the arm, and the arm with a dashed line along each side.
        /// The haul view shows the arm where the plan parks it, and before a move, where it goes next.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Session">Open edit session, or null.</param>
        /// <param name="ShowSaved">False when saved features are hidden. A draft always shows.</param>
        private void DrawPivot
            (
            DrawingContext Context,
            FeatureEditSession? Session,
            bool ShowSaved
            )
        {
            if ((Session != null) && Session.IsPlacingPivot)
            {
                PivotFeature? Draft = Session.IsPivotPlaced
                    ? Session.Pivot
                    : _HasRoadPreview ? Session.PreviewPivot(_RoadPreviewLatitude, _RoadPreviewLongitude) : null;
                if (Draft != null)
                {
                    DrawPivotFeature(Context, Draft, PivotEditReachPen, PivotEditSidePen);
                    if (TryProjectFeature(Draft.Latitude, Draft.Longitude, out Point Handle))
                        DrawFeatureHandle(Context, Handle, FeatureEditFillBrush);
                }

                return;
            }

            if (!ShowSaved)
                return;

            PivotFeature? Saved = Project!.Features.Pivot;
            if (ResolveContentView() == FieldContentView.Haul)
            {
                HaulPivotDto? Planned = Project.HaulData?.Payload.Pivot;
                bool IsInHaul = Project.HaulSettings.Pivot || (Planned != null);
                if (IsInHaul && !Project.ViewerState.Display.Pivot)
                    return;

                if (Planned != null)
                {
                    DrawPlannedPivot(Context, Planned);
                    // The plan moves the arm, so the angle of the feature is not where it is parked. One moved since shows in its new place too.
                    if ((Saved == null) || Planned.IsAt(Saved))
                        return;
                }
            }

            if (Saved != null)
                DrawPivotFeature(Context, Saved, PivotReachLightPen, PivotSidePen);
        }

        /// <summary>
        /// Draws a pivot with its arm at its own angle.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Pivot">Pivot to draw.</param>
        /// <param name="ReachPen">Stroke of the circle.</param>
        /// <param name="SidePen">Dashed stroke of the sides of the arm.</param>
        private void DrawPivotFeature
            (
            DrawingContext Context,
            PivotFeature Pivot,
            IPen ReachPen,
            IPen SidePen
            )
        {
            DrawPivotReach(Context, Pivot.Latitude, Pivot.Longitude, Pivot.ArmLengthM, ReachPen);
            DrawPivotArm(Context, Pivot.Latitude, Pivot.Longitude, Pivot.ArmLengthM, Pivot.ArmWidthM, Pivot.AngleDeg, PivotArmBrush, SidePen);
            DrawPivotPoint(Context, Pivot.Latitude, Pivot.Longitude);
        }

        /// <summary>
        /// Draws the pivot the hauls were planned around.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Pivot">Pivot of the plan.</param>
        private void DrawPlannedPivot
            (
            DrawingContext Context,
            HaulPivotDto Pivot
            )
        {
            DrawPivotReach(Context, Pivot.Latitude, Pivot.Longitude, Pivot.ArmM, PivotReachLightPen);
            int Haul = HaulRouteScrubIndex + 1;
            int Stop = Pivot.StopOf(Haul);
            if (Stop >= 0)
            {
                // The next place is only an outline, so the two cannot be mixed up.
                if (Haul == Pivot.Stops[Stop].LastHaul && Stop + 1 < Pivot.Stops.Count)
                    DrawPivotArm(Context, Pivot.Latitude, Pivot.Longitude, Pivot.ArmM, Pivot.ArmWidthM, Pivot.Stops[Stop + 1].BearingDeg, null, PivotSidePen);

                DrawPivotArm(Context, Pivot.Latitude, Pivot.Longitude, Pivot.ArmM, Pivot.ArmWidthM, Pivot.Stops[Stop].BearingDeg, PivotArmBrush, PivotSidePen);
            }

            DrawPivotPoint(Context, Pivot.Latitude, Pivot.Longitude);
        }

        /// <summary>
        /// Draws the circle the end of the arm travels.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Latitude">Latitude of the pivot point.</param>
        /// <param name="Longitude">Longitude of the pivot point.</param>
        /// <param name="ArmM">Length of the arm in metres.</param>
        /// <param name="Pen">Stroke over the dark casing.</param>
        private void DrawPivotReach
            (
            DrawingContext Context,
            double Latitude,
            double Longitude,
            double ArmM,
            IPen Pen
            )
        {
            if (!(ArmM > 0.0))
                return;

            int Count = (int)Math.Clamp(Math.Ceiling(2.0 * Math.PI * ArmM / EXCLUSION_STEP_M), PIVOT_FEWEST_STEPS, PIVOT_MOST_STEPS);
            if (LayOnGround(PivotFeature.Circle(Latitude, Longitude, ArmM, Count), IsClosed: true) is not (Point[] At, bool[] IsSeen))
                return;

            foreach ((int From, int To) in SeenRuns(IsSeen))
            {
                PolylineGeometry Line = new PolylineGeometry(At[From..(To + 1)], isFilled: false);
                Context.DrawGeometry(null, PivotReachDarkPen, Line);
                Context.DrawGeometry(null, Pen, Line);
            }
        }

        /// <summary>
        /// Draws the arm: a dashed line along each side, as far apart as the arm is wide.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Latitude">Latitude of the pivot point.</param>
        /// <param name="Longitude">Longitude of the pivot point.</param>
        /// <param name="ArmM">Length of the arm in metres.</param>
        /// <param name="WidthM">Width of the arm in metres.</param>
        /// <param name="AngleDeg">Compass direction the arm points, in degrees.</param>
        /// <param name="Fill">Fill between the lines, or null for none.</param>
        /// <param name="SidePen">Dashed stroke of the lines.</param>
        private void DrawPivotArm
            (
            DrawingContext Context,
            double Latitude,
            double Longitude,
            double ArmM,
            double WidthM,
            double AngleDeg,
            IBrush? Fill,
            IPen SidePen
            )
        {
            if (!(ArmM > 0.0))
                return;

            int Pieces = (int)Math.Clamp(Math.Ceiling(ArmM / EXCLUSION_STEP_M), 1.0, PIVOT_MOST_STEPS);
            if ((LayOnGround(PivotFeature.ArmLine(Latitude, Longitude, ArmM, AngleDeg, -WidthM / 2.0, Pieces), IsClosed: false) is not (Point[] Left, bool[] LeftSeen)) ||
                (LayOnGround(PivotFeature.ArmLine(Latitude, Longitude, ArmM, AngleDeg, WidthM / 2.0, Pieces), IsClosed: false) is not (Point[] Right, bool[] RightSeen)))
            {
                return;
            }

            if (Fill != null)
            {
                foreach ((int From, int To) in SeenRuns(LeftSeen.Zip(RightSeen, (A, B) => A && B).ToArray()))
                    Context.DrawGeometry(Fill, null, new PolylineGeometry(Left[From..(To + 1)].Concat(Right[From..(To + 1)].Reverse()), isFilled: true));
            }

            foreach ((Point[] At, bool[] IsSeen) in new[] { (Left, LeftSeen), (Right, RightSeen) })
            {
                foreach ((int From, int To) in SeenRuns(IsSeen))
                {
                    PolylineGeometry Line = new PolylineGeometry(At[From..(To + 1)], isFilled: false);
                    Context.DrawGeometry(null, PivotSideDarkPen, Line);
                    Context.DrawGeometry(null, SidePen, Line);
                }
            }
        }

        /// <summary>
        /// Draws the pivot point, unless higher ground hides it.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Latitude">Latitude of the pivot point.</param>
        /// <param name="Longitude">Longitude of the pivot point.</param>
        private void DrawPivotPoint
            (
            DrawingContext Context,
            double Latitude,
            double Longitude
            )
        {
            if (LayOnGround([new FeatureVertex(Latitude, Longitude)], IsClosed: false) is (Point[] At, bool[] IsSeen) && IsSeen[0])
                Context.DrawEllipse(PivotBrush, PivotReachDarkPen, At[0], PIVOT_POINT_RADIUS_PX, PIVOT_POINT_RADIUS_PX);
        }

        /// <summary>
        /// Puts places on the ground on show. In 3D they are at its height, and higher ground in front hides them.
        /// </summary>
        /// <param name="Path">Places close enough together to follow the ground.</param>
        /// <param name="IsClosed">True for a ring. The first place is then also given as the last one.</param>
        /// <returns>Each place on the screen and if it can be seen, or null when one cannot be drawn.</returns>
        private (Point[] At, bool[] IsSeen)? LayOnGround
            (
            IReadOnlyList<FeatureVertex> Path,
            bool IsClosed
            )
        {
            int Count = Path.Count;
            Point[] At = new Point[IsClosed ? Count + 1 : Count];
            bool[] IsSeen = new bool[At.Length];
            // The cut/fill map is flat in 3D as well.
            bool IsSolid = (ViewMode == ViewMode.ThreeD) && (ResolveContentView() != FieldContentView.CutFill);
            double[]? HeightsM = null;
            if (IsSolid)
            {
                EnsureSurfaceBuiltForFit();
                // Past the field edge there is no ground, so there the line runs on evenly.
                HeightsM = OutlineHeights.Along(_Surface, ResolveContentView(), Path.Select(Place => (Place.Latitude, Place.Longitude)).ToList(), IsClosed);
            }

            for (int Index = 0; Index < Count; Index++)
            {
                FeatureVertex Place = Path[Index];
                bool IsPlaced;
                if ((HeightsM != null) && double.IsFinite(HeightsM[Index]))
                    IsPlaced = TryProjectWithDepth(Place.Latitude, Place.Longitude, HeightsM[Index], out At[Index], out _, out IsSeen[Index]);
                else
                    IsPlaced = IsSeen[Index] = TryProjectFeature(Place.Latitude, Place.Longitude, out At[Index]);
                if (!IsPlaced)
                    return null;
            }

            if (IsClosed)
            {
                At[Count] = At[0];
                IsSeen[Count] = IsSeen[0];
            }

            if (Count > 1)
            {
                LeaveOutShortPieces(IsSeen, true);
                LeaveOutShortPieces(IsSeen, false);
            }

            return (At, IsSeen);
        }

        /// <summary>
        /// Lists the stretches of a line that can be seen.
        /// </summary>
        /// <param name="IsSeen">For each place on the line, if it can be seen.</param>
        /// <returns>First and last place of each stretch of two places or more.</returns>
        private static IEnumerable<(int From, int To)> SeenRuns
            (
            bool[] IsSeen
            )
        {
            int From = 0;
            while (From < IsSeen.Length)
            {
                int To = From;
                while (IsSeen[From] && (To + 1 < IsSeen.Length) && IsSeen[To + 1])
                    To++;
                if (To > From)
                    yield return (From, To);
                From = To + 1;
            }
        }

        /// <summary>
        /// Finds a place on the screen from the pivot point.
        /// </summary>
        /// <param name="Latitude">Latitude of the pivot point.</param>
        /// <param name="Longitude">Longitude of the pivot point.</param>
        /// <param name="DistanceM">Distance from the pivot point in metres.</param>
        /// <param name="BearingDeg">Compass direction from the pivot point in degrees.</param>
        /// <param name="Width">Map width in pixels.</param>
        /// <param name="Height">Map height in pixels.</param>
        /// <returns>Screen position. It can be off the screen.</returns>
        private Point PivotToScreen
            (
            double Latitude,
            double Longitude,
            double DistanceM,
            double BearingDeg,
            int Width,
            int Height
            )
        {
            if (DistanceM > 0.0)
            {
                UTM.UTMCoordinate Middle = UTM.FromLatLon(Latitude, Longitude);
                (double Sin, double Cos) = Math.SinCos(BearingDeg * Math.PI / 180.0);
                UTM.ToLatLon(
                    Middle.Zone,
                    Middle.IsNorthernHemisphere,
                    Middle.Easting + (DistanceM * Sin),
                    Middle.Northing + (DistanceM * Cos),
                    out Latitude,
                    out Longitude);
            }

            MapProjection.LatLonToScreen(
                Latitude,
                Longitude,
                CentreLatitude,
                CentreLongitude,
                FieldRenderer.EstimateMetresPerPixel(CentreLatitude, ZoomFactor),
                new MapViewport { Width = Width, Height = Height },
                out float X,
                out float Y);
            return new Point(X, Y);
        }
    }
}
