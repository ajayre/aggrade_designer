using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Tests.Haul;
using AgGradeDesigner.Core.Tests.TestFixtures;

using Xunit.Abstractions;

namespace AgGradeDesigner.Core.Tests.Features
{
    /// <summary>
    /// Tests for drawing, naming, saving, and hauling around exclusions.
    /// </summary>
    public sealed class ExclusionTests
    {
        /// <summary>Half of the 14 ft machine in metres, less what a half-metre room map can be off by.</summary>
        private const double NEAREST_M = 1.7;

        /// <summary>Receives the plan figures.</summary>
        private readonly ITestOutputHelper _Output;

        /// <summary>
        /// Creates the tests.
        /// </summary>
        /// <param name="Output">Test output.</param>
        public ExclusionTests
            (
            ITestOutputHelper Output
            )
        {
            _Output = Output;
        }

        /// <summary>
        /// A name generated when these were called obstructions is replaced, and one the user typed is kept.
        /// </summary>
        [Fact]
        public void OldDefaultName_IsReplaced
            (
            )
        {
            Assert.Equal("Exclusion 2", new ExclusionFeature("obstruction_2", Array.Empty<FeatureVertex>(), ExclusionFeature.WithoutOldDefault("obstruction_2", "Obstruction 2")).Name);
            Assert.Equal("Obstruction 3", ExclusionFeature.WithoutOldDefault("obstruction_2", "Obstruction 3"));
            Assert.Equal("Pond", ExclusionFeature.WithoutOldDefault("obstruction_2", "Pond"));
        }

        /// <summary>
        /// Clicks make a named exclusion. The next one gets the next number, and a deleted number is not used again.
        /// </summary>
        [Fact]
        public void Draw_NamesAndNumbersExclusions
            (
            )
        {
            FieldFeatureSet Features = new FieldFeatureSet();
            FeatureEditSession Session = new FeatureEditSession();
            Session.BeginAddExclusion(ExclusionFeature.DefaultName(Features.NextExclusionNumber));
            Click(Session, 3);
            Assert.True(Session.TryCommit(Features));
            Assert.False(Session.IsActive);
            Assert.Equal("Exclusion 1", Features.Exclusions[0].Name);
            Assert.Equal(3, Features.Exclusions[0].Vertices.Count);

            Session.BeginAddExclusion(ExclusionFeature.DefaultName(Features.NextExclusionNumber));
            Session.SetExclusionName("  Power pole ");
            Session.SetExclusionName(" ");
            Click(Session, 4);
            Assert.True(Session.TryCommit(Features));
            Assert.Equal("Power pole", Features.Exclusions[1].Name);

            Assert.True(Features.RemoveExclusion("obstruction_2"));
            Assert.Equal("obstruction_3", Features.AddExclusion(Features.Exclusions[0].Vertices).Id);
            Assert.Equal("Exclusion 3", Features.Exclusions[1].Name);
        }

        /// <summary>
        /// Two corners have no inside, so nothing is saved and the edit ends.
        /// </summary>
        [Fact]
        public void Draw_DropsTwoCorners
            (
            )
        {
            FieldFeatureSet Features = new FieldFeatureSet();
            FeatureEditSession Session = new FeatureEditSession();
            Session.BeginAddExclusion("Pond");
            Click(Session, 2);

            Assert.False(Session.TryCommit(Features));
            Assert.False(Session.IsActive);
            Assert.Empty(Features.Exclusions);
        }

