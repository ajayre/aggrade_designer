using Microsoft.Data.Sqlite;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Export;
using AgGradeDesigner.Core.Export.CutSheet;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Tests.Design;
using AgGradeDesigner.Core.Tests.Haul;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Water;

using Xunit.Abstractions;

namespace AgGradeDesigner.Core.Tests.Features
{
    /// <summary>
    /// Tests for exclusions that are taken out of the field altogether.
    /// </summary>
    public sealed class IgnoredExclusionTests
    {
        /// <summary>How much higher the ground is made inside the exclusion, like a building, in metres.</summary>
        private const double BUILDING_M = 5.0;

        private readonly ITestOutputHelper _Output;

        /// <summary>
        /// Creates the tests.
        /// </summary>
        /// <param name="Output">Test output.</param>
        public IgnoredExclusionTests
            (
            ITestOutputHelper Output
            )
        {
            _Output = Output;
        }

        /// <summary>
        /// It is off for a new exclusion and for one from an older file, and the project file keeps it. The heights stay in the file.
        /// </summary>
        [Fact]
        public void Ignore_IsOffByDefault_AndIsSaved
            (
            )
        {
            ProjectDocument Project = WithBuilding(out _);
            Assert.False(Project.Features.Exclusions[0].IsIgnored);
            int Whole = Project.DesignGrid!.Bins.Count(Bin => Bin.Valid);

            Ignore(Project, true);
            int Left = Project.DesignGrid.Bins.Count(Bin => Bin.Valid);
            Assert.True(Left < Whole);
            string Path = TempFile.Path(ProjectDocument.FILE_EXTENSION);
            try
            {
                AgDesignSerializer.Save(Project, Path);
                ProjectDocument Loaded = AgDesignSerializer.Load(Path);
                Assert.True(Loaded.Features.Exclusions[0].IsIgnored);
                Assert.Equal(Left, Loaded.DesignGrid!.Bins.Count(Bin => Bin.Valid));
                Assert.Equal(Project.Survey!.InteriorPoints.Count, Loaded.Survey!.InteriorPoints.Count);
                Assert.Equal(Project.Survey.UsedInteriorPoints.Count, Loaded.Survey.UsedInteriorPoints.Count);

                Ignore(Loaded, false);
                Assert.Equal(Whole, Loaded.DesignGrid.Bins.Count(Bin => Bin.Valid));
                Assert.Equal(Loaded.Survey.InteriorPoints.Count, Loaded.Survey.UsedInteriorPoints.Count);
            }
            finally
            {
                TempFile.DeleteIfExists(Path);
            }
        }

