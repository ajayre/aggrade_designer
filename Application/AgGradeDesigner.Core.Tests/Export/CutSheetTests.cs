using System.Text;

using AgGradeDesigner.Core.Export.CutSheet;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Units;

namespace AgGradeDesigner.Core.Tests.Export
{
    /// <summary>
    /// Checks the numbers and pages of the PDF cut sheet.
    /// </summary>
    public sealed class CutSheetTests
    {
        /// <summary>Cells along each side of the test field.</summary>
        private const int SIZE = 100;

        /// <summary>UTM easting of the test field in metres.</summary>
        private const double WEST_M = 703810.0;

        /// <summary>UTM northing of the test field in metres.</summary>
        private const double SOUTH_M = 4035817.0;

        /// <summary>UTM zone of the test field.</summary>
        private const int ZONE = 15;

        /// <summary>Proposed height in the south-west corner in metres.</summary>
        private const double BASE_M = 30.0;

        /// <summary>Cut on the west half and fill on the east half, in metres.</summary>
        private const double DEPTH_M = 0.3;

        /// <summary>Drop of the whole field that supplies the road, in metres.</summary>
        private const double LOWERED_M = 0.02;

        /// <summary>
        /// Verifies the totals, the extremes and the table all say the same thing.
        /// </summary>
        [Fact]
        public void Summary_AddsUp
            (
            )
        {
            CutSheetSummary Summary = CutSheetSummary.Build(CreateProject(), new CutSheetUnits(DisplayUnitSystem.Imperial));

            double CellM2 = FieldConstants.BIN_SIZE_M * FieldConstants.BIN_SIZE_M;
            double HalfM3 = SIZE * SIZE * CellM2 * DEPTH_M / 2.0;
            Assert.Equal(SIZE * SIZE * CellM2, Summary.AreaM2, 6);
            Assert.Equal(HalfM3, Summary.CutM3, 6);
            Assert.Equal(HalfM3, Summary.FillM3, 6);
            Assert.Equal(1.0, Summary.CutFillRatio!.Value, 6);
            Assert.Equal(DEPTH_M, Summary.MaxCutM, 9);
            Assert.Equal(DEPTH_M, Summary.MaxFillM, 9);
            Assert.True(Summary.IsPlane);
            Assert.True(Summary.MaxCutAt.East < Summary.MaxFillAt.East);
            Assert.Equal(double.NegativeInfinity, Summary.DepthBands[0].LowM);
            Assert.Equal(double.PositiveInfinity, Summary.DepthBands[Summary.DepthBands.Count - 1].HighM);
            for (int Index = 1; Index < Summary.DepthBands.Count; Index++)
                Assert.Equal(Summary.DepthBands[Index - 1].HighM, Summary.DepthBands[Index].LowM, 9);
        }

        /// <summary>
        /// Verifies benchmark distances against the ones OptiSurface printed for The Shop 2.
        /// </summary>
        [Fact]
        public void Frame_MatchesOptiSurface
            (
            )
        {
            const double WITHIN_FT = 0.05;
            CutSheetFrame Frame = new CutSheetFrame(36.44767194, -90.7239125);

            (double East, double North) = Frame.ToLocal(36.4494386, -90.72492812);

            Assert.InRange(East / FieldConstants.METERS_PER_FOOT, -298.72 - WITHIN_FT, -298.72 + WITHIN_FT);
            Assert.InRange(North / FieldConstants.METERS_PER_FOOT, 643.18 - WITHIN_FT, 643.18 + WITHIN_FT);
        }

        /// <summary>
        /// Verifies the master benchmark comes first without its point number, and one away from the field has no proposed height.
        /// </summary>
        [Fact]
        public void Benchmarks_StartAtMaster
            (
            )
        {
            ProjectDocument Project = CreateProject();
            UTM.ToLatLon(ZONE, true, WEST_M - 50.0, SOUTH_M, out double Latitude, out double Longitude);
            Project.Survey!.Benchmarks.Insert(0, new Benchmark(Latitude, Longitude, "0BM1", BASE_M));

            CutSheetSummary Summary = CutSheetSummary.Build(Project, new CutSheetUnits(DisplayUnitSystem.Imperial));

            Assert.Equal(new[] { "MB", "BM1" }, Summary.Benchmarks.Select(Mark => Mark.Name));
            Assert.Equal((0.0, 0.0), (Summary.Benchmarks[0].EastM, Summary.Benchmarks[0].NorthM));
            Assert.NotNull(Summary.Benchmarks[0].ProposedM);
            Assert.Null(Summary.Benchmarks[1].ProposedM);
        }

