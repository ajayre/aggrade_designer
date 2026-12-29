namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// Describes one USGS dataset that supplied elevations, so the user can tell lidar from coarse data.
    /// </summary>
    /// <param name="Name">USGS project or tile name</param>
    /// <param name="ResolutionM">Native spacing of the data in metres</param>
    /// <param name="CollectedYear">Year collection started, or null when USGS does not say</param>
    public record ElevationSource(string Name, double ResolutionM, int? CollectedYear);
}