        /// <summary>
        /// The views have no ground inside, with a design and with only a survey, and turning it off brings the same ground back.
        /// </summary>
        /// <param name="HasDesign">False for a survey without a design.</param>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Views_LeaveTheAreaOut
            (
            bool HasDesign
            )
        {
            ProjectDocument Project = WithBuilding(out ExclusionRings Rings);
            if (!HasDesign)
                Project.DesignGrid = null;

            FieldSurfaceSampler Before = Sample(Project);
            Assert.True(Before.MaxElevation - Before.MinElevation > BUILDING_M);
            Ignore(Project, true);
            FieldSurfaceSampler Surface = Sample(Project);
            Assert.True(Surface.MaxElevation - Surface.MinElevation < BUILDING_M, $"{Surface.MaxElevation - Surface.MinElevation}");
            Assert.Equal((Before.MinLat, Before.MaxLat, Before.MinLon, Before.MaxLon), (Surface.MinLat, Surface.MaxLat, Surface.MinLon, Surface.MaxLon));
            int Inside = 0;
            for (int Index = 0; Index < Surface.Valid.Length; Index++)
            {
                double Lat = Surface.MaxLat - ((Surface.MaxLat - Surface.MinLat) * (Index / Surface.SampleWidth) / (Surface.SampleHeight - 1));
                double Lon = Surface.MinLon + ((Surface.MaxLon - Surface.MinLon) * (Index % Surface.SampleWidth) / (Surface.SampleWidth - 1));
                bool IsOut = Surface.IsIgnored(Lat, Lon);
                Inside += IsOut ? 1 : 0;
                Assert.Equal(Before.Valid[Index] && !IsOut, Surface.Valid[Index]);
            }

            Assert.True(Inside > 50);
            foreach (FieldContentView View in new[] { FieldContentView.Existing, FieldContentView.Proposed })
            {
                FieldSurfaceSampler.ComputeScalarRangeFromProject(Project, View, out double Low, out double High);
                Assert.True(High - Low < BUILDING_M);
                IReadOnlyList<IReadOnlyList<(double Lat, double Lon)>> Lines = Surface.GetContourPolylines(View, Low, High);
                Assert.NotEmpty(Lines);
                // A contour ends on the edge, so it is tested against an outline a little smaller.
                Assert.DoesNotContain(Lines.SelectMany(Line => Line), Point => WellInside(Rings, Point.Lat, Point.Lon));
            }

            IReadOnlyList<(double Lat, double Lon)> Ring = SliceGeometry.BoundaryOf(Project)!;
            SliceGround Ground = HasDesign ? SliceGround.FromDesign(Project.DesignGrid!, Ring, ExclusionRings.FromFeatures(Project.Features)) : SliceGround.FromSurvey(Project.Survey!, Ring);
            SliceEnds Line = Across(Rings, Ring);
            SliceProfile Slice = Ground.Cut(Line)!;
            Assert.True(double.IsFinite(Slice.OriginalM[0]) && double.IsFinite(Slice.OriginalM[^1]));
            Assert.True(Slice.FieldRangeM.High - Slice.FieldRangeM.Low < BUILDING_M);
            for (int Index = 0; Index < Slice.DistanceM.Length; Index++)
            {
                double Along = (Slice.StartM + Slice.DistanceM[Index]) / Slice.LineM;
                Assert.False(double.IsFinite(Slice.OriginalM[Index]) &&
                    WellInside(Rings, Line.StartLatitude + ((Line.EndLatitude - Line.StartLatitude) * Along), Line.StartLongitude + ((Line.EndLongitude - Line.StartLongitude) * Along)));
            }

            Ignore(Project, false);
            FieldSurfaceSampler After = Sample(Project);
            Assert.Equal(Before.Existing, After.Existing);
            Assert.Equal(Before.Proposed, After.Proposed);
            Assert.Equal(Before.Valid, After.Valid);
        }

        /// <summary>
        /// A design is calculated as if the area were not there. A building in it changes nothing outside, and its bins keep their own ground.
        /// </summary>
        [Fact]
        public void Design_IsCalculatedWithoutTheArea
            (
            )
        {
            ProjectDocument Flat = Calculated(out _);
            Ignore(Flat, true);
            ProjectDocument Built = WithBuilding(out ExclusionRings Rings);
            Ignore(Built, true);
            (DesignGrid Expected, FieldCreator.Statistics ExpectedTotals) = new FieldCreator().CreateDesign(Flat.Survey!, Flat.DesignParameters!);
            System.Diagnostics.Stopwatch Watch = System.Diagnostics.Stopwatch.StartNew();
            (DesignGrid Actual, FieldCreator.Statistics Totals) = new FieldCreator().CreateDesign(Built.Survey!, Built.DesignParameters!);
            _Output.WriteLine($"{Actual.Bins.Count} bins, {Watch.ElapsedMilliseconds} ms");
            Assert.Equal(ExpectedTotals, Totals);
            Assert.Equal(Expected.PlaneC, Actual.PlaneC);
            Assert.All(Expected.Bins.Zip(Actual.Bins), Pair =>
            {
                Assert.Equal(Pair.First.Valid, Pair.Second.Valid);
                Assert.Equal(Rings.ContainsBin(Actual, Pair.Second), Pair.Second.IsIgnored);
                if (Pair.Second.Valid)
                    Assert.Equal((Pair.First.ExistingM, Pair.First.ProposedM), (Pair.Second.ExistingM, Pair.Second.ProposedM));
            });
            Assert.True(Actual.Bins.Where(Bin => Bin.IsIgnored && Bin.IsInField).Max(Bin => Bin.ExistingM) > Actual.Bins.Where(Bin => Bin.Valid).Max(Bin => Bin.ExistingM) + (BUILDING_M * 0.5));

            Built.DesignGrid = DesignBalancer.Balance(Actual, Built.DesignParameters!, HaulReach.For(Built));
            DesignStatistics Shown = DesignStatistics.Build(Built)!;
            double BinM2 = Actual.BinSizeM * Actual.BinSizeM;
            Assert.Equal(Actual.Bins.Count(Bin => Bin.Valid) * BinM2, Shown.AreaM2, 1);
            Assert.True(Shown.MaxCutM < BUILDING_M);

            CutSheetSurface Sheet = CutSheetSurface.FromProject(Built);
            for (int Row = 0; Row < Sheet.Rows; Row++)
            {
                for (int Col = 0; Col < Sheet.Cols; Col++)
                    Assert.False(Sheet.Drawn[Row, Col] && Sheet.IsObstructed(Col, Row));
            }
        }

