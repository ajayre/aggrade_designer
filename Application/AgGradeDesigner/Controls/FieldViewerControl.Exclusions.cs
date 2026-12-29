using Avalonia;
using Avalonia.Media;

using AgGradeDesigner.Core;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;

namespace AgGradeDesigner.Controls
{
    /// <summary>
    /// Draws exclusions on the field viewer: the areas the haul planner keeps the machine out of.
    /// </summary>
    public partial class FieldViewerControl
    {
        /// <summary>See-through orange inside an exclusion that is being drawn or edited.</summary>
        private static readonly IBrush ExclusionEditFillBrush = new SolidColorBrush(Color.FromArgb(90, 242, 148, 36));

        /// <summary>Outline of a saved exclusion.</summary>
        private static readonly IPen ExclusionPen = new Pen(new SolidColorBrush(Color.FromRgb(200, 30, 30)), 2.5);

        /// <summary>White line under an outline, so it shows over red ground.</summary>
        private static readonly IPen ExclusionCasingPen = new Pen(Brushes.White, 4.5);

        /// <summary>Longest straight piece of an outline in 3D, in metres. Between its ends the line does not follow the ground.</summary>
        private const double EXCLUSION_STEP_M = 3.0;

        /// <summary>Most pieces one side is split into, so a huge area does not slow the view down.</summary>
        private const int EXCLUSION_MAX_STEPS = 200;

        /// <summary>
        /// Draws the saved exclusions and the one being drawn or edited.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Features">Committed features.</param>
        /// <param name="Session">Open edit session, or null.</param>
        /// <param name="ShowSaved">False when saved features are hidden. A draft always shows.</param>
        private void DrawExclusions
            (
            DrawingContext Context,
            FieldFeatureSet Features,
            FeatureEditSession? Session,
            bool ShowSaved
            )
        {
            string? EditingId = Session?.Mode == FeatureEditMode.EditExclusion ? Session.EditingFeatureId : null;
            // A saved one has no fill, because that would hide the ground that stays there.
            foreach (ExclusionFeature Exclusion in Features.Exclusions)
            {
                if (ShowSaved && !string.Equals(Exclusion.Id, EditingId, StringComparison.Ordinal))
                    DrawExclusion(Context, Exclusion.Vertices, Exclusion.Name, null, ExclusionPen, Exclusion.IsIgnored);
            }

            if ((Session == null) || !Session.IsDrawingExclusion || (Session.EditableVertices.Count == 0))
                return;

            List<FeatureVertex> Corners = DraftCentreline(Session.EditableVertices);
            // The pointer is not a placed corner. It shows the shape the next click would give.
            if ((Session.Mode == FeatureEditMode.AddExclusion) && _HasRoadPreview)
                Corners.Add(new FeatureVertex(_RoadPreviewLatitude, _RoadPreviewLongitude));

            bool IsIgnored = (EditingId != null) && (Features.FindExclusion(EditingId)?.IsIgnored == true);
            Dictionary<FeatureVertex, double>? HeightsM = DrawExclusion(Context, Corners, Session.ExclusionName, ExclusionEditFillBrush, FeatureEditRoadPen, IsIgnored);
            foreach (DraftVertex Corner in Session.EditableVertices)
            {
                if (TryProjectExclusion(new FeatureVertex(Corner.Latitude, Corner.Longitude), HeightsM, out Point Screen))
                    DrawFeatureHandle(Context, Screen, FeatureEditFillBrush);
            }
        }