        /// <summary>
        /// Verifies the haul plan's ground is reported only while it has the roads that are on the field now.
        /// </summary>
        [Fact]
        public void Surface_UsesHaulPlanOnlyWhileCurrent
            (
            )
        {
            ProjectDocument Project = CreateProject();
            AddRoad(Project, 0.3);
            Assert.False(CutSheetSurface.FromProject(Project).IncludesFeatures);

            Project.HaulData = CreateHaul(Project);
            Assert.True(CutSheetSurface.FromProject(Project).IncludesFeatures);

            // Another road that the plan does not have.
            AddRoad(Project, 0.8);
            Assert.False(CutSheetSurface.FromProject(Project).IncludesFeatures);
            Project.Features.RemoveRoad(Project.Features.Roads[1].Id);
            Assert.True(CutSheetSurface.FromProject(Project).IncludesFeatures);

            // The plan still has the road, but it moved.
            Project.Features.RemoveRoad(Project.Features.Roads[0].Id);
            AddRoad(Project, 0.6);
            Assert.False(CutSheetSurface.FromProject(Project).IncludesFeatures);
        }

        /// <summary>
        /// Verifies the ground in an obstruction is reported as it is, that the haul plan made around it still counts as
        /// current, and that a plan made before it does not.
        /// </summary>
        [Fact]
        public async Task Obstructions_AreLeftOutOfTheVolumes
            (
            )
        {
            ProjectDocument Project = CreateProject();
            double Whole = CutSheetSummary.Build(Project, new CutSheetUnits(DisplayUnitSystem.Imperial)).CutM3;
            AddRoad(Project, 0.3);
            Project.HaulData = CreateHaul(Project);
            Project.Features.AddObstruction(
                new[] { (0.1, 0.5), (0.3, 0.5), (0.3, 0.8), (0.1, 0.8) }
                    .Select(Corner => PlaceAt(Corner.Item1, Corner.Item2))
                    .Select(Place => new FeatureVertex(Place.Latitude, Place.Longitude))
                    .ToArray(),
                "Old barn");

            CutSheetSummary Before = CutSheetSummary.Build(Project, new CutSheetUnits(DisplayUnitSystem.Imperial));
            Assert.False(Before.Surface.IncludesFeatures);
            Assert.Equal(Whole * (1.0 - (0.2 * 0.3 / 0.5)), Before.CutM3, Whole * 0.005);

            // The haul engine gives the ground inside its own height as the target.
            HaulPersistedPayload Payload = Project.HaulData.Payload;
            List<(double X, double Y)> Ring = ObstructionRings.FromFeatures(Project.Features).Rings[0];
            Payload.KeepOut.Add(new HaulKeepOutDto { X = Ring.Select(Corner => Corner.X).ToList(), Y = Ring.Select(Corner => Corner.Y).ToList() });
            for (int Row = 0; Row < SIZE; Row++)
            {
                for (int Col = 0; Col < SIZE; Col++)
                {
                    (double X, double Y) = Payload.Grid!.CellCenterXy(Col, Row);
                    if (Payload.PlannedObstructions().Contains(X, Y))
                        Payload.Grid.Target[Row, Col] = Payload.Grid.Existing[Row, Col];
                }
            }

            CutSheetSurface Surface = CutSheetSurface.FromProject(Project);
            Assert.True(Surface.IncludesFeatures);
            Assert.True(Surface.IsObstructed(20.0, 60.0));
            Assert.Equal(Surface.Existing[60, 20], Surface.Proposed[60, 20]);
            Assert.False(Surface.ContourCells(Project.Features, true)[60, 20]);
            Assert.Equal((8, 0), await ExportAsync(Project, DisplayUnitSystem.Imperial));
        }

