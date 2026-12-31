using System.Net.Http;

using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Rendering;

using AgGradeDesigner.Core.Tests.TestFixtures;

using SkiaSharp;

namespace AgGradeDesigner.Core.Tests.Rendering
{
    /// <summary>
    /// Unit tests for <see cref="SatelliteMapRenderer"/> tile drawing and placeholder fallback.
    /// </summary>
    public sealed class SatelliteMapRendererTests
    {
        /// <summary>
        /// Default centre lat used by this component.
        /// </summary>

        private const double DEFAULT_CENTRE_LAT = 36.0;
        /// <summary>
        /// Default centre lon used by this component.
        /// </summary>

        private const double DEFAULT_CENTRE_LON = -90.0;
        /// <summary>
        /// Zoom factor used by this component.
        /// </summary>

        private const double ZOOM_FACTOR = 1.0;
        /// <summary>
        /// Viewport width used by this component.
        /// </summary>

        private const int VIEWPORT_WIDTH = 800;
        /// <summary>
        /// Viewport height used by this component.
        /// </summary>

        private const int VIEWPORT_HEIGHT = 600;
        /// <summary>
        /// Expected value used when asserting placeholder count.
        /// </summary>

        private const int EXPECTED_PLACEHOLDER_COUNT = 0;
        /// <summary>
        /// Min png byte length used by this component.
        /// </summary>

        private const int MIN_PNG_BYTE_LENGTH = 1000;

        /// <summary>
        /// Creates an HTTP client configured for Esri tile requests in tests.
        /// </summary>
        /// <returns>Client with the test user-agent header applied.</returns>
        static private HttpClient CreateTestClient
            (
            )
        {
            HttpClient Client = new HttpClient();
            Client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "AgGradeDesigner-Tests/0.1");
            return Client;
        }

        /// <summary>
        /// Verifies rendering with downloaded tiles draws imagery without placeholders.
        /// </summary>
        [Fact]
        public async Task Render_WithDownloadedTiles_DrawsImageryWithoutPlaceholders
            (
            )
        {
            using HttpClient Client = CreateTestClient();
            SatelliteTileService Service = new SatelliteTileService(Client);

            double MetresPerPixel = SatelliteMapLayout.EstimateMetresPerPixel(DEFAULT_CENTRE_LAT, ZOOM_FACTOR);

            SatelliteMapViewport Layout = SatelliteMapRenderer.LayOut(
                DEFAULT_CENTRE_LAT,
                DEFAULT_CENTRE_LON,
                VIEWPORT_WIDTH,
                VIEWPORT_HEIGHT,
                MetresPerPixel,
                out _);

            foreach (SatelliteTileRequest Tile in Layout.Tiles)
            {
                byte[]? Data = await Service.EnsureTileAsync(Layout.Zoom, Tile.TileX, Tile.TileY);
                Assert.NotNull(Data);
                Assert.True(ImageBytes.LooksLikeImage(Data));
            }

            SatelliteMapRenderResult Result = SatelliteMapRenderer.Render(
                DEFAULT_CENTRE_LAT,
                DEFAULT_CENTRE_LON,
                VIEWPORT_WIDTH,
                VIEWPORT_HEIGHT,
                MetresPerPixel,
                Service);

            // Pre-cached tiles must render as real imagery with no placeholder tiles.
            Assert.True(Result.HasImagery);
            Assert.Equal(EXPECTED_PLACEHOLDER_COUNT, Result.PlaceholdersDrawn);
            Assert.Equal(Layout.Tiles.Count, Result.TilesDrawn);
            Assert.NotNull(Result.PngBytes);
            Assert.True(Result.PngBytes.Length > MIN_PNG_BYTE_LENGTH);
            Assert.True(ImageBytes.LooksLikeImage(Result.PngBytes));
            Assert.True(ImageBytes.HasVariedPixels(Result.PngBytes));
        }

