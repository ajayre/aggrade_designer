using AgGradeDesigner.Core.Export;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Tests.Import;
using AgGradeDesigner.Core.Tests.TestFixtures;

using Microsoft.Data.Sqlite;

using Xunit.Abstractions;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Planing the field after the haul.
    /// </summary>
    public sealed class LandplaneTests
    {
        private const double CELL_M = 0.6096;
        private const double LENGTH_FT = 60.0;
        private const double WIDTH_FT = 10.0;
        private const double WEST_DEG = 270.0;

        private readonly ITestOutputHelper _Output;

        /// <summary>
        /// Creates the tests.
        /// </summary>
        /// <param name="Output">Test output.</param>
        public LandplaneTests
            (
            ITestOutputHelper Output
            )
        {
            _Output = Output;
        }

        [Fact]
        public void Defaults_AreSixtyByTenFeet
            (
            )
        {
            HaulSettings Settings = new HaulSettings();
            Assert.Equal(LENGTH_FT, Settings.LandplaneLengthFt);
            Assert.Equal(WIDTH_FT, Settings.LandplaneWidthFt);
        }

        [Theory]
        [InlineData(270.0, "NW-SE,NE-SW,N-S,E-W")]
        [InlineData(268.6, "NW-SE,NE-SW,N-S,E-W")]
        [InlineData(0.0, "NE-SW,NW-SE,E-W,N-S")]
        [InlineData(180.0, "NE-SW,NW-SE,E-W,N-S")]
        [InlineData(45.0, "E-W,N-S,NW-SE,NE-SW")]
        [InlineData(-45.0, "N-S,E-W,NE-SW,NW-SE")]
        public void LastPass_RunsWithTheFall
            (
            double FallDeg,
            string Order
            )
        {
            LandplaneResult Result = LandplaneSimulator.Run(Flat(80, 80, (_, _) => 0.0), new bool[80, 80], LENGTH_FT, WIDTH_FT, FallDeg);
            Assert.Equal(Order, string.Join(",", Result.Passes.Select(Pass => Pass.Direction)));
        }

        [Fact]
        public void NarrowRidgeAndDitch_AreBlended_AndNoDirtIsLost
            (
            )
        {
            // A ridge and a ditch four inches high and deep, eight feet wide, side by side across a 400 ft field.
            const int SIZE = 200;
            HaulGrid Field = Flat(SIZE, SIZE, (_, Col) => Col is >= 90 and < 94 ? 0.1 : Col is >= 100 and < 104 ? -0.1 : 0.0);
            LandplaneResult Result = LandplaneSimulator.Run(Field, new bool[SIZE, SIZE], LENGTH_FT, WIDTH_FT, WEST_DEG);
            double Moved = 0.0;
            foreach (LandplanePass Pass in Result.Passes)
            {
                double Net = Pass.Change.ChangeM.Sum(Change => (double)Change);
                Assert.InRange(Net, -0.001, 0.001);
                Moved += Pass.Change.ChangeM.Sum(Change => Math.Abs((double)Change));
            }

            Assert.True(Moved > 1.0);
            Assert.True(Result.CloseShareBefore < 0.95);
            Assert.True(Result.Passes[^1].CloseShare > 0.99, Result.Passes[^1].CloseShare.ToString("P1"));
        }

        [Fact]
        public void BroadHill_IsLeftStanding
            (
            )
        {
            // Six inches high and a whole field wide. A sixty foot frame rides over it.
            const int SIZE = 400;
            HaulGrid Field = Flat(SIZE, SIZE, (Row, Col) => 0.15 * Math.Sin(Math.PI * Row / SIZE) * Math.Sin(Math.PI * Col / SIZE));
            LandplaneResult Result = LandplaneSimulator.Run(Field, new bool[SIZE, SIZE], LENGTH_FT, WIDTH_FT, WEST_DEG);
            HaulGrid Planed = HaulGridLeveling.BuildAfterPasses(Field, Result.Passes.Select(Pass => Pass.Change).ToList());
            Assert.InRange(Planed.Existing[SIZE / 2, SIZE / 2], 0.11, 0.16);
        }

        [Fact]
        public void DeepHoleIsListed_ShallowAndEdgeHolesAreNot
            (
            )
        {
            // Holes thirty feet square: twelve inches deep, two inches deep, and twelve inches deep at the field edge.
            const int SIZE = 300;
            HaulGrid Field = Flat(SIZE, SIZE, (Row, Col) =>
                Row is >= 140 and < 155 && Col is >= 100 and < 118 and not (>= 108 and < 110) ? -0.30
                : Row is >= 140 and < 155 && Col is >= 200 and < 215 ? -0.05
                : Row < 15 && Col is >= 100 and < 115 ? -0.30
                : 0.0);
            LandplaneResult Result = LandplaneSimulator.Run(Field, new bool[SIZE, SIZE], LENGTH_FT, WIDTH_FT, WEST_DEG);
            // The deep one is in two halves with a level strip between them, and still counts as one place.
            FillSpot Spot = Assert.Single(Result.FillFirst);
            Assert.Equal(109.0 * CELL_M, Spot.X, 3);
            Assert.Equal(147.5 * CELL_M, Spot.Y, 3);
            Assert.Equal(0.30, Spot.DepthM, 3);
            Assert.Equal(15 * 16 * CELL_M * CELL_M * 0.30 * 1.30795, Spot.Yards, 2);
        }

        [Fact]
        public void KeepOffGround_IsNotTouched
            (
            )
        {
            const int SIZE = 160;
            bool[,] KeepOff = new bool[SIZE, SIZE];
            for (int Row = 0; Row < SIZE; Row++)
            {
                for (int Col = 70; Col < 80; Col++)
                    KeepOff[Row, Col] = true;
            }

            HaulGrid Field = Flat(SIZE, SIZE, (Row, Col) => Col is >= 70 and < 80 ? 0.3 : ((Row + Col) % 9) * 0.01);
            LandplaneResult Result = LandplaneSimulator.Run(Field, KeepOff, LENGTH_FT, WIDTH_FT, WEST_DEG);
            foreach (LandplanePass Pass in Result.Passes)
            {
                Assert.NotEmpty(Pass.Change.Cells);
                Assert.DoesNotContain(Pass.Change.Cells, Cell => Cell % SIZE is >= 70 and < 80);
            }
        }

        [Fact]
        public void TheShop2_FillSpotsAreExported_WithoutShowingTheHaulFirst
            (
            )
        {
            ProjectDocument Project = ImportHandoffProjectFactory.CreateTheShop2Project();
            // The planing is left out, as in a project that has just been opened.
            HaulData Data = new HaulData { Payload = SharedHaulPlans.Get(Project, new HaulSettings()).Payload };
            Project.HaulData = Data;
            IReadOnlyList<FillSpot> Expected = LandplaneService.Simulate(Project, Data, Project.HaulSettings)!.FillFirst;
            Assert.NotEmpty(Expected);
            string ControlPath = TempFile.Write(AgControlConstants.FILE_EXTENSION, string.Empty);
            try
            {
                AgControlExporter.Export(ControlPath, Project);
                Assert.Null(Data.Landplane);
                using (SqliteConnection Connection = new SqliteConnection($"Data Source={ControlPath};Mode=ReadOnly;Pooling=False"))
                {
                    Connection.Open();
                    using SqliteCommand Command = Connection.CreateCommand();
                    Command.CommandText =
                        "SELECT SpotNumber, Latitude, Longitude, EastingM, NorthingM, RadiusM, FillBcy, DepthMm FROM FillSpots ORDER BY SpotNumber;";
                    using SqliteDataReader Reader = Command.ExecuteReader();
                    double CutPerFill = (Project.DesignParameters ?? new DesignParameters()).CutFillRatio;
                    for (int Index = 0; Index < Expected.Count; Index++)
                    {
                        FillSpot Spot = Expected[Index];
                        Assert.True(Reader.Read());
                        Assert.Equal(Index + 1, Reader.GetInt32(0));
                        UTM.UTMCoordinate Place = UTM.FromLatLon(Reader.GetDouble(1), Reader.GetDouble(2));
                        Assert.Equal(Spot.X, Place.Easting, 2);
                        Assert.Equal(Spot.Y, Place.Northing, 2);
                        Assert.Equal(Spot.X, Reader.GetDouble(3), 6);
                        Assert.Equal(Spot.Y, Reader.GetDouble(4), 6);
                        Assert.Equal(Spot.RadiusM, Reader.GetDouble(5), 6);
                        Assert.Equal(Spot.Yards * CutPerFill, Reader.GetDouble(6), 6);
                        Assert.Equal(Spot.DepthM * 1000.0, Reader.GetDouble(7), 6);
                        _Output.WriteLine($"{Index + 1}: {Reader.GetDouble(1):F7} {Reader.GetDouble(2):F7}  {Reader.GetDouble(6):F1} BCY  {Reader.GetDouble(7):F0} mm");
                    }

                    Assert.False(Reader.Read());
                }
            }
            finally
            {
                TempFile.DeleteIfExists(ControlPath);
            }
        }

        [Fact]
        public void TheShop2_PlanesCloserToTheDesign_AndStepsFollowTheHauls
            (
            )
        {
            ProjectDocument Project = ImportHandoffProjectFactory.CreateTheShop2Project();
            HaulData Shared = SharedHaulPlans.Get(Project, new HaulSettings());
            // The shared plan is used by other tests, so the planing goes on a wrapper of its own.
            HaulData Data = new HaulData { Payload = Shared.Payload };
            HaulSettings Settings = new HaulSettings();
            Assert.False(LandplaneService.IsCurrent(Data, Settings));
            Data.Landplane = LandplaneService.Simulate(Project, Data, Settings);
            Assert.True(LandplaneService.IsCurrent(Data, Settings));
            Project.HaulData = Data;

            LandplaneResult Plane = Data.Landplane!;
            _Output.WriteLine($"{Plane.CloseShareBefore:P1} -> " + string.Join(", ", Plane.Passes.Select(Pass => $"{Pass.Direction} {Pass.CloseShare:P1}")));
            Assert.Equal("E-W", Plane.Passes[^1].Direction);
            Assert.True(Plane.Passes[^1].CloseShare > Plane.CloseShareBefore + 0.05);

            int Hauls = Data.Payload.OrderedPasses.Count;
            Assert.Equal(Hauls + 4, Data.RouteStepCount);
            Assert.Equal($"{Hauls}/{Hauls}", Data.StepLabel(Hauls - 1));
            Assert.Equal("Plane 1/4", Data.StepLabel(Hauls));
            Assert.Equal("Plane 4/4", Data.StepLabel(Hauls + 3));
            Assert.Null(Data.LandplanePassAt(Hauls - 1));
            Assert.Empty(Data.GuidanceAtStep(Hauls));
            Assert.Equal(Hauls, Data.PassesShownAtStep(Hauls - 1).Count);
            Assert.Equal(Hauls + 1, Data.PassesShownAtStep(Hauls).Count);
            Assert.Equal(Hauls + 4, Data.PassesShownAtStep(Hauls + 3).Count);
            Assert.EndsWith($" route {Hauls}.tif", HaulSurfaceExport.SuggestFileName(Project, Hauls - 1, ".tif"));
            Assert.EndsWith(" landplane 4.tif", HaulSurfaceExport.SuggestFileName(Project, Hauls + 3, ".tif"));

            foreach (FillSpot Spot in Plane.FillFirst)
                _Output.WriteLine($"{Spot.X - Data.Grid.MinX:F1} {Spot.Y - Data.Grid.MinY:F1} m  {Spot.Yards:F1} yd  {Spot.DepthM * 1000.0:F0} mm  radius {Spot.RadiusM:F1} m");
            Assert.InRange(Plane.FillFirst.Count, 3, 12);
            Assert.InRange(Plane.FillFirst[0].Yards, 85.0, 105.0);
            Assert.InRange(Plane.FillFirst[0].DepthM, 0.50, 0.58);
            Assert.Empty(Data.FillSpotsAtStep(Hauls - 2));
            Assert.Equal(Plane.FillFirst.Count, Data.FillSpotsAtStep(Hauls - 1).Count);

            string Picture = Environment.GetEnvironmentVariable("AGGRADE_LANDPLANE_PNG") ?? string.Empty;
            if (Picture.Length > 0)
                File.WriteAllBytes(Picture, HaulScrubFrameBuilder.BuildFramePng(Data, Hauls + 3));

            byte[] Haul = HaulScrubFrameBuilder.BuildFramePng(Data, Hauls - 1);
            byte[] Planed = HaulScrubFrameBuilder.BuildFramePng(Data, Hauls + 3);
            Assert.NotEmpty(Planed);
            Assert.NotEqual(Haul, Planed);

            Settings.LandplaneLengthFt = 40.0;
            Assert.False(LandplaneService.IsCurrent(Data, Settings));
            Settings.LandplaneLengthFt = 0.0;
            Assert.Null(LandplaneService.Simulate(Project, Data, Settings));
        }

        [Fact]
        public void RoadAndPad_AreDrivenOver
            (
            )
        {
            const double WELL_LAT = 36.446785025870263;
            const double WELL_LON = -90.724797781442405;
            ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area A.agd");
            HaulPlanTests.AddRoad(Project, 36.447216087278015, -90.724154982134152, 36.446804378084998, -90.725410012569654);
            Project.Features.AddWell(WELL_LAT, WELL_LON, 27.432);
            HaulSettings Settings = new HaulSettings { LeaveFieldFt = 100.0 };
            HaulData Data = HaulEngineService.Generate(Project, Settings);
            LandplaneResult Plane = LandplaneService.Simulate(Project, Data, Settings)!;
            UTM.UTMCoordinate Well = UTM.FromLatLon(WELL_LAT, WELL_LON);
            UTM.UTMCoordinate Start = UTM.FromLatLon(36.447216087278015, -90.724154982134152);
            UTM.UTMCoordinate End = UTM.FromLatLon(36.446804378084998, -90.725410012569654);
            HashSet<int> Changed = Plane.Passes.SelectMany(Pass => Pass.Change.Cells).ToHashSet();
            Assert.True(Changed.Count > Data.Grid.Width * Data.Grid.Height / 4);

            // Well inside the pad top, and along the middle of the road.
            int Seen = 0;
            for (int Step = 0; Step <= 200; Step++)
            {
                double Share = Step / 200.0;
                double Turn = Share * 2.0 * Math.PI;
                Seen += Check(Well.Easting + (10.0 * Math.Cos(Turn)), Well.Northing + (10.0 * Math.Sin(Turn)));
                Seen += Check(Start.Easting + (Share * (End.Easting - Start.Easting)), Start.Northing + (Share * (End.Northing - Start.Northing)));
            }

            Assert.True(Seen > 200, Seen.ToString());

            int Check(double X, double Y)
            {
                int Col = (int)Math.Floor((X - Data.Grid.MinX) / Data.Grid.GridSizeM);
                int Row = (int)Math.Floor((Y - Data.Grid.MinY) / Data.Grid.GridSizeM);
                if (Row < 0 || Col < 0 || Row >= Data.Grid.Height || Col >= Data.Grid.Width || !Data.Grid.Valid[Row, Col])
                    return 0;

                Assert.DoesNotContain((Row * Data.Grid.Width) + Col, Changed);
                return 1;
            }
        }

        /// <summary>
        /// Makes a square field whose design is dead flat.
        /// </summary>
        /// <param name="Height">Rows.</param>
        /// <param name="Width">Columns.</param>
        /// <param name="Above">Height above the design in metres, by row and column.</param>
        /// <returns>The field.</returns>
        private static HaulGrid Flat
            (
            int Height,
            int Width,
            Func<int, int, double> Above
            )
        {
            double[,] Existing = new double[Height, Width];
            bool[,] Valid = new bool[Height, Width];
            for (int Row = 0; Row < Height; Row++)
            {
                for (int Col = 0; Col < Width; Col++)
                {
                    Existing[Row, Col] = Above(Row, Col);
                    Valid[Row, Col] = true;
                }
            }

            return new HaulGrid(CELL_M, Width, Height, 0.0, 0.0, 15, true, Existing, new double[Height, Width], Valid);
        }
    }
}
