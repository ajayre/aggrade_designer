namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// The outline of a field. Any simple polygon is allowed, including concave shapes such as an L or a
    /// field that wraps around a yard. The outline must not cross itself.
    /// </summary>
    public class FieldBoundary
    {
        /// <summary>Fewest corners that enclose an area.</summary>
        private const int MIN_VERTICES = 3;

        /// <summary>Smallest field accepted, in acres.</summary>
        public const double MIN_ACRES = 0.25;

        /// <summary>Largest field accepted, in acres. Keeps the elevation download reasonable.</summary>
        public const double MAX_ACRES = 3000.0;

        /// <summary>Corners closer together than this, in metres, are treated as one corner.</summary>
        private const double DUPLICATE_VERTEX_DISTANCE_M = 0.05;

        /// <summary>Divisor in the shoelace area formula.</summary>
        private const double SHOELACE_DIVISOR = 2.0;

        /// <summary>
        /// Creates and validates a boundary
        /// </summary>
        /// <param name="Outline">Corners in order around the field, first corner not repeated</param>
        /// <exception cref="FieldException">The outline is not a usable field</exception>
        public FieldBoundary
            (
            IEnumerable<GeoPoint> Outline
            )
        {
            List<GeoPoint> Corners = Outline.ToList();
            if (Corners.Count < MIN_VERTICES) throw new FieldException("Draw at least three corners to outline the field.");

            Projection = new LocalProjection(new GeoPoint(
                (Corners.Min(Corner => Corner.Latitude) + Corners.Max(Corner => Corner.Latitude)) / 2,
                (Corners.Min(Corner => Corner.Longitude) + Corners.Max(Corner => Corner.Longitude)) / 2));

            RemoveDuplicateCorners(Corners);
            if (Corners.Count < MIN_VERTICES) throw new FieldException("Draw at least three corners to outline the field.");

            Vertices = Corners;
            PlaneVertices = Corners.Select(Projection.ToPlane).ToArray();
            AreaM2 = CalculateArea();

            // Crossing is checked first because the area of a crossed outline means nothing.
            if (CrossesItself()) throw new FieldException("The outline crosses itself. Drag the corners so the lines do not cross.");
            if (Acres < MIN_ACRES) throw new FieldException($"The field is too small. It must be at least {MIN_ACRES} acres.");
            if (Acres > MAX_ACRES) throw new FieldException($"The field is too large. The limit is {MAX_ACRES:N0} acres.");
        }

        /// <summary>Projection centred on the field.</summary>
        public LocalProjection Projection { get; }

        /// <summary>Corners in order, first corner not repeated.</summary>
        public IReadOnlyList<GeoPoint> Vertices { get; }

        /// <summary>Corners on the local plane, in the same order as <see cref="Vertices"/>.</summary>
        public IReadOnlyList<PlanePoint> PlaneVertices { get; }

        /// <summary>Enclosed area in square metres.</summary>
        public double AreaM2 { get; }

        /// <summary>Enclosed area in acres.</summary>
        public double Acres
        {
            get { return AreaM2 / LidarUnits.SQUARE_METERS_PER_ACRE; }
        }

        /// <summary>
        /// Tests whether a position is inside the outline
        /// </summary>
        /// <param name="Point">Position on the local plane</param>
        /// <returns>True when inside</returns>
        public bool Contains
            (
            PlanePoint Point
            )
        {
            // Even-odd ray cast, which handles concave outlines without special cases.
            bool Inside = false;
            for (int Corner = 0; Corner < PlaneVertices.Count; Corner++)
            {
                PlanePoint Start = PlaneVertices[Corner];
                PlanePoint End = PlaneVertices[(Corner + 1) % PlaneVertices.Count];
                if ((Start.Y > Point.Y) == (End.Y > Point.Y)) continue;

                double CrossingX = Start.X + ((Point.Y - Start.Y) / (End.Y - Start.Y) * (End.X - Start.X));
                if (Point.X < CrossingX) Inside = !Inside;
            }

            return Inside;
        }

        /// <summary>
        /// Finds how far a position is from the nearest part of the outline
        /// </summary>
        /// <param name="Point">Position on the local plane</param>
        /// <returns>Distance in metres</returns>
        public double DistanceToEdge
            (
            PlanePoint Point
            )
        {
            double Nearest = double.MaxValue;
            for (int Corner = 0; Corner < PlaneVertices.Count; Corner++)
            {
                PlanePoint Start = PlaneVertices[Corner];
                PlanePoint End = PlaneVertices[(Corner + 1) % PlaneVertices.Count];
                double EdgeX = End.X - Start.X;
                double EdgeY = End.Y - Start.Y;
                double LengthSquared = (EdgeX * EdgeX) + (EdgeY * EdgeY);

                // Clamp to the ends so the distance is to the edge itself and not to its infinite line.
                double Along = (((Point.X - Start.X) * EdgeX) + ((Point.Y - Start.Y) * EdgeY)) / LengthSquared;
                Along = Math.Clamp(Along, 0, 1);
                Nearest = Math.Min(Nearest, Hypotenuse(Point.X - (Start.X + (Along * EdgeX)), Point.Y - (Start.Y + (Along * EdgeY))));
            }

            return Nearest;
        }

        /// <summary>
        /// Length of a vector
        /// </summary>
        /// <param name="X">East component</param>
        /// <param name="Y">North component</param>
        /// <returns>Length in the same unit</returns>
        static internal double Hypotenuse
            (
            double X,
            double Y
            )
        {
            return Math.Sqrt((X * X) + (Y * Y));
        }

        /// <summary>
        /// Removes corners that sit on top of the previous one, including a repeated closing corner
        /// </summary>
        /// <param name="Corners">Corners to clean in place</param>
        private void RemoveDuplicateCorners
            (
            List<GeoPoint> Corners
            )
        {
            // Walk backwards so removals do not disturb the corners still to be checked.
            for (int Corner = Corners.Count - 1; (Corner >= 0) && (Corners.Count > 1); Corner--)
            {
                PlanePoint Current = Projection.ToPlane(Corners[Corner]);
                PlanePoint Previous = Projection.ToPlane(Corners[(Corner + Corners.Count - 1) % Corners.Count]);
                if (Hypotenuse(Current.X - Previous.X, Current.Y - Previous.Y) < DUPLICATE_VERTEX_DISTANCE_M) Corners.RemoveAt(Corner);
            }
        }

        /// <summary>
        /// Calculates the enclosed area with the shoelace formula
        /// </summary>
        /// <returns>Area in square metres</returns>
        private double CalculateArea
            (
            )
        {
            double Sum = 0;
            for (int Corner = 0; Corner < PlaneVertices.Count; Corner++)
            {
                PlanePoint Start = PlaneVertices[Corner];
                PlanePoint End = PlaneVertices[(Corner + 1) % PlaneVertices.Count];
                Sum += (Start.X * End.Y) - (End.X * Start.Y);
            }

            return Math.Abs(Sum) / SHOELACE_DIVISOR;
        }

        /// <summary>
        /// Tests every pair of edges that do not share a corner for an intersection
        /// </summary>
        /// <returns>True when the outline crosses itself</returns>
        private bool CrossesItself
            (
            )
        {
            int Count = PlaneVertices.Count;
            for (int First = 0; First < Count; First++)
            {
                for (int Second = First + 2; Second < Count; Second++)
                {
                    // The last edge shares a corner with the first one.
                    if ((First == 0) && (Second == Count - 1)) continue;

                    if (SegmentsCross(
                            PlaneVertices[First],
                            PlaneVertices[First + 1],
                            PlaneVertices[Second],
                            PlaneVertices[(Second + 1) % Count]))
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Tests whether two segments cross
        /// </summary>
        /// <param name="FirstStart">Start of the first segment</param>
        /// <param name="FirstEnd">End of the first segment</param>
        /// <param name="SecondStart">Start of the second segment</param>
        /// <param name="SecondEnd">End of the second segment</param>
        /// <returns>True when they cross</returns>
        static private bool SegmentsCross
            (
            PlanePoint FirstStart,
            PlanePoint FirstEnd,
            PlanePoint SecondStart,
            PlanePoint SecondEnd
            )
        {
            bool SecondStraddles = (Side(FirstStart, FirstEnd, SecondStart) > 0) != (Side(FirstStart, FirstEnd, SecondEnd) > 0);
            bool FirstStraddles = (Side(SecondStart, SecondEnd, FirstStart) > 0) != (Side(SecondStart, SecondEnd, FirstEnd) > 0);
            return SecondStraddles && FirstStraddles;
        }

        /// <summary>
        /// Finds which side of a line a position is on
        /// </summary>
        /// <param name="Start">Start of the line</param>
        /// <param name="End">End of the line</param>
        /// <param name="Point">Position to test</param>
        /// <returns>Positive on the left, negative on the right, zero on the line</returns>
        static private double Side
            (
            PlanePoint Start,
            PlanePoint End,
            PlanePoint Point
            )
        {
            return ((End.X - Start.X) * (Point.Y - Start.Y)) - ((End.Y - Start.Y) * (Point.X - Start.X));
        }
    }
}