        /// <summary>
        /// Verifies rendering without cached tiles falls back to placeholders.
        /// </summary>
        [Fact]
        public void Render_WithoutCachedTiles_UsesPlaceholders
            (
            )
        {
            SatelliteTileService Service = new SatelliteTileService(new HttpClient());

            double MetresPerPixel = SatelliteMapLayout.EstimateMetresPerPixel(DEFAULT_CENTRE_LAT, ZOOM_FACTOR);

            SatelliteMapRenderResult Result = SatelliteMapRenderer.Render(
                DEFAULT_CENTRE_LAT,
                DEFAULT_CENTRE_LON,
                VIEWPORT_WIDTH,
                VIEWPORT_HEIGHT,
                MetresPerPixel,
                Service);

            // Empty cache must synthesize placeholders for every requested tile.
            Assert.False(Result.HasImagery);
            Assert.Equal(EXPECTED_PLACEHOLDER_COUNT, Result.TilesDrawn);
            Assert.True(Result.PlaceholdersDrawn > 0);
            Assert.Equal(Result.TilesRequested, Result.PlaceholdersDrawn);
        }

        /// <summary>
        /// Verifies a place in the imagery is drawn where the rest of the map draws it. This place is where grid north is 1.35 degrees off true north.
        /// </summary>
        [Theory]
        [InlineData(0.0015, 0.002)]
        [InlineData(-0.0015, 0.002)]
        [InlineData(0.0015, -0.002)]
        [InlineData(-0.0015, -0.002)]
        public void DrawToCanvas_LinesUpWithTheMap
            (
            double AwayLat,
            double AwayLon
            )
        {
            const double LAT = 36.4476;
            const double LON = -90.7239;
            const double METRES_PER_PIXEL = 0.8;
            const int BESIDE_PX = 3;

            // The imagery is one color on each side of the place, so its colors meet there.
            using HttpClient Client = new HttpClient();
            SatelliteTileService Service = new SatelliteTileService(Client);
            SatelliteMapViewport Layout = SatelliteMapRenderer.LayOut(LAT, LON, VIEWPORT_WIDTH, VIEWPORT_HEIGHT, METRES_PER_PIXEL, out _);
            WebMercator.LatLonToWorldPixel(LON + AwayLon, LAT + AwayLat, Layout.Zoom, out double PlaceX, out double PlaceY);
            foreach (SatelliteTileRequest Tile in Layout.Tiles)
            {
                using SKBitmap Picture = new SKBitmap(WebMercator.TILE_SIZE_PX, WebMercator.TILE_SIZE_PX);
                for (int Y = 0; Y < Picture.Height; Y++)
                {
                    for (int X = 0; X < Picture.Width; X++)
                    {
                        bool IsEast = (Tile.TileX * WebMercator.TILE_SIZE_PX) + X + 0.5 > PlaceX;
                        bool IsSouth = (Tile.TileY * WebMercator.TILE_SIZE_PX) + Y + 0.5 > PlaceY;
                        Picture.SetPixel(X, Y, new SKColor(IsEast ? (byte)255 : (byte)0, IsSouth ? (byte)255 : (byte)0, 0));
                    }
                }

                using SKData Png = Picture.Encode(SKEncodedImageFormat.Png, 100);
                Service.SeedTile(Layout.Zoom, Tile.TileX, Tile.TileY, Png.ToArray());
            }

            using SKBitmap Shown = new SKBitmap(VIEWPORT_WIDTH, VIEWPORT_HEIGHT, SKColorType.Bgra8888, SKAlphaType.Premul);
            using (SKCanvas Canvas = new SKCanvas(Shown))
            {
                Canvas.Clear(SKColors.Blue);
                SatelliteMapRenderer.DrawToCanvas(Canvas, LAT, LON, VIEWPORT_WIDTH, VIEWPORT_HEIGHT, METRES_PER_PIXEL, Service);
            }

            MapProjection.LatLonToScreen(
                LAT + AwayLat, LON + AwayLon, LAT, LON, METRES_PER_PIXEL,
                new MapViewport { Width = VIEWPORT_WIDTH, Height = VIEWPORT_HEIGHT }, out float ScreenX, out float ScreenY);
            foreach ((int Across, int Down) in new[] { (-BESIDE_PX, -BESIDE_PX), (BESIDE_PX, -BESIDE_PX), (-BESIDE_PX, BESIDE_PX), (BESIDE_PX, BESIDE_PX) })
            {
                SKColor Color = Shown.GetPixel((int)ScreenX + Across, (int)ScreenY + Down);
                Assert.Equal(Across > 0, Color.Red > 128);
                Assert.Equal(Down > 0, Color.Green > 128);
            }

            // Turning the imagery leaves no bare corners and no gaps between tiles.
            Assert.DoesNotContain(Shown.Pixels, Pixel => Pixel.Blue > 0);
        }
    }
}
