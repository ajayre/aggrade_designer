using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.ViewModels;

namespace AgGradeDesigner.Core.Tests.Slices
{
    /// <summary>
    /// Tests for slice lines and the cross sections cut along them.
    /// </summary>
    public sealed class SliceTests
    {
        private const int ZONE = 15;
        private const double WEST = 704000.0;
        private const double SOUTH = 4000000.0;
        private const int COLS = 100;
        private const int ROWS = 60;
        private const double CELL_M = 2.0;
        private const double BASE_M = 30.0;
        private const double FALL_EAST = 0.01;
        private const double CUT_M = 0.25;

        /// <summary>
        /// New lines go through the middle and reach both sides of the field.
        /// </summary>
        [Fact]
        public void ThroughMiddle_CrossesTheWholeField
            (
            )
        {
            IReadOnlyList<(double Lat, double Lon)> Ring = SliceGeometry.BoundaryOf(MakeProject())!;
            SliceGeometry Field = new SliceGeometry(Ring);

            SliceEnds North = Field.ThroughMiddle(SliceKind.NorthSouth);
            Assert.Equal(North.StartLongitude, North.EndLongitude, 12);
            Assert.Equal(Ring.Min(Point => Point.Lat), North.StartLatitude, 9);
            Assert.Equal(Ring.Max(Point => Point.Lat), North.EndLatitude, 9);

            SliceEnds East = Field.ThroughMiddle(SliceKind.EastWest);
            Assert.Equal(East.StartLatitude, East.EndLatitude, 12);
            Assert.Equal(Ring.Min(Point => Point.Lon), East.StartLongitude, 9);
            Assert.Equal(Ring.Max(Point => Point.Lon), East.EndLongitude, 9);
        }

        /// <summary>
        /// A short line is extended, whichever end was clicked first, and one that misses the field is refused.
        /// </summary>
        [Fact]
        public void TryThrough_ExtendsAShortLine
            (
            )
        {
            SliceGeometry Field = Geometry();
            (double Latitude, double Longitude) A = Field.ToLatLon(-5.0, -5.0);
            (double Latitude, double Longitude) B = Field.ToLatLon(5.0, 5.0);

            Assert.True(Field.TryThrough(A.Latitude, A.Longitude, B.Latitude, B.Longitude, out SliceEnds Ends));
            Assert.True(Field.TryThrough(B.Latitude, B.Longitude, A.Latitude, A.Longitude, out SliceEnds Back));
            Assert.Equal(45.0, SliceGeometry.BearingDeg(Ends), 3);
            Assert.Equal(Ends.StartLongitude, Back.StartLongitude, 9);
            (double X, double Y) Start = Field.ToMetres(Ends.StartLatitude, Ends.StartLongitude);
            (double X, double Y) End = Field.ToMetres(Ends.EndLatitude, Ends.EndLongitude);
            Assert.True(Start.X < -70.0 && End.X > 70.0);

            Assert.False(Field.TryThrough(A.Latitude, A.Longitude, A.Latitude, A.Longitude, out _));
            (double Latitude, double Longitude) FarA = Field.ToLatLon(-5.0, 500.0);
            (double Latitude, double Longitude) FarB = Field.ToLatLon(5.0, 500.0);
            Assert.False(Field.TryThrough(FarA.Latitude, FarA.Longitude, FarB.Latitude, FarB.Longitude, out _));
        }

        /// <summary>
        /// A dragged line keeps its direction, and stops at the edge of the field.
        /// </summary>
        [Fact]
        public void MoveSideways_KeepsTheDirectionAndStaysOnTheField
            (
            )
        {
            SliceGeometry Field = Geometry();
            SliceEnds Middle = Field.ThroughMiddle(SliceKind.NorthSouth);
            double Sideways = Field.SidewaysDistance(Middle, 0.0, 0.0, 30.0, 12.0);

            SliceEnds Moved = Field.MoveSideways(Middle, Sideways);
            Assert.Equal(30.0, Field.ToMetres(Moved.StartLatitude, Moved.StartLongitude).X, 6);
            Assert.Equal(Moved.StartLongitude, Moved.EndLongitude, 12);

            SliceEnds Stopped = Field.MoveSideways(Middle, Field.SidewaysDistance(Middle, 0.0, 0.0, 5000.0, 0.0));
            Assert.InRange(Field.ToMetres(Stopped.StartLatitude, Stopped.StartLongitude).X, 95.0, 101.0);
        }

