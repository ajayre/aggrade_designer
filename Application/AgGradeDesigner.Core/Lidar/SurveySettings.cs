namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// How the pretend survey is driven. The defaults imitate the real AGS surveys in Test Data\From Pat.
    /// </summary>
    public class SurveySettings
    {
        /// <summary>Smallest spacing accepted, in feet.</summary>
        private const double MIN_SPACING_FT = 2.0;

        /// <summary>Largest spacing accepted, in feet.</summary>
        private const double MAX_SPACING_FT = 500.0;

        /// <summary>Largest elevation error accepted, in feet.</summary>
        private const double MAX_NOISE_FT = 2.0;

        /// <summary>Largest steering wander accepted, in feet.</summary>
        private const double MAX_WANDER_FT = 20.0;

        /// <summary>Default distance between passes, in feet.</summary>
        private const double DEFAULT_PASS_SPACING_FT = 16.0;

        /// <summary>Default distance between points along a pass, in feet.</summary>
        private const double DEFAULT_POINT_SPACING_FT = 11.0;

        /// <summary>Default distance between points around the outline, in feet.</summary>
        private const double DEFAULT_BOUNDARY_SPACING_FT = 8.0;

        /// <summary>Default GPS elevation error (one standard deviation), in feet.</summary>
        private const double DEFAULT_NOISE_FT = 0.05;

        /// <summary>Default steering wander, in feet.</summary>
        private const double DEFAULT_WANDER_FT = 1.0;

        /// <summary>Distance between passes, in feet.</summary>
        public double PassSpacingFt { get; set; } = DEFAULT_PASS_SPACING_FT;

        /// <summary>Distance between points along a pass, in feet.</summary>
        public double PointSpacingFt { get; set; } = DEFAULT_POINT_SPACING_FT;

        /// <summary>Distance between points around the outline, in feet.</summary>
        public double BoundarySpacingFt { get; set; } = DEFAULT_BOUNDARY_SPACING_FT;

        /// <summary>GPS elevation error added to every point (one standard deviation), in feet.</summary>
        public double ElevationNoiseFt { get; set; } = DEFAULT_NOISE_FT;

        /// <summary>Farthest a pass wanders from a straight line, in feet.</summary>
        public double WanderFt { get; set; } = DEFAULT_WANDER_FT;

        /// <summary>Compass direction of the passes in degrees, or null to follow the long side of the field.</summary>
        public double? PassDirectionDegrees { get; set; }

        /// <summary>Random seed. The same field, settings and seed always give the same survey.</summary>
        public int Seed { get; set; } = 1;

        /// <summary>
        /// Checks that every setting is usable
        /// </summary>
        /// <exception cref="FieldException">A setting is out of range</exception>
        public void Validate
            (
            )
        {
            CheckRange("Pass spacing", PassSpacingFt, MIN_SPACING_FT, MAX_SPACING_FT);
            CheckRange("Point spacing", PointSpacingFt, MIN_SPACING_FT, MAX_SPACING_FT);
            CheckRange("Boundary spacing", BoundarySpacingFt, MIN_SPACING_FT, MAX_SPACING_FT);
            CheckRange("GPS noise", ElevationNoiseFt, 0, MAX_NOISE_FT);
            CheckRange("Steering wander", WanderFt, 0, MAX_WANDER_FT);
            if (PassDirectionDegrees.HasValue) CheckRange("Pass direction", PassDirectionDegrees.Value, 0, LidarUnits.DEGREES_IN_FULL_CIRCLE);
        }

        /// <summary>
        /// Checks one setting
        /// </summary>
        /// <param name="Name">Name shown to the user</param>
        /// <param name="Value">Value to check</param>
        /// <param name="Minimum">Smallest value allowed</param>
        /// <param name="Maximum">Largest value allowed</param>
        static private void CheckRange
            (
            string Name,
            double Value,
            double Minimum,
            double Maximum
            )
        {
            // Written as a negated "in range" test so that NaN is rejected as well.
            if (!((Value >= Minimum) && (Value <= Maximum))) throw new FieldException($"{Name} must be between {Minimum} and {Maximum}.");
        }
    }
}