        /// <summary>
        /// Editing moves a corner and changes the name only when it is saved, and the project file keeps both.
        /// </summary>
        [Fact]
        public void Edit_AndProjectRoundTrip
            (
            )
        {
            ProjectDocument Project = new ProjectDocument();
            FeatureEditSession Session = new FeatureEditSession();
            Session.BeginAddExclusion("Pond");
            Click(Session, 5);
            Session.TryCommit(Project.Features);
            ExclusionFeature Pond = Project.Features.Exclusions[0];

            Session.BeginEditExclusion(Pond);
            Session.SetExclusionName("Big pond");
            Assert.True(Session.TryMoveEditableVertex(0, 40.5, -93.5));
            Session.Cancel();
            Assert.Equal("Pond", Pond.Name);

            Session.BeginEditExclusion(Pond);
            Session.SetExclusionName("Big pond");
            Session.TryMoveEditableVertex(0, 40.5, -93.5);
            Assert.True(Session.TryCommit(Project.Features));

            string Path = TempFile.Path(ProjectDocument.FILE_EXTENSION);
            try
            {
                AgDesignSerializer.Save(Project, Path);
                ProjectDocument Loaded = AgDesignSerializer.Load(Path);
                ExclusionFeature Read = Assert.Single(Loaded.Features.Exclusions);
                Assert.Equal("Big pond", Read.Name);
                Assert.Equal((40.5, -93.5), (Read.Vertices[0].Latitude, Read.Vertices[0].Longitude));
                Assert.Equal(ExclusionRings.FromFeatures(Project.Features), ExclusionRings.FromFeatures(Loaded.Features));
                Assert.Equal("obstruction_2", Loaded.Features.AddExclusion(Read.Vertices).Id);
            }
            finally
            {
                TempFile.DeleteIfExists(Path);
            }
        }

        /// <summary>
        /// A real field with a block in the middle: no waypoint comes near it, no haul or landplane pass changes it,
        /// and the plan remembers what it was made around.
        /// </summary>
        [Fact]
        public void Haul_KeepsOutOfTheExclusion
            (
            )
        {
            ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
            HaulData Bare = HaulEngineService.Generate(Project, Project.HaulSettings);
            Assert.True(Bare.Payload.PlannedExclusions().Equals(ExclusionRings.FromFeatures(Project.Features)));

            // Put it where the bare plan works hardest, so staying out of it is no accident.
            HaulGrid Grid = Bare.Grid;
            (double X, double Y) Busy = Grid.CellCenterXy(Grid.Width / 2, Grid.Height / 2);
            double[] East = { -8.0, 9.0, 12.0, -3.0 };
            double[] North = { -10.0, -6.0, 8.0, 11.0 };
            List<FeatureVertex> Corners = new List<FeatureVertex>();
            for (int Index = 0; Index < East.Length; Index++)
            {
                UTM.ToLatLon(Grid.Zone, Grid.IsNorthern, Busy.X + East[Index], Busy.Y + North[Index], out double Latitude, out double Longitude);
                Corners.Add(new FeatureVertex(Latitude, Longitude));
            }

            Project.Features.AddExclusion(Corners, "Shed");
            ExclusionRings Rings = ExclusionRings.FromFeatures(Project.Features);
            Assert.False(Bare.Payload.PlannedExclusions().Equals(Rings));
            Assert.Contains(Bare.Payload.GuidancePoints, Point => Rings.Contains(Point.X, Point.Y));

            HaulData Data = HaulEngineService.Generate(Project, Project.HaulSettings);
            _Output.WriteLine(Bare.Payload.Messages[0]);
            _Output.WriteLine(Data.Payload.Messages[0]);
            Assert.True(Data.IsValid);
            Assert.True(Data.Payload.PlannedExclusions().Equals(Rings));
            double Nearest = Data.Payload.GuidancePoints.Min(Point => Rings.Contains(Point.X, Point.Y) ? 0.0 : FromRing(Point.X, Point.Y, Rings.Rings[0]));
            _Output.WriteLine($"nearest waypoint {Nearest:F2} m");
            Assert.True(Nearest > NEAREST_M, Nearest.ToString());

            LandplaneResult Plane = LandplaneService.Simulate(Project, Data, Project.HaulSettings)!;
            Assert.DoesNotContain(
                Data.Payload.OrderedPasses.Concat(Plane.Passes.Select(Pass => Pass.Change)).SelectMany(Pass => Pass.Cells),
                Cell =>
                {
                    (double X, double Y) = Data.Grid.CellCenterXy(Cell % Data.Grid.Width, Cell / Data.Grid.Width);
                    return Rings.Contains(X, Y);
                });

            HaulPersistedPayload Read = HaulDataSerializer.DeserializePayload(HaulDataSerializer.SerializePayload(Data.Payload))!;
            Assert.True(Read.PlannedExclusions().Equals(Rings));
        }