        /// <summary>
        /// A slice through a design shows both surfaces, west on the left, in true distance.
        /// </summary>
        [Fact]
        public void Cut_ReadsOriginalAndProposed
            (
            )
        {
            ProjectDocument Project = MakeProject();
            IReadOnlyList<(double Lat, double Lon)> Ring = SliceGeometry.BoundaryOf(Project)!;
            SliceGround Ground = SliceGround.FromDesign(Project.DesignGrid!, Ring);

            SliceProfile Profile = Ground.Cut(new SliceGeometry(Ring).ThroughMiddle(SliceKind.EastWest))!;

            Assert.Equal("W", Profile.StartLabel);
            Assert.Equal("E", Profile.EndLabel);
            Assert.InRange(Profile.LengthM, 195.0, 203.0);
            Assert.Null(Profile.CurrentM);
            int Middle = Profile.DistanceM.Length / 2;
            Assert.Equal(BASE_M - (FALL_EAST * COLS * CELL_M * 0.5), Profile.OriginalM[Middle], 1);
            Assert.True(Profile.OriginalM[2] > Profile.OriginalM[^3]);
            for (int Index = 0; Index < Profile.DistanceM.Length; Index++)
                Assert.Equal(CUT_M, Profile.OriginalM[Index] - Profile.ProposedM![Index], 6);
        }

        /// <summary>
        /// A field with far-apart heights has no gaps in its cross section.
        /// </summary>
        [Fact]
        public void Cut_BridgesACoarseSurvey
            (
            )
        {
            ProjectDocument Project = MakeProject(EveryNth: 5);
            IReadOnlyList<(double Lat, double Lon)> Ring = SliceGeometry.BoundaryOf(Project)!;
            SliceEnds Ends = new SliceGeometry(Ring).ThroughMiddle(SliceKind.EastWest);
            foreach (SliceGround Ground in new[]
            {
                SliceGround.FromDesign(Project.DesignGrid!, Ring),
                SliceGround.FromSurvey(Project.Survey!, Ring)
            })
            {
                SliceProfile Profile = Ground.Cut(Ends)!;
                Assert.DoesNotContain(Profile.OriginalM, double.IsNaN);
                Assert.Equal(BASE_M - (FALL_EAST * COLS * CELL_M * 0.5), Profile.OriginalM[Profile.OriginalM.Length / 2], 1);
            }
        }

        /// <summary>
        /// The haul cross section shows the ground after the hauls already driven, and leaves the original alone.
        /// </summary>
        [Fact]
        public void Cut_ShowsTheGroundAfterAHaul
            (
            )
        {
            ProjectDocument Project = MakeProject();
            IReadOnlyList<(double Lat, double Lon)> Ring = SliceGeometry.BoundaryOf(Project)!;
            HaulData Data = MakeHaul();
            SliceEnds Ends = new SliceGeometry(Ring).ThroughMiddle(SliceKind.EastWest);

            SliceProfile Before = SliceGround.FromHaul(Data.Grid, Data.PassesShownAtStep(0)).Cut(Ends)!;
            SliceProfile After = SliceGround.FromHaul(Data.Grid, Data.PassesShownAtStep(1)).Cut(Ends)!;

            int Middle = Before.DistanceM.Length / 2;
            Assert.Equal(Before.OriginalM[Middle], Before.CurrentM![Middle], 9);
            Assert.Equal(Before.OriginalM[Middle], After.OriginalM[Middle], 9);
            Assert.Equal(CUT_M, After.OriginalM[Middle] - After.CurrentM![Middle], 5);
            Assert.Equal(After.CurrentM[Middle], After.ProposedM![Middle], 5);
        }

