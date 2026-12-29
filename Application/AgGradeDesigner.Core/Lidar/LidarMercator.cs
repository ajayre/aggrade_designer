namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// Web Mercator conversions (EPSG:3857). The map and the elevation service both use this projection,
    /// so requesting elevation in it lets the relief preview line up with the imagery exactly.
    /// </summary>
    static public class LidarMercator
    {
        /// <summary>Sphere radius used by Web Mercator, in metres.</summary>
        private const double SPHERE_RADIUS_M = 6378137.0;

        /// <summary>Quarter turn in radians.</summary>
        private const double QUARTER_TURN_RAD = Math.PI / 4;

        /// <summary>Half turn offset used by the inverse latitude formula, in radians.</summary>
        private const double RIGHT_ANGLE_RAD = Math.PI / 2;

        /// <summary>
        /// Converts a longitude to an easting
        /// </summary>
        /// <param name="Longitude">Decimal degrees</param>
        /// <returns>Web Mercator X in metres</returns>
        static public double ToX
            (
            double Longitude
            )
        {
            return SPHERE_RADIUS_M * Longitude * LidarUnits.RADIANS_PER_DEGREE;
        }

        /// <summary>
        /// Converts a latitude to a northing
        /// </summary>
        /// <param name="Latitude">Decimal degrees</param>
        /// <returns>Web Mercator Y in metres</returns>
        static public double ToY
            (
            double Latitude
            )
        {
            return SPHERE_RADIUS_M * Math.Log(Math.Tan(QUARTER_TURN_RAD + (Latitude * LidarUnits.RADIANS_PER_DEGREE / 2)));
        }

        /// <summary>
        /// Converts Web Mercator back to latitude and longitude
        /// </summary>
        /// <param name="X">Easting in metres</param>
        /// <param name="Y">Northing in metres</param>
        /// <returns>Geographic position</returns>
        static public GeoPoint ToGeo
            (
            double X,
            double Y
            )
        {
            double LatitudeRad = (2 * Math.Atan(Math.Exp(Y / SPHERE_RADIUS_M))) - RIGHT_ANGLE_RAD;
            return new GeoPoint(LatitudeRad / LidarUnits.RADIANS_PER_DEGREE, X / SPHERE_RADIUS_M / LidarUnits.RADIANS_PER_DEGREE);
        }
    }
}