        /// <summary>
        /// Draws one area with its name in the middle.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Corners">Corners in order. The last one joins the first.</param>
        /// <param name="Name">Name to write.</param>
        /// <param name="Fill">Fill inside the area, or null for none.</param>
        /// <param name="Outline">Stroke round the area.</param>
        /// <param name="IsIgnored">True when the area is a hole in the field.</param>
        /// <returns>Height the outline was drawn at in each place, or null when each place is on the existing ground.</returns>
        private Dictionary<FeatureVertex, double>? DrawExclusion
            (
            DrawingContext Context,
            IReadOnlyList<FeatureVertex> Corners,
            string Name,
            IBrush? Fill,
            IPen Outline,
            bool IsIgnored
            )
        {
            bool IsArea = Corners.Count >= FieldFeatureSet.MIN_EXCLUSION_VERTICES;
            List<Point> Ring = new List<Point>(Corners.Count);
            IReadOnlyList<FeatureVertex> Path = ViewMode == ViewMode.ThreeD ? FollowGround(Corners, IsArea) : Corners;
            Dictionary<FeatureVertex, double>? HeightsM = IsIgnored && (ViewMode == ViewMode.ThreeD) ? HeightsOnView(Path, IsArea) : null;
            foreach (FeatureVertex Corner in Path)
            {
                // Leaving out a corner would draw a different area, so nothing is drawn.
                if (!TryProjectExclusion(Corner, HeightsM, out Point Screen))
                    return HeightsM;

                Ring.Add(Screen);
            }

            if (Ring.Count < FieldFeatureSet.MIN_ROAD_VERTICES)
                return HeightsM;

            PolylineGeometry Shape = new PolylineGeometry(Ring, isFilled: true);
            if (IsArea)
                Shape = new PolylineGeometry(Ring.Append(Ring[0]).ToList(), isFilled: true);

            Context.DrawGeometry(null, ExclusionCasingPen, Shape);
            Context.DrawGeometry(Fill, Outline, Shape);
            if (IsArea)
                DrawExclusionName(Context, Ring, Name);
            return HeightsM;
        }

        /// <summary>
        /// Finds the heights that put the outline of an ignored area on the surface being viewed.
        /// </summary>
        /// <param name="Path">Places along the outline.</param>
        /// <param name="IsClosed">True when the last place joins the first.</param>
        /// <returns>Height of each place in metres.</returns>
        private Dictionary<FeatureVertex, double> HeightsOnView
            (
            IReadOnlyList<FeatureVertex> Path,
            bool IsClosed
            )
        {
            EnsureSurfaceBuiltForFit();
            double[] HeightM = OutlineHeights.Along(
                _Surface,
                ResolveContentView(),
                Path.Select(Place => (Place.Latitude, Place.Longitude)).ToList(),
                IsClosed);
            Dictionary<FeatureVertex, double> Found = new Dictionary<FeatureVertex, double>();
            for (int Index = 0; Index < HeightM.Length; Index++)
                Found[Path[Index]] = HeightM[Index];

            return Found;
        }

        /// <summary>
        /// Splits the sides into short pieces, so an outline goes over the ground instead of through it.
        /// </summary>
        /// <param name="Corners">Corners in order.</param>
        /// <param name="IsClosed">True when the last corner joins the first.</param>
        /// <returns>The corners with places between them.</returns>
        private static List<FeatureVertex> FollowGround
            (
            IReadOnlyList<FeatureVertex> Corners,
            bool IsClosed
            )
        {
            List<FeatureVertex> Path = new List<FeatureVertex>();
            for (int Index = 0; Index < Corners.Count; Index++)
            {
                FeatureVertex From = Corners[Index];
                Path.Add(From);
                if (!IsClosed && (Index == Corners.Count - 1))
                    break;

                FeatureVertex To = Corners[(Index + 1) % Corners.Count];
                double NorthM = (To.Latitude - From.Latitude) * FieldConstants.METRES_PER_DEGREE_LAT;
                double EastM = (To.Longitude - From.Longitude) * FieldConstants.METRES_PER_DEGREE_LAT * Math.Cos(From.Latitude * Math.PI / 180.0);
                double Pieces = Math.Clamp(Math.Ceiling(Math.Sqrt((NorthM * NorthM) + (EastM * EastM)) / EXCLUSION_STEP_M), 1.0, EXCLUSION_MAX_STEPS);
                for (int Piece = 1; Piece < Pieces; Piece++)
                {
                    double Share = Piece / Pieces;
                    Path.Add(new FeatureVertex(
                        From.Latitude + ((To.Latitude - From.Latitude) * Share),
                        From.Longitude + ((To.Longitude - From.Longitude) * Share)));
                }
            }

            return Path;
        }

