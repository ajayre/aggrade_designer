namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// One recorded point of the pretend survey.
    /// </summary>
    /// <param name="Kind">What the point represents</param>
    /// <param name="Location">Position</param>
    /// <param name="ElevationM">Elevation in metres, including simulated GPS error</param>
    public record SurveyPoint(SurveyPointKind Kind, GeoPoint Location, double ElevationM);
}
