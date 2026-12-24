namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// One low spot in the statistics panel.
    /// </summary>
    /// <param name="Number">Number on the map.</param>
    /// <param name="Yards">Dirt to haul there, with its unit.</param>
    /// <param name="Depth">Deepest place, with its unit.</param>
    public sealed record FillSpotRow
        (
        string Number,
        string Yards,
        string Depth
        );
}
