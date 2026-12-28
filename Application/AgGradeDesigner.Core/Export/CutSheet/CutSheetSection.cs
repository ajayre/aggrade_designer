using AgGradeDesigner.Core.Slices;

using SkiaSharp;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// A cross section on a page: the existing and proposed ground, with the cut and fill between them coloured in.
    /// </summary>
    public sealed class CutSheetSection
    {
        /// <summary>Colour of the existing ground.</summary>
        static public readonly SKColor ExistingColor = new SKColor(0xFF7A4A12);

        /// <summary>Colour of the proposed ground.</summary>
        static public readonly SKColor ProposedColor = CutSheetInk.Green;

        /// <summary>Colour of the ground to take away.</summary>
        static public readonly SKColor CutColor = new SKColor(0xFFF5AAA0);

        /// <summary>Colour of the ground to add.</summary>
        static public readonly SKColor FillColor = new SKColor(0xFF9DC8F7);

        /// <summary>Colour of the strip where nothing may be cut.</summary>
        static public readonly SKColor ProtectedColor = new SKColor(0xFFF6E7C4);

        /// <summary>Text size on the axes.</summary>
        private const float TEXT_SIZE = 6.8f;

        /// <summary>Room for heights on the left in points.</summary>
        private const float LEFT_ROOM = 34.0f;

        /// <summary>Room above the plot in points.</summary>
        private const float TOP_ROOM = 12.0f;

        /// <summary>Room for distances below the plot in points.</summary>
        private const float BOTTOM_ROOM = 13.0f;

        /// <summary>Room on the right in points, for half of the last distance.</summary>
        private const float RIGHT_ROOM = 12.0f;

        /// <summary>Space between heights on the axis in points.</summary>
        private const float HEIGHT_TICK_ROOM = 14.0f;

        /// <summary>Space between distances on the axis in points.</summary>
        private const float DISTANCE_TICK_ROOM = 46.0f;

        /// <summary>Room for rounding at the ends of an axis, as a share of a step.</summary>
        private const double STEP_SLACK = 1e-6;

        /// <summary>Distance of each sample in metres, from left to right.</summary>
        public required double[] AtM { get; init; }

        /// <summary>Existing ground in metres. Not a number outside the field.</summary>
        public required double[] ExistingM { get; init; }

        /// <summary>Proposed ground in metres. Not a number outside the field.</summary>
        public required double[] ProposedM { get; init; }

        /// <summary>Distance at the left and right edge in metres.</summary>
        public required (double From, double To) RangeM { get; init; }

        /// <summary>Height at the bottom and top edge in metres.</summary>
        public required (double Low, double High) HeightM { get; init; }

        /// <summary>Compass point at the left edge.</summary>
        public required string StartLabel { get; init; }

        /// <summary>Compass point at the right edge.</summary>
        public required string EndLabel { get; init; }

        /// <summary>Half the width in metres of the strip around zero where nothing may be cut, or null without one.</summary>
        public double? ProtectedM { get; init; }

        /// <summary>Benchmarks and reference points.</summary>
        public IReadOnlyList<SliceMark> Marks { get; init; } = Array.Empty<SliceMark>();

        /// <summary>
        /// Leaves room above and below some heights.
        /// </summary>
        /// <param name="LowM">Lowest height in metres.</param>
        /// <param name="HighM">Highest height in metres.</param>
        /// <returns>Heights at the bottom and top edge.</returns>
        static public (double Low, double High) Pad
            (
            double LowM,
            double HighM
            )
        {
            const double SMALLEST_SPAN_M = 0.15;
            const double PAD_SHARE = 0.1;
            double HalfM = Math.Max(HighM - LowM, SMALLEST_SPAN_M) * (0.5 + PAD_SHARE);
            double MiddleM = (LowM + HighM) * 0.5;
            return (MiddleM - HalfM, MiddleM + HalfM);
        }

        /// <summary>
        /// Draws the cross section.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Ink">Fonts and colours.</param>
        /// <param name="Units">Units.</param>
        /// <param name="Rect">Part of the page.</param>
        public void Draw
            (
            SKCanvas Canvas,
            CutSheetInk Ink,
            CutSheetUnits Units,
            SKRect Rect
            )
        {
            SKRect Plot = new SKRect(Rect.Left + LEFT_ROOM, Rect.Top + TOP_ROOM, Rect.Right - RIGHT_ROOM, Rect.Bottom - BOTTOM_ROOM);
            float XOf(double Metres) => (float)(Plot.Left + ((Metres - RangeM.From) / (RangeM.To - RangeM.From) * Plot.Width));
            float YOf(double Metres) => (float)(Plot.Bottom - ((Metres - HeightM.Low) / (HeightM.High - HeightM.Low) * Plot.Height));

            using SKPaint Paper = CutSheetInk.Solid(CutSheetInk.Panel);
            Canvas.DrawRect(Plot, Paper);
            if (ProtectedM is double HalfM)
            {
                using SKPaint Strip = CutSheetInk.Solid(ProtectedColor);
                Canvas.DrawRect(new SKRect(XOf(-HalfM), Plot.Top, XOf(HalfM), Plot.Bottom), Strip);
            }

            DrawAxes(Canvas, Ink, Units, Plot, XOf, YOf);
            Canvas.Save();
            Canvas.ClipRect(Plot);
            DrawBetween(Canvas, XOf, YOf);
            using (SKPaint Existing = CutSheetInk.Stroke(ExistingColor, 1.3f))
            {
                using SKPathEffect Dashes = SKPathEffect.CreateDash(new[] { 4.0f, 2.6f }, 0.0f);
                Existing.PathEffect = Dashes;
                Existing.StrokeCap = SKStrokeCap.Butt;
                DrawGround(Canvas, ExistingM, Existing, XOf, YOf);
            }

            using (SKPaint Proposed = CutSheetInk.Stroke(ProposedColor, 1.3f))
                DrawGround(Canvas, ProposedM, Proposed, XOf, YOf);
            if (ProtectedM is double EdgeM)
                DrawProtection(Canvas, Plot, XOf, EdgeM);
            Canvas.Restore();
            DrawMarks(Canvas, Ink, Units, Plot, XOf, YOf);

            using SKPaint Frame = CutSheetInk.Stroke(CutSheetInk.Rule, 0.8f);
            Canvas.DrawRect(Plot, Frame);
            Ink.Draw(Canvas, StartLabel, Plot.Left, Rect.Top + 8.0f, CutSheetWeight.Bold, TEXT_SIZE + 0.6f, CutSheetInk.Text);
            Ink.Draw(Canvas, EndLabel, Plot.Right, Rect.Top + 8.0f, CutSheetWeight.Bold, TEXT_SIZE + 0.6f, CutSheetInk.Text, SKTextAlign.Right);

            // A field is long and nearly flat, so the reader has to know how much the heights are stretched.
            double Stretch = Plot.Height / (HeightM.High - HeightM.Low) * (RangeM.To - RangeM.From) / Plot.Width;
            Ink.Draw(
                Canvas,
                $"Elevation ({Units.Length}), height stretched {CutSheetUnits.Format(Stretch, Stretch < 10.0 ? "0.#" : "N0")}×",
                Plot.MidX,
                Rect.Top + 8.0f,
                CutSheetWeight.Regular,
                TEXT_SIZE,
                CutSheetInk.Muted,
                SKTextAlign.Center);
        }

        /// <summary>
        /// Draws the names of the lines and colours on one row.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Ink">Fonts and colours.</param>
        /// <param name="ProtectedText">Name of the protected strip, or null without one.</param>
        /// <param name="Left">Left edge.</param>
        /// <param name="Y">Baseline.</param>
        static public void DrawKey
            (
            SKCanvas Canvas,
            CutSheetInk Ink,
            string? ProtectedText,
            float Left,
            float Y
            )
        {
            const float SWATCH = 16.0f;
            const float SIZE = 7.6f;
            foreach ((string Text, SKColor Color, bool IsLine) in new[]
            {
                ("Existing ground", ExistingColor, true),
                ("Proposed ground", ProposedColor, true),
                ("Cut", CutColor, false),
                ("Fill", FillColor, false),
                (ProtectedText ?? string.Empty, ProtectedColor, false)
            })
            {
                if (Text.Length == 0)
                    continue;

                if (IsLine)
                {
                    using SKPaint Line = CutSheetInk.Stroke(Color, 1.6f);
                    using SKPathEffect? Dashes = Color == ExistingColor ? SKPathEffect.CreateDash(new[] { 4.0f, 2.6f }, 0.0f) : null;
                    Line.PathEffect = Dashes;
                    Line.StrokeCap = SKStrokeCap.Butt;
                    Canvas.DrawLine(Left, Y - 2.6f, Left + SWATCH, Y - 2.6f, Line);
                }
                else
                {
                    using SKPaint Block = CutSheetInk.Solid(Color);
                    Canvas.DrawRect(SKRect.Create(Left, Y - 6.0f, SWATCH, 7.0f), Block);
                }

                Ink.Draw(Canvas, Text, Left + SWATCH + 4.0f, Y, CutSheetWeight.Regular, SIZE, CutSheetInk.Text);
                Left += SWATCH + 4.0f + Ink.Measure(Text, CutSheetWeight.Regular, SIZE) + 14.0f;
            }
        }

        /// <summary>
        /// Draws the height lines and both axes.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Ink">Fonts and colours.</param>
        /// <param name="Units">Units.</param>
        /// <param name="Plot">Plot.</param>
        /// <param name="XOf">Finds the place of a distance.</param>
        /// <param name="YOf">Finds the place of a height.</param>
        private void DrawAxes
            (
            SKCanvas Canvas,
            CutSheetInk Ink,
            CutSheetUnits Units,
            SKRect Plot,
            Func<double, float> XOf,
            Func<double, float> YOf
            )
        {
            using SKPaint Line = CutSheetInk.Stroke(CutSheetInk.Text.WithAlpha(0x24), 0.4f);
            double StepM = Units.RoundDistanceM(HeightM.High - HeightM.Low, Plot.Height / HEIGHT_TICK_ROOM);
            for (int Number = (int)Math.Ceiling((HeightM.Low / StepM) - STEP_SLACK); Number * StepM <= HeightM.High; Number++)
            {
                float Y = YOf(Number * StepM);
                Canvas.DrawLine(Plot.Left, Y, Plot.Right, Y, Line);
                Ink.Draw(Canvas, Units.FormatHeight(Number * StepM), Plot.Left - 3.0f, Y + 2.4f, CutSheetWeight.Regular, TEXT_SIZE, CutSheetInk.Muted, SKTextAlign.Right);
            }

            StepM = Units.RoundDistanceM(RangeM.To - RangeM.From, Plot.Width / DISTANCE_TICK_ROOM);
            for (int Number = (int)Math.Ceiling((RangeM.From / StepM) - STEP_SLACK); (Number - STEP_SLACK) * StepM <= RangeM.To; Number++)
            {
                float X = XOf(Number * StepM);
                Canvas.DrawLine(X, Plot.Top, X, Plot.Bottom, Line);

                // Distances to either side of a pipeline are both positive.
                string Text = Units.FormatDistance(Math.Abs(Number * StepM), StepM < Units.MetresPerLength ? 1 : 0);
                Ink.Draw(Canvas, Text, X, Plot.Bottom + 8.5f, CutSheetWeight.Regular, TEXT_SIZE, CutSheetInk.Muted, SKTextAlign.Center);
            }
        }

        /// <summary>
        /// Colours the ground between the two lines, red where it is cut and blue where it is filled.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="XOf">Finds the place of a distance.</param>
        /// <param name="YOf">Finds the place of a height.</param>
        private void DrawBetween
            (
            SKCanvas Canvas,
            Func<double, float> XOf,
            Func<double, float> YOf
            )
        {
            List<SKPoint> Upper = new List<SKPoint>();
            List<SKPoint> Lower = new List<SKPoint>();
            int Side = 0;
            void Finish()
            {
                if (Upper.Count > 1 && Side != 0)
                {
                    using SKPath Area = new SKPath();
                    Area.AddPoly(Upper.Concat(Enumerable.Reverse(Lower)).ToArray(), true);
                    using SKPaint Paint = CutSheetInk.Solid(Side < 0 ? CutColor : FillColor);
                    Canvas.DrawPath(Area, Paint);
                }

                Upper.Clear();
                Lower.Clear();
                Side = 0;
            }

            for (int Index = 0; Index < AtM.Length; Index++)
            {
                double DepthM = ProposedM[Index] - ExistingM[Index];
                if (double.IsNaN(DepthM))
                {
                    Finish();
                    continue;
                }

                if (Side != 0 && DepthM * Side < 0.0)
                {
                    // The lines cross between two samples, so one colour ends there and the other starts.
                    double BeforeM = ProposedM[Index - 1] - ExistingM[Index - 1];
                    double Share = BeforeM / (BeforeM - DepthM);
                    SKPoint Crossing = new SKPoint(
                        XOf(AtM[Index - 1] + ((AtM[Index] - AtM[Index - 1]) * Share)),
                        YOf(ExistingM[Index - 1] + ((ExistingM[Index] - ExistingM[Index - 1]) * Share)));
                    Upper.Add(Crossing);
                    Lower.Add(Crossing);
                    Finish();
                    Upper.Add(Crossing);
                    Lower.Add(Crossing);
                }

                if (Side == 0)
                    Side = Math.Sign(DepthM);
                Upper.Add(new SKPoint(XOf(AtM[Index]), YOf(ProposedM[Index])));
                Lower.Add(new SKPoint(XOf(AtM[Index]), YOf(ExistingM[Index])));
            }

            Finish();
        }

        /// <summary>
        /// Draws one ground line. It breaks outside the field.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="GroundM">Heights in metres.</param>
        /// <param name="Paint">Line.</param>
        /// <param name="XOf">Finds the place of a distance.</param>
        /// <param name="YOf">Finds the place of a height.</param>
        private void DrawGround
            (
            SKCanvas Canvas,
            double[] GroundM,
            SKPaint Paint,
            Func<double, float> XOf,
            Func<double, float> YOf
            )
        {
            using SKPath Line = new SKPath();
            bool IsDown = false;
            for (int Index = 0; Index < AtM.Length; Index++)
            {
                if (double.IsNaN(GroundM[Index]))
                {
                    IsDown = false;
                    continue;
                }

                SKPoint At = new SKPoint(XOf(AtM[Index]), YOf(GroundM[Index]));
                if (IsDown)
                    Line.LineTo(At);
                else
                    Line.MoveTo(At);
                IsDown = true;
            }

            Canvas.DrawPath(Line, Paint);
        }

        /// <summary>
        /// Draws the middle of the pipeline and the edges of its strip. The depth of the pipe is not known, so no pipe is drawn.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Plot">Plot.</param>
        /// <param name="XOf">Finds the place of a distance.</param>
        /// <param name="HalfM">Half the width of the strip in metres.</param>
        static private void DrawProtection
            (
            SKCanvas Canvas,
            SKRect Plot,
            Func<double, float> XOf,
            double HalfM
            )
        {
            using SKPaint Edge = CutSheetInk.Stroke(CutSheetInk.Tan, 0.9f);
            using SKPaint Middle = CutSheetInk.Stroke(CutSheetInk.Text, 0.8f);
            using SKPathEffect Dashes = SKPathEffect.CreateDash(new[] { 7.0f, 2.0f, 1.5f, 2.0f }, 0.0f);
            Middle.PathEffect = Dashes;
            Middle.StrokeCap = SKStrokeCap.Butt;
            foreach (double AtM in new[] { -HalfM, HalfM })
                Canvas.DrawLine(XOf(AtM), Plot.Top, XOf(AtM), Plot.Bottom, Edge);
            Canvas.DrawLine(XOf(0.0), Plot.Top, XOf(0.0), Plot.Bottom, Middle);
        }

        /// <summary>
        /// Draws benchmarks as triangles and reference points as crosses. The label says how far a mark is from the line.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Ink">Fonts and colours.</param>
        /// <param name="Units">Units.</param>
        /// <param name="Plot">Plot.</param>
        /// <param name="XOf">Finds the place of a distance.</param>
        /// <param name="YOf">Finds the place of a height.</param>
        private void DrawMarks
            (
            SKCanvas Canvas,
            CutSheetInk Ink,
            CutSheetUnits Units,
            SKRect Plot,
            Func<double, float> XOf,
            Func<double, float> YOf
            )
        {
            const float HALF = 3.6f;
            const double ON_LINE_M = 0.3;
            List<SKRect> Taken = new List<SKRect>();
            foreach (SliceMark Mark in Marks.OrderBy(Mark => Mark.DistanceM))
            {
                SKPoint At = new SKPoint(XOf(Mark.DistanceM), YOf(Mark.HeightM));
                if (!Plot.Contains(At))
                    continue;

                using SKPaint Body = CutSheetInk.Solid(CutSheetInk.Text);
                using SKPaint Cross = CutSheetInk.Stroke(CutSheetInk.Text, 1.4f);
                if (Mark.IsBenchmark)
                {
                    using SKPath Triangle = new SKPath();
                    Triangle.AddPoly(
                        new[] { new SKPoint(At.X, At.Y - HALF), new SKPoint(At.X + HALF, At.Y + HALF), new SKPoint(At.X - HALF, At.Y + HALF) },
                        true);
                    Canvas.DrawPath(Triangle, Body);
                }
                else
                {
                    Canvas.DrawLine(At.X - HALF, At.Y - HALF, At.X + HALF, At.Y + HALF, Cross);
                    Canvas.DrawLine(At.X - HALF, At.Y + HALF, At.X + HALF, At.Y - HALF, Cross);
                }

                string Text = Mark.Name + (Mark.OffLineM < ON_LINE_M ? string.Empty : $" ({Units.FormatDistance(Mark.OffLineM)} {Units.Length} off)");
                float Width = Ink.Measure(Text, CutSheetWeight.SemiBold, TEXT_SIZE);
                float Left = At.X + HALF + 3.0f + Width > Plot.Right ? At.X - HALF - 3.0f - Width : At.X + HALF + 3.0f;
                SKRect Box = SKRect.Create(Left, At.Y - (TEXT_SIZE * 0.5f), Width, TEXT_SIZE);
                foreach (float Lift in new[] { 0.0f, -9.0f, 9.0f, -18.0f, 18.0f, -27.0f, 27.0f })
                {
                    SKRect Tried = SKRect.Create(Left, At.Y - (TEXT_SIZE * 0.5f) + Lift, Width, TEXT_SIZE);
                    if (!Plot.Contains(Tried) || Taken.Any(Other => Other.IntersectsWith(Tried)))
                        continue;

                    Box = Tried;
                    break;
                }

                Taken.Add(Box);
                Ink.Draw(Canvas, Text, Box.Left, Box.Bottom - 1.2f, CutSheetWeight.SemiBold, TEXT_SIZE, CutSheetInk.Text, SKTextAlign.Left, true);
            }
        }
    }
}
