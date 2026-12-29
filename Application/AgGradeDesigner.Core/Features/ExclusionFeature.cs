using System.Globalization;

namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// One committed exclusion: a named area the haul planner keeps the machine out of.
    /// The ground inside is left as it is.
    /// </summary>
    public sealed class ExclusionFeature
    {
        /// <summary>Prefix of a generated name, including the trailing space.</summary>
        public const string DEFAULT_NAME_PREFIX = "Exclusion ";

        /// <summary>Prefix of an exclusion id, before its number. Saved in projects, so it keeps the first name of the feature.</summary>
        public const string ID_PREFIX = "obstruction_";

        /// <summary>Prefix of the names generated when the feature was called an obstruction.</summary>
        private const string OLD_NAME_PREFIX = "Obstruction ";

        /// <summary>Name shown in the list and on the map.</summary>
        private string _Name = "";

        /// <summary>Corners in the order they were clicked. The last one joins the first.</summary>
        private readonly List<FeatureVertex> _Vertices = new List<FeatureVertex>();

        /// <summary>
        /// Creates an exclusion with a stable identifier and corners.
        /// </summary>
        /// <param name="Id">Stable identifier such as obstruction_1.</param>
        /// <param name="Vertices">Corners in order. The first one is not repeated at the end.</param>
        /// <param name="Name">Name typed by the user. Blank names the exclusion after its id.</param>
        public ExclusionFeature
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

        /// <summary>Stable identifier unique among exclusions in the project.</summary>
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
        /// True when the area counts as outside the field, such as a farmyard. Its ground is left out of every view,
        /// design and calculation. The survey keeps its points, so it can be turned off again.
        /// Call <see cref="Models.ProjectDocument.ApplyIgnoredAreas"/> after changing it.
        /// </summary>
        public bool IsIgnored { get; set; }

        /// <summary>
        /// Builds the name an exclusion has until the user types one.
        /// </summary>
        /// <param name="Number">Number of the exclusion, as in its id.</param>
        /// <returns>A name such as "Exclusion 1".</returns>
        static public string DefaultName
            (
            int Number
            )
        {
            return DEFAULT_NAME_PREFIX + Number.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Drops a name that was generated when the feature was called an obstruction, so it gets the present one.
        /// </summary>
        /// <param name="Id">Exclusion id.</param>
        /// <param name="Name">Name from the project file.</param>
        /// <returns>Blank for an old generated name, else the name as it is.</returns>
        static public string WithoutOldDefault
            (
            string Id,
            string Name
            )
        {
            return Id.StartsWith(ID_PREFIX, StringComparison.Ordinal) && Name == OLD_NAME_PREFIX + Id.Substring(ID_PREFIX.Length) ? "" : Name;
        }

        /// <summary>
        /// Names an exclusion after its id.
        /// </summary>
        /// <param name="Id">Exclusion id such as obstruction_1.</param>
        /// <returns>A name such as "Exclusion 1".</returns>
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