        /// <summary>
        /// Projects a place on an outline. In 3D it goes on the existing ground, because that is what stays inside.
        /// The design next to it can be far higher or lower, and a corner on the step between them could land on either.
        /// An ignored area has no ground inside, so its outline goes on the surface being viewed.
        /// </summary>
        /// <param name="Place">Place on the outline.</param>
        /// <param name="HeightsM">Heights for the outline of an ignored area, or null for the existing ground.</param>
        /// <param name="Screen">Screen position in pixels.</param>
        /// <returns>True when the projection succeeds.</returns>
        private bool TryProjectExclusion
            (
            FeatureVertex Place,
            Dictionary<FeatureVertex, double>? HeightsM,
            out Point Screen
            )
        {
            double Latitude = Place.Latitude;
            double Longitude = Place.Longitude;
            if ((ViewMode != ViewMode.ThreeD) || (ResolveContentView() == FieldContentView.CutFill))
                return TryProjectFeature(Latitude, Longitude, out Screen);

            EnsureSurfaceBuiltForFit();
            double HeightM = (HeightsM != null) && HeightsM.TryGetValue(Place, out double OnViewM)
                ? OnViewM
                : _Surface.SampleScalarPastEdge(FieldContentView.Existing, Latitude, Longitude);
            bool Placed = ProjectToolPointToScreen(Latitude, Longitude, out float ScreenX, out float ScreenY, FlatPlane: false, HeightM);
            Screen = new Point(ScreenX, ScreenY);
            return Placed;
        }

        /// <summary>
        /// Writes the name of an area in a box over its middle.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Ring">Corners in control pixels.</param>
        /// <param name="Name">Name to write.</param>
        private static void DrawExclusionName
            (
            DrawingContext Context,
            IReadOnlyList<Point> Ring,
            string Name
            )
        {
            FormattedText Text = new FormattedText(
                Name,
                System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold),
                ROAD_NAME_FONT_SIZE,
                ReferenceLabelBrush);
            Point Middle = MiddleOf(Ring);
            Point TextAt = new Point(Middle.X - (Text.Width / 2.0), Middle.Y - (Text.Height / 2.0));
            Rect Box = new Rect(TextAt, new Size(Text.Width, Text.Height)).Inflate(ROAD_NAME_PADDING_PX);
            // Over a small area the box would hide what it names, so it goes above instead.
            double Top = Ring.Min(Corner => Corner.Y);
            if ((Box.Width > Ring.Max(Corner => Corner.X) - Ring.Min(Corner => Corner.X)) || (Box.Height > Ring.Max(Corner => Corner.Y) - Top))
            {
                Vector Up = new Vector(0.0, Top - ROAD_NAME_GAP_PX - Box.Bottom);
                Box = Box.Translate(Up);
                TextAt += Up;
            }

            Context.DrawRectangle(RoadNameBoxBrush, null, Box, ROAD_NAME_PADDING_PX, ROAD_NAME_PADDING_PX);
            Context.DrawText(Text, TextAt);
        }

        /// <summary>
        /// Finds the centre of an area, so a name stays put when one side has more corners than another.
        /// </summary>
        /// <param name="Ring">Corners in control pixels.</param>
        /// <returns>The centre.</returns>
        private static Point MiddleOf
            (
            IReadOnlyList<Point> Ring
            )
        {
            double Twice = 0.0;
            double X = 0.0;
            double Y = 0.0;
            for (int Index = 0; Index < Ring.Count; Index++)
            {
                // Measured from the first corner, because the numbers are small next to screen positions.
                Point A = Ring[Index] - Ring[0];
                Point B = Ring[(Index + 1) % Ring.Count] - Ring[0];
                double Cross = (A.X * B.Y) - (B.X * A.Y);
                Twice += Cross;
                X += (A.X + B.X) * Cross;
                Y += (A.Y + B.Y) * Cross;
            }

            // Corners in a line, or sides that cross evenly, have no area to balance.
            if (Math.Abs(Twice) < 1.0)
                return new Point(Ring.Average(Corner => Corner.X), Ring.Average(Corner => Corner.Y));

            Point Centre = Ring[0] + new Point(X / (3.0 * Twice), Y / (3.0 * Twice));
            // Seen edge on, an outline crosses itself and its sides nearly cancel, which can throw the centre far away.
            bool IsAmongCorners = (Centre.X >= Ring.Min(Corner => Corner.X)) && (Centre.X <= Ring.Max(Corner => Corner.X)) &&
                (Centre.Y >= Ring.Min(Corner => Corner.Y)) && (Centre.Y <= Ring.Max(Corner => Corner.Y));
            return IsAmongCorners ? Centre : new Point(Ring.Average(Corner => Corner.X), Ring.Average(Corner => Corner.Y));
        }
    }
}
