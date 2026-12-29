using Avalonia;
using Avalonia.Media;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Slices;

namespace AgGradeDesigner.Controls
{
    /// <summary>
    /// The design ridge and the names of the areas beside it, in 2D and 3D.
    /// </summary>
    public partial class FieldViewerControl
    {
        private const double AREA_LABEL_FONT_SIZE = 20.0;
        private const double AREA_LABEL_HALO_PX = 1.5;

        private static readonly IBrush RidgeBrush = new SolidColorBrush(Color.FromRgb(255, 176, 32));
        private static readonly IPen RidgePen = new Pen(RidgeBrush, 2.5);
        private static readonly IPen DraftRidgePen = new Pen(RidgeBrush, 2.0, new DashStyle(new[] { 4.0, 3.0 }, 0.0));
        private static readonly IPen RidgeEdgePen = new Pen(RidgeBrush, 1.5, new DashStyle(new[] { 5.0, 4.0 }, 0.0));
        private static readonly IBrush AreaLabelHaloBrush = new SolidColorBrush(Color.FromRgb(20, 20, 20));
        private static readonly IPen RidgeEdgeCasingPen = new Pen(AreaLabelHaloBrush, 2.5);

        private const int ARROW_SEGMENTS = 24;
        private const double ARROW_HEAD_PX = 13.0;
        private const double ARROW_HEAD_HALF_PX = 6.0;
        private const double ARROW_MIN_PX = 6.0;
        private const double ARROW_LABEL_GAP_PX = 6.0;
        private const double ARROW_LABEL_FONT_SIZE = 13.0;
        private const double ARROW_LABEL_HALO_PX = 1.0;
        private static readonly IBrush MainArrowBrush = Brushes.White;
        private static readonly IBrush CrossArrowBrush = new SolidColorBrush(Color.FromRgb(150, 225, 255));
        private static readonly IPen MainArrowPen = new Pen(MainArrowBrush, 3.5);
        private static readonly IPen CrossArrowPen = new Pen(CrossArrowBrush, 2.0);
        private static readonly IPen ArrowCasingPen = new Pen(AreaLabelHaloBrush, 6.0);
        private static readonly IPen ArrowHeadCasingPen = new Pen(AreaLabelHaloBrush, 2.5);

        // Finding the middle of an area tests many places, so it is only done again when the ridge or the field changes.
        private (object Design, object? Survey, object? Grid)? _AreaLabelSource;
        private (double Latitude, double Longitude)? _AreaLabelA;
        private (double Latitude, double Longitude)? _AreaLabelB;
        private IReadOnlyList<SliceEnds> _RidgeEdges = Array.Empty<SliceEnds>();
        private IReadOnlyList<SlopeArrow> _SlopeArrows = Array.Empty<SlopeArrow>();

        // Settings the Design panel starts with while the project has none.
        private static readonly DesignParameters NewDesign = new DesignParameters();
        private (object Design, object? Survey, object? Grid)? _FieldArrowSource;
        private IReadOnlyList<SlopeArrow> _FieldArrows = Array.Empty<SlopeArrow>();

        /// <summary>Tells whether the Design panel is open. Null until the main window sets it.</summary>
        public Func<bool>? IsDesignPanelOpen { get; set; }

        /// <summary>Ridge line shared with the Design panel. It is open only while the ridge is drawn or edited.</summary>
        public SliceEditSession? RidgeSession { get; set; }

        /// <summary>Line that takes the pointer: the ridge while it is drawn or edited, else the slices.</summary>
        private SliceEditSession? PointerLines => RidgeSession is { IsOpen: true } ? RidgeSession : SliceSession;

        /// <summary>
        /// Draws the ridge, the edges of its flat top, the slope arrows and the names of the areas, unless the user has hidden them.
        /// Without a ridge the slope arrows are in the middle of the field while the Design panel is open.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Width">Map width in pixels.</param>
        /// <param name="Height">Map height in pixels.</param>
        private void DrawRidge
            (
            DrawingContext Context,
            int Width,
            int Height
            )
        {
            if (Project == null || !Project.HasSurvey)
                return;

            if (Project.ViewerState.Display.DesignMarks && Project.ShownDesign is DesignParameters Design && Design.Ridge is DesignRidge Ridge)
            {
                PlaceAreaMarks(Design, Ridge);
                // The edges go under the ridge line. Zoomed far out they are as good as on it.
                foreach (SliceEnds Edge in _RidgeEdges)
                    DrawSlice(Context, Edge, null, RidgeEdgePen, Width, Height, RidgeEdgeCasingPen);
                DrawSlice(Context, Ridge.Ends, null, RidgePen, Width, Height);
                foreach (SlopeArrow Arrow in _SlopeArrows)
                    DrawSlopeArrow(Context, Arrow);
                DrawAreaLabel(Context, "Area A", _AreaLabelA);
                DrawAreaLabel(Context, "Area B", _AreaLabelB);
            }
            else if (Project.ViewerState.Display.DesignMarks && IsDesignPanelOpen?.Invoke() == true)
            {
                PlaceFieldArrows(Project.ShownDesign ?? NewDesign);
                foreach (SlopeArrow Arrow in _FieldArrows)
                    DrawSlopeArrow(Context, Arrow);
            }

            if (RidgeSession is { IsOpen: true } Session)
                DrawLineTool(Context, Session, RidgeBrush, DraftRidgePen, Width, Height);
            DrawDirectionArrow(Context);
        }

