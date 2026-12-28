using AgGradeDesigner.Core.Slices;

namespace AgGradeDesigner.Core.Design
{
    /// <summary>
    /// An arrow the user draws on the map to set a slope direction. It is only there while it is being drawn.
    /// </summary>
    public sealed class SlopeDirectionSession
    {
        /// <summary>Shortest arrow that has a clear direction, in metres.</summary>
        private const double SHORTEST_M = 1.0;

        private Action<double>? _Chosen;

        /// <summary>Raised when the map or the panel has to be drawn again.</summary>
        public event Action? Changed;

        /// <summary>Field the arrow is drawn on, or null when no arrow is being drawn.</summary>
        public SliceGeometry? Field { get; private set; }

        /// <summary>True while the arrow is being drawn.</summary>
        public bool IsDrawing => Field != null;

        /// <summary>Tail of the arrow, or null before it is picked.</summary>
        public (double Latitude, double Longitude)? Tail { get; private set; }

        /// <summary>Arrow from its tail to the pointer, or null while it is too short.</summary>
        public SliceEnds? Arrow { get; private set; }

        /// <summary>
        /// Starts drawing. An arrow that was being drawn is dropped.
        /// </summary>
        /// <param name="Field">Field to draw on.</param>
        /// <param name="Chosen">Receives the direction in degrees clockwise from north, on the design grid.</param>
        public void Begin
            (
            SliceGeometry Field,
            Action<double> Chosen
            )
        {
            this.Field = Field;
            _Chosen = Chosen;
            Tail = null;
            Arrow = null;
            Changed?.Invoke();
        }

        /// <summary>
        /// Stops drawing and leaves the direction as it was.
        /// </summary>
        public void Cancel
            (
            )
        {
            if (!IsDrawing)
                return;

            Clear();
            Changed?.Invoke();
        }

        /// <summary>
        /// Picks the tail of the arrow, then its tip. The tip ends the drawing.
        /// </summary>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <returns>True when the place was the tip.</returns>
        public bool PickPoint
            (
            double Latitude,
            double Longitude
            )
        {
            if (!IsDrawing)
                return false;

            if (Tail == null)
            {
                Tail = (Latitude, Longitude);
                Changed?.Invoke();
                return false;
            }

            // A tip on top of the tail has no direction, so a better one is waited for.
            if (ArrowTo(Latitude, Longitude) is not SliceEnds Drawn)
                return false;

            Action<double>? Chosen = _Chosen;
            Clear();
            // Slope directions are measured on the design grid, the same as the direction of a ridge.
            Chosen?.Invoke(new RidgeGeometry(Drawn).BearingDeg);
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Points the arrow at the pointer.
        /// </summary>
        /// <param name="Latitude">Latitude of the pointer.</param>
        /// <param name="Longitude">Longitude of the pointer.</param>
        public void HoverPoint
            (
            double Latitude,
            double Longitude
            )
        {
            if (!IsDrawing || Tail == null)
                return;

            Arrow = ArrowTo(Latitude, Longitude);
            Changed?.Invoke();
        }

        /// <summary>
        /// Lays an arrow from the tail to a place.
        /// </summary>
        /// <param name="Latitude">Latitude of the tip.</param>
        /// <param name="Longitude">Longitude of the tip.</param>
        /// <returns>Arrow, or null when it is too short.</returns>
        private SliceEnds? ArrowTo
            (
            double Latitude,
            double Longitude
            )
        {
            (double Latitude, double Longitude) From = Tail!.Value;
            (double X, double Y) A = Field!.ToMetres(From.Latitude, From.Longitude);
            (double X, double Y) B = Field.ToMetres(Latitude, Longitude);
            double LengthM = Math.Sqrt(((B.X - A.X) * (B.X - A.X)) + ((B.Y - A.Y) * (B.Y - A.Y)));
            return LengthM >= SHORTEST_M ? new SliceEnds(From.Latitude, From.Longitude, Latitude, Longitude) : null;
        }

        /// <summary>
        /// Forgets the arrow.
        /// </summary>
        private void Clear
            (
            )
        {
            Field = null;
            Tail = null;
            Arrow = null;
            _Chosen = null;
        }
    }
}
