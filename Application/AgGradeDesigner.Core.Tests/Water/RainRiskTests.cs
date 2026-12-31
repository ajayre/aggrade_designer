using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Tests.Haul;
using AgGradeDesigner.Core.Tests.Import;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Core.Water;

using Xunit.Abstractions;

namespace AgGradeDesigner.Core.Tests.Water
{
    /// <summary>
    /// Checks where a storm leaves water, how it is added up, and how the haul is checked for it.
    /// </summary>
    public sealed class RainRiskTests
    {
        private const int SIZE = 60;
        private readonly ITestOutputHelper _Output;

        public RainRiskTests
            (
            ITestOutputHelper Output
            )
        {
            _Output = Output;
        }

        /// <summary>
        /// Rough ground behind a rim loses nothing, however often water spills from one hollow into the next, and it stands level.
        /// </summary>
        [Theory]
        [InlineData(30)]
        [InlineData(100)]
        [InlineData(600)]
        public void Storm_InsideARim_KeepsEveryDrop
            (
            uint RainfallMm
            )
        {
            for (int Seed = 0; Seed < 20; Seed++)
            {
                Random Random = new Random(Seed);
                float[,] Dem = CreateDem((Row, Col) => IsEdge(Row, Col) ? 20.0f : 5.0f + (Random.NextSingle() * 0.4f));
                WaterLayerCacheEntry Entry = Compute(Dem, RainfallMm);
                double RetentionMm = (25400.0 / 85.0) - 254.0;
                double RunningMm = RainfallMm - (0.2 * RetentionMm);
                double RunoffM = RunningMm * RunningMm / (RunningMm + RetentionMm) / 1000.0;
                Assert.Equal(RunoffM * (SIZE - 2) * (SIZE - 2), Entry.Ponds.VolumeM3, 0.001);
                for (int Row = 1; Row < SIZE; Row++)
                {
                    for (int Col = 1; Col < SIZE; Col++)
                    {
                        double? Here = Level(Entry, Dem, Row, Col);
                        double? Beside = Level(Entry, Dem, Row, Col - 1);
                        double? Above = Level(Entry, Dem, Row - 1, Col);
                        Assert.True(Here == null || Beside == null || Math.Abs(Here.Value - Beside.Value) < 1e-4);
                        Assert.True(Here == null || Above == null || Math.Abs(Here.Value - Above.Value) < 1e-4);
                    }
                }
            }
        }

        /// <summary>
        /// A small hollow at the top of a slope overflows into a large one at the bottom.
        /// </summary>
        [Fact]
        public void Storm_FullHollow_SpillsIntoTheNext
            (
            )
        {
            // A gutter from west to east between high banks. The bottom of it drains nowhere.
            float Gutter(int Col, bool WithSill) => Col == 20 && WithSill ? 10.05f : Col < 40 ? 10.0f - (0.01f * Col) : 9.0f;
            float[,] Open = CreateDem((Row, Col) => IsEdge(Row, Col) ? 20.0f : Math.Abs(Row - 30) > 3 ? 15.0f : Gutter(Col, WithSill: false));
            float[,] WithSill = CreateDem((Row, Col) => IsEdge(Row, Col) ? 20.0f : Math.Abs(Row - 30) > 3 ? 15.0f : Gutter(Col, WithSill: true));
            PondSummary Without = Compute(Open, 60).Ponds;
            PondSummary With = Compute(WithSill, 60).Ponds;
            Assert.Single(Without.Ponds);
            Assert.Equal(2, With.Ponds.Count);
            Assert.Equal(Without.VolumeM3, With.VolumeM3, 0.001);
        }

        /// <summary>
        /// The largest pond comes first, and its place is its deepest cell.
        /// </summary>
        [Fact]
        public void Ponds_AreListedLargestFirst_WhereTheyAreDeepest
            (
            )
        {
            float[] Depths = Enumerable.Repeat(float.NaN, 100).ToArray();
            Depths[11] = 0.10f;
            Depths[77] = 0.10f;
            Depths[88] = 0.30f;
            Depths[5] = 0.01f;
            PondSummary Found = PondSummary.Find(
                new WaterLayerCacheEntry { GridWidth = 10, GridHeight = 10, CellSizeM = 2.0, MinLat = 40.0, MaxLat = 41.0, MinLon = -91.0, MaxLon = -90.0, PondDepthM = Depths },
                MinimumDepthMm: 25);
            Assert.Equal(2, Found.Ponds.Count);
            Assert.Equal(1.6, Found.Ponds[0].VolumeM3, 1e-5);
            Assert.Equal(8.0, Found.Ponds[0].AreaM2, 1e-9);
            Assert.Equal(0.3, Found.Ponds[0].DepthM, 1e-6);
            Assert.Equal(40.15, Found.Ponds[0].Latitude, 1e-9);
            Assert.Equal(-90.15, Found.Ponds[0].Longitude, 1e-9);
            Assert.Equal(12.0, Found.AreaM2, 1e-9);
            Assert.Equal(2.04, Found.VolumeM3, 1e-5);
        }

        /// <summary>
        /// Strips of water between strips of fill are one wet place, and water across the field is another.
        /// </summary>
        [Fact]
        public void Ponds_CloseTogether_CountAsOne
            (
            )
        {
            float[] Depths = Enumerable.Repeat(float.NaN, 50 * 3).ToArray();
            foreach (int Col in new[] { 0, 5, 10, 30 })
                Depths[50 + Col] = 0.1f;
            PondSummary Found = PondSummary.Find(new WaterLayerCacheEntry { GridWidth = 50, GridHeight = 3, CellSizeM = 1.0, PondDepthM = Depths }, MinimumDepthMm: 25);
            Assert.Equal(new[] { 0.3, 0.1 }, Found.Ponds.Select(Pond => Math.Round(Pond.VolumeM3, 5)));
        }

