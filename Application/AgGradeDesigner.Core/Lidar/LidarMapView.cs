namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// Where the USGS LiDAR map was last looking, remembered between uses.
    /// </summary>
    public sealed class LidarMapView
    {
        /// <summary>Starting latitude, the middle of the US.</summary>
        private const double DEFAULT_LATITUDE = 38.5;

        /// <summary>Starting longitude, the middle of the US.</summary>
        private const double DEFAULT_LONGITUDE = -96.0;

        /// <summary>Starting zoom, which shows the whole country.</summary>
        private const double DEFAULT_ZOOM = 5;

        /// <summary>Latitude at the centre of the map.</summary>
        public double Latitude { get; set; } = DEFAULT_LATITUDE;

        /// <summary>Longitude at the centre of the map.</summary>
        public double Longitude { get; set; } = DEFAULT_LONGITUDE;

        /// <summary>Map zoom level.</summary>
        public double Zoom { get; set; } = DEFAULT_ZOOM;
    }
}