        /// <summary>
        /// Verifies a design made after the haul plan is reported instead of the plan.
        /// </summary>
        [Fact]
        public void Surface_IgnoresPlanForAnOlderDesign
            (
            )
        {
            ProjectDocument Project = CreateProject();
            AddRoad(Project, 0.3);
            Project.HaulData = CreateHaul(Project);
            foreach (GridBinData Bin in Project.DesignGrid!.Bins)
                Bin.ProposedM += Bin.Y * 0.002;

            Assert.False(CutSheetSurface.FromProject(Project).IncludesFeatures);
        }

        /// <summary>
        /// Verifies a road drawn past the field stops at the edge, and one that is all outside is left out.
        /// </summary>
        [Fact]
        public void Roads_StopAtFieldEdge
            (
            )
        {
            ProjectDocument Project = CreateProject();
            AddRoad(Project, 0.3, 0.5, 1.5);
            AddRoad(Project, 0.3, 1.2, 1.5);

            CutSheetSummary Summary = CutSheetSummary.Build(Project, new CutSheetUnits(DisplayUnitSystem.Imperial));

            CutSheetRoad Road = Assert.Single(Summary.Roads);
            Assert.InRange(Road.LengthM, (SIZE * FieldConstants.BIN_SIZE_M / 2.0) - 0.1, (SIZE * FieldConstants.BIN_SIZE_M / 2.0) + 0.1);
            (_, double EdgeLongitude) = PlaceAt(1.0, 0.3);
            Assert.All(Road.Pieces.SelectMany(Piece => Piece), Vertex => Assert.True(Vertex.Longitude <= EdgeLongitude + 1e-7));
        }

        /// <summary>
        /// Verifies an empty cell in the field is drawn, but does not add to the area.
        /// </summary>
        [Fact]
        public void Surface_DrawsOverPinholes
            (
            )
        {
            ProjectDocument Project = CreateProject();
            Project.DesignGrid!.Bins.RemoveAll(Bin => Bin.X == 20 && Bin.Y == 20);
            Project.DesignGrid.InvalidateBinIndex();

            CutSheetSurface Surface = CutSheetSurface.FromProject(Project);

            Assert.False(Surface.Valid[20, 20]);
            Assert.True(Surface.TrySampleCell(20.0, 20.0, out double ExistingM, out double ProposedM));
            Assert.Equal(DEPTH_M, ExistingM - ProposedM, 6);
        }

        /// <summary>
        /// Verifies contours of an even slope are straight lines at the right heights.
        /// </summary>
        [Fact]
        public void Contours_FollowAnEvenSlope
            (
            )
        {
            double[,] HeightM = new double[20, 40];
            bool[,] Valid = new bool[20, 40];
            for (int Row = 0; Row < 20; Row++)
            {
                for (int Col = 0; Col < 40; Col++)
                {
                    HeightM[Row, Col] = Col * 0.1;
                    Valid[Row, Col] = true;
                }
            }

            List<(int Number, List<(double Col, double Row)> Line)> Lines = CutSheetContours.Trace(HeightM, Valid, 1.0);

            // The one at zero runs along the edge itself.
            foreach (int Number in new[] { 1, 2, 3 })
            {
                (_, List<(double Col, double Row)> Line) = Assert.Single(Lines, Item => Item.Number == Number);
                Assert.Equal(20, Line.Count);
                Assert.All(Line, Point => Assert.Equal(Number * 10.0, Point.Col, 4));
            }
        }

        /// <summary>
        /// Verifies the file is a PDF with every page, in both unit systems. A field with a road gets three more, to show it with
        /// and without the road, whether there is a haul plan or not.
        /// </summary>
        /// <param name="System">Units.</param>
        [Theory]
        [InlineData(DisplayUnitSystem.Imperial)]
        [InlineData(DisplayUnitSystem.Metric)]
        public async Task Export_WritesEveryPage
            (
            DisplayUnitSystem System
            )
        {
            ProjectDocument Project = CreateProject();
            Assert.Equal((5, 0), await ExportAsync(Project, System));

            AddRoad(Project, 0.3);
            Assert.Equal((8, 0), await ExportAsync(Project, System));
            Project.HaulData = CreateHaul(Project);
            Assert.Equal((8, 0), await ExportAsync(Project, System));

            // Too many benchmarks for the site plan go on a page of their own.
            for (int Number = 1; Number <= 60; Number++)
                Project.Survey!.Benchmarks.Add(new Benchmark(Project.Survey.Benchmarks[0].Location, "BM" + Number, BASE_M));
            Assert.Equal((9, 0), await ExportAsync(Project, System));
        }

