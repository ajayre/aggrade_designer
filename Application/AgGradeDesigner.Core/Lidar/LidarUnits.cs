namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// Unit conversion constants shared by the geometry, analysis and survey code.
    /// </summary>
    static public class LidarUnits
    {
        /// <summary>Metres in one international foot.</summary>
        public const double METERS_PER_FOOT = 0.3048;

        /// <summary>Square metres in one acre.</summary>
        public const double SQUARE_METERS_PER_ACRE = 4046.8564224;

        /// <summary>Cubic yards in one cubic metre.</summary>
        public const double CUBIC_YARDS_PER_CUBIC_METER = 1.30795062;

        /// <summary>Degrees in half a circle.</summary>
        public const double DEGREES_IN_HALF_CIRCLE = 180.0;

        /// <summary>Degrees in a full circle.</summary>
        public const double DEGREES_IN_FULL_CIRCLE = 360.0;

        /// <summary>Radians in one degree.</summary>
        public const double RADIANS_PER_DEGREE = Math.PI / DEGREES_IN_HALF_CIRCLE;
    }
}
