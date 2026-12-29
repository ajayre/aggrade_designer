using AgGradeDesigner.Core.Survey;

namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// A survey generated from USGS elevations, ready to load into the project.
    /// </summary>
    /// <param name="Name">Field name typed by the user</param>
    /// <param name="Survey">The survey, as if it had been imported from an AGS file</param>
    public record GeneratedSurvey(string Name, SurveyModel Survey);
}