        /// <summary>
        /// Verifies a road that the haul engine refuses is left out with a warning, and the rest is still written.
        /// </summary>
        [Fact]
        public async Task Export_WarnsAboutARoadThatCannotBeBuilt
            (
            )
        {
            ProjectDocument Project = CreateProject();
            AddRoad(Project, 0.3);
            Project.HaulSettings.CutFillRatio = -1.0;
            Assert.Equal((5, 1), await ExportAsync(Project, DisplayUnitSystem.Imperial));
        }

        /// <summary>
        /// Verifies the ground built without planning hauls is the ground of a haul plan.
        /// </summary>
        [Fact]
        public void BuildGround_MatchesAHaulPlan
            (
            )
        {
            ProjectDocument Project = CreateProject();
            AddRoad(Project, 0.3);
            HaulGrid Ground = HaulEngineService.BuildGround(Project);
            HaulGrid Planned = HaulEngineService.Generate(Project, Project.HaulSettings).Payload.Grid!;
            Assert.Equal((Planned.Width, Planned.Height), (Ground.Width, Ground.Height));
            for (int Row = 0; Row < Ground.Height; Row++)
            {
                for (int Col = 0; Col < Ground.Width; Col++)
                    Assert.Equal(Planned.Target[Row, Col], Ground.Target[Row, Col], 9);
            }

            // The comparison has the road only on one side, and the same depths have the same colours.
            CutSheetSurface With = CutSheetSurface.WithFeatures(Ground, new ObstructionRings(Array.Empty<List<(double X, double Y)>>()));
            CutSheetSurface Without = CutSheetSurface.WithoutFeatures(Project);
            CutSheetUnits Units = new CutSheetUnits(DisplayUnitSystem.Imperial);
            CutSheetSummary Built = CutSheetSummary.Build(Project, Units, With, Without);
            CutSheetSummary Bare = CutSheetSummary.Build(Project, Units, Without, With);
            Assert.True(Built.MaxFillM > Bare.MaxFillM + 0.2);
            Assert.Equal(DEPTH_M, Bare.MaxFillM, 9);
            Assert.Equal(Built.DepthBands.Select(Band => (Band.Label, Band.Color)), Bare.DepthBands.Select(Band => (Band.Label, Band.Color)));
        }

        /// <summary>
        /// Verifies each slice gets a page, and one that misses the ground does not.
        /// </summary>
        [Fact]
        public async Task Slices_GetAPageEach
            (
            )
        {
            ProjectDocument Project = CreateProject();
            SliceGeometry Field = new SliceGeometry(SliceGeometry.BoundaryOf(Project)!);
            Project.Slices.Add(SliceKind.NorthSouth, Field.ThroughMiddle(SliceKind.NorthSouth));
            Project.Slices.Add(SliceKind.EastWest, Field.ThroughMiddle(SliceKind.EastWest));
            Project.Slices.Add(SliceKind.Custom, new SliceEnds(10.0, 10.0, 10.001, 10.0));
            Assert.Equal((7, 0), await ExportAsync(Project, DisplayUnitSystem.Imperial));

            SliceProfile Across = SliceGround.FromCutSheet(CutSheetSurface.FromProject(Project)).Cut(Field.ThroughMiddle(SliceKind.EastWest))!;
            int Quarter = Across.OriginalM.Length / 4;
            Assert.Equal(DEPTH_M, Across.OriginalM[Quarter] - Across.ProposedM![Quarter], 6);
            Assert.Equal(-DEPTH_M, Across.OriginalM[Quarter * 3] - Across.ProposedM[Quarter * 3], 6);
        }