        [Theory]
        [InlineData(3019, 250, 12, 2751)]
        [InlineData(871, 100, 9, 801)]
        [InlineData(13144, 1000, 13, 12001)]
        [InlineData(7, 10, 1, 1)]
        public void Hauls_AreGroupedInTidyRanges
            (
            int Hauls,
            int Size,
            int Ranges,
            int LastStart
            )
        {
            Assert.Equal(Size, RainRisk.RangeSize(Hauls));
            List<RainCheck> Checks = Enumerable.Range(1, Hauls).Select(Haul => new RainCheck(Haul, Haul % Size, 1.0)).ToList();
            IReadOnlyList<RainRange> Split = RainRisk.Split(Checks, Hauls);
            Assert.Equal(Ranges, Split.Count);
            Assert.Equal(LastStart, Split[^1].FirstHaul);
            Assert.Equal(Hauls, Split[^1].LastHaul);
            for (int Index = 1; Index < Split.Count; Index++)
                Assert.Equal(Split[Index - 1].LastHaul + 1, Split[Index].FirstHaul);
        }

        [Fact]
        public void Amounts_AreRoundedToWhatAnyoneCanUse
            (
            )
        {
            Assert.Equal("300,000 gal", WaterDisplayUnitConverter.FormatVolume(1135.6, DisplayUnitSystem.Imperial));
            Assert.Equal("1,100 m³", WaterDisplayUnitConverter.FormatVolume(1135.6, DisplayUnitSystem.Metric));
            Assert.Equal("4.0 ac", WaterDisplayUnitConverter.FormatArea(16187.0, DisplayUnitSystem.Imperial));
            Assert.Equal("5.0 in", WaterDisplayUnitConverter.FormatDepth(0.127, DisplayUnitSystem.Imperial));
        }

        /// <summary>
        /// The check of the whole haul says the same as the water layer does with the slider at that haul.
        /// </summary>
        [Fact]
        public async Task TheShop2_CheckAgreesWithTheWaterLayer
            (
            )
        {
            ProjectDocument Project = ImportHandoffProjectFactory.CreateTheShop2Project();
            HaulData Data = SharedHaulPlans.Get(Project, new HaulSettings());
            Project.HaulData = Data;
            WaterSettings Storm = Project.Water.Settings;
            System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
            RainRisk Risk = RainRisk.Check(Data, Storm, FieldExits.None);
            _Output.WriteLine($"{Risk.Checks.Count} checks in {Clock.Elapsed.TotalSeconds:F1} s");
            foreach (RainRange Range in Risk.Ranges)
                _Output.WriteLine($"{Range.FirstHaul}-{Range.LastHaul}: {Range.Worst.VolumeM3 * 264.172:F0} gal, {Range.Worst.AreaM2 / 4046.856:F2} ac, after haul {Range.Worst.Hauls}");

            Assert.True(Risk.IsCurrent(Data, Storm.Clone(), FieldExits.None));
            Assert.False(Risk.IsCurrent(Data, new WaterSettings { PondingRainfallMm = 75 }, FieldExits.None));
            int Hauls = Data.Payload.OrderedPasses.Count;
            foreach (RainCheck Check in new[] { Risk.Worst!.Worst, Risk.Checks[^1] })
            {
                WaterLayerCacheEntry Shown = await WaterLayerCalculator.ComputeAsync(Project, FieldContentView.Haul, Math.Min(Check.Hauls, Hauls - 1));
                Assert.Equal(Shown.Ponds.VolumeM3, Check.VolumeM3, 0.01);
                Assert.Equal(Shown.Ponds.AreaM2, Check.AreaM2, 0.01);
                Assert.NotEmpty(Shown.Ponds.Numbered);
            }

            WaterSessionCache.DiscardAllHaulCaches();
            using CancellationTokenSource Stop = new CancellationTokenSource();
            Stop.Cancel();
            Assert.ThrowsAny<OperationCanceledException>(() => RainRisk.Check(Data, Storm, FieldExits.None, null, Stop.Token));
        }

        private static bool IsEdge
            (
            int Row,
            int Col
            )
        {
            return Row == 0 || Col == 0 || Row == SIZE - 1 || Col == SIZE - 1;
        }

        private static double? Level
            (
            WaterLayerCacheEntry Entry,
            float[,] Dem,
            int Row,
            int Col
            )
        {
            float Depth = Entry.PondDepthM[(Row * SIZE) + Col];
            return Depth > 0.0f ? Dem[Row, Col] + (double)Depth : null;
        }

        private static float[,] CreateDem
            (
            Func<int, int, float> Elevation
            )
        {
            float[,] Dem = new float[SIZE, SIZE];
            for (int Row = 0; Row < SIZE; Row++)
            {
                for (int Col = 0; Col < SIZE; Col++)
                    Dem[Row, Col] = Elevation(Row, Col);
            }

            return Dem;
        }

        private static WaterLayerCacheEntry Compute
            (
            float[,] Dem,
            uint RainfallMm
            )
        {
            return PondingAnalysisEngine.Compute(
                new WaterElevationGridBuilder.ElevationGrid { Dem = Dem, Rows = SIZE, Cols = SIZE, CellSizeM = 1.0, MinLat = 40.0, MaxLat = 40.01, MinLon = -88.0, MaxLon = -87.99 },
                new WaterSettings { PondingRainfallMm = RainfallMm },
                WaterBasisSurfaceKind.Existing,
                RouteScrubIndex: null);
        }
    }
}
