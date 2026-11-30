using AgGradeDesigner.Core.Haul;

using SkiaSharp;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Route overlay placement when guidance leaves the haul grid.
    /// </summary>
    public sealed class HaulRouteOverlayPlacementTests
    {
        /// <summary>Pixels along one cell edge in the fixture.</summary>
        private const int PIXELS_PER_CELL = 4;

        /// <summary>Grid width and height of the fixture.</summary>
        private const int GRID_CELLS = 8;

        /// <summary>Cell edge in metres.</summary>
        private const double GRID_SIZE_M = 2.0;

        /// <summary>South-west corner easting.</summary>
        private const double MIN_X = 500000.0;

        /// <summary>South-west corner northing.</summary>
        private const double MIN_Y = 4000000.0;

        /// <summary>
        /// A guidance leg west of the field is drawn in the overlay and the overlay is placed outside the field bitmap.
        /// </summary>
        [Fact]
        public void BuildCompleteFrame_DrawsGuidanceThatLeavesTheField
            (
            )
        {
            HaulBuilder.Grid Grid = CreateGrid();
            HaulData Data = CreateData(Grid);
            Data.Payload.GuidancePoints.Add(Point(1, MIN_X + GRID_SIZE_M * 4.0, MIN_Y + GRID_SIZE_M * 4.0, "RETURN"));
            Data.Payload.GuidancePoints.Add(Point(2, MIN_X - GRID_SIZE_M * 8.0, MIN_Y + GRID_SIZE_M * 4.0, "CUT"));

            HaulScrubFrame Frame = HaulScrubFrameBuilder.BuildCompleteFrame(Data, null!, 0);

            Assert.True(Frame.RouteOverlayPlacement.OriginX < 0.0, "Overlay must extend west of the field grid.");
            Assert.True(
                Frame.RouteOverlayPlacement.SpanX > Frame.RouteOverlayPlacement.GridWidthPx,
                "Overlay span must include the field and the path outside it.");

            (double X, double Y, double Width, double Height) Screen = Frame.RouteOverlayPlacement.MapToScreen(100.0, 50.0, 200.0, 200.0);
            Assert.True(Screen.X < 100.0, $"Overlay screen left should precede the field, got {Screen.X}.");
            Assert.True(Screen.Width > 200.0, $"Overlay screen width should exceed the field, got {Screen.Width}.");
            Assert.Equal(50.0, Screen.Y, 3);
            Assert.Equal(200.0, Screen.Height, 3);

            using SKBitmap Overlay = SKBitmap.Decode(Frame.RouteOverlayPngBytes)
                ?? throw new InvalidOperationException("Failed to decode route overlay.");
            double Scale = Overlay.Width / Frame.RouteOverlayPlacement.SpanX;
            int GridStartX = (int)Math.Round(-Frame.RouteOverlayPlacement.OriginX * Scale);
            Assert.True(GridStartX > 0, "The field grid should begin inset from the overlay's left edge.");
            Assert.True(CountOpaque(Overlay, 0, GridStartX) > 0, "The guidance west of the field must be in the overlay.");
        }

        /// <summary>
        /// Guidance that stays inside the field keeps the overlay on the field-grid rectangle.
        /// </summary>
        [Fact]
        public void BuildCompleteFrame_KeepsAnInteriorRouteOnTheGrid
            (
            )
        {
            HaulBuilder.Grid Grid = CreateGrid();
            HaulData Data = CreateData(Grid);
            Data.Payload.GuidancePoints.Add(Point(1, MIN_X + GRID_SIZE_M * 3.0, MIN_Y + GRID_SIZE_M * 3.0, "CUT"));
            Data.Payload.GuidancePoints.Add(Point(2, MIN_X + GRID_SIZE_M * 5.0, MIN_Y + GRID_SIZE_M * 5.0, "FILL"));

            HaulScrubFrame Frame = HaulScrubFrameBuilder.BuildCompleteFrame(Data, null!, 0);
            (double X, double Y, double Width, double Height) Screen = Frame.RouteOverlayPlacement.MapToScreen(10.0, 20.0, 80.0, 60.0);

            Assert.Equal(0.0, Frame.RouteOverlayPlacement.OriginX, 3);
            Assert.Equal(0.0, Frame.RouteOverlayPlacement.OriginY, 3);
            Assert.Equal(10.0, Screen.X, 3);
            Assert.Equal(20.0, Screen.Y, 3);
            Assert.Equal(80.0, Screen.Width, 3);
            Assert.Equal(60.0, Screen.Height, 3);
        }

        /// <summary>
        /// Builds haul data whose live grid is the fixture grid.
        /// </summary>
        /// <param name="Grid">Grid the route is drawn against.</param>
        /// <returns>Haul data with that grid and an empty guidance list.</returns>
        private static HaulData CreateData
            (
            HaulBuilder.Grid Grid
            )
        {
            HaulBuilder.HaulBuilderResult Result = new HaulBuilder.HaulBuilderResult
            {
                Grid = Grid
            };
            HaulData Data = HaulData.FromResult(Result);
            Data.Payload.PixelsPerBin = PIXELS_PER_CELL;
            return Data;
        }

        /// <summary>
        /// Builds one guidance waypoint for pass 1.
        /// </summary>
        /// <param name="Seq">1-based sequence.</param>
        /// <param name="X">Easting in metres.</param>
        /// <param name="Y">Northing in metres.</param>
        /// <param name="Action">Inbound action code.</param>
        /// <returns>The waypoint.</returns>
        private static HaulGuidancePointDto Point
            (
            int Seq,
            double X,
            double Y,
            string Action
            )
        {
            return new HaulGuidancePointDto
            {
                Seq = Seq,
                PassNo = 1,
                Action = Action,
                Blade = "DOWN",
                X = X,
                Y = Y
            };
        }

        /// <summary>
        /// Counts pixels with any alpha in a left-hand strip of the bitmap.
        /// </summary>
        /// <param name="Bitmap">Decoded overlay.</param>
        /// <param name="X0">First column, inclusive.</param>
        /// <param name="X1">Last column, exclusive.</param>
        /// <returns>The number of opaque pixels.</returns>
        private static int CountOpaque
            (
            SKBitmap Bitmap,
            int X0,
            int X1
            )
        {
            int Count = 0;
            int Left = Math.Clamp(X0, 0, Bitmap.Width);
            int Right = Math.Clamp(X1, 0, Bitmap.Width);
            for (int Y = 0; Y < Bitmap.Height; Y++)
            {
                for (int X = Left; X < Right; X++)
                {
                    if (Bitmap.GetPixel(X, Y).Alpha > 0)
                        Count++;
                }
            }

            return Count;
        }

        /// <summary>
        /// Builds a small valid grid.
        /// </summary>
        /// <returns>The grid.</returns>
        private static HaulBuilder.Grid CreateGrid
            (
            )
        {
            double[,] Existing = new double[GRID_CELLS, GRID_CELLS];
            double[,] Target = new double[GRID_CELLS, GRID_CELLS];
            bool[,] Valid = new bool[GRID_CELLS, GRID_CELLS];
            for (int Row = 0; Row < GRID_CELLS; Row++)
            {
                for (int Column = 0; Column < GRID_CELLS; Column++)
                {
                    Existing[Row, Column] = 100.0;
                    Target[Row, Column] = 100.0;
                    Valid[Row, Column] = true;
                }
            }

            return new HaulBuilder.Grid(
                GRID_SIZE_M,
                GRID_CELLS,
                GRID_CELLS,
                MIN_X,
                MIN_Y,
                15,
                true,
                36.0,
                -90.0,
                Existing,
                Target,
                Valid,
                1.2,
                1.0,
                150.0,
                new List<List<(double X, double Y)>>());
        }
    }
}
