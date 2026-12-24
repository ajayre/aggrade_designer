namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Reads the flow arrows of a haul plan for the views and AgGrade Control.
    /// </summary>
    public static class HaulFlowFieldResolver
    {
        /// <summary>Cells between drawn arrows.</summary>
        public const int DEFAULT_ARROW_STRIDE = 2;

        private static readonly object CacheLock = new object();
        private static HaulData? CachedData;
        private static ResolvedHaulFlow? CachedResolved;

        /// <summary>
        /// Flow arrows ready to draw.
        /// </summary>
        public sealed class ResolvedHaulFlow
        {
            /// <summary>Grid the arrows sit on.</summary>
            public HaulGrid Grid { get; init; } = null!;

            /// <summary>Direction in each cell.</summary>
            public HaulFlowField Flow { get; init; } = null!;

            /// <summary>Cells between drawn arrows.</summary>
            public int ArrowStride { get; init; } = DEFAULT_ARROW_STRIDE;

            /// <summary>True when at least one arrow can be drawn.</summary>
            public bool HasVisibleArrows { get; init; }
        }

        /// <summary>
        /// Tells whether a plan has flow arrows, without unpacking them.
        /// </summary>
        /// <param name="Data">Haul plan, or null.</param>
        /// <returns>True when arrows can be shown.</returns>
        public static bool HasFlowArrowData
            (
            HaulData? Data
            )
        {
            return Data != null && Data.IsValid && HaulFlowFieldCodec.HasVisibleArrows(Data.Payload.FlowField);
        }

        /// <summary>
        /// Unpacks the flow arrows of a plan. The last plan is remembered.
        /// </summary>
        /// <param name="Data">Haul plan, or null.</param>
        /// <returns>Arrows, or null when the plan has none.</returns>
        public static ResolvedHaulFlow? TryResolve
            (
            HaulData? Data
            )
        {
            if (Data == null || !Data.IsValid)
                return null;

            lock (CacheLock)
            {
                if (ReferenceEquals(CachedData, Data))
                    return CachedResolved;

                ResolvedHaulFlow? Resolved = null;
                if (HaulFlowFieldCodec.TryDecode(Data.Payload.FlowField, out HaulGrid? Grid, out HaulFlowField? Flow))
                {
                    Resolved = new ResolvedHaulFlow
                    {
                        Grid = Grid!,
                        Flow = Flow!,
                        ArrowStride = Math.Max(1, Data.Payload.ArrowStride),
                        HasVisibleArrows = HaulFlowFieldCodec.HasVisibleArrows(Data.Payload.FlowField)
                    };
                }

                CachedData = Data;
                CachedResolved = Resolved;
                return Resolved;
            }
        }

        /// <summary>
        /// Forgets the remembered arrows.
        /// </summary>
        public static void ClearCache
            (
            )
        {
            lock (CacheLock)
            {
                CachedData = null;
                CachedResolved = null;
            }
        }
    }
}
