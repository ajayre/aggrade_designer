using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Water
{
    /// <summary>
    /// One place along the middle of a ditch.
    /// </summary>
    /// <param name="Latitude">Latitude in decimal degrees.</param>
    /// <param name="Longitude">Longitude in decimal degrees.</param>
    /// <param name="AtM">Distance from the start of the ditch, in metres.</param>
    /// <param name="DepthM">How far to cut below the ground there, with the ditches before it in the list already cut, in metres.</param>
    /// <param name="BottomM">Elevation of the ditch bottom, in metres.</param>
    public readonly record struct DitchPoint
        (
        double Latitude,
        double Longitude,
        double AtM,
        double DepthM,
        double BottomM
        );

    /// <summary>
    /// One ditch, cut with the scraper blade. Water runs from the start to the end.
    /// </summary>
    /// <param name="Path">Upper end, the bends if any, and the lower end, at the field edge or in a ditch cut before it.</param>
    /// <param name="Profile">Places from the start to the end, every five feet or closer, and at each bend.</param>
    /// <param name="LengthM">Length in metres.</param>
    /// <param name="DeepestM">Deepest place below the ground, in metres, apart from where it cuts through an unfinished road.</param>
    /// <param name="RoadCutM">Length in metres that is cut deeper, through an unfinished road, or 0.</param>
    /// <param name="CutM3">Dirt to cut, in cubic metres in the ground.</param>
    /// <param name="ReleasedM3">Water it lets out, on top of the ditches before it, in cubic metres.</param>
    /// <param name="IsBranch">True when it ends in another ditch.</param>
    public sealed record DrainDitch
        (
        IReadOnlyList<FeatureVertex> Path,
        IReadOnlyList<DitchPoint> Profile,
        double LengthM,
        double DeepestM,
        double RoadCutM,
        double CutM3,
        double ReleasedM3,
        bool IsBranch
        );

    /// <summary>
    /// A place at the field edge where one more exit would let out more water, or save much of the cutting.
    /// </summary>
    /// <param name="At">Where it would be.</param>
    /// <param name="LeftM3">Water left with it and the ditches planned for it, in cubic metres.</param>
    /// <param name="LengthM">Length of all those ditches in metres.</param>
    /// <param name="CutM3">Dirt to cut for them, in cubic metres in the ground.</param>
    /// <param name="BottomM">Elevation of the ditch bottom at the field edge, in metres. The ground outside has to be lower.</param>
    public sealed record NewExit
        (
        FeatureVertex At,
        double LeftM3,
        double LengthM,
        double CutM3,
        double BottomM
        );

    /// <summary>
    /// Ditches to cut before rain at one moment in the haul, in the order to cut them.
    /// </summary>
    /// <param name="HaulsDone">Hauls done by then.</param>
    /// <param name="BeforeM3">Water the storm would leave without them, in cubic metres.</param>
    /// <param name="Ditches">The ditches, the one that lets out the most water for its work first.</param>
    /// <param name="NoRouteM3">Water left in pools that no ditch can reach an exit from, in cubic metres.</param>
    /// <param name="NewExits">Places for one more exit, the best first.</param>
    public sealed record DrainPlan
        (
        int HaulsDone,
        double BeforeM3,
        IReadOnlyList<DrainDitch> Ditches,
        double NoRouteM3,
        IReadOnlyList<NewExit> NewExits
        )
    {
        /// <summary>A new exit has to be this close to the field edge, in metres.</summary>
        private const double FROM_EDGE_M = 12.0;

        /// <summary>
        /// Plans ditches for the ground where the slider is.
        /// </summary>
        /// <param name="Project">Open project with a haul plan.</param>
        /// <param name="Step">Slider step, from 0.</param>
        /// <param name="Progress">Receives how much is done, 0 to 1.</param>
        /// <param name="CancellationToken">Stops the work.</param>
        /// <returns>The ditches.</returns>
        public static DrainPlan Make
            (
            ProjectDocument Project,
            int Step,
            IProgress<double>? Progress = null,
            CancellationToken CancellationToken = default
            )
        {
            HaulData Data = Project.HaulData ?? throw new InvalidOperationException("Generate the haul first.");
            WaterElevationGridBuilder.ElevationGrid Grid =
                WaterElevationGridBuilder.TryBuild(Project, WaterBasisSurfaceKind.HaulCutFill, Step) ??
                throw new InvalidOperationException("There is no ground to drain.");
            int Hauls = Math.Min(Data.PassesShownAtStep(Step).Count, Data.Payload.OrderedPasses.Count);
            DitchPlanner Planner = new DitchPlanner(
                Grid,
                DitchObstacles.Find(Grid, Project, Math.Max(1, Hauls)),
                PondingAnalysisEngine.RunoffM(Project.Water.Settings),
                Project.HaulSettings.BladeWidthMm / 1000.0,
                DitchObstacles.FindRoads(Grid, Project));
            DrainPlan Plan = Planner.Plan(Hauls, Progress, CancellationToken);
            // An exit is marked on the outside edge of the field, not round an ignored area in it.
            FieldEdgeLine? Edge = FieldEdgeLine.ForProject(Project);
            return Plan with
            {
                NewExits = Plan.NewExits
                    .Where(Each => (Edge != null) && (FieldExits.LengthM([Each.At, Edge.Snap(Each.At.Latitude, Each.At.Longitude)]) <= FROM_EDGE_M))
                    .ToList(),
            };
        }
    }
}
