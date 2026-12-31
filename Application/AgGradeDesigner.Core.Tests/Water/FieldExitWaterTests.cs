using System.Globalization;

using AgGradeDesigner.Core.Export;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Tests.Haul;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Core.Water;

namespace AgGradeDesigner.Core.Tests.Water
{
    /// <summary>
    /// Checks that water only leaves at the field exits, where an opening is suggested, and which ditches are.
    /// </summary>
    public sealed class FieldExitWaterTests
    {
        private const int SIZE = 160;
        private readonly Xunit.Abstractions.ITestOutputHelper _Output;

        public FieldExitWaterTests
            (
            Xunit.Abstractions.ITestOutputHelper Output
            )
        {
            _Output = Output;
        }

        private const double WEST = 500000.0;
        private const double NORTH = 4500000.0;

        /// <summary>
        /// A field that falls to the west drains with no exits marked, or with one in the west. One in the east lets nothing out.
        /// </summary>
        [Fact]
        public void Edge_HoldsWater_ExceptAtTheExits
            (
            )
        {
            float Slope(int Row, int Col) => 10.0f + (Col * 0.005f);
            Assert.Equal(0.0, Water(Slope), 1e-6);
            Assert.Equal(0.0, Water(Slope, Exit((-2.0, 0.0), (-2.0, SIZE))), 1e-6);
            double Held = Water(Slope, Exit((SIZE + 2.0, 80.0)));
            Assert.True(Held > 400.0, Held.ToString());
            // The west edge is level, so one opening lets out all the water there is against it.
            Assert.Equal(0.0, Water(Slope, Exit((-2.0, 80.0))), 1e-6);
        }

