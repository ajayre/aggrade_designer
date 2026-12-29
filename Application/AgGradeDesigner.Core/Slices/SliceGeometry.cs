using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Slices
{
    /// <summary>
    /// Lays slice lines across a field. Every line runs from one side of the field to the other.
    /// </summary>
    public sealed class SliceGeometry
    {
        private const double MIN_DRAWN_M = 1.0;
        private const double EDGE_MARGIN_M = 1.0;
        private const double EDGE_MARGIN_SHARE = 0.1;
        private const double STRAIGHT_NORTH = 1e-9;
        private const int SIDE_SEARCH_STEPS = 40;

        private readonly double _OriginLatitude;
        private readonly double _OriginLongitude;
        private readonly double _MetresPerDegreeLongitude;
        private readonly List<(double X, double Y)> _Ring;

        /// <summary>
        /// Prepares a field.
        /// </summary>
        /// <param name="Ring">Field boundary.</param>
        public SliceGeometry
            (
            IReadOnlyList<(double Lat, double Lon)> Ring
            )
        {
            _OriginLatitude = (Ring.Min(Point => Point.Lat) + Ring.Max(Point => Point.Lat)) * 0.5;
            _OriginLongitude = (Ring.Min(Point => Point.Lon) + Ring.Max(Point => Point.Lon)) * 0.5;
            _MetresPerDegreeLongitude = GeoConstants.METRES_PER_DEGREE_LATITUDE * Math.Cos(_OriginLatitude * Math.PI / 180.0);
            _Ring = Ring.Select(Point => ToMetres(Point.Lat, Point.Lon)).ToList();
        }

        /// <summary>Latitude of the middle of the field.</summary>
        public double MiddleLatitude => _OriginLatitude;

        /// <summary>Longitude of the middle of the field.</summary>
        public double MiddleLongitude => _OriginLongitude;

        /// <summary>Shorter of the width and the height of the field, in metres.</summary>
        public double ShortSideM => Math.Min(
            _Ring.Max(Point => Point.X) - _Ring.Min(Point => Point.X),
            _Ring.Max(Point => Point.Y) - _Ring.Min(Point => Point.Y));

        /// <summary>
        /// Finds the boundary the viewer clips the field to.
        /// </summary>
        /// <param name="Project">Open project.</param>
        /// <returns>Boundary, or null when there is no field.</returns>
        public static IReadOnlyList<(double Lat, double Lon)>? BoundaryOf
            (
            ProjectDocument Project
            )
        {
            if (!Project.HasSurvey)
                return null;

            List<(double Lat, double Lon)>? Ring = FieldBoundaryResolver.Resolve(Project.Survey, null)
                ?? FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid);
            return Ring == null || Ring.Count < GeoConstants.MIN_POLYGON_VERTICES ? null : Ring;
        }

        /// <summary>
        /// Converts a place to metres east and north of the middle of the field.
        /// </summary>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <returns>Metres east and north.</returns>
        public (double X, double Y) ToMetres
            (
            double Latitude,
            double Longitude
            )
        {
            return (
                (Longitude - _OriginLongitude) * _MetresPerDegreeLongitude,
                (Latitude - _OriginLatitude) * GeoConstants.METRES_PER_DEGREE_LATITUDE);
        }

        /// <summary>
        /// Converts metres from the middle of the field to a place.
        /// </summary>
        /// <param name="X">Metres east.</param>
        /// <param name="Y">Metres north.</param>
        /// <returns>Latitude and longitude in decimal degrees.</returns>
        public (double Latitude, double Longitude) ToLatLon
            (
            double X,
            double Y
            )
        {
            return (
                _OriginLatitude + (Y / GeoConstants.METRES_PER_DEGREE_LATITUDE),
                _OriginLongitude + (X / _MetresPerDegreeLongitude));
        }

        /// <summary>
        /// Lays a line through the middle of the field.
        /// </summary>
        /// <param name="Kind">North-south or east-west.</param>
        /// <returns>Ends of the line.</returns>
        public SliceEnds ThroughMiddle
            (
            SliceKind Kind
            )
        {
            (double X, double Y) Direction = Kind == SliceKind.NorthSouth ? (0.0, 1.0) : (1.0, 0.0);
            return Across(Direction, 0.0);
        }

        /// <summary>
        /// Lays a line through two places and extends it across the field.
        /// </summary>
        /// <param name="LatitudeA">Latitude of the first place.</param>
        /// <param name="LongitudeA">Longitude of the first place.</param>
        /// <param name="LatitudeB">Latitude of the second place.</param>
        /// <param name="LongitudeB">Longitude of the second place.</param>
        /// <param name="Ends">Ends of the line.</param>
        /// <returns>False when the places are too close together, or the line misses the field.</returns>
        public bool TryThrough
            (
            double LatitudeA,
            double LongitudeA,
            double LatitudeB,
            double LongitudeB,
            out SliceEnds Ends
            )
        {
            Ends = default;
            (double X, double Y) A = ToMetres(LatitudeA, LongitudeA);
            (double X, double Y) B = ToMetres(LatitudeB, LongitudeB);
            if (!TryDirection(A, B, out (double X, double Y) Direction))
                return false;

            double Offset = OffsetOf(A, Direction);
            (double Low, double High) = OffsetRange(Direction);
            if (Offset < Low || Offset > High)
                return false;

            Ends = Across(Direction, Offset);
            return true;
        }

        /// <summary>
        /// Moves a line sideways. It stops at the edge of the field.
        /// </summary>
        /// <param name="Ends">Line to move.</param>
        /// <param name="DistanceM">Metres to move, positive to the left of the way the line runs.</param>
        /// <returns>Ends of the moved line. Zero metres only fits the line to the field again.</returns>
        public SliceEnds MoveSideways
            (
            SliceEnds Ends,
            double DistanceM
            )
        {
            (double X, double Y) A = ToMetres(Ends.StartLatitude, Ends.StartLongitude);
            (double X, double Y) B = ToMetres(Ends.EndLatitude, Ends.EndLongitude);
            if (!TryDirection(A, B, out (double X, double Y) Direction))
                Direction = (0.0, 1.0);

            return Across(Direction, OffsetOf(A, Direction) + DistanceM);
        }

        /// <summary>
        /// Lays a line beside another one. Unlike a moved line, it can go past the edge of the field.
        /// </summary>
        /// <param name="Ends">Line to lay it beside.</param>
        /// <param name="DistanceM">Metres between them, positive to the left, looking from the start of the line to its end.</param>
        /// <returns>Ends of the line beside it.</returns>
        public SliceEnds Beside
            (
            SliceEnds Ends,
            double DistanceM
            )
        {
            (double X, double Y) A = ToMetres(Ends.StartLatitude, Ends.StartLongitude);
            (double X, double Y) B = ToMetres(Ends.EndLatitude, Ends.EndLongitude);
            double Length = Math.Sqrt(((B.X - A.X) * (B.X - A.X)) + ((B.Y - A.Y) * (B.Y - A.Y)));
            if (Length < MIN_DRAWN_M)
                return Ends;

            double ShiftX = -(B.Y - A.Y) / Length * DistanceM;
            double ShiftY = (B.X - A.X) / Length * DistanceM;
            (double Latitude, double Longitude) Start = ToLatLon(A.X + ShiftX, A.Y + ShiftY);
            (double Latitude, double Longitude) End = ToLatLon(B.X + ShiftX, B.Y + ShiftY);
            return new SliceEnds(Start.Latitude, Start.Longitude, End.Latitude, End.Longitude);
        }

        /// <summary>
        /// Measures how far a drag goes sideways to a line.
        /// </summary>
        /// <param name="Ends">Line being dragged.</param>
        /// <param name="FromX">Start of the drag, metres east.</param>
        /// <param name="FromY">Start of the drag, metres north.</param>
        /// <param name="ToX">End of the drag, metres east.</param>
        /// <param name="ToY">End of the drag, metres north.</param>
        /// <returns>Metres, positive to the left of the way the line runs.</returns>
        public double SidewaysDistance
            (
            SliceEnds Ends,
            double FromX,
            double FromY,
            double ToX,
            double ToY
            )
        {
            (double X, double Y) A = ToMetres(Ends.StartLatitude, Ends.StartLongitude);
            (double X, double Y) B = ToMetres(Ends.EndLatitude, Ends.EndLongitude);
            return TryDirection(A, B, out (double X, double Y) Direction)
                ? OffsetOf((ToX - FromX, ToY - FromY), Direction)
                : 0.0;
        }

        /// <summary>
        /// Finds a place in the field near the middle of the part on one side of a line.
        /// </summary>
        /// <param name="Ends">Line across the field.</param>
        /// <param name="Left">True for the left side, looking from the start of the line to its end.</param>
        /// <returns>Latitude and longitude, or null when there is no field on that side.</returns>
        public (double Latitude, double Longitude)? MiddleOfSide
            (
            SliceEnds Ends,
            bool Left
            )
        {
            (double X, double Y) A = ToMetres(Ends.StartLatitude, Ends.StartLongitude);
            (double X, double Y) B = ToMetres(Ends.EndLatitude, Ends.EndLongitude);
            return MiddleWhere(Place => ((B.X - A.X) * (Place.Y - A.Y)) - ((B.Y - A.Y) * (Place.X - A.X)) > 0.0 == Left);
        }

        /// <summary>
        /// Finds a place in the field near its middle.
        /// </summary>
        /// <returns>Latitude and longitude, or null when the field is too thin to have one.</returns>
        public (double Latitude, double Longitude)? MiddleOfField
            (
            )
        {
            return MiddleWhere(_ => true);
        }

        /// <summary>
        /// Finds a place in the field near the middle of a part of it.
        /// </summary>
        /// <param name="IsInPart">Tells whether a place in metres is in the part.</param>
        /// <returns>Latitude and longitude, or null when there is no field in that part.</returns>
        private (double Latitude, double Longitude)? MiddleWhere
            (
            Func<(double X, double Y), bool> IsInPart
            )
        {
            double West = _Ring.Min(Point => Point.X);
            double South = _Ring.Min(Point => Point.Y);
            double StepX = (_Ring.Max(Point => Point.X) - West) / SIDE_SEARCH_STEPS;
            double StepY = (_Ring.Max(Point => Point.Y) - South) / SIDE_SEARCH_STEPS;
            List<(double X, double Y)> Inside = new List<(double X, double Y)>();
            for (int Row = 0; Row < SIDE_SEARCH_STEPS; Row++)
            {
                for (int Col = 0; Col < SIDE_SEARCH_STEPS; Col++)
                {
                    (double X, double Y) Place = (West + ((Col + 0.5) * StepX), South + ((Row + 0.5) * StepY));
                    if (IsInPart(Place) && IsInside(Place))
                        Inside.Add(Place);
                }
            }

            if (Inside.Count == 0)
                return null;

            // The middle of a bent field can be outside it, so the nearest place inside is used.
            double MiddleX = Inside.Average(Place => Place.X);
            double MiddleY = Inside.Average(Place => Place.Y);
            (double X, double Y) Best = Inside.MinBy(Place =>
                ((Place.X - MiddleX) * (Place.X - MiddleX)) + ((Place.Y - MiddleY) * (Place.Y - MiddleY)));
            return ToLatLon(Best.X, Best.Y);
        }

        /// <summary>
        /// Tells whether a place is in the field.
        /// </summary>
        /// <param name="Place">Place in metres.</param>
        /// <returns>True inside the boundary.</returns>
        public bool IsInside
            (
            (double X, double Y) Place
            )
        {
            bool Inside = false;
            for (int Index = 0, Last = _Ring.Count - 1; Index < _Ring.Count; Last = Index++)
            {
                (double X, double Y) From = _Ring[Last];
                (double X, double Y) To = _Ring[Index];
                if ((From.Y > Place.Y) != (To.Y > Place.Y) &&
                    Place.X < From.X + ((To.X - From.X) * (Place.Y - From.Y) / (To.Y - From.Y)))
                    Inside = !Inside;
            }

            return Inside;
        }

        /// <summary>
        /// Compass direction from the start of a line to its end.
        /// </summary>
        /// <param name="Ends">Line.</param>
        /// <returns>Degrees clockwise from north, 0 to 180.</returns>
        public static double BearingDeg
            (
            SliceEnds Ends
            )
        {
            double Shrink = Math.Cos((Ends.StartLatitude + Ends.EndLatitude) * Math.PI / 360.0);
            double Degrees = Math.Atan2((Ends.EndLongitude - Ends.StartLongitude) * Shrink, Ends.EndLatitude - Ends.StartLatitude) * 180.0 / Math.PI;
            return Degrees < 0.0 ? Degrees + 360.0 : Degrees;
        }

        /// <summary>
        /// Finds the direction of a line, west to east, or south to north.
        /// </summary>
        /// <param name="A">First point in metres.</param>
        /// <param name="B">Second point in metres.</param>
        /// <param name="Direction">Unit direction.</param>
        /// <returns>False when the points are too close together.</returns>
        private static bool TryDirection
            (
            (double X, double Y) A,
            (double X, double Y) B,
            out (double X, double Y) Direction
            )
        {
            double Dx = B.X - A.X;
            double Dy = B.Y - A.Y;
            double Length = Math.Sqrt((Dx * Dx) + (Dy * Dy));
            Direction = default;
            if (!(Length >= MIN_DRAWN_M))
                return false;

            Dx /= Length;
            Dy /= Length;
            if (Math.Abs(Dx) < STRAIGHT_NORTH)
                Direction = (0.0, 1.0);
            else
                Direction = Dx > 0.0 ? (Dx, Dy) : (-Dx, -Dy);

            return true;
        }

        /// <summary>
        /// Measures how far a point is to the left of the line through the middle of the field.
        /// </summary>
        /// <param name="Point">Point in metres.</param>
        /// <param name="Direction">Unit direction of the line.</param>
        /// <returns>Metres.</returns>
        private static double OffsetOf
            (
            (double X, double Y) Point,
            (double X, double Y) Direction
            )
        {
            return (Point.Y * Direction.X) - (Point.X * Direction.Y);
        }

        /// <summary>
        /// Finds how far sideways the field reaches.
        /// </summary>
        /// <param name="Direction">Unit direction of the line.</param>
        /// <returns>Lowest and highest offset in metres.</returns>
        private (double Low, double High) OffsetRange
            (
            (double X, double Y) Direction
            )
        {
            return (_Ring.Min(Point => OffsetOf(Point, Direction)), _Ring.Max(Point => OffsetOf(Point, Direction)));
        }

        /// <summary>
        /// Lays a line right across the field.
        /// </summary>
        /// <param name="Direction">Unit direction.</param>
        /// <param name="Offset">Metres to the left of the middle of the field. Kept inside the field.</param>
        /// <returns>Ends of the line.</returns>
        private SliceEnds Across
            (
            (double X, double Y) Direction,
            double Offset
            )
        {
            (double Low, double High) = OffsetRange(Direction);
            double Margin = Math.Min(EDGE_MARGIN_M, (High - Low) * EDGE_MARGIN_SHARE);
            Offset = Math.Clamp(Offset, Low + Margin, High - Margin);

            double First = _Ring.Min(Point => (Point.X * Direction.X) + (Point.Y * Direction.Y));
            double Last = _Ring.Max(Point => (Point.X * Direction.X) + (Point.Y * Direction.Y));
            (double Latitude, double Longitude) Start = ToLatLon(
                (Direction.X * First) - (Direction.Y * Offset),
                (Direction.Y * First) + (Direction.X * Offset));
            (double Latitude, double Longitude) End = ToLatLon(
                (Direction.X * Last) - (Direction.Y * Offset),
                (Direction.Y * Last) + (Direction.X * Offset));
            return new SliceEnds(Start.Latitude, Start.Longitude, End.Latitude, End.Longitude);
        }
    }
}
