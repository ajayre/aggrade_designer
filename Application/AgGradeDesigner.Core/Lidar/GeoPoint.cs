namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// A geographic position. This is what the map draws and what AGS files store.
    /// </summary>
    /// <param name="Latitude">Latitude in decimal degrees, north positive.</param>
    /// <param name="Longitude">Longitude in decimal degrees, east positive.</param>
    public readonly record struct GeoPoint(double Latitude, double Longitude);
}