        /// <summary>
        /// The haul is planned round the hole. A plan made before hides its ground there at once and says it is out of date.
        /// </summary>
        [Fact]
        public void Haul_LeavesTheAreaOut
            (
            )
        {
            ProjectDocument Project = Calculated(out ExclusionRings Rings);
            Project.HaulData = HaulEngineService.Generate(Project, Project.HaulSettings);
            HaulGrid Old = Project.HaulData.Grid;
            int OldInside = CellsInside(Old, Rings);
            Assert.True(OldInside > 0);
            Assert.True(Project.HaulData.Payload.PlannedExclusions().Equals(ExclusionRings.FromFeatures(Project.Features)));

            Ignore(Project, true);
            Assert.Equal(0, CellsInside(Project.HaulData.Grid, Rings));
            Assert.Same(Project.HaulData.Grid, Project.HaulData.Grid);
            Assert.False(Project.HaulData.Payload.PlannedExclusions().Equals(ExclusionRings.FromFeatures(Project.Features)));

            HaulData Data = HaulEngineService.Generate(Project, Project.HaulSettings);
            _Output.WriteLine(Project.HaulData.Payload.Messages[0]);
            _Output.WriteLine(Data.Payload.Messages[0]);
            Assert.True(Data.IsValid);
            Assert.Equal(0, CellsInside(Data.Payload.Grid!, Rings));
            Assert.DoesNotContain(Data.Payload.GuidancePoints, Point => Rings.Contains(Point.X, Point.Y));
            HaulPersistedPayload Read = HaulDataSerializer.DeserializePayload(HaulDataSerializer.SerializePayload(Data.Payload))!;
            Assert.True(Read.PlannedExclusions().Equals(ExclusionRings.FromFeatures(Project.Features)));

            Ignore(Project, false);
            Assert.Equal(OldInside, CellsInside(Project.HaulData.Grid, Rings));
        }

