using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Water;
using AgGradeDesigner.Rendering;

using SkiaSharp;

namespace AgGradeDesigner.Core.Tests.Water
{
    /// <summary>
    /// Regression tests for 3D water layer draping and camera-view clipping (WATER-SPEC §9.0.23–§9.0.24).
    /// </summary>
    public sealed class WaterLayerRenderer3DTests
    {
        /// <summary>Viewport width used when rasterizing 3D water overlays in tests.</summary>
        private const int VIEWPORT_WIDTH = 1200;

        /// <summary>Viewport height used when rasterizing 3D water overlays in tests.</summary>
        private const int VIEWPORT_HEIGHT = 900;

        /// <summary>Orbit pitch used for 3D projection tests.</summary>
        private const double ORBIT_PITCH_DEG = 20.0;

        /// <summary>Orbit distance used for 3D projection tests.</summary>
        private const double ORBIT_DISTANCE_M = 300.0;

        /// <summary>
        /// Verifies a ridge between the camera and a pond hides the pond, and that it shows once the ground is faded out.
        /// </summary>
        [Fact]
        public void Draw3D_PondBehindRidge_IsHiddenByGround
            (
            )
        {
            // The pond is north of the ridge. A low camera south of the ridge cannot see it; one to the north can.
            FieldSurfaceSampler Surface = BuildRidgeSurface();
            WaterLayerCacheEntry Entry = CreatePondNorthOfRidge(Surface);

            Assert.Equal(0, CountWaterPixels(Entry, Surface, FromSouth: true, HiddenByGround: true));
            Assert.True(CountWaterPixels(Entry, Surface, FromSouth: true, HiddenByGround: false) > 0);
            Assert.True(CountWaterPixels(Entry, Surface, FromSouth: false, HiddenByGround: true) > 0);
        }

        /// <summary>
        /// Verifies a pond in full view is drawn without holes.
        /// </summary>
        [Fact]
        public void Draw3D_PondInView_HasNoHoles
            (
            )
        {
            FieldSurfaceSampler Surface = BuildRidgeSurface();
            WaterLayerCacheEntry Entry = CreatePondNorthOfRidge(Surface);
            using SKBitmap Bitmap = RenderWaterLayer3D(Entry, Surface, FromSouth: false, HiddenByGround: true);

            int RowsWithWater = 0;
            for (Int32 Y = 0; Y < Bitmap.Height; Y++)
            {
                List<int> Wet = Enumerable.Range(0, Bitmap.Width).Where(X => Bitmap.GetPixel(X, Y).Alpha > 0).ToList();
                if (Wet.Count == 0)
                    continue;

                RowsWithWater++;
                Assert.Equal(Wet[^1] - Wet[0] + 1, Wet.Count);
            }

            Assert.True(RowsWithWater > 1);
        }

        /// <summary>
        /// Builds a square field with a high ridge running east-west across the middle.
        /// </summary>
        /// <returns>Sampled surface.</returns>
        private static FieldSurfaceSampler BuildRidgeSurface
            (
            )
        {
            const int STEPS = 40;
            const double STEP_DEGREES = 0.00005;
            SurveyModel Survey = new SurveyModel();
            for (Int32 Row = 0; Row <= STEPS; Row++)
            {
                for (Int32 Column = 0; Column <= STEPS; Column++)
                {
                    TopologyPoint Point = new TopologyPoint
                    {
                        Latitude = 36.41 + (Row * STEP_DEGREES),
                        Longitude = -90.67 + (Column * STEP_DEGREES),
                        ExistingElevation = 30.0 + Math.Max(0.0, 5.0 - Math.Abs(Row - (STEPS / 2))),
                    };
                    Survey.InteriorPoints.Add(Point);
                }
            }

            foreach ((int Row, int Column) in new[] { (0, 0), (0, STEPS), (STEPS, STEPS), (STEPS, 0) })
            {
                Survey.BoundaryPoints.Add(new TopologyPoint
                {
                    Latitude = 36.41 + (Row * STEP_DEGREES),
                    Longitude = -90.67 + (Column * STEP_DEGREES),
                    ExistingElevation = 30.0,
                });
            }

            FieldSurfaceSampler Surface = new FieldSurfaceSampler();
            Surface.BuildFromProject(new ProjectDocument { Survey = Survey });
            return Surface;
        }

