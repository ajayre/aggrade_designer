namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// A position on the flat local plane used for distances and areas.
    /// </summary>
    /// <param name="X">Metres east of the projection origin.</param>
    /// <param name="Y">Metres north of the projection origin.</param>
    public readonly record struct PlanePoint(double X, double Y);
}