        /// <summary>
        /// Verifies the pipeline check measures the ground itself: it passes when the strip is filled, finds the nearest cut on
        /// each side, and fails for one cut place in the strip, whatever the design settings say.
        /// </summary>
        [Fact]
        public async Task Pipeline_IsCheckedAgainstTheGround
            (
            )
        {
            const double WIDTH_M = 12.0;
            const double CUT_FROM_M = 10.0;
            ProjectDocument Project = CreateProject();
            (double SouthLatitude, double SouthLongitude) = PlaceAt(0.5, 0.0);
            (double NorthLatitude, double NorthLongitude) = PlaceAt(0.5, 1.0);
            Project.DesignParameters = new DesignParameters
            {
                Ridge = new DesignRidge(new SliceEnds(SouthLatitude, SouthLongitude, NorthLatitude, NorthLongitude), WIDTH_M, IsPipeline: true),
                AreaB = new DesignParameters().ToAreaA()
            };
            double MiddleM = SIZE * FieldConstants.BIN_SIZE_M * 0.5;
            foreach (GridBinData Bin in Project.DesignGrid!.Bins)
            {
                double AwayM = Math.Abs(((Bin.X + 0.5) * FieldConstants.BIN_SIZE_M) - MiddleM);
                Bin.ProposedM = Bin.ExistingM + (AwayM < CUT_FROM_M ? 0.05 : -0.2);
            }

            CutSheetUnits Units = new CutSheetUnits(DisplayUnitSystem.Imperial);
            CutSheetPipeline Clear = CutSheetPipeline.Measure(Project, CutSheetSurface.FromProject(Project), Units)!;
            Assert.True(Clear.IsClear);
            Assert.Equal(WIDTH_M * 0.5, Clear.HalfM, 9);
            Assert.Equal(0.05, Clear.LeastFillM, 6);
            Assert.InRange(Clear.NearestCutLeftM!.Value, CUT_FROM_M - 0.4, CUT_FROM_M + 0.7);
            Assert.InRange(Clear.NearestCutRightM!.Value, CUT_FROM_M - 0.4, CUT_FROM_M + 0.7);
            Assert.Equal(("W", "E", "S", "N"), (Clear.LeftLabel, Clear.RightLabel, Clear.StartLabel, Clear.EndLabel));
            Assert.InRange(Clear.LengthM, (SIZE - 1.5) * FieldConstants.BIN_SIZE_M, SIZE * FieldConstants.BIN_SIZE_M);
            Assert.All(Clear.Sections, Section =>
            {
                Assert.True(Section.LeastFillM > 0.0);
                Assert.True(Section.NearestCutLeftM >= Clear.NearestCutLeftM && Section.NearestCutRightM >= Clear.NearestCutRightM);
            });
            Assert.InRange(Clear.Sections.Count, 7, 12);
            Assert.Equal((9, 0), await ExportAsync(Project, DisplayUnitSystem.Imperial));

            GridBinData Dug = Project.DesignGrid.Bins.First(Bin => Bin.X == (SIZE / 2) + 3 && Bin.Y == 37);
            Dug.ProposedM = Dug.ExistingM - 0.02;
            CutSheetPipeline Cut = CutSheetPipeline.Measure(Project, CutSheetSurface.FromProject(Project), Units)!;
            Assert.False(Cut.IsClear);
            Assert.Equal(0.02, Cut.DeepestCutM, 6);
            CutSheetPipelineSection Closest = Assert.Single(Cut.Sections, Section => Section.IsClosest);
            Assert.Equal(-0.02, Closest.LeastFillM!.Value, 6);
            Assert.Equal((9, 1), await ExportAsync(Project, DisplayUnitSystem.Imperial));

            // An ordinary ridge has nothing to protect.
            Project.DesignParameters.Ridge = Project.DesignParameters.Ridge with { IsPipeline = false };
            Assert.Null(CutSheetPipeline.Measure(Project, CutSheetSurface.FromProject(Project), Units));
        }