        /// <summary>
        /// A current exit is gone when a road is built over it. The pipe of the final exit works from then on, wherever it is.
        /// </summary>
        [Fact]
        public void Road_ClosesTheCurrentExit_AndOpensThePipe
            (
            )
        {
            float Bare(int Row, int Col) => 10.0f + (Col * 0.005f);
            float Built(int Row, int Col) => Col < 8 ? 11.0f : Bare(Row, Col);
            FieldExitLine Today = new FieldExitLine([At(-1.0, 80.0)], 0.3);
            FinalExitPipe Pipe = new FinalExitPipe(At(4.0, 40.0), [At(9.5, 40.0)], 0.3);
            double Standing(Func<int, int, float> Now, params FinalExitPipe[] Pipes)
            {
                HaulGrid Ground = new HaulGrid(1.0, SIZE, SIZE, WEST, NORTH - SIZE, 15, true, Heights(Now), Heights(Built), Everywhere());
                return PondingAnalysisEngine.Compute(
                    WaterElevationGridBuilder.TryBuildFromLeveledHaulGrid(Ground, null, new FieldExits([Today], Pipes))!,
                    new WaterSettings(),
                    WaterBasisSurfaceKind.HaulCutFill,
                    RouteScrubIndex: 0).Ponds.VolumeM3;
            }

            Assert.Equal(0.0, Standing(Bare), 1e-6);
            Assert.True(Standing(Built) > 400.0, Standing(Built).ToString());
            Assert.True(Standing(Built, Pipe) < 1.0, Standing(Built, Pipe).ToString());

            // Nothing else has to be marked. Where there is no berm, the finished field is held by the high ground outside.
            HaulGrid Finished = new HaulGrid(1.0, SIZE, SIZE, WEST, NORTH - SIZE, 15, true, Heights(Bare), Heights(Bare), Everywhere());
            double Held(params (double X, double Y)[] Mouth) => PondingAnalysisEngine.Compute(
                WaterElevationGridBuilder.TryBuildFromLeveledHaulGrid(Finished, null, new FieldExits([], [new FinalExitPipe(Mouth[0], Mouth, 0.3)]))!,
                new WaterSettings(),
                WaterBasisSurfaceKind.Proposed,
                RouteScrubIndex: null).Ponds.VolumeM3;
            Assert.True(Held(At(150.0, 80.0)) > 400.0);
            Assert.True(Held(At(1.0, 80.0)) < 1.0);

            // The strip between a berm and the field edge is outside the berm, so its water runs off. A cut-off half of the field keeps its water.
            double Outside(double BermCol)
            {
                float Low(int Row, int Col) => Math.Abs(Col - BermCol) < 3 ? 12.0f : Bare(Row, Col);
                HaulGrid Bermed = new HaulGrid(1.0, SIZE, SIZE, WEST, NORTH - SIZE, 15, true, Heights(Low), Heights(Low), Everywhere());
                FieldExits Exits = new FieldExits([], [new FinalExitPipe(At(BermCol, 80.0), [At(BermCol + 5.0, 80.0)], 0.3)], [[At(BermCol, -5.0), At(BermCol, SIZE + 5.0)]]);
                return PondingAnalysisEngine.Compute(
                    WaterElevationGridBuilder.TryBuildFromLeveledHaulGrid(Bermed, null, Exits)!, new WaterSettings(), WaterBasisSurfaceKind.Proposed, RouteScrubIndex: null).Ponds.VolumeM3;
            }

            Assert.True(Outside(9.0) < 1.0, Outside(9.0).ToString());
            Assert.True(Outside(80.0) > 100.0, Outside(80.0).ToString());

            // The last cells of a road at the field edge are often not built up. Water does not run round the end of the berm there.
            float Short(int Row, int Col) => Math.Abs(Col - 9) < 3 && Row > 1 ? 12.0f : 10.0f - (Col * 0.002f);
            HaulGrid Ended = new HaulGrid(1.0, SIZE, SIZE, WEST, NORTH - SIZE, 15, true, Heights(Short), Heights(Short), Everywhere());
            FieldDrainage Water = new FieldDrainage(WaterElevationGridBuilder.TryBuildFromLeveledHaulGrid(
                Ended, null, new FieldExits([], [new FinalExitPipe(At(9.0, 80.0), [At(14.0, 80.0)], 0.3)], [[At(9.0, -5.0), At(9.0, SIZE + 5.0)]]))!);
            Assert.All(Enumerable.Range(0, SIZE), Row => Assert.Equal(12.0, Water.Ground[(Row * SIZE) + 9], 1e-6));
            Assert.True(Water.Drains[80 * SIZE]);
            Assert.False(Water.Drains[(80 * SIZE) + SIZE - 1]);

            // Before the road is there, the pipe is not either: a hollow at its mouth keeps its water.
            float Hollow(int Row, int Col) => Bare(Row, Col) - (Math.Abs(Row - 40) < 5 && Math.Abs(Col - 14) < 6 ? 0.3f : 0.0f);
            Assert.Equal(Standing(Hollow), Standing(Hollow, Pipe), 1e-6);
            Assert.True(Standing(Hollow) > 1.0);
        }

        /// <summary>
        /// The best place for an opening is the lowest place on the edge that the water stands against.
        /// </summary>
        [Fact]
        public void Opening_IsSuggestedAtTheLowestPlace
            (
            )
        {
            float Corner(int Row, int Col) => 10.0f + (Col * 0.004f) + (Math.Abs(Row - 100) * 0.002f);
            WaterElevationGridBuilder.ElevationGrid Grid = CreateGrid(Corner, Exit((SIZE + 2.0, 20.0)));
            FieldOpening Best = FieldOpening.Find(Grid, new WaterSettings())[0];
            double Held = Water(Corner, Exit((SIZE + 2.0, 20.0)));
            (double Latitude, double Longitude) = Grid.ToLatLon(100, 0);
            Assert.Equal(Latitude, Best.Latitude, 1e-9);
            Assert.Equal(Longitude, Best.Longitude, 1e-9);
            Assert.True(Best.ReleasedM3 > 0.9 * Held, $"{Best.ReleasedM3} of {Held}");
            Assert.Empty(FieldOpening.Find(CreateGrid(Corner), new WaterSettings()));
        }

