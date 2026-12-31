using System.Globalization;

using AgGradeDesigner.Core;

namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// One committed field exit: a place on the field edge where water can leave. A current exit is a stretch of the edge
    /// beside a ditch, or a single opening. It is gone once a road is built over it. A final exit is one pipe of the
    /// finished field, which works from when the road or berm over it is built.
    /// </summary>
    public sealed class FieldExitFeature
    {
        /// <summary>Prefix of a generated name, including the trailing space.</summary>
        public const string DEFAULT_NAME_PREFIX = "Field exit ";

        /// <summary>Prefix of an exit id, before its number.</summary>
        public const string ID_PREFIX = "exit_";

        /// <summary>Name of the first final exit until the user types one.</summary>
        public const string FINAL_NAME = "Final exit";

        /// <summary>How far below the field edge a new exit is, in metres. One foot.</summary>
        public const double DEFAULT_DEPTH_M = FieldConstants.METERS_PER_FOOT;

        private readonly List<FeatureVertex> _Clicks = new List<FeatureVertex>();
        private readonly List<FeatureVertex> _Path = new List<FeatureVertex>();
        private string _Name = "";

        /// <summary>
        /// Creates an exit.
        /// </summary>
        /// <param name="Id">Stable identifier such as exit_1.</param>
        /// <param name="Clicks">Places clicked on the field edge.</param>
        /// <param name="Path">The field edge from the first click to the last.</param>
        /// <param name="DepthM">How far the ditch or pipe is below the field edge, in metres.</param>
        /// <param name="Name">Name typed by the user. Blank names the exit after its id.</param>
        public FieldExitFeature
            (
            string Id,
            IReadOnlyList<FeatureVertex> Clicks,
            IReadOnlyList<FeatureVertex> Path,
            double DepthM,
            string Name = ""
            )
        {
            this.Id = Id;
            this.Name = Name;
            this.DepthM = DepthM;
            Replace(Clicks, Path);
        }

        /// <summary>Stable identifier unique among exits in the project.</summary>
        public string Id { get; }

        /// <summary>Name shown in the list. Setting it blank goes back to the generated name.</summary>
        public string Name
        {
            get => _Name;
            set => _Name = string.IsNullOrWhiteSpace(value) ? DEFAULT_NAME_PREFIX + Id.Replace(ID_PREFIX, "") : value.Trim();
        }

        /// <summary>Places clicked on the field edge. One for a single opening.</summary>
        public IReadOnlyList<FeatureVertex> Clicks => _Clicks;

        /// <summary>The field edge from the first click to the last. One place for a single opening.</summary>
        public IReadOnlyList<FeatureVertex> Path => _Path;

        /// <summary>How far the ditch or pipe is below the field edge, in metres. It limits how deep a ditch in the field can be.</summary>
        public double DepthM { get; set; }

        /// <summary>True for a pipe of the finished field, false for a place where water leaves today.</summary>
        public bool IsFinal { get; init; }

        /// <summary>
        /// Builds the name an exit has until the user types one.
        /// </summary>
        /// <param name="Number">Number of the exit, as in its id.</param>
        /// <returns>A name such as "Field exit 1".</returns>
        static public string DefaultName
            (
            int Number
            )
        {
            return DEFAULT_NAME_PREFIX + Number.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Moves the exit. Used when an edit is saved.
        /// </summary>
        /// <param name="Clicks">New places on the field edge.</param>
        /// <param name="Path">The field edge from the first to the last.</param>
        public void Replace
            (
            IReadOnlyList<FeatureVertex> Clicks,
            IReadOnlyList<FeatureVertex> Path
            )
        {
            _Clicks.Clear();
            _Clicks.AddRange(Clicks);
            _Path.Clear();
            _Path.AddRange(Path);
        }
    }
}