        /// <summary>
        /// Benchmarks show at their own height while they are turned on. Reference points show on the existing ground.
        /// </summary>
        [Fact]
        public void Cut_MarksBenchmarksAndReferencePoints
            (
            )
        {
            ProjectDocument Project = MakeProject();
            IReadOnlyList<(double Lat, double Lon)> Ring = SliceGeometry.BoundaryOf(Project)!;
            SliceGeometry Field = new SliceGeometry(Ring);
            SliceGround Ground = SliceGround.FromDesign(Project.DesignGrid!, Ring);
            SliceEnds Ends = Field.ThroughMiddle(SliceKind.EastWest);
            (double Latitude, double Longitude) Near = Field.ToLatLon(-40.0, 25.0);
            (double Latitude, double Longitude) Outside = Field.ToLatLon(-130.0, 0.0);
            (double Latitude, double Longitude) OnLine = Field.ToLatLon(50.0, 0.0);
            Project.Survey!.Benchmarks.Add(new Benchmark(Near.Latitude, Near.Longitude, "0BM1", 31.5));
            Project.Survey.Benchmarks.Add(new Benchmark(Outside.Latitude, Outside.Longitude, "0BM2", 30.2));
            Project.Features.AddReferencePoint(OnLine.Latitude, OnLine.Longitude, "Gate");

            SliceProfile Profile = Ground.Cut(Ends, SlicePlace.ShownOnMap(Project))!;

            Assert.Equal(new[] { "0BM1", "0BM2", "Gate" }, Profile.Marks.Select(Mark => Mark.Name));
            Assert.Equal(31.5, Profile.Marks[0].HeightM);
            Assert.InRange(Profile.Marks[0].DistanceM, 58.0, 63.0);
            Assert.InRange(Profile.Marks[0].OffLineM, 24.0, 26.0);
            Assert.Equal(0.0, Profile.Marks[1].DistanceM);
            Assert.InRange(Profile.Marks[1].OffLineM, 28.0, 32.0);
            Assert.False(Profile.Marks[2].IsBenchmark);
            Assert.InRange(Profile.Marks[2].HeightM, BASE_M - 1.55, BASE_M - 1.45);
            Assert.InRange(Profile.Marks[2].OffLineM, 0.0, 0.2);
            Assert.Equal(31.5, Profile.HeightRange().High);

            Project.ViewerState.Display.Benchmarks = false;
            Assert.Equal("Gate", Assert.Single(Ground.Cut(Ends, SlicePlace.ShownOnMap(Project))!.Marks).Name);
        }

        /// <summary>
        /// The locked axes are the same wherever a slice is dragged, and hold everything on it.
        /// </summary>
        [Fact]
        public void LockedAxes_DoNotChangeWhenTheSliceMoves
            (
            )
        {
            ProjectDocument Project = MakeProject();
            IReadOnlyList<(double Lat, double Lon)> Ring = SliceGeometry.BoundaryOf(Project)!;
            SliceGeometry Field = new SliceGeometry(Ring);
            SliceGround Ground = SliceGround.FromDesign(Project.DesignGrid!, Ring);
            (double Latitude, double Longitude) A = Field.ToLatLon(0.0, 0.0);
            (double Latitude, double Longitude) B = Field.ToLatLon(10.0, 10.0);
            Assert.True(Field.TryThrough(A.Latitude, A.Longitude, B.Latitude, B.Longitude, out SliceEnds Middle));

            SliceProfile First = Ground.Cut(Middle)!;
            SliceProfile Moved = Ground.Cut(Field.MoveSideways(Middle, 60.0))!;

            Assert.NotEqual(First.LengthM, Moved.LengthM, 0);
            Assert.NotEqual(First.HeightRange(), Moved.HeightRange());
            Assert.Equal(First.LineM, Moved.LineM, 1);
            Assert.Equal(First.LockedHeightRange().Low, Moved.LockedHeightRange().Low, 9);
            Assert.Equal(First.LockedHeightRange().High, Moved.LockedHeightRange().High, 9);
            Assert.Equal(GroundM(0), First.LockedHeightRange().High, 9);
            Assert.Equal(GroundM(COLS - 1) - CUT_M, First.LockedHeightRange().Low, 9);
            foreach (SliceProfile Profile in new[] { First, Moved })
                Assert.True(Profile.StartM >= 0.0 && Profile.StartM + Profile.LengthM <= Profile.LineM + 1e-6);
        }