        /// <summary>
        /// Verifies the cut sheet is still written without internet, and says that the photo is missing.
        /// </summary>
        [Fact]
        public async Task Export_WorksOffline
            (
            )
        {
            using HttpClient Client = new HttpClient(new OfflineHandler());
            Assert.Equal((5, 1), await ExportAsync(CreateProject(), DisplayUnitSystem.Imperial, new SatelliteTileService(Client)));
        }

        /// <summary>Fails every download.</summary>
        private sealed class OfflineHandler : HttpMessageHandler
        {
            /// <summary>
            /// Fails.
            /// </summary>
            /// <param name="Request">Request.</param>
            /// <param name="Token">Stops the request.</param>
            /// <returns>Never returns.</returns>
            protected override Task<HttpResponseMessage> SendAsync
                (
                HttpRequestMessage Request,
                CancellationToken Token
                )
            {
                throw new HttpRequestException("Offline");
            }
        }

        /// <summary>
        /// Verifies every row of a table that is split over columns is still there.
        /// </summary>
        [Fact]
        public void Paginate_KeepsEveryRow
            (
            )
        {
            List<CutSheetTable> Tables = new[] { 1, 37, 5, 90 }
                .Select(Count => new CutSheetTable
                {
                    Title = Count.ToString(),
                    Columns = new[] { ("Name", 1.0f) },
                    Rows = Enumerable.Range(0, Count).Select(Row => new[] { $"{Count}-{Row}" }).ToList()
                })
                .ToList();

            List<List<CutSheetTable>> Columns = CutSheetTable.Paginate(Tables, 200.0f, 500.0f);

            Assert.Equal(
                Tables.SelectMany(Table => Table.Rows).Select(Row => Row[0]),
                Columns.SelectMany(Column => Column).SelectMany(Table => Table.Rows).Select(Row => Row[0]));
            Assert.All(Columns.Skip(1), Column => Assert.True(Column.Sum(Table => Table.Height) <= 500.0f + CutSheetTable.GAP));
        }

        /// <summary>
        /// Verifies a project without a design is refused and leaves no file.
        /// </summary>
        [Fact]
        public async Task Export_NeedsADesign
            (
            )
        {
            ProjectDocument Project = CreateProject();
            Project.DesignGrid = null;
            string FilePath = TempFile.Path(".pdf");

            await Assert.ThrowsAsync<InvalidOperationException>(() => CutSheetPdfExporter.ExportAsync(
                FilePath, Project, DisplayUnitSystem.Imperial, new CutSheetAssets(), null, DateTime.Now));
            Assert.False(File.Exists(FilePath));
        }

        /// <summary>
        /// Exports a project without fonts, logo or photo.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <param name="System">Units.</param>
        /// <param name="Tiles">Imagery service, or null for none.</param>
        /// <returns>Pages and notes.</returns>
        private static async Task<(int Pages, int Notes)> ExportAsync
            (
            ProjectDocument Project,
            DisplayUnitSystem System,
            SatelliteTileService? Tiles = null
            )
        {
            string FilePath = TempFile.Path(".pdf");
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            try
            {
                IReadOnlyList<string> Notes = await CutSheetPdfExporter.ExportAsync(
                    FilePath, Project, System, new CutSheetAssets(), Tiles, new DateTime(2026, 12, 26));
                string Text = Encoding.Latin1.GetString(File.ReadAllBytes(FilePath));
                Assert.StartsWith("%PDF-", Text, StringComparison.Ordinal);
                return (Text.Split("/Type /Page\n").Length - 1, Notes.Count);
            }
            finally
            {
                TempFile.DeleteIfExists(FilePath);
            }
        }

