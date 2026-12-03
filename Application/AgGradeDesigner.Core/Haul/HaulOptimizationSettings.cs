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
        }
    }
}
