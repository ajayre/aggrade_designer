using Avalonia;
using Avalonia.Media;

using AgGradeDesigner.Core.Features;

namespace AgGradeDesigner.Controls
{
    /// <summary>
    /// Draws obstructions on the field viewer: the areas the haul planner keeps the machine out of.
    /// </summary>
    public partial class FieldViewerControl
    {
        /// <summary>See-through orange inside an obstruction that is being drawn or edited.</summary>
        private static readonly IBrush ObstructionEditFillBrush = new SolidColorBrush(Color.FromArgb(90, 242, 148, 36));

        /// <summary>Outline of a saved obstruction.</summary>
        private static readonly IPen ObstructionPen = new Pen(new SolidColorBrush(Color.FromRgb(200, 30, 30)), 2.5);

        /// <summary>White line under an outline, so it shows over red ground.</summary>
        private static readonly IPen ObstructionCasingPen = new Pen(Brushes.White, 4.5);

        /// <summary>
        /// Draws the saved obstructions and the one being drawn or edited.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Features">Committed features.</param>
        /// <param name="Session">Open edit session, or null.</param>
        /// <param name="ShowSaved">False when saved features are hidden. A draft always shows.</param>
        private void DrawObstructions
            (
            DrawingContext Context,
            FieldFeatureSet Features,
            FeatureEditSession? Session,
            bool ShowSaved
            )
        {
            string? EditingId = Session?.Mode == FeatureEditMode.EditObstruction ? Session.EditingFeatureId : null;
            // A saved one has no fill, because that would hide the ground that stays there.
            foreach (ObstructionFeature Obstruction in Features.Obstructions)
            {
                if (ShowSaved && !string.Equals(Obstruction.Id, EditingId, StringComparison.Ordinal))
                    DrawObstruction(Context, Obstruction.Vertices, Obstruction.Name, null, ObstructionPen);
            }

            if ((Session == null) || !Session.IsDrawingObstruction || (Session.EditableVertices.Count == 0))
                return;

            List<FeatureVertex> Corners = DraftCentreline(Session.EditableVertices);
            // The pointer is not a placed corner. It shows the shape the next click would give.
            if ((Session.Mode == FeatureEditMode.AddObstruction) && _HasRoadPreview)
                Corners.Add(new FeatureVertex(_RoadPreviewLatitude, _RoadPreviewLongitude));

            DrawObstruction(Context, Corners, Session.ObstructionName, ObstructionEditFillBrush, FeatureEditRoadPen);
            foreach (DraftVertex Corner in Session.EditableVertices)
            {
                if (TryProjectFeature(Corner.Latitude, Corner.Longitude, out Point Screen))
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
        private void DrawObstruction
            (
            DrawingContext Context,
            IReadOnlyList<FeatureVertex> Corners,
            string Name,
            IBrush? Fill,
            IPen Outline
            )
        {
            List<Point> Ring = new List<Point>(Corners.Count);
            foreach (FeatureVertex Corner in Corners)
            {
                // Leaving out a corner would draw a different area, so nothing is drawn.
                if (!TryProjectFeature(Corner.Latitude, Corner.Longitude, out Point Screen))
                    return;

                Ring.Add(Screen);
            }

            if (Ring.Count < FieldFeatureSet.MIN_ROAD_VERTICES)
                return;

            PolylineGeometry Shape = new PolylineGeometry(Ring, isFilled: true);
            if (Ring.Count >= FieldFeatureSet.MIN_OBSTRUCTION_VERTICES)
                Shape = new PolylineGeometry(Ring.Append(Ring[0]).ToList(), isFilled: true);

            Context.DrawGeometry(null, ObstructionCasingPen, Shape);
            Context.DrawGeometry(Fill, Outline, Shape);
            if (Ring.Count >= FieldFeatureSet.MIN_OBSTRUCTION_VERTICES)
                DrawObstructionName(Context, Ring, Name);
        }

        /// <summary>
        /// Writes the name of an area in a box over its middle.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Ring">Corners in control pixels.</param>
        /// <param name="Name">Name to write.</param>
        private static void DrawObstructionName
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

            return Ring[0] + new Point(X / (3.0 * Twice), Y / (3.0 * Twice));
        }
    }
}
