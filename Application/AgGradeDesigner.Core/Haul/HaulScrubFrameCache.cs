namespace AgGradeDesigner.Core.Haul
{
    /// <summary>Whether a haul scrub frame is a full leveled map or a fast route-only sprite.</summary>
    public enum HaulScrubFrameKind
    {
        /// <summary>Cut/fill base map with prior passes applied plus the current route.</summary>
        Complete,

        /// <summary>Cropped route symbology only, placed in map space during active scrubbing.</summary>
        Partial
    }

    /// <summary>
    /// Resumable checkpoint for preempted haul scrub frame generation (§4.7.5).
    /// </summary>
    public sealed class HaulPartialFrameState
    {
        /// <summary>Route scrub index being generated.</summary>
        public int RouteScrubIndex { get; init; }

        /// <summary>Opaque progress marker for future resumable workers.</summary>
        public int ProgressMarker { get; set; }
    }

    /// <summary>
    /// One cached haul scrub frame keyed by route scrub index (§4.7.2).
    /// </summary>
    public sealed class HaulScrubFrame
    {
        /// <summary>Route scrub index for this frame.</summary>
        public int RouteScrubIndex { get; init; }

        /// <summary>Leveled cut/fill base map for complete frames, or cropped route sprite for partial frames.</summary>
        public byte[] PngBytes { get; init; } = Array.Empty<byte>();

        /// <summary>Transparent route symbology overlay for complete frames (cut/fill swaths, track, vertices).</summary>
        public byte[] RouteOverlayPngBytes { get; init; } = Array.Empty<byte>();

        /// <summary>Whether this is a complete leveled map or a fast partial route sprite.</summary>
        public HaulScrubFrameKind Kind { get; init; } = HaulScrubFrameKind.Complete;

        /// <summary>Southern edge of partial sprites in decimal degrees.</summary>
        public double MinLat { get; init; }

        /// <summary>Northern edge of the sprite in decimal degrees.</summary>
        public double MaxLat { get; init; }

        /// <summary>Western edge of the sprite in decimal degrees.</summary>
        public double MinLon { get; init; }

        /// <summary>Eastern edge of the sprite in decimal degrees.</summary>
        public double MaxLon { get; init; }

        /// <summary>Whether <see cref="PngBytes"/> has geographic placement for map drawing.</summary>
        public bool HasPlacement => PngBytes.Length > 0;

        /// <summary>
        /// Where the route overlay sits relative to the haul-grid bitmap.
        /// The grid bitmap stays on the field. This placement lets the cut, fill, and guidance
        /// continue outside that bitmap when the haul generated them there.
        /// </summary>
        public HaulRouteOverlayPlacement RouteOverlayPlacement { get; init; } = HaulRouteOverlayPlacement.SameAsGrid;
    }

    /// <summary>
    /// Screen placement of a haul route overlay relative to the field-grid bitmap.
    /// Coordinates are haul-grid pixels at the frame's pixels-per-bin, before any downscale of the PNG.
    /// </summary>
    public sealed class HaulRouteOverlayPlacement
    {
        /// <summary>Overlay that covers the haul grid and nothing outside it.</summary>
        public static HaulRouteOverlayPlacement SameAsGrid { get; } = new HaulRouteOverlayPlacement();

        /// <summary>Grid-pixel X of the overlay's left edge. Negative when the path leaves the field to the west.</summary>
        public double OriginX { get; init; }

        /// <summary>Grid-pixel Y of the overlay's top edge. Negative when the path leaves the field to the north.</summary>
        public double OriginY { get; init; }

        /// <summary>Overlay width in haul-grid pixels.</summary>
        public double SpanX { get; init; }

        /// <summary>Overlay height in haul-grid pixels.</summary>
        public double SpanY { get; init; }

        /// <summary>Haul grid width in the same pixel space as <see cref="OriginX"/>.</summary>
        public double GridWidthPx { get; init; }

        /// <summary>Haul grid height in the same pixel space as <see cref="OriginY"/>.</summary>
        public double GridHeightPx { get; init; }

        /// <summary>
        /// Maps the overlay onto the screen rectangle already used for the field-grid bitmap.
        /// </summary>
        /// <param name="BaseX">Left edge of the field-grid bitmap on screen.</param>
        /// <param name="BaseY">Top edge of the field-grid bitmap on screen.</param>
        /// <param name="BaseWidth">Screen width of the field-grid bitmap.</param>
        /// <param name="BaseHeight">Screen height of the field-grid bitmap.</param>
        /// <returns>Screen rectangle for the overlay. The field rectangle when this placement does not extend it.</returns>
        public (double X, double Y, double Width, double Height) MapToScreen
            (
            double BaseX,
            double BaseY,
            double BaseWidth,
            double BaseHeight
            )
        {
            // A missing grid size means the overlay PNG is already the field bitmap.
            if (GridWidthPx <= 0.0 || GridHeightPx <= 0.0 || SpanX <= 0.0 || SpanY <= 0.0)
                return (BaseX, BaseY, BaseWidth, BaseHeight);

            return (
                BaseX + BaseWidth * (OriginX / GridWidthPx),
                BaseY + BaseHeight * (OriginY / GridHeightPx),
                BaseWidth * (SpanX / GridWidthPx),
                BaseHeight * (SpanY / GridHeightPx));
        }
    }

    /// <summary>
    /// Session-scoped in-memory store mapping route scrub indices to completed frames (§5.1.2).
    /// </summary>
    public sealed class HaulScrubFrameCache
    {
        /// <summary>Completed frames keyed by route scrub index.</summary>
        private readonly Dictionary<int, HaulScrubFrame> _Frames = new Dictionary<int, HaulScrubFrame>();

        /// <summary>Partial generation checkpoints keyed by route scrub index.</summary>
        private readonly Dictionary<int, HaulPartialFrameState> _PartialStates = new Dictionary<int, HaulPartialFrameState>();

        /// <summary>Serializes concurrent prefetch workers.</summary>
        private readonly object _Lock = new object();

        /// <summary>Number of cached completed frames.</summary>
        public int CachedFrameCount
        {
            get
            {
                lock (_Lock)
                {
                    return _Frames.Count;
                }
            }
        }

        /// <summary>
        /// Returns whether a completed frame exists for the supplied index.
        /// </summary>
        /// <param name="RouteScrubIndex">Zero-based route scrub index.</param>
        /// <returns>True when the frame is cached.</returns>
        public bool IsCached
            (
            int RouteScrubIndex
            )
        {
            lock (_Lock)
            {
                return _Frames.ContainsKey(RouteScrubIndex);
            }
        }

        /// <summary>
        /// Returns whether partial generation state exists for the supplied index.
        /// </summary>
        /// <param name="RouteScrubIndex">Zero-based route scrub index.</param>
        /// <returns>True when a partial checkpoint is stored.</returns>
        public bool HasPartialState
            (
            int RouteScrubIndex
            )
        {
            lock (_Lock)
            {
                return _PartialStates.ContainsKey(RouteScrubIndex);
            }
        }

        /// <summary>
        /// Attempts to retrieve a cached frame.
        /// </summary>
        /// <param name="RouteScrubIndex">Zero-based route scrub index.</param>
        /// <param name="Frame">Cached frame when present.</param>
        /// <returns>True when the frame was found.</returns>
        public bool TryGetFrame
            (
            int RouteScrubIndex,
            out HaulScrubFrame? Frame
            )
        {
            lock (_Lock)
            {
                return _Frames.TryGetValue(RouteScrubIndex, out Frame);
            }
        }

        /// <summary>
        /// Stores a completed frame and clears any partial checkpoint for the same index.
        /// </summary>
        /// <param name="Frame">Completed frame to cache.</param>
        public void StoreFrame
            (
            HaulScrubFrame Frame
            )
        {
            lock (_Lock)
            {
                _Frames[Frame.RouteScrubIndex] = Frame;
                _PartialStates.Remove(Frame.RouteScrubIndex);
            }
        }

        /// <summary>
        /// Stores partial generation state for a preempted frame.
        /// </summary>
        /// <param name="State">Partial checkpoint.</param>
        public void StorePartialState
            (
            HaulPartialFrameState State
            )
        {
            lock (_Lock)
            {
                _PartialStates[State.RouteScrubIndex] = State;
            }
        }

        /// <summary>
        /// Clears all cached frames and partial checkpoints (§7.3.3).
        /// </summary>
        public void Clear
            (
            )
        {
            lock (_Lock)
            {
                _Frames.Clear();
                _PartialStates.Clear();
            }
        }
    }
}
