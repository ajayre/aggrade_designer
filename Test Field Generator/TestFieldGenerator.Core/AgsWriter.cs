using System.Globalization;

namespace TestFieldGenerator.Core
{
    /// <summary>
    /// Writes a survey as an AGS file. Each line is latitude, longitude, elevation in metres and a point code.
    /// </summary>
    static public class AgsWriter
    {
        /// <summary>Line ending found in real AGS files, used whatever the current platform.</summary>
        private const string LINE_ENDING = "\r\n";

        /// <summary>Nine decimals of a degree, about 0.1 mm, as in real AGS files.</summary>
        private const string DEGREES_FORMAT = "0.#########";

        /// <summary>Elevations are written to the millimetre.</summary>
        private const string ELEVATION_FORMAT = "0.###";

        /// <summary>
        /// Writes a survey, replacing any existing content
        /// </summary>
        /// <param name="Output">Where to write</param>
        /// <param name="Points">Points in file order. The master benchmark must be first</param>
        static public void Write
            (
            TextWriter Output,
            IEnumerable<SurveyPoint> Points
            )
        {
            foreach (SurveyPoint Point in Points)
            {
                // Invariant culture keeps the decimal point on systems that normally use a comma.
                Output.Write(Point.Location.Latitude.ToString(DEGREES_FORMAT, CultureInfo.InvariantCulture));
                Output.Write(", ");
                Output.Write(Point.Location.Longitude.ToString(DEGREES_FORMAT, CultureInfo.InvariantCulture));
                Output.Write(", ");
                Output.Write(Point.ElevationM.ToString(ELEVATION_FORMAT, CultureInfo.InvariantCulture));
                Output.Write(", ");
                Output.Write(GetCode(Point.Kind));
                Output.Write(LINE_ENDING);
            }
        }

        /// <summary>
        /// Finds the AGS code for a kind of point
        /// </summary>
        /// <param name="Kind">Kind of point</param>
        /// <returns>Code used in the fourth column</returns>
        static private string GetCode
            (
            SurveyPointKind Kind
            )
        {
            switch (Kind)
            {
                case SurveyPointKind.MasterBenchmark:
                    return "0mb_4g";
                case SurveyPointKind.Boundary:
                    return "2PER";
                case SurveyPointKind.Interior:
                    return "3GRD";
                default:
                    throw new ArgumentOutOfRangeException(nameof(Kind));
            }
        }
    }
}