        /// <summary>
        /// A hollow in the middle gets a straight ditch to the exit, no deeper than a foot, that goes round nothing it may not cross.
        /// </summary>
        [Fact]
        public void Ditch_RunsFromTheHollowToTheExit
            (
            )
        {
            // The hollow is a hand deep, on ground that falls gently to the west.
            float Hollow(int Row, int Col) => 10.0f + (Col * 0.001f) - (Math.Abs(Row - 80) < 20 && Math.Abs(Col - 90) < 20 ? 0.15f : 0.0f);
            WaterElevationGridBuilder.ElevationGrid Grid = CreateGrid(Hollow, Exit((-2.0, 10.0), (-2.0, 150.0)));
            DrainPlan Plan = new DitchPlanner(Grid, new bool[SIZE * SIZE], 0.02, 2.59).Plan(7, null, CancellationToken.None);
            Assert.Equal(7, Plan.HaulsDone);
            DrainDitch First = Plan.Ditches[0];
            Assert.True(First.ReleasedM3 > 0.8 * Plan.BeforeM3, $"{First.ReleasedM3} of {Plan.BeforeM3}");
            Assert.InRange(First.DeepestM, 0.1, 0.4);
            Assert.InRange(First.LengthM, 60.0, 130.0);
            Assert.True(First.CutM3 > 5.0);
            // It ends at the west edge.
            Assert.True(First.Path[^1].Longitude < First.Path[0].Longitude);
            Assert.Equal(Grid.ToLatLon(80, 0).Longitude, First.Path[^1].Longitude, 2e-5);

            // A road all the way across the west leaves no straight way to the exit.
            bool[] Road = Enumerable.Range(0, SIZE * SIZE).Select(Cell => Cell % SIZE is 30 or 31).ToArray();
            DrainPlan Shut = new DitchPlanner(Grid, Road, 0.02, 2.59).Plan(7, null, CancellationToken.None);
            Assert.Empty(Shut.Ditches);
            Assert.True(Shut.NoRouteM3 > 0.8 * Shut.BeforeM3, $"{Shut.NoRouteM3} of {Shut.BeforeM3}");

            // Water that no marked exit can take gets a suggestion for a new one, on this side of the road.
            NewExit Suggested = Assert.Single(Shut.NewExits);
            Assert.True(Suggested.LeftM3 < 0.3 * Shut.BeforeM3, $"{Suggested.LeftM3} of {Shut.BeforeM3}");
            Assert.True(Suggested.At.Longitude > Grid.ToLatLon(80, 31).Longitude);

            // With a gap at one end of the road the ditch goes round through it.
            bool[] Gap = Road.Select((IsRoad, Cell) => IsRoad && Cell / SIZE < 130).ToArray();
            DrainDitch Round = new DitchPlanner(Grid, Gap, 0.02, 2.59).Plan(7, null, CancellationToken.None).Ditches[0];
            Assert.True(Round.ReleasedM3 > 0.6 * Plan.BeforeM3, $"{Round.ReleasedM3} of {Plan.BeforeM3}");
            Assert.InRange(Round.DeepestM, 0.1, 0.46);

            // Its places follow the route, bends included, and the bottom always falls.
            Assert.All(Round.Path, Bend => Assert.Contains(Round.Profile, Place =>
                Math.Abs(Place.Latitude - Bend.Latitude) < 1e-9 && Math.Abs(Place.Longitude - Bend.Longitude) < 1e-9));
            Assert.Equal(Round.LengthM, Round.Profile[^1].AtM, 0.01);
            foreach ((DitchPoint Before, DitchPoint After) in Round.Profile.Zip(Round.Profile.Skip(1)))
            {
                Assert.InRange(After.AtM - Before.AtM, 0.01, 1.53);
                Assert.True(After.BottomM < Before.BottomM);
            }

            Assert.InRange(Round.Profile.Max(Place => Place.DepthM), Round.DeepestM - 0.02, Round.DeepestM + 1e-6);

            string File = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + DitchCsvExporter.FILE_EXTENSION);
            try
            {
                DrainPlan Two = Plan with { Ditches = [First, Round] };
                DitchCsvExporter.Export(File, Two, DisplayUnitSystem.Imperial);
                string[] Lines = System.IO.File.ReadAllLines(File);
                Assert.Equal("Ditch,Point,Latitude,Longitude,Depth (ft),Bottom elevation (ft),Distance (ft)", Lines[0]);
                Assert.Equal(1 + First.Profile.Count + Round.Profile.Count, Lines.Length);
                string[] Last = Lines[^1].Split(',');
                Assert.Equal("2", Last[0]);
                Assert.Equal(Round.Profile.Count.ToString(), Last[1]);
                Assert.Equal(Round.Path[^1].Latitude, double.Parse(Last[2], CultureInfo.InvariantCulture), 1e-8);
                Assert.Equal(Round.Profile[^1].DepthM / 0.3048, double.Parse(Last[4], CultureInfo.InvariantCulture), 0.0051);
            }
            finally
            {
                System.IO.File.Delete(File);
            }
        }

