using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Tests.Import;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Cells without a survey point must not leave holes in the haul 3D view.
    /// </summary>
    [Trait("Category", "HaulRegression")]
    public sealed class HaulSurfaceGapTests
    {
        private const double CELL_M = 2.0;

        /// <summary>
        /// Gaps inside the field take the height around them, and the ground outside the field stays empty.
        /// </summary>
        [Fact]
        public void FillInteriorGaps_FillsInsideOnly
            (
            )
        {
            HaulGrid Grid = CreateGrid(12, 12, 0.0, 0.0, 15, true);
            Grid.Valid[5, 5] = false;
            Grid.Existing[5, 5] = 0.0;
            for (int Row = 7; Row < 10; Row++)
            {
                for (int Col = 7; Col < 10; Col++)
                    Grid.Valid[Row, Col] = false;
            }

            Grid.Valid[3, 0] = false;
            Grid.Valid[3, 1] = false;

            HaulGrid Filled = HaulSurfaceBuilder.FillInteriorGaps(Grid);

            Assert.True(Filled.Valid[5, 5]);
            Assert.Equal(105.0, Filled.Existing[5, 5], 9);
            Assert.True(Filled.Valid[8, 8]);
            Assert.InRange(Filled.Existing[8, 8], 106.0, 110.0);
            Assert.False(Filled.Valid[3, 0]);
            Assert.False(Filled.Valid[3, 1]);
            Assert.False(Grid.Valid[5, 5]);
            Assert.Equal(0.0, Grid.Existing[5, 5]);
        }

        /// <summary>
        /// A one-cell gap under a 3D sample still gives that sample a height.
        /// </summary>
        [Fact]
        public void HaulChannel_HasNoHoleAtOneCellGap
            (
            )
        {
            FieldSurfaceSampler Sampler = new FieldSurfaceSampler();
            Sampler.BuildFromProject(ImportHandoffProjectFactory.CreateFakeField01Project());
            UTM.UTMCoordinate[] Corners =
            {
                UTM.FromLatLon(Sampler.MinLat, Sampler.MinLon),
                UTM.FromLatLon(Sampler.MinLat, Sampler.MaxLon),
                UTM.FromLatLon(Sampler.MaxLat, Sampler.MinLon),
                UTM.FromLatLon(Sampler.MaxLat, Sampler.MaxLon)
            };
            double MinX = Corners.Min(Corner => Corner.Easting) - (5.0 * CELL_M);
            double MinY = Corners.Min(Corner => Corner.Northing) - (5.0 * CELL_M);
            int Width = (int)Math.Ceiling((Corners.Max(Corner => Corner.Easting) - MinX) / CELL_M) + 5;
            int Height = (int)Math.Ceiling((Corners.Max(Corner => Corner.Northing) - MinY) / CELL_M) + 5;
            HaulGrid Grid = CreateGrid(Width, Height, MinX, MinY, Corners[0].Zone, Corners[0].IsNorthernHemisphere);

            // The gap goes under a sample in the middle of the field.
            int[] Inside = Enumerable.Range(0, Sampler.Valid.Length).Where(Index => Sampler.Valid[Index]).ToArray();
            int Sample = Inside[Inside.Length / 2];
            int SampleRow = Sample / Sampler.SampleWidth;
            int SampleCol = Sample % Sampler.SampleWidth;
            double Lat = Sampler.MaxLat - (SampleRow / (double)(Sampler.SampleHeight - 1) * (Sampler.MaxLat - Sampler.MinLat));
            double Lon = Sampler.MinLon + (SampleCol / (double)(Sampler.SampleWidth - 1) * (Sampler.MaxLon - Sampler.MinLon));
            UTM.UTMCoordinate Spot = UTM.FromLatLon(Lat, Lon);
            Grid.Valid[(int)((Spot.Northing - MinY) / CELL_M), (int)((Spot.Easting - MinX) / CELL_M)] = false;

            HaulSurfaceBuilder.PopulateHaulLeveledChannel(Sampler, Grid);

            Assert.True(double.IsFinite(Sampler.HaulLeveled[Sample]));
            Assert.DoesNotContain(Inside, Index => !double.IsFinite(Sampler.HaulLeveled[Index]));
        }

        /// <summary>
        /// Creates a full grid whose ground rises one metre per column from 100.
        /// </summary>
        private static HaulGrid CreateGrid
            (
            int Width,
            int Height,
            double MinX,
            double MinY,
            int Zone,
            bool IsNorthern
            )
        {
            double[,] Existing = new double[Height, Width];
            bool[,] Valid = new bool[Height, Width];
            for (int Row = 0; Row < Height; Row++)
            {
                for (int Col = 0; Col < Width; Col++)
                {
                    Existing[Row, Col] = 100.0 + Col;
                    Valid[Row, Col] = true;
                }
            }

            return new HaulGrid(CELL_M, Width, Height, MinX, MinY, Zone, IsNorthern, Existing, new double[Height, Width], Valid);
        }
    }
}
