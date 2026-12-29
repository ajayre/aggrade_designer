using System.Globalization;

using AgGradeDesigner.Core.Export.CutSheet;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// The design with its roads and well pads built in, for showing. The design grid itself stays without them,
    /// because the haul engine starts from that and builds them itself.
    /// </summary>
    public sealed class FinishedGround
    {
        private readonly DesignGrid? _Design;
        private readonly string _Basis;
        private readonly ExclusionRings _Exclusions;

        private FinishedGround
            (
            ProjectDocument Project,
            HaulGrid? Grid,
            string? Problem
            )
        {
            _Design = Project.DesignGrid;
            _Basis = DescribeBasis(Project);
            _Exclusions = ExclusionRings.FromFeatures(Project.Features);
            this.Grid = Grid;
            this.Problem = Problem;
        }

        /// <summary>Existing and finished heights, or null when the engine could not build the roads and pads.</summary>
        public HaulGrid? Grid { get; }

        /// <summary>Why there are no heights, or null when there are.</summary>
        public string? Problem { get; }

        /// <summary>
        /// Tells whether a project has a design with a road or a well pad to build into it.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <returns>True when it has.</returns>
        static public bool IsNeeded
            (
            ProjectDocument Project
            )
        {
            return Project.HasSurvey && Project.HasDesign && CutSheetSurface.HasFeatures(Project);
        }

        /// <summary>
        /// Builds the roads and pads into the design of a project. It takes seconds on a large field, so it belongs on a
        /// background thread. The project must not be edited meanwhile.
        /// </summary>
        /// <param name="Project">Project that needs it.</param>
        /// <returns>The ground, or the reason there is none.</returns>
        static public FinishedGround Build
            (
            ProjectDocument Project
            )
        {
            try
            {
                return new FinishedGround(Project, HaulEngineService.BuildGround(Project), null);
            }
            catch (Exception Ex)
            {
                // The engine refuses some roads and machines. The design is still worth showing without them.
                return new FinishedGround(Project, null, Ex.Message);
            }
        }

        /// <summary>
        /// Builds the roads and pads into a design that is not in the project yet.
        /// </summary>
        /// <param name="Project">Project the design is for. It is not changed.</param>
        /// <param name="Design">New design grid.</param>
        /// <param name="Parameters">Settings of the new design.</param>
        /// <returns>The ground, or null when the project has no road or pad.</returns>
        static public FinishedGround? BuildFor
            (
            ProjectDocument Project,
            DesignGrid Design,
            DesignParameters Parameters
            )
        {
            // The features go in first, because they tell which areas the survey and the design leave out.
            ProjectDocument Planned = new ProjectDocument { Features = Project.Features };
            Planned.Survey = Project.Survey;
            Planned.SurveySourceFormat = Project.SurveySourceFormat;
            Planned.HaulSettings = Project.HaulSettings.Clone();
            Planned.DesignParameters = Parameters;
            Planned.DesignGrid = Design;
            Planned.CopyCutFillRatioToHaul();
            return IsNeeded(Planned) ? Build(Planned) : null;
        }

        /// <summary>
        /// Takes the ground of a haul plan that was just made. It is the same ground, so it is not built twice.
        /// </summary>
        /// <param name="Project">Project with the new plan.</param>
        /// <returns>The ground, or null when the project has no road or pad.</returns>
        static public FinishedGround? FromNewHaul
            (
            ProjectDocument Project
            )
        {
            return IsNeeded(Project) && Project.HaulData?.Payload.Grid is HaulGrid Planned
                ? new FinishedGround(Project, Planned, null)
                : null;
        }

        /// <summary>
        /// Tells whether this still belongs to the design, features and machine of a project.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <returns>False when it has to be built again.</returns>
        public bool IsCurrent
            (
            ProjectDocument Project
            )
        {
            return ReferenceEquals(_Design, Project.DesignGrid) &&
                (_Basis == DescribeBasis(Project)) &&
                _Exclusions.Equals(ExclusionRings.FromFeatures(Project.Features));
        }

        /// <summary>
        /// Writes down everything but the design and the exclusions that decides the finished heights.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <returns>Text that is the same only while they are.</returns>
        static private string DescribeBasis
            (
            ProjectDocument Project
            )
        {
            HaulSettings Settings = Project.HaulSettings;
            List<string> Parts = new List<string>
            {
                FormattableString.Invariant($"{Settings.CutFillRatio:R} {Settings.BladeWidthMm:R} {Settings.EquipmentWidthFt:R} {Settings.EquipmentLengthFt:R} {Settings.TurningCircleFt:R} {Settings.LeaveFieldFt:R}")
            };

            // The views read this on background threads, so it goes through copies in case a feature is added meanwhile.
            foreach (WellFeature Well in Project.Features.Wells.ToArray())
                Parts.Add(FormattableString.Invariant($"well {Well.Latitude:R} {Well.Longitude:R} {Well.PadDiameterM:R}"));
            foreach (RoadFeature Road in Project.Features.Roads.ToArray())
            {
                Parts.Add(FormattableString.Invariant($"road {Road.BedWidthM:R} {Road.HeightM:R} {Road.SideSlope:R} ") +
                    string.Join(" ", Road.Vertices.Select(Vertex => Vertex.Latitude.ToString("R", CultureInfo.InvariantCulture) + "," + Vertex.Longitude.ToString("R", CultureInfo.InvariantCulture))));
            }

            return string.Join("|", Parts);
        }
    }
}
