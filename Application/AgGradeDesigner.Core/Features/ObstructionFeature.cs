using System.Globalization;

namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// One committed obstruction: a named area the haul planner keeps the machine out of.
    /// The ground inside is left as it is.
    /// </summary>
    public sealed class ObstructionFeature
    {
        /// <summary>Prefix of a generated name, including the trailing space.</summary>
        public const string DEFAULT_NAME_PREFIX = "Obstruction ";

        /// <summary>Prefix of an obstruction id, before its number.</summary>
        public const string ID_PREFIX = "obstruction_";

        /// <summary>Name shown in the list and on the map.</summary>
        private string _Name = "";

        /// <summary>Corners in the order they were clicked. The last one joins the first.</summary>
        private readonly List<FeatureVertex> _Vertices = new List<FeatureVertex>();

        /// <summary>
        /// Creates an obstruction with a stable identifier and corners.
        /// </summary>
        /// <param name="Id">Stable identifier such as obstruction_1.</param>
        /// <param name="Vertices">Corners in order. The first one is not repeated at the end.</param>
        /// <param name="Name">Name typed by the user. Blank names the obstruction after its id.</param>
        public ObstructionFeature
            (
            string Id,
            IReadOnlyList<FeatureVertex> Vertices,
            string Name = ""
            )
        {
            this.Id = Id;
            this.Name = Name;
            _Vertices.AddRange(Vertices);
        }

        /// <summary>Stable identifier unique among obstructions in the project.</summary>
        public string Id { get; }

        /// <summary>Name shown in the list and on the map. Setting it blank goes back to the generated name.</summary>
        public string Name
        {
            get => _Name;
            set => _Name = string.IsNullOrWhiteSpace(value) ? NameFromId(Id) : value.Trim();
        }

        /// <summary>Corners in order. The last one joins the first.</summary>
        public IReadOnlyList<FeatureVertex> Vertices => _Vertices;

        /// <summary>
        /// Builds the name an obstruction has until the user types one.
        /// </summary>
        /// <param name="Number">Number of the obstruction, as in its id.</param>
        /// <returns>A name such as "Obstruction 1".</returns>
        static public string DefaultName
            (
            int Number
            )
        {
            return DEFAULT_NAME_PREFIX + Number.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Names an obstruction after its id.
        /// </summary>
        /// <param name="Id">Obstruction id such as obstruction_1.</param>
        /// <returns>A name such as "Obstruction 1".</returns>
        static private string NameFromId
            (
            string Id
            )
        {
            return DEFAULT_NAME_PREFIX + (Id.StartsWith(ID_PREFIX, StringComparison.Ordinal) ? Id.Substring(ID_PREFIX.Length) : Id);
        }

        /// <summary>
        /// Replaces the corners. Used when an edit is saved.
        /// </summary>
        /// <param name="Vertices">New corners in order.</param>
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
