using System.Globalization;

namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// One committed road: an ordered centreline, a bed width, a height, and a side slope.
    /// </summary>
    public sealed class RoadFeature
    {
        /// <summary>Prefix of a generated name, including the trailing space.</summary>
        public const string DEFAULT_NAME_PREFIX = "Road ";

        /// <summary>Prefix of a road id, before its number.</summary>
        private const string ID_PREFIX = "road_";

        /// <summary>Name shown in the road list and on the map.</summary>
        private string _Name = "";

        /// <summary>Ordered centreline vertices. At least two after a successful commit.</summary>
        private readonly List<FeatureVertex> _Vertices = new List<FeatureVertex>();

        /// <summary>
        /// Creates a road with a stable identifier and centreline.
        /// </summary>
        /// <param name="Id">Stable identifier such as road_1.</param>
        /// <param name="Vertices">Centreline from start to end.</param>
        /// <param name="BedWidthM">Full road bed width in metres.</param>
        /// <param name="HeightM">Embankment height in metres.</param>
        /// <param name="SideSlope">Horizontal run per one vertical.</param>
        /// <param name="Name">Name typed by the user. Blank names the road after its id.</param>
        public RoadFeature
            (
            string Id,
            IReadOnlyList<FeatureVertex> Vertices,
            double BedWidthM,
            double HeightM,
            double SideSlope,
            string Name = ""
            )
        {
            this.Id = Id;
            this.Name = Name;
            this.BedWidthM = BedWidthM > 0.0 ? BedWidthM : RoadCrossSection.DefaultBedWidthM(0.0, RoadCrossSection.DEFAULT_SIDE_SLOPE);
            this.HeightM = HeightM > 0.0 ? HeightM : RoadCrossSection.DefaultHeightM;
            this.SideSlope = (SideSlope >= 0.0) && !double.IsNaN(SideSlope) && !double.IsInfinity(SideSlope)
                ? SideSlope
                : RoadCrossSection.DEFAULT_SIDE_SLOPE;
            _Vertices.AddRange(Vertices);
        }

        /// <summary>Stable identifier unique among roads in the project.</summary>
        public string Id { get; }

        /// <summary>Name shown in the road list and on the map. Setting it blank goes back to the generated name.</summary>
        public string Name
        {
            get => _Name;
            set => _Name = string.IsNullOrWhiteSpace(value) ? NameFromId(Id) : value.Trim();
        }

        /// <summary>Full road bed width in metres.</summary>
        public double BedWidthM { get; set; }

        /// <summary>Embankment height in metres.</summary>
        public double HeightM { get; set; }

        /// <summary>Side slope as horizontal run per one vertical.</summary>
        public double SideSlope { get; set; }

        /// <summary>Ordered centreline vertices from start to end.</summary>
        public IReadOnlyList<FeatureVertex> Vertices => _Vertices;

        /// <summary>First centreline vertex.</summary>
        public FeatureVertex Start => _Vertices[0];

        /// <summary>Last centreline vertex.</summary>
        public FeatureVertex End => _Vertices[_Vertices.Count - 1];

        /// <summary>
        /// Builds the name a road has until the user types one.
        /// </summary>
        /// <param name="Number">Number of the road, as in its id.</param>
        /// <returns>A name such as "Road 1".</returns>
        static public string DefaultName
            (
            int Number
            )
        {
            return DEFAULT_NAME_PREFIX + Number.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Names a road after its id, so roads from projects saved before roads had names keep the same one each time.
        /// </summary>
        /// <param name="Id">Road id such as road_1.</param>
        /// <returns>A name such as "Road 1".</returns>
        static private string NameFromId
            (
            string Id
            )
        {
            return DEFAULT_NAME_PREFIX + (Id.StartsWith(ID_PREFIX, StringComparison.Ordinal) ? Id.Substring(ID_PREFIX.Length) : Id);
        }

        /// <summary>
        /// Replaces the centreline. Used when an edit is saved.
        /// </summary>
        /// <param name="Vertices">New centreline from start to end.</param>
        public void ReplaceVertices
            (
            IReadOnlyList<FeatureVertex> Vertices
            )
        {
            _Vertices.Clear();
            _Vertices.AddRange(Vertices);
        }
    }
}