        /// <summary>
        /// The proposed ground, the cut and fill, and a slice all keep the existing ground inside an exclusion,
        /// and the design outside it stays the same.
        /// </summary>
        [Fact]
        public void ProposedSurface_KeepsTheExistingGroundInside
            (
            )
        {
            ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
            FieldSurfaceSampler Bare = new FieldSurfaceSampler();
            Bare.BuildFromProject(Project);
            IReadOnlyList<(double Lat, double Lon)> Edge = FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid)!;
            double Latitude = (Edge.Min(Point => Point.Lat) + Edge.Max(Point => Point.Lat)) / 2.0;
            double Longitude = (Edge.Min(Point => Point.Lon) + Edge.Max(Point => Point.Lon)) / 2.0;
            const double HALF_DEG = 0.0002;
            Project.Features.AddExclusion(new[]
            {
                new FeatureVertex(Latitude - HALF_DEG, Longitude - HALF_DEG),
                new FeatureVertex(Latitude - HALF_DEG, Longitude + HALF_DEG),
                new FeatureVertex(Latitude + HALF_DEG, Longitude + HALF_DEG),
                new FeatureVertex(Latitude + HALF_DEG, Longitude - HALF_DEG)
            });

            ExclusionRings Rings = ExclusionRings.FromFeatures(Project.Features);
            FieldSurfaceSampler Surface = new FieldSurfaceSampler();
            Surface.BuildFromProject(Project);
            Assert.Equal(Bare.Existing, Surface.Existing);
            int Inside = 0;
            int Changed = 0;
            for (int Index = 0; Index < Surface.Valid.Length; Index++)
            {
                if (!Surface.Valid[Index])
                    continue;

                double Lat = Surface.MaxLat - ((Surface.MaxLat - Surface.MinLat) * (Index / Surface.SampleWidth) / (Surface.SampleHeight - 1));
                double Lon = Surface.MinLon + ((Surface.MaxLon - Surface.MinLon) * (Index % Surface.SampleWidth) / (Surface.SampleWidth - 1));
                UTM.UTMCoordinate Place = UTM.FromLatLon(Lat, Lon);
                bool Kept = Rings.Contains(Place.Easting, Place.Northing);
                Assert.Equal(Kept ? Surface.Existing[Index] : Bare.Proposed[Index], Surface.Proposed[Index]);
                Inside += Kept ? 1 : 0;
                Changed += Surface.Proposed[Index] != Bare.Proposed[Index] ? 1 : 0;
            }

            _Output.WriteLine($"{Inside} samples inside, {Changed} changed");
            Assert.True(Changed > 0);

            IReadOnlyList<(double Lat, double Lon)> Ring = SliceGeometry.BoundaryOf(Project)!;
            SliceEnds Across = new SliceGeometry(Ring).ThroughMiddle(SliceKind.EastWest);
            SliceProfile Before = SliceGround.FromDesign(Project.DesignGrid!, Ring).Cut(Across)!;
            SliceProfile After = SliceGround.FromDesign(Project.DesignGrid!, Ring, Rings).Cut(Across)!;
            int Middle = After.DistanceM.Length / 2;
            Assert.NotEqual(Before.OriginalM[Middle], Before.ProposedM![Middle], 3);
            Assert.Equal(After.OriginalM[Middle], After.ProposedM![Middle], 9);
            Assert.Equal(Before.ProposedM[2], After.ProposedM[2]);
        }

        /// <summary>
        /// A place past the field has the height of the nearest edge, and a place in the field has its own.
        /// </summary>
        [Fact]
        public void PastTheField_TheEdgeHeightCarriesOn
            (
            )
        {
            FieldSurfaceSampler Surface = new FieldSurfaceSampler();
            Surface.BuildFromProject(HaulPlanTests.OpenAgd("Shop Test Area C.agd"));
            int Row = Surface.SampleHeight / 2;
            int East = Enumerable.Range(0, Surface.SampleWidth).Last(Col => Surface.Valid[(Row * Surface.SampleWidth) + Col]);
            double Lat = Surface.MaxLat - ((Surface.MaxLat - Surface.MinLat) * Row / (Surface.SampleHeight - 1));
            double Lon = Surface.MinLon + ((Surface.MaxLon - Surface.MinLon) * East / (Surface.SampleWidth - 1));
            double EdgeM = Surface.Existing[(Row * Surface.SampleWidth) + East];
            Assert.True(EdgeM > Surface.MinElevation + 0.02);

            Assert.True(double.IsNaN(Surface.SampleExisting(Lat, Lon + 0.0003)));
            Assert.Equal(EdgeM, Surface.SampleScalarPastEdge(FieldContentView.Existing, Lat, Lon + 0.0003), 1);
            double Middle = (Surface.MinLon + Surface.MaxLon) / 2.0;
            Assert.Equal(Surface.SampleProposed(Lat, Middle), Surface.SampleScalarPastEdge(FieldContentView.Proposed, Lat, Middle));
        }

