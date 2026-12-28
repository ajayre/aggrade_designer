using System.Runtime.InteropServices;

using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Slices;

using SkiaSharp;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// Draws the field on one part of a page, north up and to scale.
    /// </summary>
    public sealed class CutSheetMap
    {
        /// <summary>Pixels in one point of the colour picture.</summary>
        private const double PIXELS_PER_POINT = 3.0;

        /// <summary>Middle of a cell or pixel as a share of its size.</summary>
        private const double MIDDLE = 0.5;

        /// <summary>Points in an inch.</summary>
        private const double POINTS_PER_INCH = 72.0;

        /// <summary>Longest scale bar in points.</summary>
        private const double LONGEST_BAR = 130.0;

        /// <summary>Text size of map labels.</summary>
        private const float LABEL_SIZE = 7.5f;

        /// <summary>Text size of contour and stake labels.</summary>
        private const float SMALL_SIZE = 6.5f;

        /// <summary>Shortest contour that gets a label, in points.</summary>
        private const double SHORTEST_LABELLED = 90.0;

        /// <summary>Closest two contour labels in points.</summary>
        private const double CONTOUR_LABEL_GAP = 48.0;

        /// <summary>Contours from one heavy line to the next. A step of a half gets a heavy line every whole.</summary>
        private const int HEAVY_EVERY = 5;

        /// <summary>Half the length of the slope arrow in points.</summary>
        private const float ARROW_HALF = 38.0f;

        /// <summary>Room below the field for the scale bar in points.</summary>
        private const float BAR_ROOM = 36.0f;

        /// <summary>Room a stake label needs in points.</summary>
        private const double STAKE_ROOM = 33.0;

        /// <summary>Distance from a mark to its label in points.</summary>
        private const float LABEL_GAP = 7.0f;

        /// <summary>Radius of a well mark in points.</summary>
        private const float WELL_RADIUS = 3.6f;

        /// <summary>Half the width of a benchmark triangle in points.</summary>
        private const float BENCHMARK_HALF = 4.4f;

        /// <summary>Thinnest road in points.</summary>
        private const double THINNEST_ROAD = 1.8;

        /// <summary>Width of the light band around the stake distances, in points.</summary>
        private const float RULER = 13.0f;

        /// <summary>Round distances for the scale bar, in feet or metres.</summary>
        static private readonly double[] BarLengths = { 10, 20, 50, 100, 200, 300, 500, 1000, 2000, 3000, 5000, 10000 };

        private readonly CutSheetSummary _Summary;
        private readonly CutSheetUnits _Units;
        private readonly CutSheetInk _Ink;
        private readonly double _Scale;
        private readonly double _MiddleEast;
        private readonly double _MiddleNorth;
        private readonly double[] _CellToLocal;
        private readonly double[] _LocalToCell;
        private readonly List<SKRect> _Taken = new List<SKRect>();
        private SKPoint _ArrowMiddle;

        /// <summary>
        /// Fits the field into a part of a page.
        /// </summary>
        /// <param name="Summary">Ground and numbers.</param>
        /// <param name="Units">Units.</param>
        /// <param name="Ink">Fonts and colours.</param>
        /// <param name="Rect">Part of the page.</param>
        /// <param name="Margin">Room to leave around the field in points.</param>
        public CutSheetMap
            (
            CutSheetSummary Summary,
            CutSheetUnits Units,
            CutSheetInk Ink,
            SKRect Rect,
            float Margin
            )
        {
            _Summary = Summary;
            _Units = Units;
            _Ink = Ink;
            this.Rect = Rect;
            (_CellToLocal, _LocalToCell) = RelateGrid(Summary);
            SKRect Field = FieldArea(Summary);
            _Scale = Math.Min(
                (Rect.Width - (2.0 * Margin)) / Math.Max(1.0, Field.Width),
                (Rect.Height - Margin - BAR_ROOM) / Math.Max(1.0, Field.Height));
            _MiddleEast = Field.MidX;
            _MiddleNorth = Field.MidY - ((BAR_ROOM - Margin) * MIDDLE / _Scale);
            _ArrowMiddle = new SKPoint(Rect.MidX, Rect.MidY);
        }

        /// <summary>Part of the page.</summary>
        public SKRect Rect { get; }

        /// <summary>Ground feet or metres in one inch of paper.</summary>
        public double LengthPerInch => POINTS_PER_INCH / _Scale / _Units.MetresPerLength;

        /// <summary>
        /// Gets the ground the map shows, in metres from the origin. Top is south.
        /// </summary>
        public SKRect Shown => new SKRect(
            (float)(_MiddleEast - (Rect.Width * MIDDLE / _Scale)),
            (float)(_MiddleNorth - (Rect.Height * MIDDLE / _Scale)),
            (float)(_MiddleEast + (Rect.Width * MIDDLE / _Scale)),
            (float)(_MiddleNorth + (Rect.Height * MIDDLE / _Scale)));

        /// <summary>
        /// Relates grid cells to metres from the origin. The grid is square to UTM north, which leans from true north.
        /// </summary>
        /// <param name="Summary">Ground and its frame.</param>
        /// <returns>Six numbers each way: offset, by column and by row for east or column, then the same for north or row.</returns>
        static private (double[] CellToLocal, double[] LocalToCell) RelateGrid
            (
            CutSheetSummary Summary
            )
        {
            CutSheetSurface Ground = Summary.Surface;
            (double East, double North) Place
                (
                int Col,
                int Row
                )
            {
                UTM.ToLatLon(
                    Ground.Zone,
                    Ground.IsNorthern,
                    Ground.MinX + ((Col + MIDDLE) * Ground.CellM),
                    Ground.MinY + ((Row + MIDDLE) * Ground.CellM),
                    out double Latitude,
                    out double Longitude);
                return Summary.Frame.ToLocal(Latitude, Longitude);
            }

            (double East0, double North0) = Place(0, 0);
            (double EastCol, double NorthCol) = Place(Ground.Cols, 0);
            (double EastRow, double NorthRow) = Place(0, Ground.Rows);
            double A = (EastCol - East0) / Ground.Cols;
            double B = (EastRow - East0) / Ground.Rows;
            double C = (NorthCol - North0) / Ground.Cols;
            double D = (NorthRow - North0) / Ground.Rows;
            double Det = (A * D) - (B * C);
            return (
                new[] { East0, A, B, North0, C, D },
                new[]
                {
                    ((B * North0) - (D * East0)) / Det, D / Det, -B / Det,
                    ((C * East0) - (A * North0)) / Det, -C / Det, A / Det
                });
        }

        /// <summary>
        /// Finds the ground the field covers.
        /// </summary>
        /// <param name="Summary">Ground and its frame.</param>
        /// <returns>Area in metres from the origin. Top is south.</returns>
        static private SKRect FieldArea
            (
            CutSheetSummary Summary
            )
        {
            (double[] ToLocal, _) = RelateGrid(Summary);
            bool[,] Valid = Summary.Surface.Valid;
            double West = double.PositiveInfinity;
            double South = double.PositiveInfinity;
            double East = double.NegativeInfinity;
            double North = double.NegativeInfinity;
            for (int Row = 0; Row < Summary.Surface.Rows; Row++)
            {
                for (int Col = 0; Col < Summary.Surface.Cols; Col++)
                {
                    if (!Valid[Row, Col])
                        continue;

                    double X = ToLocal[0] + (ToLocal[1] * Col) + (ToLocal[2] * Row);
                    double Y = ToLocal[3] + (ToLocal[4] * Col) + (ToLocal[5] * Row);
                    West = Math.Min(West, X);
                    East = Math.Max(East, X);
                    South = Math.Min(South, Y);
                    North = Math.Max(North, Y);
                }
            }

            return new SKRect((float)West, (float)South, (float)East, (float)North);
        }

        /// <summary>
        /// Gets the place on the page of a place on the ground.
        /// </summary>
        /// <param name="East">Metres east of the origin.</param>
        /// <param name="North">Metres north of the origin.</param>
        /// <returns>Point on the page.</returns>
        public SKPoint ToPage
            (
            double East,
            double North
            )
        {
            return new SKPoint(
                (float)(Rect.MidX + ((East - _MiddleEast) * _Scale)),
                (float)(Rect.MidY - ((North - _MiddleNorth) * _Scale)));
        }

        /// <summary>
        /// Gets the place on the page of a latitude and longitude.
        /// </summary>
        /// <param name="Latitude">Latitude in degrees.</param>
        /// <param name="Longitude">Longitude in degrees.</param>
        /// <returns>Point on the page.</returns>
        private SKPoint PlaceToPage
            (
            double Latitude,
            double Longitude
            )
        {
            (double East, double North) = _Summary.Frame.ToLocal(Latitude, Longitude);
            return ToPage(East, North);
        }

        /// <summary>
        /// Fills the map's background and draws the aerial photo.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Aerial">Photo, or null for a plain background.</param>
        public void DrawBackground
            (
            SKCanvas Canvas,
            CutSheetAerial? Aerial
            )
        {
            using SKPaint Paper = CutSheetInk.Solid(CutSheetInk.Panel);
            Canvas.DrawRect(Rect, Paper);
            if (Aerial == null)
                return;

            SKPoint NorthWest = ToPage(Aerial.West, Aerial.North);
            SKPoint SouthEast = ToPage(Aerial.East, Aerial.South);
            Canvas.Save();
            Canvas.ClipRect(Rect);
            Canvas.DrawImage(
                Aerial.Photo,
                new SKRect(NorthWest.X, NorthWest.Y, SouthEast.X, SouthEast.Y),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            Canvas.Restore();
        }

        /// <summary>
        /// Colours the field by a value.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Bands">Bands from low to high.</param>
        /// <param name="Value">Picks the value to colour from the existing and proposed heights.</param>
        /// <param name="Lighten">Share of white to mix in, so numbers can be read on top.</param>
        public void DrawBands
            (
            SKCanvas Canvas,
            IReadOnlyList<CutSheetBand> Bands,
            Func<double, double, double> Value,
            double Lighten = 0.0
            )
        {
            int Width = (int)Math.Ceiling(Rect.Width * PIXELS_PER_POINT);
            int Height = (int)Math.Ceiling(Rect.Height * PIXELS_PER_POINT);
            int[] Colors = Bands
                .Select(Band => unchecked((int)(uint)CutSheetSummary.Mix(Band.Color, SKColors.White, Lighten)))
                .ToArray();
            int[] Pixels = new int[Width * Height];
            Parallel.For(0, Height, Y =>
            {
                double North = _MiddleNorth + ((Rect.Height * MIDDLE) - ((Y + MIDDLE) / PIXELS_PER_POINT)) / _Scale;
                for (int X = 0; X < Width; X++)
                {
                    double East = _MiddleEast + (((X + MIDDLE) / PIXELS_PER_POINT) - (Rect.Width * MIDDLE)) / _Scale;
                    double Col = _LocalToCell[0] + (_LocalToCell[1] * East) + (_LocalToCell[2] * North);
                    double Row = _LocalToCell[3] + (_LocalToCell[4] * East) + (_LocalToCell[5] * North);
                    if (_Summary.Surface.TrySampleCell(Col, Row, out double ExistingM, out double ProposedM))
                        Pixels[(Y * Width) + X] = Colors[CutSheetBand.Find(Bands, Value(ExistingM, ProposedM))];
                }
            });

            using SKBitmap Picture = new SKBitmap(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            for (int Y = 0; Y < Height; Y++)
                Marshal.Copy(Pixels, Y * Width, Picture.GetPixels() + (Y * Picture.RowBytes), Width);
            using SKImage Image = SKImage.FromBitmap(Picture);
            Canvas.DrawImage(
                Image,
                new SKRect(Rect.Left, Rect.Top, Rect.Left + (float)(Width / PIXELS_PER_POINT), Rect.Top + (float)(Height / PIXELS_PER_POINT)),
                new SKSamplingOptions(SKFilterMode.Nearest));
        }

        /// <summary>
        /// Draws contours with their heights.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="HeightM">Heights in metres.</param>
        /// <param name="Cells">Cells to draw over.</param>
        /// <param name="StepM">Height between contours in metres.</param>
        /// <param name="Avoid">Places the heights stay clear of.</param>
        public void DrawContours
            (
            SKCanvas Canvas,
            double[,] HeightM,
            bool[,] Cells,
            double StepM,
            IReadOnlyList<SKPoint> Avoid
            )
        {
            const double HALF_STEP = 5.0;
            const double TENFOLD = 10.0;

            // Heavy lines fall on whole steps of the next size up, such as every foot for half-foot contours.
            double Shown = StepM / _Units.MetresPerLength;
            double Digit = Math.Round(Shown / Math.Pow(TENFOLD, Math.Floor(Math.Log10(Shown) + FieldConstants.EPSILON)));
            int HeavyEvery = Digit == HALF_STEP ? 2 : HEAVY_EVERY;
            const float LIGHT_WIDTH = 0.45f;
            const float HEAVY_WIDTH = 1.0f;
            SKColor Brown = new SKColor(0xFF3D2A12);
            using SKPaint Light = CutSheetInk.Stroke(Brown.WithAlpha(0xA0), LIGHT_WIDTH);
            using SKPaint Heavy = CutSheetInk.Stroke(Brown, HEAVY_WIDTH);
            List<(string Text, SKPoint At, double Degrees)> Labels = new List<(string Text, SKPoint At, double Degrees)>();
            foreach ((int Number, List<(double Col, double Row)> Line) in
                CutSheetContours.Trace(HeightM, Cells, StepM).OrderBy(Item => Item.Number % HeavyEvery == 0 ? 0 : 1))
            {
                SKPoint[] Points = Line
                    .Select(Cell => ToPage(
                        _CellToLocal[0] + (_CellToLocal[1] * Cell.Col) + (_CellToLocal[2] * Cell.Row),
                        _CellToLocal[3] + (_CellToLocal[4] * Cell.Col) + (_CellToLocal[5] * Cell.Row)))
                    .ToArray();
                Canvas.DrawPoints(SKPointMode.Polygon, Thin(Points), Number % HeavyEvery == 0 ? Heavy : Light);
                AddContourLabels(Labels, Points, _Units.FormatHeight(Number * StepM), Avoid);
            }

            foreach ((string Text, SKPoint At, double Degrees) in Labels)
            {
                Canvas.Save();
                Canvas.Translate(At.X, At.Y);
                Canvas.RotateDegrees((float)Degrees);
                _Ink.Draw(Canvas, Text, 0.0f, SMALL_SIZE * 0.36f, CutSheetWeight.SemiBold, SMALL_SIZE, Brown, SKTextAlign.Center, true);
                Canvas.Restore();
            }
        }

        /// <summary>
        /// Lists the places on the page that roads, wells, obstructions, benchmarks and the slope arrow cover.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <param name="HasArrow">Whether the map gets a slope arrow.</param>
        /// <returns>Points close enough together to leave no gaps.</returns>
        public List<SKPoint> CoveredPlaces
            (
            ProjectDocument Project,
            bool HasArrow
            )
        {
            const float SPACING = 8.0f;
            List<SKPoint> Places = _Summary.Benchmarks.Select(Mark => ToPage(Mark.EastM, Mark.NorthM)).ToList();
            foreach (WellFeature Well in Project.Features.Wells)
            {
                // Lines across the pad, so all of it is covered.
                SKPoint At = PlaceToPage(Well.Latitude, Well.Longitude);
                float Radius = (float)(Well.PadDiameterM * MIDDLE * _Scale);
                for (float Down = -Radius; Down <= Radius; Down += SPACING)
                {
                    float Half = (float)Math.Sqrt((Radius * Radius) - (Down * Down));
                    AddAlong(Places, new SKPoint(At.X - Half, At.Y + Down), new SKPoint(At.X + Half, At.Y + Down), SPACING);
                }
            }

            foreach (List<FeatureVertex> Piece in _Summary.Roads.SelectMany(Road => Road.Pieces))
                AddPiece(Places, Piece, SPACING);

            foreach (ObstructionFeature Obstruction in Project.Features.Obstructions)
            {
                using SKPath Outline = OutlineOf(Obstruction);
                for (float Y = Outline.Bounds.Top; Y <= Outline.Bounds.Bottom; Y += SPACING)
                {
                    for (float X = Outline.Bounds.Left; X <= Outline.Bounds.Right; X += SPACING)
                    {
                        if (Outline.Contains(X, Y))
                            Places.Add(new SKPoint(X, Y));
                    }
                }

                AddPiece(Places, Obstruction.Vertices.Append(Obstruction.Vertices[0]).ToList(), SPACING);
            }

            if (HasArrow)
            {
                // The arrow goes where the most room is.
                double MostRoom = double.NegativeInfinity;
                foreach (float Down in new[] { 0.2f, -0.2f, 0.0f, 0.3f, -0.3f })
                {
                    foreach (float Across in new[] { 0.0f, -0.2f, 0.2f })
                    {
                        SKPoint Middle = new SKPoint(Rect.MidX + (Rect.Width * Across), Rect.MidY + (Rect.Height * Down));
                        double Room = Places.Count == 0 ? ARROW_HALF : Math.Min(ARROW_HALF, Places.Min(Place => SKPoint.Distance(Place, Middle)));
                        if (!IsOnField(Middle) || Room <= MostRoom)
                            continue;

                        MostRoom = Room;
                        _ArrowMiddle = Middle;
                    }
                }

                for (float Down = -ARROW_HALF; Down <= ARROW_HALF; Down += SPACING)
                    AddAlong(Places, new SKPoint(_ArrowMiddle.X - ARROW_HALF, _ArrowMiddle.Y + Down), new SKPoint(_ArrowMiddle.X + ARROW_HALF, _ArrowMiddle.Y + Down), SPACING);
            }

            return Places;
        }

        /// <summary>
        /// Adds points along a piece of road.
        /// </summary>
        /// <param name="Places">Points so far.</param>
        /// <param name="Piece">Piece of road.</param>
        /// <param name="Spacing">Distance between points.</param>
        private void AddPiece
            (
            List<SKPoint> Places,
            List<FeatureVertex> Piece,
            float Spacing
            )
        {
            SKPoint[] Points = Piece.Select(Vertex => PlaceToPage(Vertex.Latitude, Vertex.Longitude)).ToArray();
            for (int Index = 1; Index < Points.Length; Index++)
                AddAlong(Places, Points[Index - 1], Points[Index], Spacing);
        }

        /// <summary>
        /// Adds points along a line.
        /// </summary>
        /// <param name="Places">Points so far.</param>
        /// <param name="From">Start.</param>
        /// <param name="To">End.</param>
        /// <param name="Spacing">Distance between points.</param>
        static private void AddAlong
            (
            List<SKPoint> Places,
            SKPoint From,
            SKPoint To,
            float Spacing
            )
        {
            int Steps = Math.Max(1, (int)Math.Ceiling(SKPoint.Distance(From, To) / Spacing));
            for (int Step = 0; Step <= Steps; Step++)
                Places.Add(new SKPoint(From.X + ((To.X - From.X) * Step / Steps), From.Y + ((To.Y - From.Y) * Step / Steps)));
        }

        /// <summary>
        /// Checks for field at a place on the page.
        /// </summary>
        /// <param name="At">Point on the page.</param>
        /// <returns>False off the field.</returns>
        private bool IsOnField
            (
            SKPoint At
            )
        {
            double East = _MiddleEast + ((At.X - Rect.MidX) / _Scale);
            double North = _MiddleNorth - ((At.Y - Rect.MidY) / _Scale);
            return _Summary.Surface.TrySampleCell(
                _LocalToCell[0] + (_LocalToCell[1] * East) + (_LocalToCell[2] * North),
                _LocalToCell[3] + (_LocalToCell[4] * East) + (_LocalToCell[5] * North),
                out _,
                out _);
        }

        /// <summary>
        /// Drops points closer together than print can show.
        /// </summary>
        /// <param name="Points">Line.</param>
        /// <returns>Line with fewer points and the same ends.</returns>
        static private SKPoint[] Thin
            (
            SKPoint[] Points
            )
        {
            const float CLOSEST = 0.7f;
            List<SKPoint> Kept = new List<SKPoint> { Points[0] };
            for (int Index = 1; Index < Points.Length; Index++)
            {
                if (Index == Points.Length - 1 || SKPoint.Distance(Kept[Kept.Count - 1], Points[Index]) >= CLOSEST)
                    Kept.Add(Points[Index]);
            }

            return Kept.ToArray();
        }

        /// <summary>
        /// Picks a place for a contour's height, clear of the other heights.
        /// </summary>
        /// <param name="Labels">Heights placed so far.</param>
        /// <param name="Points">Contour on the page.</param>
        /// <param name="Text">Height.</param>
        /// <param name="Avoid">Places to stay clear of.</param>
        static private void AddContourLabels
            (
            List<(string Text, SKPoint At, double Degrees)> Labels,
            SKPoint[] Points,
            string Text,
            IReadOnlyList<SKPoint> Avoid
            )
        {
            const float SPAN = 9.0f;
            const double STEEPEST_DOWN_DEG = 80.0;
            const float CLEAR_OF_MARKS = 15.0f;
            double[] Along = new double[Points.Length];
            for (int Index = 1; Index < Points.Length; Index++)
                Along[Index] = Along[Index - 1] + SKPoint.Distance(Points[Index - 1], Points[Index]);
            double Length = Along[Points.Length - 1];
            if (Length < SHORTEST_LABELLED)
                return;

            foreach (double Share in new[] { 0.5, 0.35, 0.65, 0.2, 0.8, 0.1, 0.9 })
            {
                int Middle = FirstAtLeast(Along, Length * Share);
                SKPoint At = Points[Middle];
                if (Labels.Any(Label => SKPoint.Distance(Label.At, At) < CONTOUR_LABEL_GAP) ||
                    Avoid.Any(Mark => SKPoint.Distance(Mark, At) < CLEAR_OF_MARKS))
                    continue;

                SKPoint From = Points[FirstAtLeast(Along, Along[Middle] - SPAN)];
                SKPoint To = Points[FirstAtLeast(Along, Along[Middle] + SPAN)];
                double Degrees = Math.Atan2(To.Y - From.Y, To.X - From.X) * FieldConstants.DEGREES_PER_RADIAN / Math.PI;

                // Numbers read from the bottom or the right of the page, never upside down.
                if (Degrees > STEEPEST_DOWN_DEG)
                    Degrees -= 180.0;
                else if (Degrees <= STEEPEST_DOWN_DEG - 180.0)
                    Degrees += 180.0;
                Labels.Add((Text, At, Degrees));
                return;
            }
        }

        /// <summary>
        /// Finds the first point at a distance along a line.
        /// </summary>
        /// <param name="Along">Distance to each point.</param>
        /// <param name="Distance">Distance.</param>
        /// <returns>Position of the point, or the last one.</returns>
        static private int FirstAtLeast
            (
            double[] Along,
            double Distance
            )
        {
            int Index = Array.BinarySearch(Along, Distance);
            return Math.Min(Index < 0 ? ~Index : Index, Along.Length - 1);
        }

        /// <summary>
        /// Gets the distance between stakes for this map.
        /// </summary>
        /// <returns>Metres.</returns>
        public double StakeStepM
            (
            )
        {
            return _Units.StakeStepM(STAKE_ROOM / _Scale);
        }

        /// <summary>
        /// Draws lines at even distances from the master benchmark, with the distances along the edges.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="StepM">Distance between lines in metres.</param>
        public void DrawGrid
            (
            SKCanvas Canvas,
            double StepM
            )
        {
            const float LINE_WIDTH = 0.4f;
            const float TEXT_SIZE = 6.0f;
            using SKPaint Line = CutSheetInk.Stroke(CutSheetInk.Text.WithAlpha(0x38), LINE_WIDTH);
            using SKPaint Edge = CutSheetInk.Solid(SKColors.White.WithAlpha(0xE8));
            SKRect Area = Shown;
            Canvas.DrawRect(new SKRect(Rect.Left, Rect.Top, Rect.Right, Rect.Top + RULER), Edge);
            Canvas.DrawRect(new SKRect(Rect.Left, Rect.Top + RULER, Rect.Left + RULER, Rect.Bottom), Edge);

            // Distances are only printed where they do not run into each other.
            int Every = (int)Math.Ceiling(STAKE_ROOM / (StepM * _Scale));
            for (int Number = (int)Math.Ceiling(Area.Left / StepM); Number * StepM <= Area.Right; Number++)
            {
                float X = ToPage(Number * StepM, 0.0).X;
                if (X < Rect.Left + RULER)
                    continue;

                Canvas.DrawLine(X, Rect.Top + RULER, X, Rect.Bottom, Line);
                if (Number % Every == 0 && X + (RULER * 1.2f) < Rect.Right)
                    _Ink.Draw(Canvas, GridLabel(Number * StepM, "E", "W"), X, Rect.Top + RULER - 4.0f, CutSheetWeight.Regular, TEXT_SIZE, CutSheetInk.Muted, SKTextAlign.Center);
            }

            for (int Number = (int)Math.Ceiling(Area.Top / StepM); Number * StepM <= Area.Bottom; Number++)
            {
                float Y = ToPage(0.0, Number * StepM).Y;
                if (Y < Rect.Top + RULER)
                    continue;

                Canvas.DrawLine(Rect.Left + RULER, Y, Rect.Right, Y, Line);
                if (Number % Every != 0 || Y - (RULER * 1.2f) < Rect.Top + RULER || Y + (RULER * 1.2f) > Rect.Bottom)
                    continue;

                Canvas.Save();
                Canvas.Translate(Rect.Left + RULER - 4.0f, Y);
                Canvas.RotateDegrees(-90.0f);
                _Ink.Draw(Canvas, GridLabel(Number * StepM, "N", "S"), 0.0f, 0.0f, CutSheetWeight.Regular, TEXT_SIZE, CutSheetInk.Muted, SKTextAlign.Center);
                Canvas.Restore();
            }
        }

        /// <summary>
        /// Writes a distance from the master benchmark.
        /// </summary>
        /// <param name="Metres">Distance in metres.</param>
        /// <param name="Positive">Letter for a positive distance.</param>
        /// <param name="Negative">Letter for a negative distance.</param>
        /// <returns>Text such as 300 E.</returns>
        private string GridLabel
            (
            double Metres,
            string Positive,
            string Negative
            )
        {
            string Distance = _Units.FormatDistance(Math.Abs(Metres));
            return Distance == "0" ? "0" : $"{Distance} {(Metres > 0.0 ? Positive : Negative)}";
        }

        /// <summary>
        /// Writes the cut or fill at each stake.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="StepM">Distance between stakes in metres.</param>
        public void DrawStakes
            (
            SKCanvas Canvas,
            double StepM
            )
        {
            const float DOT = 0.9f;
            const float ABOVE = 2.6f;
            using SKPaint Dot = CutSheetInk.Solid(CutSheetInk.Text);
            SKRect Area = Shown;
            for (int Up = (int)Math.Ceiling(Area.Top / StepM); Up * StepM <= Area.Bottom; Up++)
            {
                for (int Across = (int)Math.Ceiling(Area.Left / StepM); Across * StepM <= Area.Right; Across++)
                {
                    double East = Across * StepM;
                    double North = Up * StepM;
                    double Col = _LocalToCell[0] + (_LocalToCell[1] * East) + (_LocalToCell[2] * North);
                    double Row = _LocalToCell[3] + (_LocalToCell[4] * East) + (_LocalToCell[5] * North);
                    if (_Summary.Surface.IsObstructed(Col, Row) || !_Summary.Surface.TrySampleCell(Col, Row, out double ExistingM, out double ProposedM))
                        continue;

                    double DepthM = ProposedM - ExistingM;
                    string Depth = _Units.FormatHeight(Math.Abs(DepthM));
                    bool IsLevel = !Depth.Any(Letter => Letter >= '1' && Letter <= '9');
                    SKPoint At = ToPage(East, North);
                    Canvas.DrawCircle(At, DOT, Dot);
                    _Taken.Add(new SKRect(At.X - (float)(STAKE_ROOM * MIDDLE), At.Y - ABOVE - SMALL_SIZE, At.X + (float)(STAKE_ROOM * MIDDLE), At.Y + DOT));
                    _Ink.Draw(
                        Canvas,
                        IsLevel ? Depth : (DepthM < 0.0 ? "C " : "F ") + Depth,
                        At.X,
                        At.Y - ABOVE,
                        CutSheetWeight.SemiBold,
                        SMALL_SIZE,
                        CutSheetInk.Text,
                        SKTextAlign.Center,
                        true);
                }
            }
        }

        /// <summary>
        /// Draws the field edge.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="OnPhoto">Whether it is over a photo and has to stand out.</param>
        public void DrawBoundary
            (
            SKCanvas Canvas,
            bool OnPhoto
            )
        {
            IReadOnlyList<(double Lat, double Lon)>? Boundary = _Summary.Boundary;
            if (Boundary == null || Boundary.Count < GeoConstants.MIN_POLYGON_VERTICES)
                return;

            SKPoint[] Points = Boundary.Append(Boundary[0]).Select(Place => PlaceToPage(Place.Lat, Place.Lon)).ToArray();
            if (OnPhoto)
            {
                using SKPaint Glow = CutSheetInk.Stroke(SKColors.Black.WithAlpha(0x80), 3.4f);
                Canvas.DrawPoints(SKPointMode.Polygon, Points, Glow);
            }

            using SKPaint Line = CutSheetInk.Stroke(OnPhoto ? SKColors.White : CutSheetInk.Text, OnPhoto ? 1.8f : 1.0f);
            Canvas.DrawPoints(SKPointMode.Polygon, Points, Line);
        }

        /// <summary>
        /// Hatches the areas the machine has to stay out of. An area that hangs over the field edge is drawn whole.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Project">Project.</param>
        public void DrawObstructions
            (
            SKCanvas Canvas,
            ProjectDocument Project
            )
        {
            const float HATCH_GAP = 5.0f;
            const float HATCH_WIDTH = 0.9f;
            const float EDGE_WIDTH = 1.4f;
            foreach (ObstructionFeature Obstruction in Project.Features.Obstructions)
            {
                using SKPath Outline = OutlineOf(Obstruction);
                // Black on white stands out from the red and blue of the cut and fill, and survives a black and white printer.
                using SKPaint Paper = CutSheetInk.Solid(SKColors.White.WithAlpha(0xC8));
                using SKPaint Hatch = CutSheetInk.Stroke(CutSheetInk.Text, HATCH_WIDTH);
                using SKPaint Edge = CutSheetInk.Stroke(CutSheetInk.Text, EDGE_WIDTH);
                SKRect Area = Outline.Bounds;
                Canvas.Save();
                Canvas.ClipRect(Rect);
                Canvas.Save();
                Canvas.ClipPath(Outline, SKClipOperation.Intersect, true);
                Canvas.DrawRect(Area, Paper);
                for (float X = Area.Left - Area.Height; X <= Area.Right; X += HATCH_GAP)
                    Canvas.DrawLine(X, Area.Bottom, X + Area.Height, Area.Top, Hatch);
                Canvas.Restore();
                Canvas.DrawPath(Outline, Edge);
                Canvas.Restore();
            }
        }

        /// <summary>
        /// Names the obstructions. The operator has to know these on every page.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Project">Project.</param>
        public void NameObstructions
            (
            SKCanvas Canvas,
            ProjectDocument Project
            )
        {
            foreach (ObstructionFeature Obstruction in Project.Features.Obstructions)
            {
                using SKPath Outline = OutlineOf(Obstruction);
                if (Rect.Contains(Outline.Bounds.MidX, Outline.Bounds.MidY))
                    Label(Canvas, Obstruction.Name, new SKPoint(Outline.Bounds.MidX, Outline.Bounds.Top), true);
            }
        }

        /// <summary>
        /// Traces an obstruction on the page.
        /// </summary>
        /// <param name="Obstruction">Obstruction.</param>
        /// <returns>Closed outline.</returns>
        private SKPath OutlineOf
            (
            ObstructionFeature Obstruction
            )
        {
            SKPath Outline = new SKPath { FillType = SKPathFillType.EvenOdd };
            Outline.AddPoly(Obstruction.Vertices.Select(Vertex => PlaceToPage(Vertex.Latitude, Vertex.Longitude)).ToArray(), true);
            return Outline;
        }

        /// <summary>
        /// Draws the roads and well pads up to the field edge. The edge is drawn after them, so it is never covered.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Project">Project.</param>
        public void DrawRoads
            (
            SKCanvas Canvas,
            ProjectDocument Project
            )
        {
            const float CASING = 1.1f;
            Canvas.Save();
            Canvas.ClipRect(Rect);
            if (_Summary.Boundary != null && _Summary.Boundary.Count >= GeoConstants.MIN_POLYGON_VERTICES)
            {
                // The middle of a road stops at the edge, but its width and round end would still stick out.
                using SKPath Field = new SKPath();
                Field.AddPoly(_Summary.Boundary.Select(Place => PlaceToPage(Place.Lat, Place.Lon)).ToArray(), true);
                Canvas.ClipPath(Field, SKClipOperation.Intersect, true);
            }

            foreach (CutSheetRoad Road in _Summary.Roads)
            {
                float Width = (float)Math.Max(THINNEST_ROAD, Road.Road.BedWidthM * _Scale);
                using SKPaint Casing = CutSheetInk.Stroke(CutSheetInk.Text, Width + CASING);
                using SKPaint Bed = CutSheetInk.Stroke(new SKColor(0xFFF3D9A4), Width);
                foreach (List<FeatureVertex> Piece in Road.Pieces)
                {
                    SKPoint[] Points = Piece.Select(Vertex => PlaceToPage(Vertex.Latitude, Vertex.Longitude)).ToArray();
                    Canvas.DrawPoints(SKPointMode.Polygon, Points, Casing);
                    Canvas.DrawPoints(SKPointMode.Polygon, Points, Bed);
                }
            }

            foreach (WellFeature Well in Project.Features.Wells)
            {
                SKPoint At = PlaceToPage(Well.Latitude, Well.Longitude);
                float Radius = (float)(Well.PadDiameterM * MIDDLE * _Scale);
                using SKPaint Pad = CutSheetInk.Solid(new SKColor(0xFFF3D9A4).WithAlpha(0xB0));
                using SKPaint Edge = CutSheetInk.Stroke(CutSheetInk.Text, 0.6f);
                Canvas.DrawCircle(At, Radius, Pad);
                Canvas.DrawCircle(At, Radius, Edge);
            }

            Canvas.Restore();
        }

        /// <summary>
        /// Marks the wells and benchmarks, and names the obstructions and roads.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Project">Project.</param>
        /// <param name="ShowNames">Whether to label the roads and wells.</param>
        /// <param name="HasWells">Whether to mark the wells.</param>
        public void DrawFeatures
            (
            SKCanvas Canvas,
            ProjectDocument Project,
            bool ShowNames,
            bool HasWells = true
            )
        {
            Canvas.Save();
            Canvas.ClipRect(Rect);
            foreach (WellFeature Well in HasWells ? Project.Features.Wells : Array.Empty<WellFeature>())
            {
                SKPoint At = PlaceToPage(Well.Latitude, Well.Longitude);
                using SKPaint Mark = CutSheetInk.Solid(CutSheetInk.Green);
                using SKPaint Ring = CutSheetInk.Stroke(SKColors.White, 1.0f);
                Canvas.DrawCircle(At, WELL_RADIUS, Mark);
                Canvas.DrawCircle(At, WELL_RADIUS, Ring);
                Take(At, WELL_RADIUS);
            }

            Canvas.Restore();
            List<(string Name, SKPoint At)> Marks = _Summary.Benchmarks
                .Select(Mark => (Mark.Name, At: ToPage(Mark.EastM, Mark.NorthM)))
                .Where(Mark => Rect.Contains(Mark.At))
                .ToList();
            foreach ((_, SKPoint At) in Marks)
            {
                SKPoint[] Corners =
                {
                    new SKPoint(At.X, At.Y - BENCHMARK_HALF),
                    new SKPoint(At.X + BENCHMARK_HALF, At.Y + (BENCHMARK_HALF * 0.8f)),
                    new SKPoint(At.X - BENCHMARK_HALF, At.Y + (BENCHMARK_HALF * 0.8f))
                };
                using SKPath Triangle = new SKPath();
                Triangle.AddPoly(Corners, true);
                using SKPaint Body = CutSheetInk.Solid(CutSheetInk.Text);
                using SKPaint Edge = CutSheetInk.Stroke(SKColors.White, 1.0f);
                Canvas.DrawPath(Triangle, Body);
                Canvas.DrawPath(Triangle, Edge);
                Take(At, BENCHMARK_HALF);
            }

            foreach ((string Name, SKPoint At) in Marks)
                Label(Canvas, Name, At);

            NameObstructions(Canvas, Project);
            if (!ShowNames)
                return;

            for (int Index = 0; Index < Project.Features.Wells.Count; Index++)
            {
                WellFeature Well = Project.Features.Wells[Index];
                Label(Canvas, WellName(Project, Index), PlaceToPage(Well.Latitude, Well.Longitude));
            }

            const float CLEAR_OF_ROADS = 26.0f;
            const float SPACING = 8.0f;
            List<List<SKPoint>> Roads = new List<List<SKPoint>>();
            foreach (CutSheetRoad Road in _Summary.Roads)
            {
                List<SKPoint> Places = new List<SKPoint>();
                foreach (List<FeatureVertex> Piece in Road.Pieces)
                    AddPiece(Places, Piece, SPACING);
                Roads.Add(Places);
            }

            for (int Road = 0; Road < Roads.Count; Road++)
            {
                // Names near a crossing could belong to either road, so another part of the road is tried.
                int Position = Roads[Road].Count / 2;
                foreach (double Share in new[] { 0.5, 0.3, 0.7, 0.15, 0.85 })
                {
                    int Tried = (int)(Share * (Roads[Road].Count - 1));
                    if (Roads.Where((_, Other) => Other != Road).All(Places => Places.All(Place => SKPoint.Distance(Place, Roads[Road][Tried]) >= CLEAR_OF_ROADS)))
                    {
                        Position = Tried;
                        break;
                    }
                }

                SKPoint Before = Roads[Road][Math.Max(0, Position - 1)];
                SKPoint After = Roads[Road][Math.Min(Roads[Road].Count - 1, Position + 1)];
                Label(Canvas, _Summary.Roads[Road].Road.Name, Roads[Road][Position], Math.Abs(After.X - Before.X) >= Math.Abs(After.Y - Before.Y));
            }
        }

        /// <summary>
        /// Draws the slice lines, with one of them standing out.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Lines">Every slice line.</param>
        /// <param name="Shown">The one the page is about.</param>
        /// <param name="Profile">Cross section of that one.</param>
        public void DrawSlices
            (
            SKCanvas Canvas,
            IReadOnlyList<SliceLine> Lines,
            SliceLine Shown,
            SliceProfile Profile
            )
        {
            const float PAST_END = 9.0f;
            Canvas.Save();
            Canvas.ClipRect(Rect);
            using SKPaint Other = CutSheetInk.Stroke(CutSheetInk.Muted, 0.8f);
            foreach (SliceLine Line in Lines.Where(Line => !ReferenceEquals(Line, Shown)))
                Canvas.DrawLine(PlaceToPage(Line.Ends.StartLatitude, Line.Ends.StartLongitude), PlaceToPage(Line.Ends.EndLatitude, Line.Ends.EndLongitude), Other);
            Canvas.Restore();

            // Only the part with ground is on the cross section, so the map shows the same part.
            SKPoint From = PlaceOn(Shown.Ends, Profile.StartM / Profile.LineM);
            SKPoint To = PlaceOn(Shown.Ends, (Profile.StartM + Profile.LengthM) / Profile.LineM);
            using SKPaint Casing = CutSheetInk.Stroke(SKColors.White, 4.6f);
            using SKPaint Body = CutSheetInk.Stroke(CutSheetInk.Text, 2.2f);
            Canvas.DrawLine(From, To, Casing);
            Canvas.DrawLine(From, To, Body);

            float Length = Math.Max(1.0f, SKPoint.Distance(From, To));
            SKPoint Way = new SKPoint((To.X - From.X) / Length, (To.Y - From.Y) / Length);
            foreach ((SKPoint End, float Side, string Text) in new[] { (From, -1.0f, Profile.StartLabel), (To, 1.0f, Profile.EndLabel) })
            {
                SKPoint At = new SKPoint(End.X + (Way.X * Side * PAST_END), End.Y + (Way.Y * Side * PAST_END));
                _Ink.Draw(Canvas, Text, At.X, At.Y + (LABEL_SIZE * 0.4f), CutSheetWeight.Bold, LABEL_SIZE + 1.5f, CutSheetInk.Text, SKTextAlign.Center, true);
                Take(At, LABEL_SIZE * 0.7f);
            }

            Label(Canvas, Shown.Name, new SKPoint((From.X * 0.7f) + (To.X * 0.3f), (From.Y * 0.7f) + (To.Y * 0.3f)), Math.Abs(Way.X) > Math.Abs(Way.Y));
        }

        /// <summary>
        /// Finds a place on a slice line on the page.
        /// </summary>
        /// <param name="Ends">Ends of the line.</param>
        /// <param name="Along">Share of the length, 0 to 1.</param>
        /// <returns>Point on the page.</returns>
        private SKPoint PlaceOn
            (
            SliceEnds Ends,
            double Along
            )
        {
            return PlaceToPage(
                Ends.StartLatitude + ((Ends.EndLatitude - Ends.StartLatitude) * Along),
                Ends.StartLongitude + ((Ends.EndLongitude - Ends.StartLongitude) * Along));
        }

        /// <summary>
        /// Draws the pipeline, the strip where nothing may be cut, and the numbered cross sections.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Pipeline">Pipeline.</param>
        public void DrawPipeline
            (
            SKCanvas Canvas,
            CutSheetPipeline Pipeline
            )
        {
            const float NUMBER_RADIUS = 6.5f;
            SKPoint At(double AlongM, double RightM)
            {
                (double Latitude, double Longitude) = Pipeline.PlaceAt(AlongM, RightM);
                return PlaceToPage(Latitude, Longitude);
            }

            double FromM = Pipeline.StartAlongM;
            double ToM = Pipeline.StartAlongM + Pipeline.LengthM;
            Canvas.Save();
            Canvas.ClipRect(Rect);
            using SKPath Strip = new SKPath();
            Strip.AddPoly(new[] { At(FromM, -Pipeline.HalfM), At(ToM, -Pipeline.HalfM), At(ToM, Pipeline.HalfM), At(FromM, Pipeline.HalfM) }, true);
            using SKPaint Inside = CutSheetInk.Solid(CutSheetSection.ProtectedColor.WithAlpha(0xA0));
            using SKPaint Edge = CutSheetInk.Stroke(CutSheetInk.Text, 0.7f);
            using SKPaint Pipe = CutSheetInk.Stroke(CutSheetInk.Text, 1.4f);
            using SKPathEffect Dashes = SKPathEffect.CreateDash(new[] { 7.0f, 2.0f, 1.5f, 2.0f }, 0.0f);
            Pipe.PathEffect = Dashes;
            Pipe.StrokeCap = SKStrokeCap.Butt;
            Canvas.DrawPath(Strip, Inside);
            Canvas.DrawPath(Strip, Edge);
            Canvas.DrawLine(At(FromM, 0.0), At(ToM, 0.0), Pipe);

            using SKPaint Cut = CutSheetInk.Stroke(CutSheetInk.Text, 0.9f);
            using SKPaint Paper = CutSheetInk.Solid(SKColors.White);
            foreach (CutSheetPipelineSection Section in Pipeline.Sections)
            {
                SKPoint Left = At(Section.AlongM, -Pipeline.ReachM);
                SKPoint Right = At(Section.AlongM, Pipeline.ReachM);
                Canvas.DrawLine(Left, Right, Cut);

                // Two sections close together have their numbers at opposite ends.
                bool IsCrowded = Section.Number % 2 == 0 && Pipeline.Sections.Any(Other =>
                    Other.Number != Section.Number && SKPoint.Distance(At(Other.AlongM, 0.0), At(Section.AlongM, 0.0)) < NUMBER_RADIUS * 2.2f);
                float Length = Math.Max(1.0f, SKPoint.Distance(Left, Right));
                SKPoint End = IsCrowded ? Right : Left;
                SKPoint Start = IsCrowded ? Left : Right;
                SKPoint Number = new SKPoint(End.X + ((End.X - Start.X) / Length * NUMBER_RADIUS), End.Y + ((End.Y - Start.Y) / Length * NUMBER_RADIUS));
                Canvas.DrawCircle(Number, NUMBER_RADIUS, Paper);
                Canvas.DrawCircle(Number, NUMBER_RADIUS, Cut);
                _Ink.Draw(Canvas, Section.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), Number.X, Number.Y + 2.6f, CutSheetWeight.Bold, LABEL_SIZE, CutSheetInk.Text, SKTextAlign.Center);
                Take(Number, NUMBER_RADIUS);
            }

            Canvas.Restore();
        }

        /// <summary>
        /// Names a well.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <param name="Index">Position of the well.</param>
        /// <returns>Well, with a number when there are several.</returns>
        static public string WellName
            (
            ProjectDocument Project,
            int Index
            )
        {
            return Project.Features.Wells.Count == 1 ? "Well" : $"Well {Index + 1}";
        }

        /// <summary>
        /// Marks the deepest cut and the highest fill.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        public void DrawExtremes
            (
            SKCanvas Canvas
            )
        {
            const float RADIUS = 3.2f;
            foreach ((double DepthM, (double East, double North) Place, string Name) in new[]
            {
                (_Summary.MaxCutM, _Summary.MaxCutAt, "Deepest cut"),
                (_Summary.MaxFillM, _Summary.MaxFillAt, "Highest fill")
            })
            {
                if (DepthM <= 0.0)
                    continue;

                SKPoint At = ToPage(Place.East, Place.North);
                using SKPaint Outer = CutSheetInk.Stroke(SKColors.White, 2.4f);
                using SKPaint Inner = CutSheetInk.Stroke(CutSheetInk.Text, 1.0f);
                Canvas.DrawCircle(At, RADIUS, Outer);
                Canvas.DrawCircle(At, RADIUS, Inner);
                Take(At, RADIUS);
                Label(Canvas, $"{Name} {_Units.FormatHeight(DepthM)} {_Units.Length}", At);
            }
        }

        /// <summary>
        /// Draws an arrow down the slope.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="HeadingDeg">Downhill direction in degrees clockwise from north.</param>
        /// <param name="Text">Slope.</param>
        public void DrawSlopeArrow
            (
            SKCanvas Canvas,
            double HeadingDeg,
            string Text
            )
        {
            const float HEAD = 11.0f;
            const float TEXT_SIZE = 10.0f;
            const float TEXT_GAP = 9.0f;
            SKPoint Middle = _ArrowMiddle;
            Canvas.Save();
            Canvas.Translate(Middle.X, Middle.Y);
            Canvas.RotateDegrees((float)HeadingDeg);
            foreach ((SKColor Color, float Width) in new[] { (SKColors.White, 6.0f), (CutSheetInk.Green, 2.8f) })
            {
                using SKPaint Line = CutSheetInk.Stroke(Color, Width);
                Canvas.DrawLine(0.0f, ARROW_HALF, 0.0f, -ARROW_HALF, Line);
                Canvas.DrawLine(0.0f, -ARROW_HALF, -HEAD * 0.6f, -ARROW_HALF + HEAD, Line);
                Canvas.DrawLine(0.0f, -ARROW_HALF, HEAD * 0.6f, -ARROW_HALF + HEAD, Line);
            }

            Canvas.Restore();

            // The text sits beside the arrow, whichever way it points.
            double Radians = HeadingDeg * Math.PI / FieldConstants.DEGREES_PER_RADIAN;
            float Clear = TEXT_GAP + (float)(Math.Abs(Math.Cos(Radians)) * _Ink.Measure(Text, CutSheetWeight.Bold, TEXT_SIZE) * MIDDLE);
            float Side = Math.Cos(Radians) >= 0.0 ? 1.0f : -1.0f;
            _Ink.Draw(
                Canvas,
                Text,
                Middle.X + (Side * (float)Math.Cos(Radians) * Clear),
                Middle.Y + (Side * (float)Math.Sin(Radians) * Clear) + (Math.Abs(Math.Cos(Radians)) < MIDDLE ? (Math.Sin(Radians) * Side > 0.0 ? TEXT_SIZE * 0.6f : 0.0f) : TEXT_SIZE * 0.36f),
                CutSheetWeight.Bold,
                TEXT_SIZE,
                CutSheetInk.Green,
                SKTextAlign.Center,
                true);
        }

        /// <summary>
        /// Draws the frame, the north arrow and the scale bar.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="HasPhoto">Whether the photo needs its credit.</param>
        public void DrawFrame
            (
            SKCanvas Canvas,
            bool HasPhoto
            )
        {
            const float INSET = 8.0f;
            const float PAD = 6.0f;
            const float BAR_HEIGHT = 3.0f;
            const float BOX_HEIGHT = 22.0f;
            const float CREDIT_SIZE = 5.0f;
            double BarLength = BarLengths[0];
            foreach (double Length in BarLengths)
            {
                if (Length * _Units.MetresPerLength * _Scale <= LONGEST_BAR)
                    BarLength = Length;
            }

            float Bar = (float)(BarLength * _Units.MetresPerLength * _Scale);
            string End = $"{CutSheetUnits.Format(BarLength, "N0")} {_Units.Length}";
            float North = 16.0f;
            float BoxWidth = PAD + Bar + (_Ink.Measure(End, CutSheetWeight.Regular, SMALL_SIZE) * 0.5f) + PAD + North + PAD;
            SKRect Box = SKRect.Create(Rect.Right - INSET - BoxWidth, Rect.Bottom - INSET - BOX_HEIGHT, BoxWidth, BOX_HEIGHT);
            using SKPaint White = CutSheetInk.Solid(SKColors.White.WithAlpha(0xEB));
            using SKPaint Dark = CutSheetInk.Solid(CutSheetInk.Text);
            using SKPaint Thin = CutSheetInk.Stroke(CutSheetInk.Text, 0.6f);
            Canvas.DrawRoundRect(Box, 3.0f, 3.0f, White);
            float BarLeft = Box.Left + PAD;
            float BarTop = Box.Bottom - PAD - BAR_HEIGHT;
            Canvas.DrawRect(BarLeft, BarTop, Bar * 0.5f, BAR_HEIGHT, Dark);
            Canvas.DrawRect(BarLeft, BarTop, Bar, BAR_HEIGHT, Thin);
            _Ink.Draw(Canvas, "0", BarLeft, BarTop - 3.0f, CutSheetWeight.Regular, SMALL_SIZE, CutSheetInk.Text);
            _Ink.Draw(Canvas, End, BarLeft + Bar, BarTop - 3.0f, CutSheetWeight.Regular, SMALL_SIZE, CutSheetInk.Text, SKTextAlign.Center);

            float ArrowX = Box.Right - PAD - (North * 0.35f);
            using SKPath Arrow = new SKPath();
            Arrow.AddPoly(
                new[]
                {
                    new SKPoint(ArrowX, Box.Top + 3.0f),
                    new SKPoint(ArrowX + 4.0f, Box.Top + 12.0f),
                    new SKPoint(ArrowX, Box.Top + 10.0f),
                    new SKPoint(ArrowX - 4.0f, Box.Top + 12.0f)
                },
                true);
            Canvas.DrawPath(Arrow, Dark);
            _Ink.Draw(Canvas, "N", ArrowX, Box.Bottom - 3.0f, CutSheetWeight.Bold, SMALL_SIZE, CutSheetInk.Text, SKTextAlign.Center);

            if (HasPhoto)
                _Ink.Draw(Canvas, CutSheetAerial.CREDIT, Rect.Left + INSET, Rect.Bottom - INSET, CutSheetWeight.Regular, CREDIT_SIZE, CutSheetInk.Text, SKTextAlign.Left, true);
            using SKPaint Frame = CutSheetInk.Stroke(CutSheetInk.Rule, 0.8f);
            Canvas.DrawRect(Rect, Frame);
        }

        /// <summary>
        /// Keeps labels off a mark.
        /// </summary>
        /// <param name="At">Middle of the mark.</param>
        /// <param name="Radius">Radius in points.</param>
        private void Take
            (
            SKPoint At,
            float Radius
            )
        {
            _Taken.Add(new SKRect(At.X - Radius, At.Y - Radius, At.X + Radius, At.Y + Radius));
        }

        /// <summary>
        /// Labels a mark in the first free place around it.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Text">Label.</param>
        /// <param name="At">Middle of the mark.</param>
        /// <param name="IsAbove">Whether above and below are tried first.</param>
        private void Label
            (
            SKCanvas Canvas,
            string Text,
            SKPoint At,
            bool IsAbove = false
            )
        {
            const float UP = 0.75f;
            (float Dx, float Dy)[] Sides = { (1.0f, 0.0f), (-1.0f, 0.0f), (0.0f, -1.0f), (0.0f, 1.0f), (1.0f, -1.0f), (1.0f, 1.0f), (-1.0f, -1.0f), (-1.0f, 1.0f) };
            if (IsAbove)
                Sides = Sides.OrderBy(Side => Side.Dx == 0.0f ? 0 : Side.Dy != 0.0f ? 1 : 2).ToArray();
            float Width = _Ink.Measure(Text, CutSheetWeight.SemiBold, LABEL_SIZE);
            SKRect Best = SKRect.Empty;
            double LeastOverlap = double.PositiveInfinity;
            foreach (float Away in new[] { LABEL_GAP, LABEL_GAP * 2.0f })
            {
                foreach ((float Dx, float Dy) in Sides)
                {
                    float Left = At.X + (Dx * Away) + (Dx > 0.0f ? 0.0f : Dx < 0.0f ? -Width : -Width * 0.5f);
                    float Middle = At.Y + (Dy * (Away + 1.0f));
                    SKRect Place = new SKRect(Left, Middle - (LABEL_SIZE * 0.5f), Left + Width, Middle + (LABEL_SIZE * 0.5f));
                    double Overlap = _Taken.Sum(Other => OverlapOf(Place, Other));
                    if (Place.Left < Rect.Left || Place.Right > Rect.Right || Place.Top < Rect.Top || Place.Bottom > Rect.Bottom)
                        Overlap += Place.Width * Place.Height;
                    if (Overlap >= LeastOverlap)
                        continue;

                    LeastOverlap = Overlap;
                    Best = Place;
                }
            }

            _Taken.Add(Best);
            _Ink.Draw(Canvas, Text, Best.Left, Best.Top + (LABEL_SIZE * UP) + 0.8f, CutSheetWeight.SemiBold, LABEL_SIZE, CutSheetInk.Text, SKTextAlign.Left, true);
        }

        /// <summary>
        /// Measures how much two boxes overlap.
        /// </summary>
        /// <param name="One">First box.</param>
        /// <param name="Other">Second box.</param>
        /// <returns>Area in square points.</returns>
        static private double OverlapOf
            (
            SKRect One,
            SKRect Other
            )
        {
            double Width = Math.Min(One.Right, Other.Right) - Math.Max(One.Left, Other.Left);
            double Height = Math.Min(One.Bottom, Other.Bottom) - Math.Max(One.Top, Other.Top);
            return Width > 0.0 && Height > 0.0 ? Width * Height : 0.0;
        }
    }
}