        /// <summary>
        /// The axis lock is on for a new project, and the choice is saved even without slices.
        /// </summary>
        [Fact]
        public void SaveAndLoad_KeepsTheAxisLock
            (
            )
        {
            string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".agproject");
            try
            {
                ProjectDocument Project = MakeProject();
                AgDesignSerializer.Save(Project, Path);
                Assert.True(AgDesignSerializer.Load(Path).Slices.LockAxes);

                SliceEditSession Session = new SliceEditSession();
                SlicePaletteViewModel Panel = new SlicePaletteViewModel(() => Project, Session, () => 0, () => DisplayUnitSystem.Imperial, () => false);
                int Edits = 0;
                Session.Edited += () => Edits++;
                Panel.Reload();
                Assert.True(Panel.LockAxes);
                Assert.Equal(0, Edits);
                Panel.LockAxes = false;
                Assert.Equal(1, Edits);

                AgDesignSerializer.Save(Project, Path);
                Project = AgDesignSerializer.Load(Path);
                Assert.False(Project.Slices.LockAxes);
                Panel.LockAxes = true;
                Edits = 0;
                Panel.Reload();
                Assert.False(Panel.LockAxes);
                Assert.Equal(0, Edits);
            }
            finally
            {
                TempFile.DeleteIfExists(Path);
            }
        }

