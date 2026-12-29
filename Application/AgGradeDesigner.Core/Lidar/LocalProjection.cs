namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// Converts between latitude/longitude and metres on a plane centred on the field.
    /// A field is small enough that a fixed scale at its centre is accurate to well under GPS error.
    /// </summary>
    public class LocalProjection
    {
        /// <summary>WGS84 equatorial radius in metres.</summary>
        private const double SEMI_MAJOR_AXIS_M = 6378137.0;

        /// <summary>WGS84 first eccentricity squared.</summary>
        private const double ECCENTRICITY_SQUARED = 0.00669437999014;

        /// <summary>Exponent in the meridian radius of curvature formula.</summary>
        private const double MERIDIAN_RADIUS_EXPONENT = 1.5;

        /// <summary>Position that maps to 0, 0.</summary>
        private readonly GeoPoint _Origin;

        /// <summary>Metres north per degree of latitude at the origin.</summary>
        private readonly double _MetersPerDegreeLatitude;

        /// <summary>Metres east per degree of longitude at the origin.</summary>
        private readonly double _MetersPerDegreeLongitude;

        /// <summary>
        /// Creates a projection
        /// </summary>
        /// <param name="Origin">Position that maps to 0, 0</param>
        public LocalProjection
            (
            GeoPoint Origin
            )
        {
            _Origin = Origin;

            double LatitudeRad = Origin.Latitude * LidarUnits.RADIANS_PER_DEGREE;
            double SinLatitude = Math.Sin(LatitudeRad);
            double Curvature = 1.0 - (ECCENTRICITY_SQUARED * SinLatitude * SinLatitude);

            // North-south and east-west radii differ on the ellipsoid, so each axis gets its own scale.
            double MeridianRadius = SEMI_MAJOR_AXIS_M * (1.0 - ECCENTRICITY_SQUARED) / Math.Pow(Curvature, MERIDIAN_RADIUS_EXPONENT);
            double PrimeVerticalRadius = SEMI_MAJOR_AXIS_M / Math.Sqrt(Curvature);
            _MetersPerDegreeLatitude = MeridianRadius * LidarUnits.RADIANS_PER_DEGREE;
            _MetersPerDegreeLongitude = PrimeVerticalRadius * Math.Cos(LatitudeRad) * LidarUnits.RADIANS_PER_DEGREE;
        }

        /// <summary>
        /// Converts a geographic position to the plane
        /// </summary>
        /// <param name="Point">Position to convert</param>
        /// <returns>Metres east and north of the origin</returns>
        public PlanePoint ToPlane
            (
            GeoPoint Point
            )
        {
            return new PlanePoint(
                (Point.Longitude - _Origin.Longitude) * _MetersPerDegreeLongitude,
                (Point.Latitude - _Origin.Latitude) * _MetersPerDegreeLatitude);
        }

        /// <summary>
        /// Converts a plane position back to latitude and longitude
        /// </summary>
        /// <param name="Point">Metres east and north of the origin</param>
        /// <returns>Geographic position</returns>
        public GeoPoint ToGeo
            (
            PlanePoint Point
            )
        {
            return new GeoPoint(
                _Origin.Latitude + (Point.Y / _MetersPerDegreeLatitude),
                _Origin.Longitude + (Point.X / _MetersPerDegreeLongitude));
        }
    }
}