        /// <summary>
        /// A road that cuts the corner of the field runs some way inside the exit. The pipe still goes under it.
        /// </summary>
        [Fact]
        public void Pipe_GoesUnderARoadThatCutsTheCorner
            (
            )
        {
            FeatureVertex Place(double Col, double Row)
            {
                UTM.ToLatLon(15, true, WEST + Col, NORTH - Row, out double Latitude, out double Longitude);
                return new FeatureVertex(Latitude, Longitude);
            }

            FieldFeatureSet Features = new FieldFeatureSet();
            Features.AddRoad([Place(10.0, 0.0), Place(10.0, 160.0)], 4.3, 0.3, 3.0);
            Features.AddExit([Place(0.5, 80.0)], [Place(0.5, 80.0)], 0.3048, "Final exit", IsFinal: true);
            FinalExitPipe Pipe = Assert.Single(FieldExits.FromFeatures(Features).Pipes);
            Assert.Equal(WEST + 10.0, Pipe.Under.X, 0.1);
            Assert.InRange(Assert.Single(Pipe.Mouths).X, WEST + 12.0, WEST + 17.0);
        }

        /// <summary>
        /// A ditch may cross where a road is still to be built, but not the finished road. With a pipe under it, the ditch ends at the pipe.
        /// </summary>
        [Fact]
        public void Road_StopsADitch_OnlyWhereItIsBuilt
            (
            )
        {
            // The road runs from north to south, 30 m in from the west edge, and is 1 ft high when it is done.
            float Bare(int Row, int Col) => 10.0f + (Col * 0.001f) - (Math.Abs(Row - 80) < 20 && Math.Abs(Col - 110) < 20 ? 0.15f : 0.0f);
            float Built(int Row, int Col) => Bare(Row, Col) + (Math.Abs(Col - 30) < 3 ? 0.3f : 0.0f);
            FieldExitLine West = Exit((-2.0, 10.0), (-2.0, 150.0));
            WaterElevationGridBuilder.ElevationGrid Before = CreateGrid(Bare, West);
            WaterElevationGridBuilder.ElevationGrid After = CreateGrid(Built, West);
            HaulGrid Ground = new HaulGrid(1.0, SIZE, SIZE, WEST, NORTH - SIZE, 15, true, Heights(Bare), Heights(Built), Everywhere());
            ProjectDocument Project = new ProjectDocument { HaulData = new HaulData { Payload = new HaulPersistedPayload { Grid = Ground } } };
            FeatureVertex Place(double Col, double Row)
            {
                UTM.ToLatLon(15, true, WEST + Col, NORTH - Row, out double Latitude, out double Longitude);
                return new FeatureVertex(Latitude, Longitude);
            }

            Project.Features.AddRoad([Place(30.5, -5.0), Place(30.5, 165.0)], 4.0, 0.3, 3.0);
            DrainPlan Plan(WaterElevationGridBuilder.ElevationGrid Grid) =>
                new DitchPlanner(Grid, DitchObstacles.Find(Grid, Project, 1), 0.02, 2.59).Plan(1, null, CancellationToken.None);
            Assert.NotEmpty(Plan(Before).Ditches);
            Assert.Empty(Plan(After).Ditches);

            // Half built and 2 ft high, it is cut through where the ditch crosses it. The same bank where no road goes stops the ditch.
            float Bank(int Row, int Col) => Bare(Row, Col) + (Math.Abs(Col - 30) < 3 ? 0.6f : 0.0f);
            WaterElevationGridBuilder.ElevationGrid Half = CreateGrid(Bank, West);
            bool[] Open = new bool[SIZE * SIZE];
            DrainDitch Through = new DitchPlanner(Half, Open, 0.02, 2.59, DitchObstacles.FindRoads(Half, Project)).Plan(1, null, CancellationToken.None).Ditches[0];
            Assert.InRange(Through.RoadCutM, 3.0, 15.0);
            Assert.InRange(Through.DeepestM, 0.0, 0.46);
            Assert.Empty(new DitchPlanner(Half, Open, 0.02, 2.59).Plan(1, null, CancellationToken.None).Ditches);

            FinalExitPipe Pipe = new FinalExitPipe(At(30.0, 80.0), [At(35.0, 80.0)], 0.3048);
            DrainPlan ToPipe = Plan(CreateGrid(Built, new FieldExits([West], [Pipe])));
            Assert.NotEmpty(ToPipe.Ditches);
            Assert.InRange(ToPipe.Ditches[0].Path[^1].Longitude, Place(32.0, 80.0).Longitude, Place(38.0, 80.0).Longitude);
        }