        /// <summary>
        /// Creates a square field on a 0.1% slope, with cut on the west half and fill on the east half.
        /// </summary>
        /// <returns>Project.</returns>
        private static ProjectDocument CreateProject
            (
            )
        {
            DesignGrid Grid = new DesignGrid
            {
                Width = SIZE,
                Height = SIZE,
                UtmZone = ZONE,
                UtmNorth = true,
                OriginEastingM = WEST_M,
                OriginNorthingM = SOUTH_M,
                PlaneA = 0.001,
                PlaneC = BASE_M,
                CompositeSlopePercent = 0.1,
                CompositeSlopeHeadingDeg = 270.0
            };
            for (int Y = 0; Y < SIZE; Y++)
            {
                for (int X = 0; X < SIZE; X++)
                {
                    double ProposedM = BASE_M + (0.001 * (X + 0.5) * Grid.BinSizeM);
                    Grid.Bins.Add(new GridBinData
                    {
                        X = X,
                        Y = Y,
                        ProposedM = ProposedM,
                        ExistingM = ProposedM + (X < SIZE / 2 ? DEPTH_M : -DEPTH_M),
                        Valid = true
                    });
                }
            }

            Grid.EnsureCentroidsFromUtm();
            SurveyModel Survey = new SurveyModel();
            foreach ((double Across, double Up) in new[] { (0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0) })
            {
                (double Latitude, double Longitude) = PlaceAt(Across, Up);
                Survey.BoundaryPoints.Add(new TopologyPoint { Latitude = Latitude, Longitude = Longitude, ExistingElevation = BASE_M });
            }

            (double MasterLatitude, double MasterLongitude) = PlaceAt(0.5, 0.5);
            Survey.Benchmarks.Add(new Benchmark(MasterLatitude, MasterLongitude, "0MB", BASE_M));
            return new ProjectDocument
            {
                Survey = Survey,
                DesignGrid = Grid,
                DesignParameters = new DesignParameters { MainSlopeDirectionDeg = 270.0 }
            };
        }

        /// <summary>
        /// Gets a place in the field.
        /// </summary>
        /// <param name="Across">Share of the way east.</param>
        /// <param name="Up">Share of the way north.</param>
        /// <returns>Latitude and longitude in degrees.</returns>
        private static (double Latitude, double Longitude) PlaceAt
            (
            double Across,
            double Up
            )
        {
            double SideM = SIZE * FieldConstants.BIN_SIZE_M;
            UTM.ToLatLon(ZONE, true, WEST_M + (Across * SideM), SOUTH_M + (Up * SideM), out double Latitude, out double Longitude);
            return (Latitude, Longitude);
        }

        /// <summary>
        /// Adds a road that runs east, from one side of the field to the other unless told otherwise.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <param name="Up">Share of the way north.</param>
        /// <param name="From">Share of the way east where it starts.</param>
        /// <param name="To">Share of the way east where it ends. More than one is past the field.</param>
        private static void AddRoad
            (
            ProjectDocument Project,
            double Up,
            double From = 0.0,
            double To = 1.0
            )
        {
            (double WestLatitude, double WestLongitude) = PlaceAt(From, Up);
            (double EastLatitude, double EastLongitude) = PlaceAt(To, Up);
            Project.Features.AddRoad(
                new[] { new FeatureVertex(WestLatitude, WestLongitude), new FeatureVertex(EastLatitude, EastLongitude) },
                4.0,
                0.3,
                3.0);
        }

        /// <summary>
        /// Creates the haul plan's ground: the whole field a little lower, and the first road built.
        /// </summary>
        /// <param name="Project">Project with a road at 0.3 of the way north.</param>
        /// <returns>Haul plan.</returns>
        private static HaulData CreateHaul
            (
            ProjectDocument Project
            )
        {
            double[,] Existing = new double[SIZE, SIZE];
            double[,] Target = new double[SIZE, SIZE];
            bool[,] Valid = new bool[SIZE, SIZE];
            foreach (GridBinData Bin in Project.DesignGrid!.Bins)
            {
                bool OnRoad = Math.Abs(Bin.Y + 0.5 - (0.3 * SIZE)) * FieldConstants.BIN_SIZE_M <= 2.0;
                Existing[Bin.Y, Bin.X] = Bin.ExistingM;
                Target[Bin.Y, Bin.X] = Bin.ProposedM - LOWERED_M + (OnRoad ? 0.3 : 0.0);
                Valid[Bin.Y, Bin.X] = true;
            }

            HaulData Data = new HaulData();
            Data.Payload.OrderedPasses.Add(new HaulPassDto());
            Data.Payload.Grid = new HaulGrid(FieldConstants.BIN_SIZE_M, SIZE, SIZE, WEST_M, SOUTH_M, ZONE, true, Existing, Target, Valid);
            return Data;
        }
    }
}
