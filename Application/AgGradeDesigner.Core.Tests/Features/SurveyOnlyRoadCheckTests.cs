using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Tests.TestFixtures;

namespace AgGradeDesigner.Core.Tests.Features
{
    /// <summary>
    /// Tests for the road check on a field that has a survey and no design.
    /// The survey was driven in passes much further apart than the machine is wide.
    /// </summary>
    public sealed class SurveyOnlyRoadCheckTests
    {
        /// <summary>Bed width in metres.</summary>
        private const double BED_M = 4.2672;

        /// <summary>Height in metres.</summary>
        private const double HEIGHT_M = 0.3048;

        /// <summary>Side slope.</summary>
        private const double SLOPE = 3.0;

        /// <summary>
        /// Roads both along and across the survey passes can be built, with and without a surveyed boundary.
        /// </summary>
        /// <param name="HasBoundary">False to leave out the boundary points, so the edge is worked out from the passes.</param>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Check_BuildsRoadsBetweenThePasses
            (
            bool HasBoundary
            )
        {
            ProjectDocument Project = Open(HasBoundary);
            RoadBuildCheck Check = new RoadBuildCheck(RoadBuildCheck.KeyFor(Project)!);
            FeatureVertex Place(double East, double North) => At(Project, East, North);

            Assert.All(Check.Check(new[] { Place(0.2, 0.5), Place(0.8, 0.5) }, BED_M, HEIGHT_M, SLOPE), Part => Assert.True(Part.CanBuild));
            Assert.All(Check.Check(new[] { Place(0.5, 0.2), Place(0.5, 0.8) }, BED_M, HEIGHT_M, SLOPE), Part => Assert.True(Part.CanBuild));

            RoadReachArea Area = Check.Reach(Check.LanesAcross(BED_M, HEIGHT_M, SLOPE));

            // Only the ground near the field edge may be short of room. The middle half of the map is well away from it.
            for (int Row = Area.Height / 4; Row < Area.Height * 3 / 4; Row++)
            {
                for (int Column = Area.Width / 4; Column < Area.Width * 3 / 4; Column++)
                    Assert.Equal(RoadReachKind.AnyDirection, Area.Cells[(Row * Area.Width) + Column]);
            }
        }

        /// <summary>
        /// Ground past the field edge still cannot have a road.
        /// </summary>
        [Fact]
        public void Check_RefusesARoadPastTheEdge
            (
            )
        {
            ProjectDocument Project = Open(true);
            RoadBuildCheck Check = new RoadBuildCheck(RoadBuildCheck.KeyFor(Project)!);
            List<RoadBuildStretch> Stretches = Check.Check(new[] { At(Project, 0.5, 0.5), At(Project, 1.2, 0.5) }, BED_M, HEIGHT_M, SLOPE);

            Assert.True(Stretches[0].CanBuild);
            Assert.False(Stretches[^1].CanBuild);
        }

        /// <summary>
        /// Reads the survey into a project with no design.
        /// </summary>
        /// <param name="HasBoundary">False to leave out the boundary points.</param>
        /// <returns>The project.</returns>
        static private ProjectDocument Open
            (
            bool HasBoundary
            )
        {
            SurveyModel Survey = new SurveyModel();
            Survey.LoadFromMultiplane(Path.Combine(TestDataPaths.TestDataDirectory, "MultiPlane.txt"));
            if (!HasBoundary)
                Survey.BoundaryPoints.Clear();

            return new ProjectDocument { Survey = Survey };
        }

        /// <summary>
        /// Finds a place by its share of the way across the survey.
        /// </summary>
        /// <param name="Project">Project with the survey.</param>
        /// <param name="East">Share of the way from west to east.</param>
        /// <param name="North">Share of the way from south to north.</param>
        /// <returns>The place.</returns>
        static private FeatureVertex At
            (
            ProjectDocument Project,
            double East,
            double North
            )
        {
            List<TopologyPoint> Points = Project.Survey!.InteriorPoints.ToList();
            double South = Points.Min(Point => Point.Latitude);
            double West = Points.Min(Point => Point.Longitude);
            return new FeatureVertex(
                South + ((Points.Max(Point => Point.Latitude) - South) * North),
                West + ((Points.Max(Point => Point.Longitude) - West) * East));
        }
    }
}