        /// <summary>
        /// The pipe of the final exit goes a set depth below the finished field, on the field side of the road, and falls to the outside.
        /// </summary>
        [Fact]
        public void Pipe_IsLaidBelowTheFinishedField
            (
            )
        {
            ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
            FieldEdgeLine Edge = FieldEdgeLine.ForProject(Project)!;
            (double Latitude, double Longitude)[] Bins = Project.DesignGrid!.Bins.Where(Bin => Bin.Valid)
                .Select(Bin =>
                {
                    UTM.ToLatLon(
                        Project.DesignGrid.UtmZone,
                        Project.DesignGrid.UtmNorth,
                        Project.DesignGrid.OriginEastingM + (Bin.X * Project.DesignGrid.BinSizeM),
                        Project.DesignGrid.OriginNorthingM + (Bin.Y * Project.DesignGrid.BinSizeM),
                        out double Latitude,
                        out double Longitude);
                    return (Latitude, Longitude);
                }).ToArray();
            double West = Bins.Min(Bin => Bin.Longitude);
            double South = Bins.Min(Bin => Bin.Latitude);
            double North = Bins.Max(Bin => Bin.Latitude);
            FeatureVertex On = Edge.Snap((South + North) / 2.0, West);
            FieldExitFeature Final = Project.Features.AddExit([On], [On], 0.3048, "Final exit", IsFinal: true);

            PipeLevels Bare = PipeLevels.Find(Project, Final)!;
            Assert.Equal(Bare.FieldM - 0.3048, Bare.InletM, 1e-9);
            Assert.Null(Bare.OutletM);

            double InDeg = 4.0 / FieldConstants.METRES_PER_DEGREE_LAT / Math.Cos(South * Math.PI / 180.0);
            double Room = (North - South) * 0.15;
            Project.Features.AddRoad([new FeatureVertex(South + Room, On.Longitude + InDeg), new FeatureVertex(North - Room, On.Longitude + InDeg)], 5.0, 0.3048, 3.0, "Berm");
            Project.FinishedGround = FinishedGround.Build(Project);
            Assert.Null(Project.FinishedGround.Problem);
            PipeLevels Levels = PipeLevels.Find(Project, Final)!;
            _Output.WriteLine(Levels.ToString());
            Assert.Equal(Levels.FieldM - 0.3048, Levels.InletM, 1e-9);
            Assert.InRange(Levels.LengthM!.Value, 9.0, 11.0);
            Assert.Equal(Levels.LengthM.Value * PipeLevels.FALL, Levels.InletM - Levels.OutletM!.Value, 1e-9);
            Assert.InRange(Levels.RoadTopM!.Value - Levels.FieldM, 0.15, 0.6);
        }

