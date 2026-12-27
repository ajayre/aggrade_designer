using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

using AgGradeDesigner.Core;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Units;

namespace AgGradeDesigner.Controls
{
    /// <summary>
    /// Draws a cross section: height against distance along the slice. The pointer reads off the heights.
    /// </summary>
    public sealed class SliceChart : Control
    {
        private const double LEFT_PX = 58.0;
        private const double RIGHT_PX = 18.0;
        private const double TOP_PX = 20.0;
        private const double BOTTOM_PX = 24.0;
        private const double FONT_PX = 11.0;
        private const double MIN_PLOT_PX = 24.0;
        private const double PX_PER_HEIGHT_TICK = 18.0;
        private const double PX_PER_DISTANCE_TICK = 90.0;
        private const double HEIGHT_PADDING_SHARE = 0.08;
        private const double MIN_HEIGHT_SPAN_M = 0.05;
        private const double READOUT_PAD_PX = 8.0;
        private const double READOUT_ROW_PX = 16.0;
        private const double READOUT_KEY_PX = 14.0;
        private const double READOUT_GAP_PX = 12.0;
        private const double MARKER_RADIUS_PX = 4.0;
        private const double ON_GRADE_M = 0.0015;
        private const double MARK_HALF_PX = 6.0;
        private const double MARK_LABEL_GAP_PX = 9.0;
        private const double MARK_HOVER_PX = 10.0;
        private const double ON_LINE_M = 0.3;

        /// <summary>Colour of the existing ground.</summary>
        public static readonly IBrush OriginalBrush = new SolidColorBrush(Color.FromRgb(0xB4, 0xBE, 0xB4));

        /// <summary>Colour of the current ground.</summary>
        public static readonly IBrush CurrentBrush = new SolidColorBrush(Color.FromRgb(0xD9, 0x7A, 0x10));

        /// <summary>Colour of the proposed ground.</summary>
        public static readonly IBrush ProposedBrush = new SolidColorBrush(Color.FromRgb(0x39, 0x87, 0xE5));

