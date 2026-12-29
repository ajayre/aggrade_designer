namespace AgGradeDesigner.Core.Export.Generic
{
    /// <summary>
    /// Choices for the generic export.
    /// </summary>
    /// <param name="SurfaceToleranceFt">Most the exported surfaces may differ from the full grid, in feet.</param>
    /// <param name="PointSpacingFt">Distance between the rows in points.csv, in feet. It is rounded to whole grid cells.</param>
    /// <param name="IncludeHaulRoutes">Whether to write the haul routes.</param>
    public sealed record GenericExportOptions(double SurfaceToleranceFt, double PointSpacingFt, bool IncludeHaulRoutes)
    {
        /// <summary>Surface tolerance offered first, in feet.</summary>
        public const double DEFAULT_TOLERANCE_FT = 0.02;

        /// <summary>Point spacing offered first, in feet.</summary>
        public const double DEFAULT_SPACING_FT = 10.0;
    }
}