        /// <summary>
        /// The haul is planned with the exits of the project, and the plan remembers them.
        /// </summary>
        [Fact]
        public void Haul_IsPlannedWithTheExits
            (
            )
        {
            ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
            FieldEdgeLine Edge = FieldEdgeLine.ForProject(Project)!;
            (double Latitude, double Longitude) = FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid)![0];
            FeatureVertex On = Edge.Snap(Latitude, Longitude);
            Project.Features.AddExit([On], [On], 0.3048);
            FieldExits Exits = FieldExits.FromFeatures(Project.Features);
            HaulData Data = HaulEngineService.Generate(Project, Project.HaulSettings);
            Assert.True(Data.IsValid);
            Assert.True(Data.Payload.IsPlannedWith(Exits));
            Assert.False(Data.Payload.IsPlannedWith(FieldExits.None));
            Assert.True(HaulDataSerializer.DeserializePayload(HaulDataSerializer.SerializePayload(Data.Payload))!.IsPlannedWith(Exits));

            Project.HaulData = Data;
            DrainPlan Plan = DrainPlan.Make(Project, 40);
            Assert.Equal(40, Plan.HaulsDone);
            Assert.True(Plan.BeforeM3 >= Plan.Ditches.Sum(Ditch => Ditch.ReleasedM3));
        }

        /// <summary>Heights for a haul grid, whose rows start in the south.</summary>
        private static double[,] Heights
            (
            Func<int, int, float> Elevation
            )
        {
            double[,] Height = new double[SIZE, SIZE];
            for (int Row = 0; Row < SIZE; Row++)
            {
                for (int Col = 0; Col < SIZE; Col++)
                    Height[SIZE - 1 - Row, Col] = Elevation(Row, Col);
            }

            return Height;
        }

        private static bool[,] Everywhere
            (
            )
        {
            bool[,] Valid = new bool[SIZE, SIZE];
            for (int Cell = 0; Cell < SIZE * SIZE; Cell++)
                Valid[Cell / SIZE, Cell % SIZE] = true;
            return Valid;
        }

        private static (double X, double Y) At
            (
            double Col,
            double Row
            )
        {
            return (WEST + Col, NORTH - Row);
        }

        private static FieldExitLine Exit
            (
            params (double Col, double Row)[] Places
            )
        {
            return new FieldExitLine(Places.Select(Place => At(Place.Col, Place.Row)).ToList(), 0.3048);
        }

        private static WaterElevationGridBuilder.ElevationGrid CreateGrid
            (
            Func<int, int, float> Elevation,
            params FieldExitLine[] Exits
            )
        {
            return CreateGrid(Elevation, new FieldExits(Exits));
        }

        private static WaterElevationGridBuilder.ElevationGrid CreateGrid
            (
            Func<int, int, float> Elevation,
            FieldExits Exits
            )
        {
            float[,] Dem = new float[SIZE, SIZE];
            for (int Row = 0; Row < SIZE; Row++)
            {
                for (int Col = 0; Col < SIZE; Col++)
                    Dem[Row, Col] = Elevation(Row, Col);
            }

            UTM.ToLatLon(15, true, WEST, NORTH - SIZE, out double South, out double West);
            UTM.ToLatLon(15, true, WEST + SIZE, NORTH, out double North, out double East);
            return new WaterElevationGridBuilder.ElevationGrid
            {
                Dem = Dem,
                Rows = SIZE,
                Cols = SIZE,
                CellSizeM = 1.0,
                CornerM = (WEST, NORTH),
                Exits = Exits,
                MinLat = South,
                MaxLat = North,
                MinLon = West,
                MaxLon = East,
            };
        }

        private static double Water
            (
            Func<int, int, float> Elevation,
            params FieldExitLine[] Exits
            )
        {
            return PondingAnalysisEngine.Compute(CreateGrid(Elevation, Exits), new WaterSettings(), WaterBasisSurfaceKind.Existing, RouteScrubIndex: null).Ponds.VolumeM3;
        }
    }
}
