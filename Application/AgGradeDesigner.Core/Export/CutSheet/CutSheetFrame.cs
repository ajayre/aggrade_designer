using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// Flat metres east and north of one place on the ground. Every map and stake distance on the cut sheet uses it, so north is true north.
    /// </summary>
    public sealed class CutSheetFrame
    {
        /// <summary>WGS84 equatorial radius in metres.</summary>
        private const double EARTH_RADIUS_M = 6378137.0;

        /// <summary>WGS84 first eccentricity squared.</summary>
        private const double ECCENTRICITY_SQUARED = 0.00669437999014;

        private readonly double _MetresPerDegreeLat;
        private readonly double _MetresPerDegreeLon;

        /// <summary>
        /// Starts a frame at a place.
        /// </summary>
        /// <param name="Latitude">Latitude of the origin in degrees.</param>
        /// <param name="Longitude">Longitude of the origin in degrees.</param>
        public CutSheetFrame
            (
            double Latitude,
            double Longitude
            )
        {
            OriginLatitude = Latitude;
            OriginLongitude = Longitude;
            double LatRad = Latitude * Math.PI / GeoConstants.DEGREES_IN_HALF_CIRCLE;
            double SinLat = Math.Sin(LatRad);
            double Curve = 1.0 - (ECCENTRICITY_SQUARED * SinLat * SinLat);
            double AcrossRadiusM = EARTH_RADIUS_M / Math.Sqrt(Curve);
            double AlongRadiusM = AcrossRadiusM * (1.0 - ECCENTRICITY_SQUARED) / Curve;
            _MetresPerDegreeLat = AlongRadiusM * Math.PI / GeoConstants.DEGREES_IN_HALF_CIRCLE;
            _MetresPerDegreeLon = AcrossRadiusM * Math.Cos(LatRad) * Math.PI / GeoConstants.DEGREES_IN_HALF_CIRCLE;
        }

        /// <summary>Latitude of the origin in degrees.</summary>
        public double OriginLatitude { get; }

        /// <summary>Longitude of the origin in degrees.</summary>
        public double OriginLongitude { get; }

        /// <summary>
        /// Gets the distances east and north of the origin.
        /// </summary>
        /// <param name="Latitude">Latitude in degrees.</param>
        /// <param name="Longitude">Longitude in degrees.</param>
        /// <returns>Metres east and north.</returns>
        public (double East, double North) ToLocal
            (
            double Latitude,
            double Longitude
            )
        {
            return ((Longitude - OriginLongitude) * _MetresPerDegreeLon, (Latitude - OriginLatitude) * _MetresPerDegreeLat);
        }

        /// <summary>
        /// Gets the place at a distance from the origin.
        /// </summary>
        /// <param name="East">Metres east.</param>
        /// <param name="North">Metres north.</param>
        /// <returns>Latitude and longitude in degrees.</returns>
        public (double Latitude, double Longitude) ToLatLon
            (
            double East,
            double North
            )
        {
            return (OriginLatitude + (North / _MetresPerDegreeLat), OriginLongitude + (East / _MetresPerDegreeLon));
        }

        /// <summary>
        /// Finds the master benchmark.
        /// </summary>
        /// <param name="Benchmarks">Survey benchmarks.</param>
        /// <returns>The benchmark named MB, or the first one, or null when there are none.</returns>
        static public Benchmark? FindMaster
            (
            IReadOnlyList<Benchmark> Benchmarks
            )
        {
            return Benchmarks.FirstOrDefault(Mark => (Mark.Name ?? string.Empty).Contains("MB", StringComparison.OrdinalIgnoreCase))
                ?? Benchmarks.FirstOrDefault();
        }
    }
}
