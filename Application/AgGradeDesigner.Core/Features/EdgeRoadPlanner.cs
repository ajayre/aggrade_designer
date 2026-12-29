using NetTopologySuite.Geometries;
using NetTopologySuite.Operation.Buffer;
using NetTopologySuite.Simplify;

namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// Lays a road just inside the field edge. Where the edge turns a corner too tight for the machine,
    /// the road eases in from the edge and goes round on a curve the machine can build.
    /// All positions are easting and northing in metres.
    /// </summary>
    public sealed class EdgeRoadPlanner
    {
        /// <summary>Extra distance from the edge, so that straightening the line does not take it too close.</summary>
        private const double STRAIGHTEN_SPARE_M = 0.5;

        /// <summary>Wiggles in the edge smaller than this are straightened out.</summary>
        private const double STRAIGHTEN_M = 1.0;

        /// <summary>Turns closer together than this belong to one corner.</summary>
        private const double ONE_CORNER_M = 20.0;

        /// <summary>A bend smaller than this is ignored when looking for corners.</summary>
        private const double SMALLEST_TURN_DEG = 2.0;

        /// <summary>How much line beyond a corner is used to find the direction of the edge there.</summary>
        private const double DIRECTION_M = 30.0;

        /// <summary>Bends the same way that are no further apart than this may be rounded in one curve.</summary>
        private const double ONE_CURVE_M = 60.0;

        /// <summary>Most bends rounded in one curve.</summary>
        private const int MOST_BENDS_IN_CURVE = 4;

        /// <summary>Line kept on both sides of a corner while it is tried.</summary>
        private const double TRIAL_MARGIN_M = 12.0;

        /// <summary>The road moves in from the edge by one metre in this many.</summary>
        private const double EASE_RUN = 10.0;

        /// <summary>Between two close corners it may move in by one metre in this many.</summary>
        private const double QUICKEST_EASE_RUN = 4.0;

        /// <summary>The edge turns at least this far at a real corner. Anything less is a bend.</summary>
        private const double REAL_CORNER_DEG = 25.0;

        /// <summary>A road that starts or ends this close to a corner stops short of it instead of going round.</summary>
        private const double AT_CORNER_M = 20.0;

        /// <summary>A corner sharper than this cannot be rounded.</summary>
        private const double SHARPEST_CORNER_DEG = 150.0;

        /// <summary>A click this close to the line needs no extra piece of road to reach it.</summary>
        private const double ON_LINE_M = 2.0;

        /// <summary>A click further than this from the line is only used to pick a place along it.</summary>
        private const double FURTHEST_TIE_M = 25.0;

        /// <summary>The road is carried on to a click only when that needs no sharper bend than this.</summary>
        private const double SHARPEST_TIE_DEG = 45.0;

        /// <summary>Points closer together than this are one point.</summary>
        private const double SAME_POINT_M = 0.3;

        private const double HALF = 0.5;

        /// <summary>
        /// Bends that are tried at each point of a curve, the best first. Big bends leave long straight pieces, and
        /// a long piece takes a decent load each time the scraper goes over it.
        /// </summary>
        private static readonly double[] BENDS_DEG = { 30.0, 22.5, 15.0 };

        /// <summary>Distances in from the edge that are tried at a corner.</summary>
        private static readonly double[] INSETS_M = { 0.0, 1.5, 3.0, 4.5, 6.0, 7.5, 9.0, 12.0 };

        /// <summary>Curve radii that are tried at a corner.</summary>
        private static readonly double[] RADII_M = { 12.0, 15.0, 18.0, 21.0, 24.0, 30.0, 40.0, 50.0, 60.0 };

        /// <summary>The line just inside the edge, counterclockwise. The last point joins the first.</summary>
        private readonly List<(double X, double Y)> _Line;

        /// <summary>Distance along the line to each point, with the whole length last.</summary>
        private readonly double[] _At;

        /// <summary>Corners that had to be eased.</summary>
        private readonly List<Corner> _Corners = new List<Corner>();

        /// <summary>Gives the metres of a road that cannot be built.</summary>
        private readonly Func<IReadOnlyList<(double X, double Y)>, double> _Unbuildable;

        /// <summary>
        /// Finds the edge line of a field and eases its corners.
        /// </summary>
        /// <param name="Boundary">Field ring. It may be closed or open.</param>
        /// <param name="InsetM">Smallest distance from the edge to the centre of the road.</param>
        /// <param name="Unbuildable">Gives the metres of a road that the machine cannot build.</param>
        /// <param name="Ignored">Areas that count as outside the field, or null for none. The edge goes round them.</param>
        /// <param name="ClearM">Smallest distance from an ignored area to the centre of the road, so the machine never enters it.</param>
        public EdgeRoadPlanner
            (
            IReadOnlyList<(double X, double Y)> Boundary,
            double InsetM,
            Func<IReadOnlyList<(double X, double Y)>, double> Unbuildable,
            IReadOnlyList<IReadOnlyList<(double X, double Y)>>? Ignored = null,
            double ClearM = 0.0
            )
        {
            _Unbuildable = Unbuildable;
            _Line = EdgeLine(Boundary, InsetM, Ignored ?? Array.Empty<IReadOnlyList<(double X, double Y)>>(), ClearM);
            _At = new double[_Line.Count + 1];
            for (int Index = 0; Index < _Line.Count; Index++)
                _At[Index + 1] = _At[Index] + Distance(_Line[Index], _Line[(Index + 1) % _Line.Count]);

            if (_Line.Count > 0)
                EaseCorners();
        }

        /// <summary>True when the field is wide enough for a road inside its edge.</summary>
        public bool HasLine => _Line.Count > 0;

        /// <summary>Length of the whole edge line in metres.</summary>
        private double Total => _At[_At.Length - 1];

        /// <summary>
        /// Gives the road that follows the edge from the first click to the last.
        /// Between two clicks it goes the shorter way round, so a click in between chooses the way.
        /// </summary>
        /// <param name="Clicks">Places clicked, in order. They need not be on the edge.</param>
        /// <returns>Centreline vertices. Fewer than two when there is no road yet.</returns>
        public List<(double X, double Y)> Follow
            (
            IReadOnlyList<(double X, double Y)> Clicks
            )
        {
            List<(double X, double Y)> Road = new List<(double X, double Y)>();
            if (!HasLine || (Clicks.Count == 0))
                return Road;

            double First = Nearest(Clicks[0]);
            double Here = First;
            double Travelled = 0.0;
            for (int Index = 1; Index < Clicks.Count; Index++)
            {
                double Next = Nearest(Clicks[Index]);
                double Step = Wrap(Next - Here);
                if (Step > Total * HALF)
                    Step -= Total;

                Travelled += Step;
                Here = Next;
            }

            if (Math.Abs(Travelled) < SAME_POINT_M)
                return Road;

            // Once round is as far as a road can go.
            bool Round = Math.Abs(Travelled) >= Total - SAME_POINT_M;
            double Length = Math.Min(Math.Abs(Travelled), Total);
            double Start = Travelled > 0.0 ? First : Wrap(First + Travelled);
            if (!Round)
                StopAtCorners(ref Start, ref Length);

            if (Length < SAME_POINT_M)
                return Road;

            Road = Forward(Start, Length);
            if (Travelled < 0.0)
                Road.Reverse();

            if (!Round)
            {
                Tie(Road, Clicks[0], AtStart: true);
                Tie(Road, Clicks[Clicks.Count - 1], AtStart: false);
            }

            return Road;
        }

        /// <summary>
        /// Trims a road that would only just get round a corner at one of its ends.
        /// </summary>
        /// <param name="Start">Where the road starts along the line.</param>
        /// <param name="Length">Length of the road.</param>
        private void StopAtCorners
            (
            ref double Start,
            ref double Length
            )
        {
            foreach (Corner Shape in _Corners)
            {
                double In = Wrap(Shape.TurnTo - Start);
                if ((In <= (Shape.TurnTo - Shape.TurnFrom) + AT_CORNER_M) && (In < Length))
                {
                    Start = Wrap(Start + In);
                    Length -= In;
                }

                double Out = Wrap(Start + Length - Shape.TurnFrom);
                if ((Out <= (Shape.TurnTo - Shape.TurnFrom) + AT_CORNER_M) && (Out < Length))
                    Length -= Out;
            }
        }

        /// <summary>
        /// Offsets the field ring inward and straightens it.
        /// </summary>
        /// <param name="Boundary">Field ring.</param>
        /// <param name="InsetM">Distance in from the ring.</param>
        /// <param name="Ignored">Areas that are cut out of the field first.</param>
        /// <param name="ClearM">Smallest distance from an ignored area.</param>
        /// <returns>Counterclockwise points without a repeated last point. Empty when nothing is left inside.</returns>
        private static List<(double X, double Y)> EdgeLine
            (
            IReadOnlyList<(double X, double Y)> Boundary,
            double InsetM,
            IReadOnlyList<IReadOnlyList<(double X, double Y)>> Ignored,
            double ClearM
            )
        {
            List<(double X, double Y)> Line = new List<(double X, double Y)>();
            if (Boundary.Count < 3)
                return Line;

            Geometry Field = ToArea(Boundary);
            BufferParameters Square = new BufferParameters(8, EndCapStyle.Round, JoinStyle.Mitre, 5.0);
            // The machine may brush the field edge but not an ignored area, so straightening the line must not bring it closer there.
            double GrowM = Math.Max(0.0, ClearM + STRAIGHTEN_M - (InsetM + STRAIGHTEN_SPARE_M));
            foreach (IReadOnlyList<(double X, double Y)> Area in Ignored.Where(Area => Area.Count >= 3))
                Field = Field.Difference(ToArea(Area).Buffer(GrowM, Square));

            Geometry Inside = TopologyPreservingSimplifier.Simplify(
                Field.Buffer(-(InsetM + STRAIGHTEN_SPARE_M), Square),
                STRAIGHTEN_M);
            Polygon? Largest = null;
            for (int Index = 0; Index < Inside.NumGeometries; Index++)
            {
                if ((Inside.GetGeometryN(Index) is Polygon Part) && !Part.IsEmpty && ((Largest == null) || (Part.Area > Largest.Area)))
                    Largest = Part;
            }

            if (Largest == null)
                return Line;

            Coordinate[] Shell = Largest.ExteriorRing.Coordinates;
            for (int Index = 0; Index < Shell.Length - 1; Index++)
                Line.Add((Shell[Index].X, Shell[Index].Y));

            if (Area(Line) < 0.0)
                Line.Reverse();

            return Line;
        }

        /// <summary>
        /// Makes a ring into an area. A ring that touches itself is repaired by a buffer of nothing.
        /// </summary>
        /// <param name="Corners">Ring. It may be closed or open.</param>
        /// <returns>The area inside.</returns>
        private static Geometry ToArea
            (
            IReadOnlyList<(double X, double Y)> Corners
            )
        {
            List<Coordinate> Ring = Corners.Select(Point => new Coordinate(Point.X, Point.Y)).ToList();
            if (!Ring[0].Equals2D(Ring[Ring.Count - 1]))
                Ring.Add(Ring[0].Copy());

            return new GeometryFactory().CreatePolygon(Ring.ToArray()).Buffer(0.0);
        }

        /// <summary>
        /// Finds every corner the machine cannot follow, and the smallest easing that lets it.
        /// </summary>
        private void EaseCorners
            (
            )
        {
            int Count = _Line.Count;
            List<(double From, double To)> Turns = new List<(double From, double To)>();
            int First = Enumerable.Range(0, Count).FirstOrDefault(Index => Math.Abs(TurnAt(Index)) <= SMALLEST_TURN_DEG, 0);
            double Last = double.NegativeInfinity;
            for (int Step = 0; Step < Count; Step++)
            {
                int Index = (First + Step) % Count;
                double At = _At[Index] + ((First + Step) >= Count ? Total : 0.0);
                if (Math.Abs(TurnAt(Index)) <= SMALLEST_TURN_DEG)
                    continue;

                if (At - Last <= ONE_CORNER_M)
                    Turns[Turns.Count - 1] = (Turns[Turns.Count - 1].From, At);
                else
                    Turns.Add((At, At));

                Last = At;
            }

            // The real corners first. A slight bend close to one is swallowed by its easing.
            foreach (bool Sharp in new[] { true, false })
            {
                foreach ((double From, double To) in Turns.Where(Turn => (TurnOver(Turn.From, Turn.To) >= REAL_CORNER_DEG) == Sharp).ToList())
                {
                    if (_Corners.Any(Shape => Overlaps(Shape.From, Shape.To, From, To)))
                        continue;

                    (double Before, double After) = Room(Turns, From, To);
                    Corner? Eased = Ease(From, To, Before, After);
                    if (Eased != null)
                        _Corners.Add(Eased);
                }
            }

            for (int Bends = 2; Bends <= Math.Min(MOST_BENDS_IN_CURVE, Turns.Count - 1); Bends++)
                CombineBends(Turns, Bends);
        }

        /// <summary>
        /// Rounds bends that are close together in one curve, where rounding them one by one leaves road that cannot be built.
        /// </summary>
        /// <param name="Turns">Every turn of the line, in order.</param>
        /// <param name="Bends">How many turns to round together.</param>
        private void CombineBends
            (
            List<(double From, double To)> Turns,
            int Bends
            )
        {
            for (int First = 0; First < Turns.Count; First++)
            {
                List<(double From, double To)> Run = Enumerable.Range(First, Bends).Select(Index => Turns[Index % Turns.Count]).ToList();
                bool Close = Enumerable.Range(1, Bends - 1).All(Index => Wrap(Run[Index].From - Run[Index - 1].To) <= ONE_CURVE_M);
                if (!Close || Run.Any(Turn => TurnOver(Turn.From, Turn.To) <= 0.0))
                    continue;

                double From = Run[0].From;
                double To = From + Wrap(Run[Bends - 1].To - From);
                double Start = From - ONE_CURVE_M;
                double Length = To - From + (2.0 * ONE_CURVE_M);
                double Now = _Unbuildable(Forward(Start, Length));
                if (Now <= 0.0)
                    continue;

                List<Corner> Kept = new List<Corner>(_Corners);
                _Corners.RemoveAll(Shape => Overlaps(From, To, Shape.TurnFrom, Shape.TurnTo));
                (double Before, double After) = Room(Turns, From, To);
                Corner? Eased = Ease(From, To, Before, After);
                if (Eased != null)
                    _Corners.Add(Eased);

                if ((Eased != null) && (_Unbuildable(Forward(Start, Length)) < Now - SAME_POINT_M))
                    continue;

                _Corners.Clear();
                _Corners.AddRange(Kept);
            }
        }

        /// <summary>
        /// Gives the length of line that easing a corner may use, back to the corner before it and on to the corner after.
        /// Two corners share the line between them. A bend out of the field needs no easing, so it needs no share.
        /// </summary>
        /// <param name="Turns">Every turn of the line.</param>
        /// <param name="From">Where the corner starts along the line.</param>
        /// <param name="To">Where it ends.</param>
        /// <returns>Length before the corner and length after it.</returns>
        private (double Before, double After) Room
            (
            List<(double From, double To)> Turns,
            double From,
            double To
            )
        {
            double Before = Total * HALF;
            double After = Total * HALF;
            foreach ((double OtherFrom, double OtherTo) in Turns)
            {
                double Turn = TurnOver(OtherFrom, OtherTo);
                if (Overlaps(From, To, OtherFrom, OtherTo) || (Math.Abs(Turn) < REAL_CORNER_DEG))
                    continue;

                double Share = Turn > 0.0 ? HALF : 1.0;
                Before = Math.Min(Before, Wrap(From - OtherTo) * Share);
                After = Math.Min(After, Wrap(OtherFrom - To) * Share);
            }

            foreach (Corner Shape in _Corners)
            {
                Before = Math.Min(Before, Wrap(From - Shape.To));
                After = Math.Min(After, Wrap(Shape.From - To));
            }

            return (Before, After);
        }

        /// <summary>Whole turn of the line between two places, in degrees. A kink that turns back again counts for nothing.</summary>
        private double TurnOver
            (
            double From,
            double To
            )
        {
            double Sum = 0.0;
            for (int Index = 0; Index < _Line.Count; Index++)
            {
                if (Wrap(_At[Index] - From + SAME_POINT_M) <= To - From + (2.0 * SAME_POINT_M))
                    Sum += TurnAt(Index);
            }

            return Sum;
        }

        /// <summary>True when two lengths of the line share any of it.</summary>
        private bool Overlaps
            (
            double FromA,
            double ToA,
            double FromB,
            double ToB
            )
        {
            return (Wrap(FromB - FromA) <= ToA - FromA) || (Wrap(FromA - FromB) <= ToB - FromB);
        }

        /// <summary>
        /// Eases one corner.
        /// </summary>
        /// <param name="From">Where the corner starts along the line.</param>
        /// <param name="To">Where it ends.</param>
        /// <param name="Before">Length of line before the corner that it may use.</param>
        /// <param name="After">Length of line after the corner that it may use.</param>
        /// <returns>The eased corner, or null when the machine can follow the edge as it is.</returns>
        private Corner? Ease
            (
            double From,
            double To,
            double Before,
            double After
            )
        {
            List<(double X, double Y)> Plain = Points(From - Math.Min(TRIAL_MARGIN_M, Before), To + Math.Min(TRIAL_MARGIN_M, After));
            double Worst = _Unbuildable(Plain);
            if (Worst <= 0.0)
                return null;

            (double X, double Y) Into = Unit(PointAt(From - Math.Min(DIRECTION_M, Before)), PointAt(From));
            (double X, double Y) Out = Unit(PointAt(To), PointAt(To + Math.Min(DIRECTION_M, After)));
            double Turn = Math.Atan2((Into.X * Out.Y) - (Into.Y * Out.X), (Into.X * Out.X) + (Into.Y * Out.Y));
            if ((Turn <= 0.0) || (Turn >= SHARPEST_CORNER_DEG * Math.PI / 180.0))
                return null;

            // Of the longest pieces that fit, the curve that gives up the least ground.
            // When none can be built, the one that comes closest.
            Corner? Best = null;
            foreach (double Bend in BENDS_DEG)
            {
                foreach (Corner Shape in Shapes(From, To, Before, After, Into, Out, Turn, Bend))
                {
                    List<(double X, double Y)> Road = new List<(double X, double Y)>();
                    Append(Road, Points(Shape.From - Math.Min(TRIAL_MARGIN_M, Before), Shape.From));
                    Append(Road, Shape.Road);
                    Append(Road, Points(Shape.To, Shape.To + Math.Min(TRIAL_MARGIN_M, After)));
                    double Bad = _Unbuildable(Road);
                    if (Bad < Worst)
                    {
                        Worst = Bad;
                        Best = Shape;
                    }

                    if (Bad <= 0.0)
                        return Best;
                }
            }

            return Best;
        }

        /// <summary>
        /// Gives every easing of one corner that fits on the line, the one that gives up the least ground first.
        /// </summary>
        private IEnumerable<Corner> Shapes
            (
            double From,
            double To,
            double Before,
            double After,
            (double X, double Y) Into,
            (double X, double Y) Out,
            double Turn,
            double BendDeg
            )
        {
            List<(double Lost, Corner Shape)> Found = new List<(double Lost, Corner Shape)>();
            foreach (double InsetIn in INSETS_M)
            {
                foreach (double InsetOut in INSETS_M)
                {
                    foreach (double Radius in RADII_M)
                    {
                        Corner? Shape = Round(From, To, Before, After, Into, Out, Turn, BendDeg, InsetIn, InsetOut, Radius);
                        if (Shape != null)
                            Found.Add((Lost(Shape), Shape));
                    }
                }
            }

            return Found.OrderBy(Shape => Shape.Lost).Select(Shape => Shape.Shape);
        }

        /// <summary>
        /// Builds one candidate for a corner: ease in, curve, ease out.
        /// </summary>
        /// <returns>The candidate, or null when it does not fit between the corners on either side.</returns>
        private Corner? Round
            (
            double From,
            double To,
            double Before,
            double After,
            (double X, double Y) Into,
            (double X, double Y) Out,
            double Turn,
            double BendDeg,
            double InsetIn,
            double InsetOut,
            double Radius
            )
        {
            // Counterclockwise, so the field is on the left.
            (double X, double Y) A = PointAt(From);
            (double X, double Y) B = PointAt(To);
            A = (A.X - (Into.Y * InsetIn), A.Y + (Into.X * InsetIn));
            B = (B.X - (Out.Y * InsetOut), B.Y + (Out.X * InsetOut));
            double Cross = (Into.X * Out.Y) - (Into.Y * Out.X);
            double Along = (((B.X - A.X) * Out.Y) - ((B.Y - A.Y) * Out.X)) / Cross;
            (double X, double Y) Meet = (A.X + (Into.X * Along), A.Y + (Into.Y * Along));
            double Tangent = Radius * Math.Tan(Turn * HALF);
            (double X, double Y) Start = (Meet.X - (Into.X * Tangent), Meet.Y - (Into.Y * Tangent));
            (double X, double Y) End = (Meet.X + (Out.X * Tangent), Meet.Y + (Out.Y * Tangent));

            double Back = Math.Max(0.0, Tangent - Along);
            double On = Math.Max(0.0, Tangent - (((B.X - Meet.X) * Out.X) + ((B.Y - Meet.Y) * Out.Y)));
            double EaseFrom = From - Back - (InsetIn * EASE_RUN);
            double EaseTo = To + On + (InsetOut * EASE_RUN);

            // Between two close corners the road may have to come in quicker, but never with a kink.
            EaseFrom = Math.Max(EaseFrom, From - Before);
            EaseTo = Math.Min(EaseTo, To + After);
            if ((From - Back - EaseFrom < InsetIn * QUICKEST_EASE_RUN) || (EaseTo - To - On < InsetOut * QUICKEST_EASE_RUN))
                return null;

            List<(double X, double Y)> Road = new List<(double X, double Y)>();
            Append(Road, PointAt(EaseFrom));
            (double X, double Y) Centre = (Start.X - (Into.Y * Radius), Start.Y + (Into.X * Radius));
            int Steps = Math.Max(1, (int)Math.Ceiling((Turn * 180.0 / Math.PI / BendDeg) - 1e-6));
            double Heading = Math.Atan2(Into.Y, Into.X);
            for (int Step = 0; Step <= Steps; Step++)
            {
                double Angle = Heading + (Turn * Step / Steps);
                Append(Road, (Centre.X + (Radius * Math.Sin(Angle)), Centre.Y - (Radius * Math.Cos(Angle))));
            }

            Append(Road, PointAt(EaseTo));
            return new Corner(EaseFrom, EaseTo, From, To, Road);
        }

        /// <summary>
        /// Ground between the edge line and an eased corner, in square metres.
        /// </summary>
        /// <param name="Shape">Eased corner.</param>
        /// <returns>Area given up.</returns>
        private double Lost
            (
            Corner Shape
            )
        {
            List<(double X, double Y)> Ring = Points(Shape.From, Shape.To);
            for (int Index = Shape.Road.Count - 1; Index >= 0; Index--)
                Ring.Add(Shape.Road[Index]);

            return Math.Abs(Area(Ring));
        }

        /// <summary>
        /// Gives the road over a length of the line, counterclockwise, with the corners it goes round eased.
        /// </summary>
        /// <param name="Start">Where it starts along the line.</param>
        /// <param name="Length">How far it goes.</param>
        /// <returns>Centreline vertices.</returns>
        private List<(double X, double Y)> Forward
            (
            double Start,
            double Length
            )
        {
            double End = Start + Length;
            List<(double From, double To, Corner Shape)> Used = new List<(double From, double To, Corner Shape)>();
            foreach (Corner Shape in _Corners)
            {
                for (int Lap = -1; Lap <= 1; Lap++)
                {
                    double Shift = Lap * Total;
                    bool WholeCorner = (Shape.TurnFrom + Shift >= Start) &&
                        (Shape.TurnTo + Shift > Start + SAME_POINT_M) &&
                        (Shape.TurnTo + Shift <= End) &&
                        (Shape.TurnFrom + Shift < End - SAME_POINT_M);
                    if (WholeCorner)
                        Used.Add((Shape.From + Shift, Shape.To + Shift, Shape));
                }
            }

            Used.Sort((Left, Right) => Left.From.CompareTo(Right.From));
            List<(double X, double Y)> Road = new List<(double X, double Y)>();
            double Here = Start;
            foreach ((double From, double To, Corner Shape) in Used)
            {
                if (From > Here)
                    Append(Road, Points(Here, From));

                IReadOnlyList<(double X, double Y)> Eased = Shape.Road;
                int First = 0;
                int Last = Eased.Count - 1;

                // A road that starts or ends part way along an easing joins it there.
                if (From < Start)
                {
                    Append(Road, NearestOn(Eased[0], Eased[1], PointAt(Start)));
                    First = 1;
                }

                if (To > End)
                    Last--;

                for (int Index = First; Index <= Last; Index++)
                    Append(Road, Eased[Index]);

                if (To > End)
                    Append(Road, NearestOn(Eased[Eased.Count - 2], Eased[Eased.Count - 1], PointAt(End)));

                Here = To;
            }

            if (Here < End)
                Append(Road, Points(Here, End));

            return Road;
        }

        /// <summary>
        /// Carries the road on to the place clicked, when that is a little way past the line and nearly straight on.
        /// </summary>
        /// <param name="Road">Road to extend.</param>
        /// <param name="Click">Place clicked.</param>
        /// <param name="AtStart">True for the first end of the road.</param>
        private static void Tie
            (
            List<(double X, double Y)> Road,
            (double X, double Y) Click,
            bool AtStart
            )
        {
            if (Road.Count < 2)
                return;

            (double X, double Y) End = AtStart ? Road[0] : Road[Road.Count - 1];
            (double X, double Y) Before = AtStart ? Road[1] : Road[Road.Count - 2];
            double Away = Distance(End, Click);
            if ((Away <= ON_LINE_M) || (Away > FURTHEST_TIE_M))
                return;

            (double X, double Y) Out = Unit(Before, End);
            (double X, double Y) On = Unit(End, Click);
            if ((Out.X * On.X) + (Out.Y * On.Y) < Math.Cos(SHARPEST_TIE_DEG * Math.PI / 180.0))
                return;

            Road.Insert(AtStart ? 0 : Road.Count, Click);
        }

        /// <summary>
        /// Finds the place on the line nearest a point.
        /// </summary>
        /// <param name="Point">Point to look from.</param>
        /// <returns>Distance along the line.</returns>
        private double Nearest
            (
            (double X, double Y) Point
            )
        {
            double Best = double.MaxValue;
            double At = 0.0;
            for (int Index = 0; Index < _Line.Count; Index++)
            {
                (double X, double Y) Found = NearestOn(_Line[Index], _Line[(Index + 1) % _Line.Count], Point);
                double Away = Distance(Found, Point);
                if (Away < Best)
                {
                    Best = Away;
                    At = _At[Index] + Distance(_Line[Index], Found);
                }
            }

            return At;
        }

        /// <summary>
        /// Gives the line between two distances along it, with its ends.
        /// </summary>
        private List<(double X, double Y)> Points
            (
            double From,
            double To
            )
        {
            List<(double X, double Y)> Found = new List<(double X, double Y)>();
            Append(Found, PointAt(From));
            double Lap = Math.Floor(From / Total) * Total;
            for (; Lap <= To; Lap += Total)
            {
                for (int Index = 0; Index < _Line.Count; Index++)
                {
                    double At = _At[Index] + Lap;
                    if ((At > From) && (At < To))
                        Append(Found, _Line[Index]);
                }
            }

            Append(Found, PointAt(To));
            return Found;
        }

        /// <summary>Gives the point at a distance along the line. Distances past the end go round again.</summary>
        private (double X, double Y) PointAt
            (
            double At
            )
        {
            double Along = Wrap(At);
            int Index = Array.BinarySearch(_At, Along);
            if (Index < 0)
                Index = ~Index - 1;

            Index = Math.Clamp(Index, 0, _Line.Count - 1);
            (double X, double Y) A = _Line[Index];
            (double X, double Y) B = _Line[(Index + 1) % _Line.Count];
            double Length = _At[Index + 1] - _At[Index];
            double Share = Length > 0.0 ? (Along - _At[Index]) / Length : 0.0;
            return (A.X + ((B.X - A.X) * Share), A.Y + ((B.Y - A.Y) * Share));
        }

        /// <summary>Turn at one point of the line in degrees. Positive goes round the field, negative bends out of it.</summary>
        private double TurnAt
            (
            int Index
            )
        {
            (double X, double Y) Into = Unit(_Line[(Index + _Line.Count - 1) % _Line.Count], _Line[Index]);
            (double X, double Y) Out = Unit(_Line[Index], _Line[(Index + 1) % _Line.Count]);
            return Math.Atan2((Into.X * Out.Y) - (Into.Y * Out.X), (Into.X * Out.X) + (Into.Y * Out.Y)) * 180.0 / Math.PI;
        }

        private double Wrap
            (
            double At
            )
        {
            double Along = At % Total;
            return Along < 0.0 ? Along + Total : Along;
        }

        private static void Append
            (
            List<(double X, double Y)> Road,
            (double X, double Y) Point
            )
        {
            if ((Road.Count == 0) || (Distance(Road[Road.Count - 1], Point) > SAME_POINT_M))
                Road.Add(Point);
        }

        private static void Append
            (
            List<(double X, double Y)> Road,
            IReadOnlyList<(double X, double Y)> More
            )
        {
            for (int Index = 0; Index < More.Count; Index++)
                Append(Road, More[Index]);
        }

        private static (double X, double Y) NearestOn
            (
            (double X, double Y) A,
            (double X, double Y) B,
            (double X, double Y) Point
            )
        {
            double Dx = B.X - A.X;
            double Dy = B.Y - A.Y;
            double Square = (Dx * Dx) + (Dy * Dy);
            double Share = Square > 0.0
                ? Math.Clamp((((Point.X - A.X) * Dx) + ((Point.Y - A.Y) * Dy)) / Square, 0.0, 1.0)
                : 0.0;
            return (A.X + (Dx * Share), A.Y + (Dy * Share));
        }

        private static double Distance
            (
            (double X, double Y) A,
            (double X, double Y) B
            )
        {
            return Math.Sqrt(((B.X - A.X) * (B.X - A.X)) + ((B.Y - A.Y) * (B.Y - A.Y)));
        }

        private static (double X, double Y) Unit
            (
            (double X, double Y) A,
            (double X, double Y) B
            )
        {
            double Length = Math.Max(1e-9, Distance(A, B));
            return ((B.X - A.X) / Length, (B.Y - A.Y) / Length);
        }

        /// <summary>Signed area of a ring. Counterclockwise is positive.</summary>
        private static double Area
            (
            IReadOnlyList<(double X, double Y)> Ring
            )
        {
            if (Ring.Count == 0)
                return 0.0;

            // Measured from the first point, because eastings and northings are too big to multiply exactly.
            (double X, double Y) Origin = Ring[0];
            double Twice = 0.0;
            for (int Index = 0; Index < Ring.Count; Index++)
            {
                (double X, double Y) A = Ring[Index];
                (double X, double Y) B = Ring[(Index + 1) % Ring.Count];
                Twice += ((A.X - Origin.X) * (B.Y - Origin.Y)) - ((B.X - Origin.X) * (A.Y - Origin.Y));
            }

            return Twice * HALF;
        }

        /// <summary>A corner the road eases round. Distances are along the edge line.</summary>
        /// <param name="From">Where the road leaves the line.</param>
        /// <param name="To">Where it is back on the line.</param>
        /// <param name="TurnFrom">Where the edge itself starts to turn.</param>
        /// <param name="TurnTo">Where the edge stops turning.</param>
        /// <param name="Road">Centreline between the two.</param>
        private sealed record Corner
            (
            double From,
            double To,
            double TurnFrom,
            double TurnTo,
            List<(double X, double Y)> Road
            );
    }
}
