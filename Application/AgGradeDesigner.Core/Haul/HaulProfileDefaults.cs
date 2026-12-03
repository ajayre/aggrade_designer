namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Values a plan profile fills when the user has not set that field.
    /// These match <c>PlanProfilePresets</c> in the haul library. Finish is off.
    /// Intermediate is a 25 mm band, a 25 percent publish floor, residue sweep, no blade-up cap,
    /// a 1 m entry, no exit straight, and leave-field on.
    /// </summary>
    public static class HaulProfileDefaults
    {
        /// <summary>Intermediate grade band, in millimetres.</summary>
        public const double INTERMEDIATE_GRADE_MM = 25.0;

        /// <summary>Intermediate publish floor, as a fraction of the bowl.</summary>
        public const double INTERMEDIATE_FLOOR = 0.25;

        /// <summary>Blade-up cap both profiles use when the user has not set one, in metres. Zero is unlimited.</summary>
        public const double BLADE_UP_M = 0.0;

        /// <summary>
        /// One-metre entry, in feet. This is <c>1 / 0.3048</c>, the same length the library stores.
        /// </summary>
        public static double JoinEntryFt => 1.0 / AgGradeDesigner.Core.FieldConstants.METERS_PER_FOOT;

        /// <summary>
        /// Grade band the profile shows, in millimetres.
        /// </summary>
        /// <param name="Profile">Finish or Intermediate.</param>
        /// <returns>25 mm for Intermediate, otherwise zero.</returns>
        public static double GradeMm
            (
            HaulBuilder.PlanProfile Profile
            )
        {
            return Profile == HaulBuilder.PlanProfile.Intermediate ? INTERMEDIATE_GRADE_MM : 0.0;
        }

        /// <summary>
        /// Publish floor the profile shows, as a fraction of the bowl.
        /// </summary>
        /// <param name="Profile">Finish or Intermediate.</param>
        /// <returns>0.25 for Intermediate, otherwise zero.</returns>
        public static double PublishFloor
            (
            HaulBuilder.PlanProfile Profile
            )
        {
            return Profile == HaulBuilder.PlanProfile.Intermediate ? INTERMEDIATE_FLOOR : 0.0;
        }

        /// <summary>
        /// Whether the profile packs leftover scraper-depth cells.
        /// </summary>
        /// <param name="Profile">Finish or Intermediate.</param>
        /// <returns>True for Intermediate.</returns>
        public static bool ResidueSweep
            (
            HaulBuilder.PlanProfile Profile
            )
        {
            return Profile == HaulBuilder.PlanProfile.Intermediate;
        }

        /// <summary>
        /// Entry straight the profile shows, in feet. Null means the equipment length.
        /// </summary>
        /// <param name="Profile">Finish or Intermediate.</param>
        /// <returns>One metre for Intermediate, otherwise blank.</returns>
        public static double? EntryFt
            (
            HaulBuilder.PlanProfile Profile
            )
        {
            return Profile == HaulBuilder.PlanProfile.Intermediate ? JoinEntryFt : null;
        }

        /// <summary>
        /// Exit straight the profile shows, in feet. Null means the equipment length.
        /// </summary>
        /// <param name="Profile">Finish or Intermediate.</param>
        /// <returns>Zero for Intermediate, otherwise blank.</returns>
        public static double? ExitFt
            (
            HaulBuilder.PlanProfile Profile
            )
        {
            return Profile == HaulBuilder.PlanProfile.Intermediate ? 0.0 : null;
        }

        /// <summary>
        /// Whether the profile lets a shorter path leave the field.
        /// </summary>
        /// <param name="Profile">Finish or Intermediate.</param>
        /// <returns>True for Intermediate.</returns>
        public static bool AllowLeaveField
            (
            HaulBuilder.PlanProfile Profile
            )
        {
            return Profile == HaulBuilder.PlanProfile.Intermediate;
        }
    }
}
