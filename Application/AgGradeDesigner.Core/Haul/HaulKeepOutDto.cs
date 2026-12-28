namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// The outline of one obstruction a haul plan was made around, in project metres.
    /// </summary>
    public sealed class HaulKeepOutDto
    {
        /// <summary>Easting of each corner.</summary>
        public List<double> X { get; set; } = new List<double>();

        /// <summary>Northing of each corner.</summary>
        public List<double> Y { get; set; } = new List<double>();
    }
}