        /// <summary>
        /// Flipping swaps the ends, turns the ground and marks around, and stays with that slice when the project is saved.
        /// </summary>
        [Fact]
        public void Flip_ViewsTheSliceFromTheOtherSide
            (
            )
        {
            string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".agproject");
            try
            {
                ProjectDocument Project = MakeProject();
                Project.ViewerState.FieldContentView = FieldContentView.Proposed;
                UTM.ToLatLon(ZONE, true, WEST + 50.0, SOUTH + (ROWS * CELL_M * 0.5), out double Latitude, out double Longitude);
                Project.Survey!.Benchmarks.Add(new Benchmark(Latitude, Longitude, "BM", BASE_M));
                Project.ViewerState.Display.Benchmarks = true;
                SliceEditSession Session = new SliceEditSession();
                SlicePaletteViewModel Panel = new SlicePaletteViewModel(() => Project, Session, () => 0, () => DisplayUnitSystem.Imperial, () => false);
                Panel.Reload();
                Panel.SetOpen(true);
                Assert.False(Panel.FlipCommand.CanExecute(null));
                Panel.AddNorthSouthCommand.Execute(null);
                Panel.AddEastWestCommand.Execute(null);
                int Edits = 0;
                Session.Edited += () => Edits++;

                SliceProfile Before = Panel.Profile!;
                Assert.True(Panel.FlipCommand.CanExecute(null));
                Panel.FlipCommand.Execute(null);
                SliceProfile After = Panel.Profile!;
                Assert.Equal(1, Edits);
                Assert.Equal(("W", "E"), (Before.StartLabel, Before.EndLabel));
                Assert.Equal(("E", "W"), (After.StartLabel, After.EndLabel));
                Assert.Equal(Before.OriginalM.Reverse(), After.OriginalM);
                Assert.Equal(Before.ProposedM!.Reverse(), After.ProposedM!);
                Assert.Equal(0.0, After.DistanceM[0], 9);
                Assert.Equal(Before.LengthM, After.LengthM, 9);
                Assert.Equal(Before.LineM, Before.StartM + After.StartM + After.LengthM, 9);
                Assert.Equal(Before.LengthM, Assert.Single(Before.Marks).DistanceM + Assert.Single(After.Marks).DistanceM, 9);

                // Dragging keeps the side, and the other slice has its own.
                Session.BeginDrag();
                Session.DragSideways(6.0);
                Assert.Equal("E", Panel.Profile!.StartLabel);
                Panel.SelectedRow = Panel.Rows[0];
                Assert.Equal("S", Panel.Profile!.StartLabel);

                AgDesignSerializer.Save(Project, Path);
                Assert.Equal(new[] { false, true }, AgDesignSerializer.Load(Path).Slices.Lines.Select(Line => Line.IsFlipped));

                Panel.SelectedRow = Panel.Rows[1];
                Panel.FlipCommand.Execute(null);
                Assert.Equal("W", Panel.Profile!.StartLabel);
            }
            finally
            {
                TempFile.DeleteIfExists(Path);
            }
        }

        /// <summary>
        /// Two clicks make a line. Dragging it reports one edit, at the end.
        /// </summary>
        [Fact]
        public void Session_DrawsThenDrags
            (
            )
        {
            ProjectDocument Project = MakeProject();
            SliceGeometry Field = Geometry();
            SliceEditSession Session = new SliceEditSession();
            Session.Attach(Project.Slices, Field);
            Session.SetOpen(true);
            int Edits = 0;
            Session.Edited += () => Edits++;

            Session.BeginDrawing();
            (double Latitude, double Longitude) A = Field.ToLatLon(-10.0, 0.0);
            (double Latitude, double Longitude) B = Field.ToLatLon(10.0, 5.0);
            Assert.False(Session.PickPoint(A.Latitude, A.Longitude));
            Assert.False(Session.PickPoint(A.Latitude, A.Longitude));
            Assert.True(Session.PickPoint(B.Latitude, B.Longitude));
            Assert.False(Session.IsDrawing);
            Assert.Equal(SliceKind.Custom, Session.Selected!.Kind);
            Assert.Equal(1, Edits);

            SliceEnds Start = Session.Selected.Ends;
            Session.BeginDrag();
            Session.DragSideways(4.0);
            Session.DragSideways(8.0);
            Assert.Equal(1, Edits);
            Session.FinishDrag();
            Assert.Equal(2, Edits);
            Assert.Equal(Field.MoveSideways(Start, 8.0).StartLatitude, Session.Selected.Ends.StartLatitude, 12);

            Session.Remove(Session.Selected.Id);
            Assert.Null(Session.Selected);
        }

        /// <summary>
        /// Slice lines come back from a saved project.
        /// </summary>
        [Fact]
        public void SaveAndLoad_KeepsSlices
            (
            )
        {
            string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".agproject");
            try
            {
                ProjectDocument Project = MakeProject();
                SliceLine Line = Project.Slices.Add(SliceKind.Custom, new SliceEnds(36.1, -90.8, 36.2, -90.7));
                Line.Name = "Well & road";
                Project.Slices.Add(SliceKind.NorthSouth, new SliceEnds(36.1, -90.75, 36.2, -90.75));

                AgDesignSerializer.Save(Project, Path);
                ProjectDocument Loaded = AgDesignSerializer.Load(Path);

                Assert.Equal(2, Loaded.Slices.Lines.Count);
                Assert.Equal("Well & road", Loaded.Slices.Lines[0].Name);
                Assert.Equal(SliceKind.Custom, Loaded.Slices.Lines[0].Kind);
                Assert.Equal(Line.Ends, Loaded.Slices.Lines[0].Ends);
                Assert.Equal(SliceKind.NorthSouth, Loaded.Slices.Lines[1].Kind);
                Assert.Equal(3, Loaded.Slices.NextNumber);
            }
            finally
            {
                TempFile.DeleteIfExists(Path);
            }
        }

        /// <summary>
        /// The panel shows the surfaces of the view on screen, and the cross section follows the line.
        /// </summary>
        [Fact]
        public async Task Panel_ShowsTheSurfacesOfTheView
            (
            )
        {
            ProjectDocument Project = MakeProject();
            Project.HaulData = MakeHaul();
            int Step = 0;
            SliceEditSession Session = new SliceEditSession();
            SlicePaletteViewModel Panel = new SlicePaletteViewModel(() => Project, Session, () => Step, () => DisplayUnitSystem.Imperial, () => false);
            Panel.Reload();
            Panel.SetOpen(true);
            Assert.False(Panel.HasSlices);
            Assert.Null(Panel.Profile);

            Project.ViewerState.FieldContentView = FieldContentView.Proposed;
            Panel.AddNorthSouthCommand.Execute(null);
            Assert.True(Panel.HasSlices);
            Assert.True(Panel.ShowProposed);
            Assert.False(Panel.ShowCurrent);

            double Height = Panel.Profile!.OriginalM[10];
            Session.BeginDrag();
            Session.DragSideways(20.0);
            Assert.NotEqual(Height, Panel.Profile!.OriginalM[10], 3);

            Project.ViewerState.FieldContentView = FieldContentView.Existing;
            Panel.RefreshProfile();
            Assert.True(Panel.ShowProposed);
            Assert.False(Panel.ShowCurrent);

            DesignGrid Design = Project.DesignGrid!;
            Project.DesignGrid = null;
            Panel.RefreshProfile();
            Assert.NotNull(Panel.Profile);
            Assert.False(Panel.ShowProposed);
            Project.DesignGrid = Design;

            Project.ViewerState.FieldContentView = FieldContentView.Haul;
            Step = 1;
            Panel.RefreshProfile();
            for (int Wait = 0; Wait < 200 && !Panel.ShowCurrent; Wait++)
                await Task.Delay(10);
            Assert.True(Panel.ShowCurrent);
            Assert.True(Panel.ShowProposed);

            Panel.SelectedRow!.Name = "Levee";
            Assert.Equal("Levee", Project.Slices.Lines[0].Name);
            Panel.SelectedTabIndex = 1;
            Panel.DeleteCommand.Execute(Panel.SelectedRow);
            Assert.False(Panel.HasSlices);
            Assert.Equal(0, Panel.SelectedTabIndex);
            Assert.Null(Panel.Profile);
        }

        private static SliceGeometry Geometry
            (
            )
        {
            return new SliceGeometry(SliceGeometry.BoundaryOf(MakeProject())!);
        }

        private static double GroundM
            (
            int Col
            )
        {
            return BASE_M - (FALL_EAST * (Col + 0.5) * CELL_M);
        }

        /// <summary>
        /// Makes a 200 by 120 metre field that falls to the east, designed one cut lower.
        /// </summary>
        /// <param name="EveryNth">Keeps only every nth height each way.</param>
        /// <returns>Project with a survey and a design.</returns>
        private static ProjectDocument MakeProject
            (
            int EveryNth = 1
            )
        {
            SurveyModel Survey = new SurveyModel();
            foreach ((double X, double Y) in new[] { (0.0, 0.0), (COLS * CELL_M, 0.0), (COLS * CELL_M, ROWS * CELL_M), (0.0, ROWS * CELL_M) })
            {
                UTM.ToLatLon(ZONE, true, WEST + X, SOUTH + Y, out double Latitude, out double Longitude);
                Survey.BoundaryPoints.Add(new TopologyPoint { Latitude = Latitude, Longitude = Longitude, ExistingElevation = BASE_M - (FALL_EAST * X) });
            }

            DesignGrid Grid = new DesignGrid
            {
                BinSizeM = CELL_M,
                Width = COLS,
                Height = ROWS,
                UtmZone = ZONE,
                UtmNorth = true,
                OriginEastingM = WEST,
                OriginNorthingM = SOUTH
            };
            for (int Row = EveryNth / 2; Row < ROWS; Row += EveryNth)
            {
                for (int Col = EveryNth / 2; Col < COLS; Col += EveryNth)
                {
                    UTM.ToLatLon(ZONE, true, WEST + ((Col + 0.5) * CELL_M), SOUTH + ((Row + 0.5) * CELL_M), out double Latitude, out double Longitude);
                    Survey.InteriorPoints.Add(new TopologyPoint { Latitude = Latitude, Longitude = Longitude, ExistingElevation = GroundM(Col) });
                    Grid.Bins.Add(new GridBinData
                    {
                        X = Col,
                        Y = Row,
                        ExistingM = GroundM(Col),
                        ProposedM = GroundM(Col) - CUT_M,
                        CentroidLat = Latitude,
                        CentroidLon = Longitude,
                        Valid = true
                    });
                }
            }

            return new ProjectDocument { Survey = Survey, DesignGrid = Grid, DesignParameters = new DesignParameters() };
        }

        /// <summary>
        /// Makes a plan with two hauls. The first one cuts the whole field to grade.
        /// </summary>
        /// <returns>Haul plan.</returns>
        private static HaulData MakeHaul
            (
            )
        {
            double[,] Existing = new double[ROWS, COLS];
            double[,] Target = new double[ROWS, COLS];
            bool[,] Valid = new bool[ROWS, COLS];
            for (int Row = 0; Row < ROWS; Row++)
            {
                for (int Col = 0; Col < COLS; Col++)
                {
                    Existing[Row, Col] = GroundM(Col);
                    Target[Row, Col] = GroundM(Col) - CUT_M;
                    Valid[Row, Col] = true;
                }
            }

            HaulData Data = new HaulData();
            Data.Payload.Grid = new HaulGrid(CELL_M, COLS, ROWS, WEST, SOUTH, ZONE, true, Existing, Target, Valid);
            Data.Payload.OrderedPasses.Add(new HaulPassDto
            {
                Cells = Enumerable.Range(0, ROWS * COLS).ToArray(),
                ChangeM = Enumerable.Repeat((float)-CUT_M, ROWS * COLS).ToArray()
            });
            Data.Payload.OrderedPasses.Add(new HaulPassDto());
            return Data;
        }
    }
}
