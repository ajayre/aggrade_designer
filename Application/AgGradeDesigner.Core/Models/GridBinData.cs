namespace AgGradeDesigner.Core.Models
{
    /// <summary>
    /// One bin cell in the design grid with existing/proposed elevations and geodetic centroid.
    /// </summary>
    public sealed class GridBinData
    {
        /// <summary>Bin column index in the design grid.</summary>
        public int X { get; set; }

        /// <summary>Bin row index in the design grid.</summary>
        public int Y { get; set; }

        /// <summary>Existing ground elevation in metres at the bin centroid.</summary>
        public double ExistingM { get; set; }

        /// <summary>Proposed design elevation in metres at the bin centroid.</summary>
        public double ProposedM { get; set; }

        /// <summary>Latitude of the bin centroid in decimal degrees.</summary>
        public double CentroidLat { get; set; }

        /// <summary>Longitude of the bin centroid in decimal degrees.</summary>
        public double CentroidLon { get; set; }

        /// <summary>True when the bin lies inside the field boundary and has elevations, whether or not it is ignored.</summary>
        public bool IsInField { get; set; }

        /// <summary>
        /// True when the bin is inside an exclusion that is ignored. It keeps its elevations for when that is turned off.
        /// <see cref="DesignGrid.MarkIgnored"/> sets it.
        /// </summary>
        public bool IsIgnored { get; set; }

        /// <summary>
        /// True when the bin counts as part of the field: it is inside the boundary, has elevations, and is not ignored.
        /// Setting it sets <see cref="IsInField"/>.
        /// </summary>
        public bool Valid
        {
            get => IsInField && !IsIgnored;
            set => IsInField = value;
        }

        /// <summary>
        /// True when the design was balanced without this bin, because the scraper cannot work it: it is inside an
        /// exclusion, or there is no room to drive over it. Its cut and fill stay undone.
        /// </summary>
        public bool IsUnworked { get; set; }
    }
}
