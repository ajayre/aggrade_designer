using System.Reflection;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Tests.Integration;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.ViewModels;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Verifies that the proposed ground is shown with the roads and well pads built in, before any haul is planned.
    /// </summary>
    public sealed class FinishedGroundTests
    {
        private const double BED_M = 4.2672;
        private const double HEIGHT_M = 0.3048;
        private const double SLOPE = 3.0;
        private const double PAD_M = 27.432;

        /// <summary>Least rise of a road or pad that counts as built, in metres.</summary>
        private const double RAISED_M = 0.15;

        /// <summary>
        /// Creating a design builds the roads and pads that were drawn before it, and later edits change them.
        /// </summary>
        [Fact]
        public async Task MainWindow_ShowsRoadsAndPadsInTheDesign
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                MainWindowViewModel ViewModel = new MainWindowViewModel();
                ProjectDocument Project = ViewModel.Project;
                SurveyModel Survey = new SurveyModel();
                Survey.LoadFromMultiplane(Path.Combine(TestDataPaths.TestDataDirectory, "MultiPlane.txt"));
                Project.Survey = Survey;
                Project.SurveySourceFormat = SurveySourceFormat.Multiplane;
                AddFeatures(Project);
                Call(ViewModel, "RefreshAll");
                int Prepared = 0;
                ViewModel.PrepareViewerAsync = (_, _) =>
                {
                    Prepared++;
                    return Task.FromResult(false);
                };

                await (Task)Call(ViewModel, "CalculateDesignAsync", new DesignParameters { MainSlopePercent = 0.1, CutFillRatio = 1.2 })!;
                Assert.Equal(1, Prepared);
                Assert.Null(Project.FinishedGround!.Problem);
                Assert.True(RoadRise(Project) > RAISED_M);
                Assert.True(PadRise(Project) > RAISED_M);

                // The haul engine starts from the design, so that must stay a plane.
                Assert.True(DesignPlaneFitter.FitsPlane(Project.DesignGrid!));

                // A new pad size builds it again, once, and a new name does not.
                HaulGrid First = Project.ShownFinishedGround!;
                Project.Features.Wells[0].PadDiameterM = PAD_M * 1.5;
                Assert.Null(Project.ShownFinishedGround);
                Call(ViewModel, "RefreshFinishedGroundAfterEditAsync");
                await (Task)Call(ViewModel, "RefreshFinishedGroundAfterEditAsync")!;
                Assert.Equal(2, Prepared);
                Assert.NotSame(First, Project.ShownFinishedGround);
                await (Task)Call(ViewModel, "RefreshFinishedGroundAfterEditAsync")!;
                Assert.Equal(2, Prepared);

                // Without the road the ground there is the design again, and without either nothing is built.
                Project.Features.RemoveRoad(Project.Features.Roads[0].Id);
                await (Task)Call(ViewModel, "RefreshFinishedGroundAfterEditAsync")!;
                Assert.True(Math.Abs(RoadRise(Project)) < 0.02);
                Assert.True(PadRise(Project) > RAISED_M);
                Project.Features.RemoveWell(Project.Features.Wells[0].Id);
                await (Task)Call(ViewModel, "RefreshFinishedGroundAfterEditAsync")!;
                Assert.Null(Project.FinishedGround);
                Assert.Equal(4, Prepared);
                return true;
            });
        }

        /// <summary>
        /// The proposed ground without a haul plan is the finished ground that the haul view compares with.
        /// </summary>
        [Fact]
        public void Proposed_IsWhatTheHaulViewComparesWith
            (
            )
        {
            ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
            List<(double Lat, double Lon)> Ring = FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid)!;
            double Lat = (Ring.Min(Point => Point.Lat) + Ring.Max(Point => Point.Lat)) / 2.0;
            double West = Ring.Min(Point => Point.Lon);
            double Width = Ring.Max(Point => Point.Lon) - West;
            Project.Features.AddRoad(new[] { new FeatureVertex(Lat, West + (0.3 * Width)), new FeatureVertex(Lat, West + (0.7 * Width)) }, BED_M, HEIGHT_M, SLOPE);
            Project.FinishedGround = FinishedGround.Build(Project);
            Assert.Null(Project.FinishedGround.Problem);

            FieldSurfaceSampler Surface = new FieldSurfaceSampler();
            Surface.BuildFromProject(Project);
            HaulData Data = HaulEngineService.Generate(Project, Project.HaulSettings);
            HaulSurfaceBuilder.BuildHaulLeveledChannelForScrubIndex(Data, Project, 0, Surface);
            int Compared = 0;
            for (int Index = 0; Index < Surface.Valid.Length; Index++)
            {
                if (!Surface.Valid[Index] || double.IsNaN(Surface.HaulTarget[Index]))
                    continue;

                Assert.Equal(Surface.HaulTarget[Index], Surface.Proposed[Index], 6);
                Compared++;
            }

            Assert.True(Compared > 1000);
            FieldSurfaceSampler.ComputeScalarRangeFromProject(Project, FieldContentView.Proposed, out double Low, out double High);
            Assert.All(Enumerable.Range(0, Surface.Valid.Length).Where(Index => Surface.Valid[Index]), Index => Assert.InRange(Surface.Proposed[Index], Low - 0.01, High + 0.01));

            // A slice along the middle of the field crosses the road.
            SliceProfile Slice = SliceGround.FromFinished(Project.ShownFinishedGround!, ExclusionRings.FromFeatures(Project.Features))
                .Cut(new SliceEnds(Ring.Min(Point => Point.Lat), West + (Width / 2.0), Ring.Max(Point => Point.Lat), West + (Width / 2.0)))!;
            SliceProfile Plain = SliceGround.FromDesign(Project.DesignGrid!, Ring)
                .Cut(new SliceEnds(Ring.Min(Point => Point.Lat), West + (Width / 2.0), Ring.Max(Point => Point.Lat), West + (Width / 2.0)))!;
            Assert.Null(Slice.CurrentM);
            int Middle = Slice.ProposedM!.Length / 2;
            Assert.True(Slice.ProposedM[Middle] > Plain.ProposedM![Plain.ProposedM.Length / 2] + RAISED_M);
        }

        /// <summary>
        /// A machine the engine refuses gives a reason, and the design is shown as it is.
        /// </summary>
        [Fact]
        public void Build_KeepsTheDesignWhenTheEngineRefuses
            (
            )
        {
            ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
            Project.Features.AddWell(Project.DesignGrid!.Bins[0].CentroidLat, Project.DesignGrid.Bins[0].CentroidLon, PAD_M);
            Project.HaulSettings.CutFillRatio = -1.0;
            Project.FinishedGround = FinishedGround.Build(Project);
            Assert.False(string.IsNullOrEmpty(Project.FinishedGround.Problem));
            Assert.True(Project.FinishedGround.IsCurrent(Project));
            Assert.Null(Project.ShownFinishedGround);
        }

        static private void AddFeatures
            (
            ProjectDocument Project
            )
        {
            // Where they were in the project that showed neither.
            Project.Features.AddWell(36.447610754288661, -90.72369723083618, PAD_M);
            Project.Features.AddRoad(
                new[] { new FeatureVertex(36.447616124519058, -90.723701745624481), new FeatureVertex(36.447603441403793, -90.720956214072586) },
                BED_M,
                HEIGHT_M,
                SLOPE);
        }

        static private double RoadRise(ProjectDocument Project) => Rise(Project, 36.44761, -90.7225);

        static private double PadRise(ProjectDocument Project) => Rise(Project, 36.44761, -90.72373);

        /// <summary>
        /// Measures how far the shown ground is above the design 40 m to the north. The design falls to the north or south only.
        /// </summary>
        static private double Rise
            (
            ProjectDocument Project,
            double Lat,
            double Lon
            )
        {
            const double AWAY_DEG = 0.00036;
            FieldSurfaceSampler Surface = new FieldSurfaceSampler();
            Surface.BuildFromProject(Project);
            return Surface.SampleProposed(Lat, Lon) - ((Surface.SampleProposed(Lat - AWAY_DEG, Lon) + Surface.SampleProposed(Lat + AWAY_DEG, Lon)) / 2.0);
        }

        static private object? Call
            (
            MainWindowViewModel ViewModel,
            string Name,
            params object[] Arguments
            )
        {
            return typeof(MainWindowViewModel).GetMethod(Name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(ViewModel, Arguments);
        }
    }
}