        private static readonly IBrush PlotBrush = new SolidColorBrush(Color.FromRgb(0x1A, 0x1D, 0x1A));
        private static readonly IBrush TextBrush = new SolidColorBrush(Color.FromRgb(0xE8, 0xEC, 0xE8));
        private static readonly IBrush QuietTextBrush = new SolidColorBrush(Color.FromRgb(0x9A, 0xA8, 0x9A));
        private static readonly IBrush ReadoutBrush = new SolidColorBrush(Color.FromArgb(0xF0, 0x2E, 0x33, 0x2E));
        private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.FromRgb(0x2E, 0x33, 0x2E)), 1.0);
        private static readonly IPen ReadoutPen = new Pen(new SolidColorBrush(Color.FromRgb(0x3A, 0x40, 0x3A)), 1.0);
        private static readonly IPen CrosshairPen = new Pen(QuietTextBrush, 1.0);
        private static readonly IPen MarkerPen = new Pen(PlotBrush, 2.0);

        // The same gold as benchmarks and reference points on the map.
        private static readonly IBrush MarkBrush = new SolidColorBrush(Color.FromRgb(0xD4, 0xA0, 0x17));
        private static readonly IPen MarkOutlinePen = new Pen(Brushes.White, 1.0);
        private static readonly IPen MarkCrossPen = new Pen(MarkBrush, 2.0);
        private static readonly IPen MarkCrossOutlinePen = new Pen(Brushes.White, 4.0);

        // The original is wider and drawn first, so it still shows where another surface lies on it.
        private static readonly IPen OriginalPen = new Pen(OriginalBrush, 3.5, lineJoin: PenLineJoin.Round);
        private static readonly IPen CurrentPen = new Pen(CurrentBrush, 2.0, lineJoin: PenLineJoin.Round);
        private static readonly IPen ProposedPen = new Pen(ProposedBrush, 2.0, lineJoin: PenLineJoin.Round);

        /// <summary>Cross section to draw.</summary>
        public static readonly StyledProperty<SliceProfile?> ProfileProperty =
            AvaloniaProperty.Register<SliceChart, SliceProfile?>(nameof(Profile));

        /// <summary>Units of the axes.</summary>
        public static readonly StyledProperty<DisplayUnitSystem> UnitsProperty =
            AvaloniaProperty.Register<SliceChart, DisplayUnitSystem>(nameof(Units));

        /// <summary>True to keep the axes the same wherever the slice is dragged.</summary>
        public static readonly StyledProperty<bool> LockAxesProperty =
            AvaloniaProperty.Register<SliceChart, bool>(nameof(LockAxes));

        private Point? _Pointer;

        static SliceChart
            (
            )
        {
            AffectsRender<SliceChart>(ProfileProperty, UnitsProperty, LockAxesProperty);
        }

        /// <summary>Cross section to draw.</summary>
        public SliceProfile? Profile
        {
            get => GetValue(ProfileProperty);
            set => SetValue(ProfileProperty, value);
        }

        /// <summary>Units of the axes.</summary>
        public DisplayUnitSystem Units
        {
            get => GetValue(UnitsProperty);
            set => SetValue(UnitsProperty, value);
        }

        /// <summary>True to keep the axes the same wherever the slice is dragged.</summary>
        public bool LockAxes
        {
            get => GetValue(LockAxesProperty);
            set => SetValue(LockAxesProperty, value);
        }

        /// <summary>
        /// Moves the readout with the pointer.
        /// </summary>
        /// <param name="Args">Pointer event.</param>
        protected override void OnPointerMoved
            (
            PointerEventArgs Args
            )
        {
            base.OnPointerMoved(Args);
            _Pointer = Args.GetPosition(this);
            InvalidateVisual();
        }

        /// <summary>
        /// Hides the readout.
        /// </summary>
        /// <param name="Args">Pointer event.</param>
        protected override void OnPointerExited
            (
            PointerEventArgs Args
            )
        {
            base.OnPointerExited(Args);
            _Pointer = null;
            InvalidateVisual();
        }

        /// <summary>
        /// Draws the cross section.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        public override void Render
            (
            DrawingContext Context
            )
        {
            Context.FillRectangle(PlotBrush, new Rect(Bounds.Size));
            Rect Plot = new Rect(
                LEFT_PX,
                TOP_PX,
                Math.Max(0.0, Bounds.Width - LEFT_PX - RIGHT_PX),
                Math.Max(0.0, Bounds.Height - TOP_PX - BOTTOM_PX));
            if (Profile is not SliceProfile Shown || Plot.Width < MIN_PLOT_PX || Plot.Height < MIN_PLOT_PX)
                return;

            double UnitM = Units == DisplayUnitSystem.Imperial ? FieldConstants.METERS_PER_FOOT : 1.0;
            string UnitName = Units == DisplayUnitSystem.Imperial ? "ft" : "m";
            (double LowM, double HighM) = LockAxes ? Shown.LockedHeightRange() : Shown.HeightRange();
            double SpanM = Math.Max(HighM - LowM, MIN_HEIGHT_SPAN_M);
            double MiddleM = (LowM + HighM) * 0.5;
            double BottomM = MiddleM - (SpanM * (0.5 + HEIGHT_PADDING_SHARE));
            double TopM = MiddleM + (SpanM * (0.5 + HEIGHT_PADDING_SHARE));

            // Locked, the distances count from the start of the line, so the same ground stays in the same place as the slice is dragged.
            double ShiftM = LockAxes ? Shown.StartM : 0.0;
            double AxisM = LockAxes ? Shown.LineM : Shown.LengthM;
            double XOf(double DistanceM) => Plot.Left + ((DistanceM + ShiftM) / AxisM * Plot.Width);
            double YOf(double HeightM) => Plot.Bottom - ((HeightM - BottomM) / (TopM - BottomM) * Plot.Height);

            double HeightStep = NiceStep((TopM - BottomM) / UnitM, Plot.Height / PX_PER_HEIGHT_TICK);
            string HeightFormat = "F" + Math.Max(0, (int)Math.Ceiling(-Math.Log10(HeightStep) - 1e-9)).ToString(CultureInfo.InvariantCulture);
            for (double Tick = Math.Ceiling(BottomM / UnitM / HeightStep) * HeightStep; Tick * UnitM <= TopM; Tick += HeightStep)
            {
                double Y = Math.Round(YOf(Tick * UnitM)) + 0.5;
                Context.DrawLine(GridPen, new Point(Plot.Left, Y), new Point(Plot.Right, Y));
                FormattedText Label = Text(Tick.ToString(HeightFormat, CultureInfo.InvariantCulture), QuietTextBrush);
                Context.DrawText(Label, new Point(Plot.Left - 6.0 - Label.Width, Y - (Label.Height * 0.5)));
            }

            double DistanceStep = NiceStep(AxisM / UnitM, Plot.Width / PX_PER_DISTANCE_TICK);
            for (double Tick = 0.0; Tick * UnitM <= AxisM; Tick += DistanceStep)
            {
                double X = XOf((Tick * UnitM) - ShiftM);
                FormattedText Label = Text(Tick.ToString("#,0.##", CultureInfo.InvariantCulture), QuietTextBrush);
                Context.DrawLine(GridPen, new Point(X, Plot.Bottom), new Point(X, Plot.Bottom + 4.0));
                Context.DrawText(Label, new Point(Math.Min(X - (Label.Width * 0.5), Bounds.Width - Label.Width - 2.0), Plot.Bottom + 6.0));
            }

            // A field is long and nearly flat, so the reader has to know how much the heights are stretched.
            double Stretch = (Plot.Height / (TopM - BottomM)) / (Plot.Width / AxisM);
            FormattedText Scale = Text(
                $"Height ({UnitName}) stretched {Stretch.ToString(Stretch < 10.0 ? "0.#" : "#,0", CultureInfo.InvariantCulture)}×",
                QuietTextBrush);
            Context.DrawText(Scale, new Point(Plot.Left + ((Plot.Width - Scale.Width) * 0.5), 3.0));
            Context.DrawText(Text(Shown.StartLabel, TextBrush, FontWeight.Bold), new Point(Plot.Left, 3.0));
            FormattedText EndText = Text(Shown.EndLabel, TextBrush, FontWeight.Bold);
            Context.DrawText(EndText, new Point(Plot.Right - EndText.Width, 3.0));

            DrawSurface(Context, Shown, Shown.OriginalM, OriginalPen, XOf, YOf);
            DrawSurface(Context, Shown, Shown.ProposedM, ProposedPen, XOf, YOf);
            DrawSurface(Context, Shown, Shown.CurrentM, CurrentPen, XOf, YOf);

            DrawMarks(Context, Shown, Plot, UnitM, UnitName, XOf, YOf);

            if (_Pointer is Point Pointer && Pointer.X >= Plot.Left && Pointer.X <= Plot.Right)
                DrawReadout(Context, Shown, Plot, ((Pointer.X - Plot.Left) / Plot.Width * AxisM) - ShiftM, ShiftM, UnitM, UnitName, XOf, YOf);
        }

        /// <summary>
        /// Draws one surface. It breaks where the line is outside the field.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Shown">Cross section.</param>
        /// <param name="HeightM">Heights, or null when the surface does not apply.</param>
        /// <param name="Pen">Line of the surface.</param>
        /// <param name="XOf">Finds the place of a distance.</param>
        /// <param name="YOf">Finds the place of a height.</param>
        private static void DrawSurface
            (
            DrawingContext Context,
            SliceProfile Shown,
            double[]? HeightM,
            IPen Pen,
            Func<double, double> XOf,
            Func<double, double> YOf
            )
        {
            if (HeightM == null)
                return;

            StreamGeometry Shape = new StreamGeometry();
            using (StreamGeometryContext Path = Shape.Open())
            {
                bool Down = false;
                for (int Index = 0; Index < HeightM.Length; Index++)
                {
                    if (double.IsNaN(HeightM[Index]))
                    {
                        if (Down)
                            Path.EndFigure(false);
                        Down = false;
                        continue;
                    }

                    Point At = new Point(XOf(Shown.DistanceM[Index]), YOf(HeightM[Index]));
                    if (Down)
                        Path.LineTo(At);
                    else
                        Path.BeginFigure(At, false);
                    Down = true;
                }

                if (Down)
                    Path.EndFigure(false);
            }

            Context.DrawGeometry(null, Pen, Shape);
        }

        /// <summary>
        /// Draws benchmarks and reference points at their heights, with the same markers as the map.
        /// The label says how far a mark is from the line.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Shown">Cross section.</param>
        /// <param name="Plot">Plot area.</param>
        /// <param name="UnitM">Metres in one display unit.</param>
        /// <param name="UnitName">Display unit.</param>
        /// <param name="XOf">Finds the place of a distance.</param>
        /// <param name="YOf">Finds the place of a height.</param>
        private static void DrawMarks
            (
            DrawingContext Context,
            SliceProfile Shown,
            Rect Plot,
            double UnitM,
            string UnitName,
            Func<double, double> XOf,
            Func<double, double> YOf
            )
        {
            List<Rect> Taken = Shown.Marks
                .Select(Mark => new Rect(XOf(Mark.DistanceM) - MARK_HALF_PX, YOf(Mark.HeightM) - MARK_HALF_PX, MARK_HALF_PX * 2.0, MARK_HALF_PX * 2.0))
                .ToList();
            foreach (SliceMark Mark in Shown.Marks)
            {
                Point At = new Point(XOf(Mark.DistanceM), YOf(Mark.HeightM));
                if (Mark.IsBenchmark)
                {
                    StreamGeometry Triangle = new StreamGeometry();
                    using (StreamGeometryContext Path = Triangle.Open())
                    {
                        Path.BeginFigure(new Point(At.X, At.Y - MARK_HALF_PX), true);
                        Path.LineTo(new Point(At.X + MARK_HALF_PX, At.Y + MARK_HALF_PX));
                        Path.LineTo(new Point(At.X - MARK_HALF_PX, At.Y + MARK_HALF_PX));
                        Path.EndFigure(true);
                    }

                    Context.DrawGeometry(MarkBrush, MarkOutlinePen, Triangle);
                }
                else
                {
                    Vector Down = new Vector(MARK_HALF_PX, MARK_HALF_PX);
                    Vector Up = new Vector(MARK_HALF_PX, -MARK_HALF_PX);
                    foreach (IPen Stroke in new[] { MarkCrossOutlinePen, MarkCrossPen })
                    {
                        Context.DrawLine(Stroke, At - Down, At + Down);
                        Context.DrawLine(Stroke, At - Up, At + Up);
                    }
                }

                string Away = Mark.OffLineM < ON_LINE_M
                    ? string.Empty
                    : " (" + (Mark.OffLineM / UnitM).ToString("#,0", CultureInfo.InvariantCulture) + " " + UnitName + " off)";
                FormattedText Label = Text(Mark.Name + Away, TextBrush);
                Rect Box = PlaceLabel(At, Label, Plot, Taken, Room => CrossesGround(Shown, Room, XOf, YOf));
                Taken.Add(Box);
                Context.DrawText(Label, Box.TopLeft);
            }
        }

        /// <summary>
        /// Finds room for a label beside its mark.
        /// </summary>
        /// <param name="At">Mark.</param>
        /// <param name="Label">Label.</param>
        /// <param name="Plot">Plot area.</param>
        /// <param name="Taken">Marks and labels already placed.</param>
        /// <param name="OnGround">Tells whether a ground line runs through a place.</param>
        /// <returns>Where the label goes. It covers a ground line, and after that another label, only when there is no room.</returns>
        private static Rect PlaceLabel
            (
            Point At,
            FormattedText Label,
            Rect Plot,
            List<Rect> Taken,
            Func<Rect, bool> OnGround
            )
        {
            double Right = At.X + MARK_LABEL_GAP_PX;
            double Left = At.X - MARK_LABEL_GAP_PX - Label.Width;
            List<Rect> Choices = new List<Rect>();
            foreach (double Lift in new[] { 0.5, 1.4, -0.4, 2.3, -1.3, 3.2, -2.2 })
            {
                foreach (double X in new[] { Right, Left })
                    Choices.Add(new Rect(X, At.Y - (Label.Height * Lift), Label.Width, Label.Height));
            }

            List<Rect> Inside = Choices.Where(Plot.Contains).ToList();
            List<Rect> Free = Inside.Where(Choice => !Taken.Any(Choice.Intersects)).ToList();
            foreach (Rect Choice in Free)
            {
                if (!OnGround(Choice))
                    return Choice;
            }

            return Free.Concat(Inside).Concat(Choices).First();
        }

        /// <summary>
        /// Tells whether a ground line runs through a place on the chart.
        /// </summary>
        /// <param name="Shown">Cross section.</param>
        /// <param name="Room">Place to test.</param>
        /// <param name="XOf">Finds the place of a distance.</param>
        /// <param name="YOf">Finds the place of a height.</param>
        /// <returns>True when a line would run through a label there.</returns>
        private static bool CrossesGround
            (
            SliceProfile Shown,
            Rect Room,
            Func<double, double> XOf,
            Func<double, double> YOf
            )
        {
            for (int Index = 0; Index < Shown.DistanceM.Length; Index++)
            {
                double X = XOf(Shown.DistanceM[Index]);
                if (X < Room.Left || X > Room.Right)
                    continue;

                foreach (double[]? HeightM in new[] { Shown.OriginalM, Shown.CurrentM, Shown.ProposedM })
                {
                    // Outside the field the height is not a number, and never inside the place.
                    if (HeightM != null && YOf(HeightM[Index]) >= Room.Top && YOf(HeightM[Index]) <= Room.Bottom)
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Draws the heights under the pointer.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Shown">Cross section.</param>
        /// <param name="Plot">Plot area.</param>
        /// <param name="AtM">Distance under the pointer, from the first ground, in metres.</param>
        /// <param name="ShiftM">Distance on the axis where the first ground is, in metres.</param>
        /// <param name="UnitM">Metres in one display unit.</param>
        /// <param name="UnitName">Display unit.</param>
        /// <param name="XOf">Finds the place of a distance.</param>
        /// <param name="YOf">Finds the place of a height.</param>
        private static void DrawReadout
            (
            DrawingContext Context,
            SliceProfile Shown,
            Rect Plot,
            double AtM,
            double ShiftM,
            double UnitM,
            string UnitName,
            Func<double, double> XOf,
            Func<double, double> YOf
            )
        {
            int Index = (int)Math.Round(AtM / Shown.LengthM * (Shown.DistanceM.Length - 1));
            if (Index < 0 || Index >= Shown.DistanceM.Length)
                return;

            double X = XOf(Shown.DistanceM[Index]);
            Context.DrawLine(CrosshairPen, new Point(X, Plot.Top), new Point(X, Plot.Bottom));
            if (double.IsNaN(Shown.OriginalM[Index]))
                return;

            string HeightFormat = UnitName == "ft" ? "F2" : "F3";
            string Height(double ValueM) => (ValueM / UnitM).ToString(HeightFormat, CultureInfo.InvariantCulture) + " " + UnitName;
            List<(IBrush? Key, FormattedText Text)> Rows = new List<(IBrush? Key, FormattedText Text)>
            {
                (null, Text(((Shown.DistanceM[Index] + ShiftM) / UnitM).ToString("#,0", CultureInfo.InvariantCulture) + " " + UnitName + " along", QuietTextBrush))
            };
            void AddSurface(string Name, double[]? HeightM, IBrush Brush)
            {
                if (HeightM == null)
                    return;

                Context.DrawEllipse(Brush, MarkerPen, new Point(X, YOf(HeightM[Index])), MARKER_RADIUS_PX, MARKER_RADIUS_PX);
                Rows.Add((Brush, Text(Name + "  " + Height(HeightM[Index]), TextBrush)));
            }

            AddSurface("Existing", Shown.OriginalM, OriginalBrush);
            AddSurface("Current", Shown.CurrentM, CurrentBrush);
            AddSurface("Proposed", Shown.ProposedM, ProposedBrush);
            if (Shown.ProposedM != null)
            {
                double ToMoveM = Shown.ProposedM[Index] - (Shown.CurrentM ?? Shown.OriginalM)[Index];
                string Left = Shown.CurrentM == null ? string.Empty : " left";
                string Work = Math.Abs(ToMoveM) < ON_GRADE_M
                    ? "On grade"
                    : (ToMoveM < 0.0 ? "Cut" : "Fill") + Left + "  " + Height(Math.Abs(ToMoveM));
                Rows.Add((null, Text(Work, TextBrush, FontWeight.Bold)));
            }

            foreach (SliceMark Mark in Shown.Marks)
            {
                if (Math.Abs(XOf(Mark.DistanceM) - X) <= MARK_HOVER_PX)
                    Rows.Add((MarkBrush, Text(Mark.Name + "  " + Height(Mark.HeightM), TextBrush)));
            }

            double Width = Rows.Max(Row => Row.Text.Width) + READOUT_KEY_PX + (READOUT_PAD_PX * 2.0);
            double BoxHeight = (Rows.Count * READOUT_ROW_PX) + READOUT_PAD_PX;
            double Left0 = X + READOUT_GAP_PX + Width <= Plot.Right ? X + READOUT_GAP_PX : X - READOUT_GAP_PX - Width;
            Rect Box = new Rect(Math.Max(0.0, Left0), Plot.Top + 2.0, Width, BoxHeight);
            Context.DrawRectangle(ReadoutBrush, ReadoutPen, Box, 4.0, 4.0);
            for (int Row = 0; Row < Rows.Count; Row++)
            {
                double Y = Box.Top + (READOUT_PAD_PX * 0.5) + (Row * READOUT_ROW_PX);
                if (Rows[Row].Key is IBrush Key)
                    Context.FillRectangle(Key, new Rect(Box.Left + READOUT_PAD_PX, Y + 6.0, 9.0, 3.0));
                Context.DrawText(Rows[Row].Text, new Point(Box.Left + READOUT_PAD_PX + READOUT_KEY_PX, Y));
            }
        }

        /// <summary>
        /// Picks a round step for an axis.
        /// </summary>
        /// <param name="Span">Length of the axis in display units.</param>
        /// <param name="Ticks">Number of ticks there is room for.</param>
        /// <returns>1, 2 or 5 times a power of ten.</returns>
        private static double NiceStep
            (
            double Span,
            double Ticks
            )
        {
            double Rough = Span / Math.Max(1.0, Ticks);
            double Power = Math.Pow(10.0, Math.Floor(Math.Log10(Rough)));
            double Share = Rough / Power;
            return Power * (Share <= 1.0 ? 1.0 : Share <= 2.0 ? 2.0 : Share <= 5.0 ? 5.0 : 10.0);
        }

        /// <summary>
        /// Lays out a label.
        /// </summary>
        /// <param name="Value">Label text.</param>
        /// <param name="Brush">Text colour.</param>
        /// <param name="Weight">Text weight.</param>
        /// <returns>Text ready to draw.</returns>
        private static FormattedText Text
            (
            string Value,
            IBrush Brush,
            FontWeight Weight = FontWeight.Normal
            )
        {
            return new FormattedText(
                Value,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, Weight),
                FONT_PX,
                Brush);
        }
    }
}
