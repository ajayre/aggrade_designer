namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Haul-selection and route-order tuning that is still a public library option.
    /// Consolidation, pair refinement, multi-route exchange, cycle-chain search, and the cluster window
    /// are library constants and are not stored.
    /// </summary>
    public sealed class HaulOptimizationSettings
    {
        /// <summary>Optimizer defaults from a new <see cref="HaulBuilder.HaulBuilderOptions"/>.</summary>
        private static readonly HaulBuilder.HaulOptimizationOptions EngineDefaults =
            new HaulBuilder.HaulBuilderOptions().Optimization;

        /// <summary>
        /// Route relocation search window. Zero disables relocation.
        /// </summary>
        public int RouteReorderWindow { get; set; } = EngineDefaults.RouteReorderWindow;

        /// <summary>
        /// Whether routes are driven as strip bands before the field-edge batch.
        /// </summary>
        public bool EnableEarlyFullStripBanding { get; set; } = EngineDefaults.EnableEarlyFullStripBanding;

        /// <summary>
        /// Whether the next load is chosen by metres rather than seconds.
        /// </summary>
        public bool OptimizeRouteOrderByDistance { get; set; } = EngineDefaults.OptimizeRouteOrderByDistance;

        /// <summary>Share of a bowl below which the search may leave the flow ribbon. Zero stays on the ribbon.</summary>
        public double ClusterModeLoadFraction { get; set; } = EngineDefaults.ClusterModeLoadFraction;

        /// <summary>
        /// Load below which a short trip is topped up. This is not the publish floor.
        /// </summary>
        public double PackingMinLoadPct { get; set; } = EngineDefaults.PackingMinLoadPct;

        /// <summary>Late cost ratio the finishing stop switch turns on.</summary>
        public const double FINISHING_STOP_COST_RATIO = 3.0;

        /// <summary>Cut the finishing stop switch lets finishing keep, in bank cubic yards per acre.</summary>
        public const double FINISHING_STOP_BCY_PER_ACRE = 20.0;

        /// <summary>Deep spot limit the finishing stop switch turns on, in millimetres. 0.3 ft.</summary>
        public const double FINISHING_STOP_DEEP_SPOT_MM = 91.44;

        /// <summary>Loaded detour ratio the finishing stop switch turns on.</summary>
        public const double FINISHING_STOP_DETOUR_RATIO = 3.0;

        /// <summary>Whether the haul cost limit is fixed from this job's loads instead of the first 500 flow trips.</summary>
        public bool ScaleCostBaseline { get; set; } = EngineDefaults.ScaleCostBaseline;

        /// <summary>Guided cost, times the median load, above which a finished haul is left out. Zero is off.</summary>
        public double LateCostRatio { get; set; } = EngineDefaults.LateCostRatio;

        /// <summary>Cut outside the grade band that may be left to finishing, in bank cubic yards per acre. Zero is off.</summary>
        public double StopHaulingBcyPerAcre { get; set; } = EngineDefaults.StopHaulingBcyPerAcre;

        /// <summary>Miss that is never left to finishing, in millimetres. Zero is off.</summary>
        public double DeepSpotMm { get; set; } = EngineDefaults.DeepSpotMm;

        /// <summary>Whether the job ends with one drag coverage, blade at the target.</summary>
        public bool FinishDragPass { get; set; } = EngineDefaults.FinishDragPass;

        /// <summary>Longest loaded drive to the next cut piece, times the straight distance. Zero is off.</summary>
        public double MaxLoadedDetourRatio { get; set; } = EngineDefaults.MaxLoadedDetourRatio;

        /// <summary>
        /// Creates an independent copy.
        /// </summary>
        /// <returns>Settings with the same values.</returns>
        public HaulOptimizationSettings Clone
            (
            )
        {
            HaulOptimizationSettings Copy = new HaulOptimizationSettings();
            Copy.CopyFrom(this);
            return Copy;
        }

        /// <summary>
        /// Copies values from another optimization settings instance.
        /// </summary>
        /// <param name="Source">Settings to copy.</param>
        public void CopyFrom
            (
            HaulOptimizationSettings Source
            )
        {
            RouteReorderWindow = Source.RouteReorderWindow;
            EnableEarlyFullStripBanding = Source.EnableEarlyFullStripBanding;
            OptimizeRouteOrderByDistance = Source.OptimizeRouteOrderByDistance;
            ClusterModeLoadFraction = Source.ClusterModeLoadFraction;
            PackingMinLoadPct = Source.PackingMinLoadPct;
            ScaleCostBaseline = Source.ScaleCostBaseline;
            LateCostRatio = Source.LateCostRatio;
            StopHaulingBcyPerAcre = Source.StopHaulingBcyPerAcre;
            DeepSpotMm = Source.DeepSpotMm;
            FinishDragPass = Source.FinishDragPass;
            MaxLoadedDetourRatio = Source.MaxLoadedDetourRatio;
        }
    }
}
