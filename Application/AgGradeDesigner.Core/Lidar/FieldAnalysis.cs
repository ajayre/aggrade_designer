namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// Summary of a field's shape, used to judge whether it makes an interesting test field.
    /// </summary>
    /// <param name="Acres">Field area in acres</param>
    /// <param name="LowFt">Low end of the field in feet, ignoring the lowest one percent</param>
    /// <param name="HighFt">High end of the field in feet, ignoring the highest one percent</param>
    /// <param name="SlopePercent">Slope of the best-fit plane in percent</param>
    /// <param name="FallDirectionDegrees">Compass direction the best-fit plane falls toward</param>
    /// <param name="RoughnessFt">Typical height of the ground above or below the best-fit plane, in feet</param>
    /// <param name="CutPerAcreCy">Cut needed to reach the best-fit plane, in cubic yards per acre</param>
    public record FieldAnalysis
        (
        double Acres,
        double LowFt,
        double HighFt,
        double SlopePercent,
        double FallDirectionDegrees,
        double RoughnessFt,
        double CutPerAcreCy
        )
    {
        /// <summary>Roughness below this, in feet, suggests the field has already been leveled.</summary>
        private const double LEVELED_ROUGHNESS_FT = 0.15;

        /// <summary>Total relief in feet.</summary>
        public double ReliefFt
        {
            get { return HighFt - LowFt; }
        }

        /// <summary>True when the field is so close to a plane that there is little dirt to move.</summary>
        public bool LooksLeveled
        {
            get { return RoughnessFt < LEVELED_ROUGHNESS_FT; }
        }
    }
}
