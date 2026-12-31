using System.Text.Json.Serialization;

using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// One haul: what it digs, where it takes it, and how it changes the ground.
    /// </summary>
    public sealed class HaulPassDto
    {
        /// <summary>Load in bank cubic yards.</summary>
        public double LoadBcy { get; set; }

        /// <summary>Loaded driving distance in metres.</summary>
        public double HaulDistanceM { get; set; }

        /// <summary>Easting where the first cut starts, in metres.</summary>
        public double CutStartX { get; set; }

        /// <summary>Northing where the first cut starts, in metres.</summary>
        public double CutStartY { get; set; }

        /// <summary>Easting where the last cut ends, in metres.</summary>
        public double CutEndX { get; set; }

        /// <summary>Northing where the last cut ends, in metres.</summary>
        public double CutEndY { get; set; }

        /// <summary>Easting where the first fill starts, in metres.</summary>
        public double FillStartX { get; set; }

        /// <summary>Northing where the first fill starts, in metres.</summary>
        public double FillStartY { get; set; }

        /// <summary>Easting where the last fill ends, in metres.</summary>
        public double FillEndX { get; set; }

        /// <summary>Northing where the last fill ends, in metres.</summary>
        public double FillEndY { get; set; }

        /// <summary>Changed cells of the haul grid, as row times width plus column. Saved in packed form.</summary>
        [JsonIgnore]
        public int[] Cells { get; set; } = Array.Empty<int>();

        /// <summary>Height change of each changed cell in metres. Cuts are negative. Saved in packed form.</summary>
        [JsonIgnore]
        public float[] ChangeM { get; set; } = Array.Empty<float>();
    }

    /// <summary>
    /// One waypoint of the driven route.
    /// </summary>
    public sealed class HaulGuidancePointDto
    {
        /// <summary>Order along the whole route, from 1.</summary>
        public int Seq { get; set; }

        /// <summary>Haul number, from 1.</summary>
        public int PassNo { get; set; }

        /// <summary>What the machine does on the way to this point.</summary>
        public string Action { get; set; } = string.Empty;

        /// <summary>UP or DOWN.</summary>
        public string Blade { get; set; } = string.Empty;

        /// <summary>Easting in metres.</summary>
        public double X { get; set; }

        /// <summary>Northing in metres.</summary>
        public double Y { get; set; }

        /// <summary>Latitude in decimal degrees.</summary>
        public double Lat { get; set; }

        /// <summary>Longitude in decimal degrees.</summary>
        public double Lon { get; set; }

        /// <summary>Cut or fill depth under the blade in millimetres. Zero with the blade up.</summary>
        public double DepthMm { get; set; }

        /// <summary>Compass heading in degrees.</summary>
        public double HeadingDeg { get; set; }
    }

    /// <summary>
    /// How close the finished field comes to the design, as the haul engine measured it.
    /// </summary>
    public sealed class HaulFinishDto
    {
        /// <summary>Grade tolerance the plan was made with, in millimetres.</summary>
        public double ToleranceMm { get; set; }

        /// <summary>Share of the field within the tolerance, 0 to 1.</summary>
        public double FinishedShare { get; set; }

        /// <summary>Cut left per acre in bank cubic yards, not counting ground the machine cannot reach.</summary>
        public double LeftPerAcreBcy { get; set; }

        /// <summary>Cut left where the machine cannot drive, in bank cubic yards.</summary>
        public double OutOfReachBcy { get; set; }

        /// <summary>Cut left that the machine can reach, in bank cubic yards. Null in plans saved before it was kept.</summary>
        public double? LeftToCutBcy { get; set; }

        /// <summary>Fill left, as the bank cubic yards of cut it would take. Null in plans saved before it was kept.</summary>
        public double? LeftToFillBcy { get; set; }

        /// <summary>Cut the field is short of to make its fills, in bank cubic yards. Zero when there is enough.</summary>
        public double ShortBcy { get; set; }

        /// <summary>How far below the design the low ground is left because of that, in millimetres.</summary>
        public double LeftLowMm { get; set; }

        /// <summary>Cut per acre the plan was allowed to stop at, in bank cubic yards. Null in plans saved before it was kept.</summary>
        public double? StopBcyPerAcre { get; set; }

        /// <summary>Why the haul engine stopped, in its own words. Empty in plans saved before it was kept.</summary>
        public string StopReason { get; set; } = string.Empty;
    }

    /// <summary>
    /// The part of a haul plan that is saved with the project.
    /// </summary>
    public sealed class HaulPersistedPayload
    {
        /// <summary>Format of plans made by the current haul engine. Older plans cannot be shown and are dropped.</summary>
        public const int CURRENT_VERSION = 2;

        /// <summary>Format version.</summary>
        public int Version { get; set; } = CURRENT_VERSION;

        /// <summary>Hauls in the order they are driven.</summary>
        public List<HaulPassDto> OrderedPasses { get; set; } = new List<HaulPassDto>();

        /// <summary>Waypoints in driving order. Saved in packed form.</summary>
        [JsonIgnore]
        public List<HaulGuidancePointDto> GuidancePoints { get; set; } = new List<HaulGuidancePointDto>();

        /// <summary>Ground before the first haul, and the heights it is graded to. Saved in packed form.</summary>
        [JsonIgnore]
        public HaulGrid? Grid { get; set; }

        /// <summary>Packed grid, cell changes and waypoints. Only filled while the plan is being saved or read.</summary>
        public string Packed { get; set; } = string.Empty;

        /// <summary>Picture pixels along one grid cell.</summary>
        public int PixelsPerBin { get; set; } = 1;

        /// <summary>Blade width in metres, for drawing the cut and fill strips.</summary>
        public double BladeWidthM { get; set; }

        /// <summary>Messages from the haul engine.</summary>
        public List<string> Messages { get; set; } = new List<string>();

        /// <summary>Which way the plan moves dirt, for the flow arrows.</summary>
        public HaulFlowFieldDto? FlowField { get; set; }

        /// <summary>Cells between drawn flow arrows.</summary>
        public int ArrowStride { get; set; } = HaulFlowFieldResolver.DEFAULT_ARROW_STRIDE;

        /// <summary>Load, distance and time of each haul.</summary>
        public List<HaulCutFillPairDto> CutFillPairs { get; set; } = new List<HaulCutFillPairDto>();

        /// <summary>Time for the whole plan.</summary>
        public HaulGuidanceTimeDto? GuidanceTime { get; set; }

        /// <summary>Diesel cost of the whole plan in dollars.</summary>
        public double? DieselCost { get; set; }

        /// <summary>How close the finished field comes to the design.</summary>
        public HaulFinishDto? Finish { get; set; }

        /// <summary>Bank yards of cut for one yard of finished fill the plan was made with. Null in plans saved before it was kept.</summary>
        public double? CutFillRatio { get; set; }

        /// <summary>Center pivot and where to park its arm, or null when the plan has none.</summary>
        public HaulPivotDto? Pivot { get; set; }

        /// <summary>Outlines of the exclusions the plan was made around. Empty when there were none.</summary>
        public List<HaulKeepOutDto> KeepOut { get; set; } = new List<HaulKeepOutDto>();

        /// <summary>Where water could leave the field when the plan was made: the current field exits, then the pipes of the final ones.</summary>
        public List<HaulKeepOutDto> WaterExits { get; set; } = new List<HaulKeepOutDto>();

        /// <summary>
        /// Tells whether the plan was made with the field exits a project has now.
        /// </summary>
        /// <param name="Exits">Field exits of the project.</param>
        /// <returns>False when an exit was added, moved or deleted since.</returns>
        public bool IsPlannedWith
            (
            FieldExits Exits
            )
        {
            List<List<(double X, double Y)>> Now = Exits.ForHaulPlan();
            return (WaterExits.Count == Now.Count) && WaterExits.Zip(Now).All(Pair => Pair.First.X.Zip(Pair.First.Y).SequenceEqual(Pair.Second));
        }

        /// <summary>
        /// Gives the exclusions the plan was made around in the form the project's own are compared in.
        /// </summary>
        /// <returns>The outlines.</returns>
        public ExclusionRings PlannedExclusions
            (
            )
        {
            return new ExclusionRings(KeepOut.Select(Area => Area.X.Zip(Area.Y)), KeepOut.Select(Area => Area.IsIgnored));
        }
    }

    /// <summary>
    /// A haul plan and what the views and exports need from it.
    /// </summary>
    public sealed class HaulData
    {
        private readonly object _Gate = new object();
        private Dictionary<int, List<HaulGuidancePointDto>>? _GuidanceByPass;

        /// <summary>The saved plan.</summary>
        public HaulPersistedPayload Payload { get; set; } = new HaulPersistedPayload();

        /// <summary>Field outline picture for the haul view.</summary>
        [JsonIgnore]
        public byte[]? FieldBoundaryPngBytes { get; set; }

        /// <summary>Where the field outline picture goes.</summary>
        [JsonIgnore]
        public FieldBounds? FieldBoundaryBounds { get; set; }

        /// <summary>True when there is at least one haul.</summary>
        public bool IsValid => Payload.OrderedPasses.Count > 0;

        /// <summary>What the landplane does after the last haul, or null without one. Worked out again when the plan is opened.</summary>
        [JsonIgnore]
        public LandplaneResult? Landplane { get; set; }

        /// <summary>Number of slider steps: one for each haul, then one for each landplane pass.</summary>
        public int RouteStepCount => Payload.OrderedPasses.Count + (Landplane?.Passes.Count ?? 0);

        /// <summary>Areas that count as outside the field now, whether or not the plan was made without them.</summary>
        [JsonIgnore]
        public ExclusionRings Ignored { get; private set; } = ExclusionRings.None;

        /// <summary>The saved ground, and the same ground without the ignored areas.</summary>
        private (HaulGrid Saved, HaulGrid Shown)? _Ground;

        /// <summary>Ground before the first haul, without the ignored areas.</summary>
        public HaulGrid Grid
        {
            get
            {
                HaulGrid Saved = Payload.Grid
                    ?? throw new InvalidOperationException("The haul plan has no ground. Generate it again.");
                lock (_Gate)
                {
                    // Callers compare grids by reference, so the same one is given until something changes.
                    if (_Ground == null || !ReferenceEquals(_Ground.Value.Saved, Saved))
                        _Ground = (Saved, Saved.Without(Ignored));

                    return _Ground.Value.Shown;
                }
            }
        }

        /// <summary>
        /// Sets the areas that count as outside the field.
        /// </summary>
        /// <param name="Areas">Outlines of the ignored areas.</param>
        public void SetIgnored
            (
            ExclusionRings Areas
            )
        {
            lock (_Gate)
            {
                if (Areas.Equals(Ignored))
                    return;

                Ignored = Areas;
                _Ground = null;
            }
        }

        /// <summary>
        /// Lists the hauls whose work shows on the ground at a slider step.
        /// A step shows the ground its own haul starts from. The last haul's step shows the ground after it.
        /// A landplane step shows the ground after its own pass.
        /// </summary>
        /// <param name="StepIndex">Slider step, from 0.</param>
        /// <returns>Hauls and landplane passes already driven.</returns>
        public IReadOnlyList<HaulPassDto> PassesShownAtStep
            (
            int StepIndex
            )
        {
            int Planed = StepIndex - Payload.OrderedPasses.Count + 1;
            if (Planed > 0 && Landplane != null)
                return Payload.OrderedPasses.Concat(Landplane.Passes.Take(Planed).Select(Pass => Pass.Change)).ToList();
            if (Planed >= 0)
                return Payload.OrderedPasses;
            if (StepIndex <= 0)
                return Array.Empty<HaulPassDto>();

            return Payload.OrderedPasses.GetRange(0, StepIndex);
        }

        /// <summary>
        /// Finds the landplane pass of a slider step.
        /// </summary>
        /// <param name="StepIndex">Slider step, from 0.</param>
        /// <returns>Pass number from 0, or null when the step is a haul.</returns>
        public int? LandplanePassAt
            (
            int StepIndex
            )
        {
            int Pass = StepIndex - Payload.OrderedPasses.Count;
            return Landplane != null && Pass >= 0 && Pass < Landplane.Passes.Count ? Pass : null;
        }

        /// <summary>
        /// Lists the low spots to show at a slider step. They show once the hauling is done.
        /// </summary>
        /// <param name="StepIndex">Slider step, from 0.</param>
        /// <returns>Spots to fill before planing, empty during the haul.</returns>
        public IReadOnlyList<FillSpot> FillSpotsAtStep
            (
            int StepIndex
            )
        {
            return Landplane != null && StepIndex >= Payload.OrderedPasses.Count - 1
                ? Landplane.FillFirst
                : Array.Empty<FillSpot>();
        }

        /// <summary>
        /// Names a slider step.
        /// </summary>
        /// <param name="StepIndex">Slider step, from 0.</param>
        /// <returns>The haul or landplane pass, and how many there are.</returns>
        public string StepLabel
            (
            int StepIndex
            )
        {
            return LandplanePassAt(StepIndex) is int Pass
                ? $"Plane {Pass + 1}/{Landplane!.Passes.Count}"
                : $"{StepIndex + 1}/{Payload.OrderedPasses.Count}";
        }

        /// <summary>
        /// Returns the waypoints of one slider step.
        /// </summary>
        /// <param name="StepIndex">Slider step, from 0.</param>
        /// <returns>Waypoints in driving order.</returns>
        public IReadOnlyList<HaulGuidancePointDto> GuidanceAtStep
            (
            int StepIndex
            )
        {
            lock (_Gate)
            {
                _GuidanceByPass ??= Payload.GuidancePoints
                    .GroupBy(Point => Point.PassNo)
                    .ToDictionary(Group => Group.Key, Group => Group.OrderBy(Point => Point.Seq).ToList());
                return _GuidanceByPass.TryGetValue(StepIndex + 1, out List<HaulGuidancePointDto>? Points)
                    ? Points
                    : Array.Empty<HaulGuidancePointDto>();
            }
        }
    }
}