        /// <summary>
        /// Nothing about the area is in the file for AgGrade Field: not its outline, and no ground, arrow or route inside it.
        /// </summary>
        [Fact]
        public void FieldExport_HasNothingOfTheArea
            (
            )
        {
            ProjectDocument Project = WithBuilding(out ExclusionRings Rings);
            Ignore(Project, true);
            Project.HaulData = HaulEngineService.Generate(Project, Project.HaulSettings);
            Project.Features.AddExclusion(Square(Project.DesignGrid!.MeanLat + 0.1, Project.DesignGrid.MeanLon, 0.0002), "Shed");
            string FilePath = TempFile.Write(AgControlConstants.FILE_EXTENSION, string.Empty);
            try
            {
                AgControlExporter.Export(FilePath, Project);
                using SqliteConnection Connection = new SqliteConnection($"Data Source={FilePath};Mode=ReadOnly;Pooling=False");
                Connection.Open();

                // The other exclusion is still there, and is numbered from one.
                Assert.Equal(new[] { (1.0, 0.0) }, Read("SELECT ObstructionID, 0 FROM Obstructions WHERE Name = 'Shed'"));
                Assert.Single(Read("SELECT ObstructionID, 0 FROM Obstructions"));
                Assert.All(Read("SELECT ObstructionID, 0 FROM ObstructionVertices"), Row => Assert.Equal(1.0, Row.First));

                foreach (string Places in new[]
                {
                    "SELECT CentroidLat, CentroidLon FROM FieldState",
                    "SELECT Latitude, Longitude FROM HaulArrows",
                    "SELECT Latitude, Longitude FROM HaulPaths"
                })
                {
                    List<(double First, double Second)> Found = Read(Places);
                    Assert.NotEmpty(Found);
                    Assert.DoesNotContain(Found, Place => WellInside(Rings, Place.First, Place.Second));
                }

                List<(double First, double Second)> Read(string Sql)
                {
                    using SqliteCommand Command = Connection.CreateCommand();
                    Command.CommandText = Sql;
                    using SqliteDataReader Reader = Command.ExecuteReader();
                    List<(double First, double Second)> Rows = new List<(double First, double Second)>();
                    while (Reader.Read())
                        Rows.Add((Reader.GetDouble(0), Reader.GetDouble(1)));
                    return Rows;
                }
            }
            finally
            {
                TempFile.DeleteIfExists(FilePath);
            }
        }

        /// <summary>
        /// Water is worked out without the area, and leaves the field at its edge as it does at every other edge.
        /// </summary>
        /// <param name="HasDesign">False for a survey without a design.</param>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Water_TreatsTheAreaAsOutside
            (
            bool HasDesign
            )
        {
            ProjectDocument Project = WithBuilding(out _);
            if (!HasDesign)
                Project.DesignGrid = null;

            Assert.Null(WaterElevationGridBuilder.TryBuild(Project, WaterBasisSurfaceKind.Existing, 0)!.Ignored);
            Ignore(Project, true);
            WaterElevationGridBuilder.ElevationGrid Grid = WaterElevationGridBuilder.TryBuild(Project, WaterBasisSurfaceKind.Existing, 0)!;
            int Cells = 0;
            for (int Row = 0; Row < Grid.Rows; Row++)
            {
                for (int Col = 0; Col < Grid.Cols; Col++)
                {
                    if (!Grid.Ignored![Row, Col])
                        continue;

                    Cells++;
                    Assert.True(float.IsNaN(Grid.Dem[Row, Col]));
                }
            }

            Assert.True(Cells > 50);

            // A bowl with its lowest ground round a hole holds water when the hole is missing data, and drains into an ignored area.
            float[,] Bowl = new float[21, 21];
            bool[,] Hole = new bool[21, 21];
            for (int Row = 0; Row < 21; Row++)
            {
                for (int Col = 0; Col < 21; Col++)
                {
                    int Away = Math.Max(Math.Abs(Row - 10), Math.Abs(Col - 10));
                    Hole[Row, Col] = Away <= 2;
                    Bowl[Row, Col] = Away <= 2 ? float.NaN : Away * 0.1f;
                }
            }

            Assert.True(DeepestPond(Bowl, null) > 0.0f);
            Assert.Equal(0.0f, DeepestPond(Bowl, Hole));
        }

        /// <summary>
        /// The field outline is not drawn where it goes through an ignored area.
        /// </summary>
        [Fact]
        public void Border_StopsAtAnAreaOnTheEdge
            (
            )
        {
            ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
            List<(double Lat, double Lon)> Ring = FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid)!;
            Assert.Equal(Ring.Count + 1, Assert.Single(FieldBorder.VisibleParts(Ring, Sample(Project))).Count);

