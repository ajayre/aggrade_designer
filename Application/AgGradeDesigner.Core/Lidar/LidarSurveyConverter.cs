using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Survey;

namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// Turns generated points into the survey model used by the rest of the application. The result is the same
    /// as writing the points to an AGS file and importing it.
    /// </summary>
    static public class LidarSurveyConverter
    {
        /// <summary>AGS code of the master benchmark.</summary>
        private const string MASTER_BENCHMARK_CODE = "0mb_4g";

        /// <summary>AGS code of a point on the outline.</summary>
        private const string BOUNDARY_CODE = "2PER";

        /// <summary>AGS code of a point inside the field.</summary>
        private const string INTERIOR_CODE = "3GRD";

        /// <summary>
        /// Converts generated points to a survey
        /// </summary>
        /// <param name="Points">Points in driving order</param>
        /// <returns>Survey with elevations in metres</returns>
        static public SurveyModel ToSurveyModel
            (
            IEnumerable<SurveyPoint> Points
            )
        {
            SurveyModel Survey = new SurveyModel();
            foreach (SurveyPoint Point in Points)
            {
                switch (Point.Kind)
                {
                    case SurveyPointKind.MasterBenchmark:
                        Survey.Benchmarks.Add(new Benchmark(
                            new Coordinate(Point.Location.Latitude, Point.Location.Longitude),
                            MASTER_BENCHMARK_CODE,
                            Point.ElevationM));
                        break;
                    case SurveyPointKind.Boundary:
                        Survey.BoundaryPoints.Add(ToTopologyPoint(Point, BOUNDARY_CODE));
                        break;
                    case SurveyPointKind.Interior:
                        Survey.InteriorPoints.Add(ToTopologyPoint(Point, INTERIOR_CODE));
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(Points));
                }
            }

            return Survey;
        }

        /// <summary>
        /// Converts one ground point
        /// </summary>
        /// <param name="Point">Generated point</param>
        /// <param name="Code">AGS code for its kind</param>
        /// <returns>Survey point</returns>
        static private TopologyPoint ToTopologyPoint
            (
            SurveyPoint Point,
            string Code
            )
        {
            return new TopologyPoint
            {
                Latitude = Point.Location.Latitude,
                Longitude = Point.Location.Longitude,
                ExistingElevation = Point.ElevationM,
                Code = Code
            };
        }
    }
}