        /// <summary>
        /// Finds the middle of each area, the edges of the flat top of the ridge, and the places of the slope arrows.
        /// </summary>
        /// <param name="Design">Design settings. They are replaced, not changed, when the user edits them.</param>
        /// <param name="Ridge">Ridge of the design.</param>
        private void PlaceAreaMarks
            (
            DesignParameters Design,
            DesignRidge Ridge
            )
        {
            (object, object?, object?) Source = (Design, Project!.Survey, Project.DesignGrid);
            if (_AreaLabelSource == Source)
                return;

            IReadOnlyList<(double Lat, double Lon)>? Ring = SliceGeometry.BoundaryOf(Project);
            SliceGeometry? Field = Ring == null ? null : new SliceGeometry(Ring);
            _AreaLabelA = Field?.MiddleOfSide(Ridge.Ends, Left: true);
            _AreaLabelB = Field?.MiddleOfSide(Ridge.Ends, Left: false);
            _RidgeEdges = Field == null || Ridge.WidthM <= 0.0
                ? Array.Empty<SliceEnds>()
                : new[] { Field.Beside(Ridge.Ends, Ridge.WidthM * 0.5), Field.Beside(Ridge.Ends, -Ridge.WidthM * 0.5) };
            _SlopeArrows = Field == null ? Array.Empty<SlopeArrow>() : SlopeArrows.Build(Design, Field);
            _AreaLabelSource = Source;
        }

        /// <summary>
        /// Lays out the slope arrows of a field without a ridge.
        /// </summary>
        /// <param name="Design">Design settings. They are replaced, not changed, when the user edits them.</param>
        private void PlaceFieldArrows
            (
            DesignParameters Design
            )
        {
            (object, object?, object?) Source = (Design, Project!.Survey, Project.DesignGrid);
            if (_FieldArrowSource == Source)
                return;

            IReadOnlyList<(double Lat, double Lon)>? Ring = SliceGeometry.BoundaryOf(Project);
            _FieldArrows = Ring == null ? Array.Empty<SlopeArrow>() : SlopeArrows.BuildWholeField(Design, new SliceGeometry(Ring));
            _FieldArrowSource = Source;
        }

        /// <summary>
        /// Draws an arrow down a slope, with its grade at the tip. In 3D the arrow lies on the ground.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Arrow">Arrow.</param>
        private void DrawSlopeArrow
            (
            DrawingContext Context,
            SlopeArrow Arrow
            )
        {
            string Text = (Arrow.IsMain ? "Main " : "Cross ") +
                Arrow.Percent.ToString("0.00#", System.Globalization.CultureInfo.CurrentCulture) + "%";
            DrawArrow(Context, Arrow.Line, Arrow.IsMain ? MainArrowBrush : CrossArrowBrush, Arrow.IsMain ? MainArrowPen : CrossArrowPen, Text, StopsAtEdge: true);
        }

