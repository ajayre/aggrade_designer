namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// What a survey point represents. Each kind has its own code in an AGS file.
    /// </summary>
    public enum SurveyPointKind
    {
        /// <summary>The master benchmark.</summary>
        MasterBenchmark,

        /// <summary>A point on the field outline.</summary>
        Boundary,

        /// <summary>A point on a pass across the field.</summary>
        Interior
    }
}
