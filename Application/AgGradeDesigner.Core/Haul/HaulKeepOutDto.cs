namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// The outline of one exclusion a haul plan was made around, or the line of one field exit, in project metres.
    /// </summary>
    public sealed class HaulKeepOutDto
    {
        /// <summary>Easting of each corner or place.</summary>
        public List<double> X { get; set; } = new List<double>();

        /// <summary>Northing of each corner or place.</summary>
        public List<double> Y { get; set; } = new List<double>();

        /// <summary>True when the area was left out of the field altogether.</summary>
        public bool IsIgnored { get; set; }
    }
}