        /// <summary>
        /// Draws an arrow with a dark edge. In 3D it lies on the ground.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Line">From the tail of the arrow to its tip.</param>
        /// <param name="Brush">Colour of the head and the text.</param>
        /// <param name="ShaftPen">Line of the shaft.</param>
        /// <param name="Text">Text past the tip, or null for none.</param>
        /// <param name="StopsAtEdge">True to draw only the part that is on the field.</param>
        private void DrawArrow
            (
            DrawingContext Context,
            SliceEnds Line,
            IBrush Brush,
            IPen ShaftPen,
            string? Text,
            bool StopsAtEdge
            )
        {
            List<Point> Path = new List<Point>(ARROW_SEGMENTS + 1);
            for (int Index = 0; Index <= ARROW_SEGMENTS; Index++)
            {
                double Along = Index / (double)ARROW_SEGMENTS;
                (double Latitude, double Longitude) = SlicePoint(Line, Along);
                if (StopsAtEdge ? TryProjectSlicePoint(Line, Along, out Point At) : TryProjectSlicePlace(Latitude, Longitude, out At))
                    Path.Add(At);
            }

            if (Path.Count < 2 || Distance(Path[0], Path[^1]) < ARROW_MIN_PX)
                return;

            Point Tip = Path[^1];
            Vector Way = (Tip - Path[0]) / Distance(Path[0], Tip);
            Vector Side = new Vector(-Way.Y, Way.X);
            Point Neck = Tip - (Way * ARROW_HEAD_PX);

            // The shaft ends under the head, so its square end does not show past the point.
            List<Point> Shaft = Path.Where(At => Distance(At, Tip) > ARROW_HEAD_PX).Append(Neck).ToList();
            StreamGeometry Head = new StreamGeometry();
            using (StreamGeometryContext Figure = Head.Open())
            {
                Figure.BeginFigure(Tip, true);
                Figure.LineTo(Neck + (Side * ARROW_HEAD_HALF_PX));
                Figure.LineTo(Neck - (Side * ARROW_HEAD_HALF_PX));
                Figure.EndFigure(true);
            }

            Context.DrawGeometry(AreaLabelHaloBrush, ArrowHeadCasingPen, Head);
            foreach (IPen Pen in new[] { ArrowCasingPen, ShaftPen })
            {
                for (int Index = 1; Index < Shaft.Count; Index++)
                    Context.DrawLine(Pen, Shaft[Index - 1], Shaft[Index]);
            }

            Context.DrawGeometry(Brush, null, Head);

            if (Text == null)
                return;

            // The text goes past the tip, clear of the head whichever way the arrow points.
            FormattedText Halo = CreateAreaLabel(Text, AreaLabelHaloBrush, ARROW_LABEL_FONT_SIZE);
            double Reach = (Math.Abs(Way.X) * Halo.Width * 0.5) + (Math.Abs(Way.Y) * Halo.Height * 0.5) + ARROW_LABEL_GAP_PX;
            DrawHaloText(Context, Text, Brush, Tip + (Way * Reach), ARROW_LABEL_FONT_SIZE, ARROW_LABEL_HALO_PX);
        }

        /// <summary>
        /// Writes the name of an area with a dark edge, so it reads on every colour of the map.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Name">Name of the area.</param>
        /// <param name="Place">Middle of the area, or null when it has no ground.</param>
        private void DrawAreaLabel
            (
            DrawingContext Context,
            string Name,
            (double Latitude, double Longitude)? Place
            )
        {
            if (Place is not (double Latitude, double Longitude) || !TryProjectSlicePlace(Latitude, Longitude, out Point Middle))
                return;

            DrawHaloText(Context, Name, Brushes.White, Middle, AREA_LABEL_FONT_SIZE, AREA_LABEL_HALO_PX);
        }

        /// <summary>
        /// Writes text with a dark edge.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Text">Text.</param>
        /// <param name="Brush">Text colour.</param>
        /// <param name="Middle">Middle of the text.</param>
        /// <param name="FontSize">Text height in pixels.</param>
        /// <param name="HaloPx">Width of the edge in pixels.</param>
        static private void DrawHaloText
            (
            DrawingContext Context,
            string Text,
            IBrush Brush,
            Point Middle,
            double FontSize,
            double HaloPx
            )
        {
            FormattedText Halo = CreateAreaLabel(Text, AreaLabelHaloBrush, FontSize);
            Point Corner = new Point(Middle.X - (Halo.Width * 0.5), Middle.Y - (Halo.Height * 0.5));
            for (int Across = -1; Across <= 1; Across++)
            {
                for (int Down = -1; Down <= 1; Down++)
                    Context.DrawText(Halo, new Point(Corner.X + (Across * HaloPx), Corner.Y + (Down * HaloPx)));
            }

            Context.DrawText(CreateAreaLabel(Text, Brush, FontSize), Corner);
        }

        /// <summary>
        /// Lays out the name of an area.
        /// </summary>
        /// <param name="Name">Name of the area.</param>
        /// <param name="Brush">Text colour.</param>
        /// <param name="FontSize">Text height in pixels.</param>
        /// <returns>Text.</returns>
        static private FormattedText CreateAreaLabel
            (
            string Name,
            IBrush Brush,
            double FontSize
            )
        {
            return new FormattedText(
                Name,
                System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold),
                FontSize,
                Brush);
        }
    }
}