            (double Lat, double Lon) = Ring[Ring.Count / 2];
            Project.Features.AddExclusion(Square(Lat, Lon, 0.0002)).IsIgnored = true;
            Assert.True(Project.ApplyIgnoredAreas());
            Assert.False(Project.ApplyIgnoredAreas());
            FieldSurfaceSampler Surface = Sample(Project);
            Assert.Equal(Ring, FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid)!);
            ExclusionRings Rings = ExclusionRings.FromFeatures(Project.Features);
            IReadOnlyList<IReadOnlyList<(double Lat, double Lon)>> Parts = FieldBorder.VisibleParts(Ring, Surface);
            Assert.NotEmpty(Parts);
            Assert.DoesNotContain(Parts.SelectMany(Part => Part), Point => WellInside(Rings, Point.Lat, Point.Lon));
            Assert.All(Parts, Part => Assert.True(Part.Count >= 2));
        }

        /// <summary>
        /// In 3D the outline is on the surface being viewed, and runs evenly where there is no ground, inside and past the field.
        /// </summary>
        [Fact]
        public void Outline_LiesOnTheViewedSurface
            (
            )
        {
            ProjectDocument Project = Calculated(out _);
            List<(double Lat, double Lon)> Ring = FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid)!;
            (double Lat, double Lon) = Ring[Ring.Count / 2];
            Project.Features.RemoveExclusion(Project.Features.Exclusions[0].Id);
            FeatureVertex[] Corners = Square(Lat, Lon, 0.0002);
            Project.Features.AddExclusion(Corners).IsIgnored = true;
            Project.ApplyIgnoredAreas();
            FieldSurfaceSampler Surface = Sample(Project);
            const int STEPS = 40;
            List<(double Lat, double Lon)> Places = Enumerable.Range(0, Corners.Length * STEPS).Select(Index =>
            {
                FeatureVertex From = Corners[Index / STEPS];
                FeatureVertex To = Corners[((Index / STEPS) + 1) % Corners.Length];
                double Share = (Index % STEPS) / (double)STEPS;
                return (From.Latitude + ((To.Latitude - From.Latitude) * Share), From.Longitude + ((To.Longitude - From.Longitude) * Share));
            }).ToList();

            foreach (FieldContentView View in new[] { FieldContentView.Existing, FieldContentView.Proposed })
            {
                double[] GroundM = Places.Select(Place => Surface.SampleScalar(View, Place.Lat, Place.Lon)).ToArray();
                double[] HeightM = OutlineHeights.Along(Surface, View, Places, true);
                Assert.Contains(GroundM, double.IsNaN);
                Assert.Contains(GroundM, double.IsFinite);
                double MostM = 0.0;
                for (int Index = 0; Index < Places.Count; Index++)
                {
                    int Next = (Index + 1) % Places.Count;
                    if (double.IsFinite(GroundM[Index]))
                        Assert.Equal(GroundM[Index], HeightM[Index]);
                    if (double.IsFinite(GroundM[Index]) && double.IsFinite(GroundM[Next]))
                        MostM = Math.Max(MostM, Math.Abs(GroundM[Next] - GroundM[Index]));
                }

                for (int Index = 0; Index < Places.Count; Index++)
                    Assert.True(Math.Abs(HeightM[(Index + 1) % Places.Count] - HeightM[Index]) <= Math.Max(MostM, 0.05));
            }

            // Without any ground under it, the outline is level.
            double[] Away = OutlineHeights.Along(Surface, FieldContentView.Proposed, new[] { (Lat + 0.02, Lon), (Lat + 0.021, Lon), (Lat + 0.021, Lon + 0.001) }, true);
            Assert.Single(Away.Distinct());
            Assert.True(double.IsFinite(Away[0]));
        }

        /// <summary>
        /// An edge road goes round an ignored area on the field edge, and the machine can build it there.
        /// One in the middle of the field, and one that is not ignored, leave the road where it was.
        /// </summary>
        [Fact]
        public void EdgeRoad_GoesRoundAnAreaOnTheEdge
            (
            )
        {
            const double BED_M = 4.2672;
            const double HEIGHT_M = 0.3048;
            const double SLOPE = 3.0;
            ProjectDocument Project = HaulPlanTests.OpenAgd("TheShop2_2ft.agd");
            List<(double Lat, double Lon)> Ring = FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid)!;
            double West = Ring.Min(Point => Point.Lon);
            double East = Ring.Max(Point => Point.Lon);
            double South = Ring.Min(Point => Point.Lat);
            double North = Ring.Max(Point => Point.Lat);
            (double Lat, double Lon) Nearest(double Lat, double Lon) => Ring.MinBy(Point => Math.Pow(Point.Lat - Lat, 2.0) + Math.Pow((Point.Lon - Lon) * 0.8, 2.0));

            // The south edge, from one side of the area to the other.
            (double Lat, double Lon) Middle = Nearest(South, (West + East) / 2.0);
            (double Lat, double Lon) From = Nearest(South, West + ((East - West) * 0.25));
            (double Lat, double Lon) To = Nearest(South, West + ((East - West) * 0.75));
            FeatureVertex[] Clicks = { new FeatureVertex(From.Lat, From.Lon), new FeatureVertex(To.Lat, To.Lon) };
            List<FeatureVertex> Lay() => new RoadBuildCheck(RoadBuildCheck.KeyFor(Project)!).FollowEdge(Clicks, BED_M, HEIGHT_M, SLOPE);

            List<FeatureVertex> Straight = Lay();
            // Round a much smaller area the sides are too short for the machine to get straight between the corners.
            ExclusionFeature Yard = Project.Features.AddExclusion(Square(Middle.Lat, Middle.Lon, 0.0005));
            ExclusionRings Rings = ExclusionRings.FromFeatures(Project.Features);
            bool Enters(IReadOnlyList<FeatureVertex> Road) => Enumerable.Range(1, Road.Count - 1).Any(Index => Enumerable.Range(0, 201).Any(Step =>
            {
                FeatureVertex A = Road[Index - 1];
                FeatureVertex B = Road[Index];
                UTM.UTMCoordinate Place = UTM.FromLatLon(
                    A.Latitude + ((B.Latitude - A.Latitude) * Step / 200.0),
                    A.Longitude + ((B.Longitude - A.Longitude) * Step / 200.0));
                return Rings.Contains(Place.Easting, Place.Northing);
            }));
            Assert.True(Enters(Straight));
            Assert.True(Enters(Lay()));

            Yard.IsIgnored = true;
            Project.ApplyIgnoredAreas();
            List<FeatureVertex> Round = Lay();
            Assert.True(Round.Count > Straight.Count);
            Assert.False(Enters(Round));
            List<RoadBuildStretch> Stretches = new RoadBuildCheck(RoadBuildCheck.KeyFor(Project)!).Check(Round, BED_M, HEIGHT_M, SLOPE);
            Assert.All(Stretches, Part => Assert.True(Part.CanBuild));

            Project.Features.RemoveExclusion(Yard.Id);
            Project.Features.AddExclusion(Square((South + North) / 2.0, (West + East) / 2.0, 0.0003)).IsIgnored = true;
            Project.ApplyIgnoredAreas();
            Assert.Equal(Straight, Lay());
        }

        /// <summary>
        /// A field that is ignored altogether gives a message instead of a design.
        /// </summary>
        [Fact]
        public void WholeFieldIgnored_GivesAMessage
            (
            )
        {
            ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
            GridBinData Any = Project.DesignGrid!.Bins[0];
            Project.Features.AddExclusion(Square(Any.CentroidLat, Any.CentroidLon, 0.05)).IsIgnored = true;
            Project.ApplyIgnoredAreas();
            InvalidDataException Error = Assert.Throws<InvalidDataException>(() => new FieldCreator().CreateDesign(Project.Survey!, Project.DesignParameters!));
            Assert.Contains("whole field", Error.Message);
            Assert.DoesNotContain(true, Sample(Project).Valid);
            Assert.Same(Project.DesignGrid, DesignBalancer.Balance(Project.DesignGrid!, Project.DesignParameters!, HaulReach.For(Project)));
            Assert.Null(DesignStatistics.Build(Project));
        }

        static private ProjectDocument Calculated
            (
            out ExclusionRings Rings
            )
        {
            ProjectDocument Project = DesignBalancerTests.Calculated();
            Rings = DesignBalancerTests.BlockTheCut(Project);
            return Project;
        }

        /// <summary>
        /// Raises the surveyed ground inside the exclusion, as a building does in LiDAR.
        /// </summary>
        /// <param name="Rings">Outline of the exclusion.</param>
        /// <returns>Project with a calculated design.</returns>
        static private ProjectDocument WithBuilding
            (
            out ExclusionRings Rings
            )
        {
            ProjectDocument Project = Calculated(out Rings);
            foreach (TopologyPoint Point in Project.Survey!.InteriorPoints)
            {
                UTM.UTMCoordinate Place = UTM.FromLatLon(Point.Latitude, Point.Longitude);
                if (Rings.Contains(Place.Easting, Place.Northing))
                    Point.ExistingElevation += BUILDING_M;
            }

            (Project.DesignGrid, _) = new FieldCreator().CreateDesign(Project.Survey, Project.DesignParameters!);
            return Project;
        }

        static private void Ignore
            (
            ProjectDocument Project,
            bool IsIgnored
            )
        {
            Project.Features.Exclusions[0].IsIgnored = IsIgnored;
            Assert.True(Project.ApplyIgnoredAreas());
        }

        static private FieldSurfaceSampler Sample
            (
            ProjectDocument Project
            )
        {
            FieldSurfaceSampler Surface = new FieldSurfaceSampler();
            Surface.BuildFromProject(Project);
            return Surface;
        }

        static private int CellsInside
            (
            HaulGrid Grid,
            ExclusionRings Rings
            )
        {
            int Count = 0;
            for (int Row = 0; Row < Grid.Height; Row++)
            {
                for (int Col = 0; Col < Grid.Width; Col++)
                {
                    (double X, double Y) = Grid.CellCenterXy(Col, Row);
                    Count += Grid.Valid[Row, Col] && Rings.Contains(X, Y) ? 1 : 0;
                }
            }

            return Count;
        }

        static private bool WellInside
            (
            ExclusionRings Rings,
            double Lat,
            double Lon
            )
        {
            UTM.UTMCoordinate Place = UTM.FromLatLon(Lat, Lon);
            return new[] { (-0.5, 0.0), (0.5, 0.0), (0.0, -0.5), (0.0, 0.5) }
                .All(Step => Rings.Contains(Place.Easting + Step.Item1, Place.Northing + Step.Item2));
        }

        static private SliceEnds Across
            (
            ExclusionRings Rings,
            IReadOnlyList<(double Lat, double Lon)> Field
            )
        {
            UTM.UTMCoordinate Zone = UTM.FromLatLon(Field[0].Lat, Field[0].Lon);
            UTM.ToLatLon(Zone.Zone, Zone.IsNorthernHemisphere, Rings.Rings[0].Average(Corner => Corner.X), Rings.Rings[0].Average(Corner => Corner.Y), out double Lat, out _);
            return new SliceEnds(Lat, Field.Min(Point => Point.Lon), Lat, Field.Max(Point => Point.Lon));
        }

        static private FeatureVertex[] Square
            (
            double Lat,
            double Lon,
            double Half
            )
        {
            return new[]
            {
                new FeatureVertex(Lat - Half, Lon - Half),
                new FeatureVertex(Lat - Half, Lon + Half),
                new FeatureVertex(Lat + Half, Lon + Half),
                new FeatureVertex(Lat + Half, Lon - Half)
            };
        }

        static private float DeepestPond
            (
            float[,] Dem,
            bool[,]? Ignored
            )
        {
            WaterLayerCacheEntry Entry = PondingAnalysisEngine.Compute(
                new WaterElevationGridBuilder.ElevationGrid { Dem = Dem, Ignored = Ignored, Rows = Dem.GetLength(0), Cols = Dem.GetLength(1), CellSizeM = 1.0 },
                new WaterSettings { PondingRainfallMm = 100, PondingCurveNumber = 90 },
                WaterBasisSurfaceKind.Existing,
                null);
            return Entry.PondDepthM.Where(float.IsFinite).DefaultIfEmpty(0.0f).Max();
        }
    }
}