        /// <summary>
        /// Creates a water layer with one rectangular pond just north of the ridge.
        /// </summary>
        /// <param name="Surface">Surface the layer covers.</param>
        /// <returns>Water layer ready to draw.</returns>
        private static WaterLayerCacheEntry CreatePondNorthOfRidge
            (
            FieldSurfaceSampler Surface
            )
        {
            const int SIZE = 41;
            float[] Depths = new float[SIZE * SIZE];
            Array.Fill(Depths, float.NaN);

            // Row 0 is the north edge and the ridge is at row 20.
            for (Int32 Row = 11; Row <= 14; Row++)
            {
                for (Int32 Column = 15; Column <= 25; Column++)
                    Depths[(Row * SIZE) + Column] = 0.1f;
            }

            WaterLayerCacheEntry Entry = new WaterLayerCacheEntry
            {
                GridWidth = SIZE,
                GridHeight = SIZE,
                CellSizeM = 5.0,
                MinLat = Surface.MinLat,
                MaxLat = Surface.MaxLat,
                MinLon = Surface.MinLon,
                MaxLon = Surface.MaxLon,
                PondDepthM = Depths,
            };
            PondingAnalysisEngine.AssignSmoothOverlay(Entry, new WaterSettings());
            return Entry;
        }

        /// <summary>
        /// Renders the water layer on a transparent background.
        /// </summary>
        /// <param name="Entry">Water layer to draw.</param>
        /// <param name="Surface">Active basis surface sampler.</param>
        /// <param name="FromSouth">True to look north from the south, false to look south from the north.</param>
        /// <param name="HiddenByGround">False when the ground is faded out.</param>
        /// <returns>Rendered bitmap.</returns>
        private static SKBitmap RenderWaterLayer3D
            (
            WaterLayerCacheEntry Entry,
            FieldSurfaceSampler Surface,
            bool FromSouth,
            bool HiddenByGround
            )
        {
            const double HEADING_FROM_SOUTH_DEG = 180.0;
            const double HEADING_FROM_NORTH_DEG = 0.0;
            FieldCamera3D Camera = new FieldCamera3D(
                Surface,
                FromSouth ? HEADING_FROM_SOUTH_DEG : HEADING_FROM_NORTH_DEG,
                ORBIT_PITCH_DEG,
                ORBIT_DISTANCE_M,
                DisplaySettings.DEFAULT_VERTICAL_EXAGGERATION);
            SKBitmap Bitmap = new SKBitmap(VIEWPORT_WIDTH, VIEWPORT_HEIGHT, SKColorType.Rgba8888, SKAlphaType.Premul);
            using SKCanvas Canvas = new SKCanvas(Bitmap);
            Canvas.Clear(SKColors.Transparent);
            WaterLayerRenderer.Draw3D(
                Canvas,
                new SKRect(0, 0, VIEWPORT_WIDTH, VIEWPORT_HEIGHT),
                Entry,
                Surface,
                FieldContentView.Existing,
                Camera,
                HiddenByGround);
            return Bitmap;
        }

        /// <summary>
        /// Counts the pixels where water shows.
        /// </summary>
        /// <param name="Entry">Water layer to draw.</param>
        /// <param name="Surface">Active basis surface sampler.</param>
        /// <param name="FromSouth">True to look north from the south, false to look south from the north.</param>
        /// <param name="HiddenByGround">False when the ground is faded out.</param>
        /// <returns>Pixel count.</returns>
        private static int CountWaterPixels
            (
            WaterLayerCacheEntry Entry,
            FieldSurfaceSampler Surface,
            bool FromSouth,
            bool HiddenByGround
            )
        {
            using SKBitmap Bitmap = RenderWaterLayer3D(Entry, Surface, FromSouth, HiddenByGround);
            return Bitmap.Pixels.Count(Pixel => Pixel.Alpha > 0);
        }
    }
}