        /// <summary>
        /// A road through an exclusion shows as one the machine cannot build there.
        /// </summary>
        [Fact]
        public void RoadCheck_SeesTheExclusion
            (
            )
        {
            ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
            Project.HaulSettings.LeaveFieldFt = 100.0;
            RoadBuildCheckKey Before = RoadBuildCheck.KeyFor(Project)!;
            Assert.Equal(Before, RoadBuildCheck.KeyFor(Project));

            IReadOnlyList<(double Lat, double Lon)> Edge = FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid)!;
            double Latitude = (Edge.Min(Point => Point.Lat) + Edge.Max(Point => Point.Lat)) / 2.0;
            double West = Edge.Min(Point => Point.Lon);
            double Width = Edge.Max(Point => Point.Lon) - West;
            FeatureVertex[] Road = { new FeatureVertex(Latitude, West + (0.3 * Width)), new FeatureVertex(Latitude, West + (0.7 * Width)) };
            double Middle = West + (0.5 * Width);
            const double HALF_DEG = 0.00004;
            Project.Features.AddExclusion(new[]
            {
                new FeatureVertex(Latitude - HALF_DEG, Middle - HALF_DEG),
                new FeatureVertex(Latitude - HALF_DEG, Middle + HALF_DEG),
                new FeatureVertex(Latitude + HALF_DEG, Middle + HALF_DEG),
                new FeatureVertex(Latitude + HALF_DEG, Middle - HALF_DEG)
            });
            RoadBuildCheckKey After = RoadBuildCheck.KeyFor(Project)!;
            Assert.NotEqual(Before, After);

            Assert.All(new RoadBuildCheck(Before).Check(Road, 4.2672, 0.3048, 3.0), Part => Assert.True(Part.CanBuild));
            Assert.Contains(new RoadBuildCheck(After).Check(Road, 4.2672, 0.3048, 3.0), Part => !Part.CanBuild && (Part.From.Longitude <= Middle) && (Part.To.Longitude >= Middle));
        }

        /// <summary>
        /// Clicks corners round a circle.
        /// </summary>
        /// <param name="Session">Open session.</param>
        /// <param name="Corners">Number of corners.</param>
        private static void Click
            (
            FeatureEditSession Session,
            int Corners
            )
        {
            for (int Index = 0; Index < Corners; Index++)
            {
                (double Sin, double Cos) = Math.SinCos(Index * 2.0 * Math.PI / Corners);
                Session.AppendExclusionVertex(40.1 + (0.001 * Sin), -93.4 + (0.001 * Cos));
            }
        }

        /// <summary>
        /// Measures from a place to the outline.
        /// </summary>
        /// <param name="X">Easting in metres.</param>
        /// <param name="Y">Northing in metres.</param>
        /// <param name="Ring">Outline.</param>
        /// <returns>Distance in metres.</returns>
        private static double FromRing
            (
            double X,
            double Y,
            IReadOnlyList<(double X, double Y)> Ring
            )
        {
            return Enumerable.Range(0, Ring.Count).Min(Index =>
            {
                (double X, double Y) A = Ring[Index];
                (double X, double Y) B = Ring[(Index + 1) % Ring.Count];
                double Dx = B.X - A.X;
                double Dy = B.Y - A.Y;
                double Share = Math.Clamp((((X - A.X) * Dx) + ((Y - A.Y) * Dy)) / ((Dx * Dx) + (Dy * Dy)), 0.0, 1.0);
                return Math.Sqrt(Math.Pow(X - A.X - (Share * Dx), 2.0) + Math.Pow(Y - A.Y - (Share * Dy), 2.0));
            });
        }
    }
}
