using AgGradeDesigner.Core.Features;

namespace AgGradeDesigner.Core.Water
{
    /// <summary>
    /// Finds long straight ditches that let the water out of a half-done field. Each one is as wide as the scraper blade,
    /// always falls, and ends where water leaves the field or in a ditch cut before it. A ditch bends only where that is
    /// cheaper than going straight, such as round the pivot arm.
    /// </summary>
    internal sealed class DitchPlanner
    {
        /// <summary>Most ditches in a plan.</summary>
        private const int MOST_DITCHES = 12;

        /// <summary>Directions tried, over half a circle. Each is tried both ways.</summary>
        private const int HEADINGS = 24;

        /// <summary>Directions tried straight at each narrow way out, over the full circle.</summary>
        private const int AIMS = 240;

        /// <summary>A way out no longer than this is narrow, in metres. Lines side by side can miss it.</summary>
        private const double NARROW_M = 12.0;

        /// <summary>Distance between two lines side by side, in metres.</summary>
        private const double LINE_GAP_M = 2.4;

        /// <summary>Distance between two starting places along a line, in metres.</summary>
        private const double START_GAP_M = 12.0;

        /// <summary>Least fall of the ditch bottom, 0.1 ft in 100 ft.</summary>
        private const double FALL = 0.001;

        /// <summary>Deepest cut, in metres. A foot and a half. Deeper takes too long to cut and to fill in again.</summary>
        private const double DEEPEST_M = 0.46;

        /// <summary>
        /// Deepest cut through a road that is not finished, in metres, and how much of a ditch may be that deep. Three feet, for
        /// fifty feet: enough to cross the road, not to run along it.
        /// </summary>
        private const double DEEPEST_ROAD_M = 0.92;
        private const double MOST_ROAD_M = 15.0;

        /// <summary>Shortest straight ditch, in metres. About 65 ft to the field edge, and 150 ft into another ditch.</summary>
        private const double SHORTEST_M = 20.0;
        private const double SHORTEST_BRANCH_M = 45.0;

        /// <summary>Dirt from a ditch is handled twice: cut now, and filled in again before the field is finished.</summary>
        private const double HANDLED = 2.0;

        /// <summary>Longest distance between two places in the profile of a ditch, in metres. Five feet.</summary>
        private const double PROFILE_M = 1.524;

        /// <summary>Work to start a ditch and to drive along it, in cubic metres of cutting.</summary>
        private const double SETUP_M3 = 25.0;
        private const double DRIVE_M3_PER_M = 0.025;

        /// <summary>Ditches tried with a full storm before the best is picked.</summary>
        private const int TRIED = 14;

        /// <summary>A ditch has to let out this share of all the water, and this much in cubic metres.</summary>
        private const double SMALLEST_SHARE = 0.015;
        private const double SMALLEST_M3 = 10.0;

        /// <summary>Largest pools a way out is looked for from, each time.</summary>
        private const int ROUTED = 12;

        /// <summary>Distance between two places where a ditch can bend, in metres.</summary>
        private const double STRIDE_M = 4.0;

        /// <summary>From this close a ditch can go straight to a way out, in metres.</summary>
        private const double CLOSE_M = 25.0;

        /// <summary>A bend counts as this much more cutting, in cubic metres, so ditches stay straight.</summary>
        private const double BEND_M3 = 15.0;

        /// <summary>Directions a ditch with bends can take, in order round the circle.</summary>
        private static readonly (int Row, int Col)[] Steps =
        [
            (0, 1), (1, 2), (1, 1), (2, 1), (1, 0), (2, -1), (1, -1), (1, -2),
            (0, -1), (-1, -2), (-1, -1), (-2, -1), (-1, 0), (-2, 1), (-1, 1), (-1, 2),
        ];

        /// <summary>Water a ditch has to let out for the work of it, in cubic metres of each.</summary>
        private const double WORTH = 0.1;

        /// <summary>
        /// Most places tried for a new exit, on the bare ground and again with the ditches. One is worth naming when it lets out
        /// this share of all the water more, or needs no more than this share of the cutting.
        /// </summary>
        private const int MOST_NEW_EXITS = 1;
        private const double LESS_WORK = 0.7;
        private const double NEW_EXIT_SHARE = 0.05;

        /// <summary>Share of the time that goes into the ditches to the marked exits.</summary>
        private const double PLAN_SHARE = 0.25;

        /// <summary>Two new exits this close together are the same one, in metres.</summary>
        private const double SAME_EXIT_M = 40.0;

        /// <summary>Most pools looked at to tell how much water has no way out.</summary>
        private const int CHECKED = 40;

        /// <summary>Water shallower than this does not join two pools, in metres.</summary>
        private const double SHALLOW_M = 0.01;

        /// <summary>A ditch bottom this close to the ground is on it, in metres.</summary>
        private const double SAME_M = 1e-4;

        /// <summary>
        /// A straight line over the field, through a place, in grid cells. It runs the whole way across, or ends at the place.
        /// </summary>
        /// <param name="Row">Row of the place.</param>
        /// <param name="Col">Column of the place.</param>
        /// <param name="Angle">Which way it runs.</param>
        /// <param name="EndsThere">True when it ends at the place.</param>
        /// <param name="Bunch">The same for lines so close together that they do much the same.</param>
        private readonly record struct Track(double Row, double Col, double Angle, bool EndsThere, int Bunch);

        /// <summary>A line worth trying.</summary>
        private readonly record struct Candidate(double Score, int Track, int From, int To, bool IsBranch, List<(int Cell, double AtM)>? Route = null, List<int>? Corners = null);

        /// <summary>A pool: its water in metres over one cell, the height of its bottom, and the lowest cell a ditch can start in, or -1.</summary>
        private readonly record struct Pool(double Water, double BottomM, int Start);

        /// <summary>A ditch laid in the ground.</summary>
        private sealed record Laid(double[] Ground, List<int> Cells, float[] DepthM, double Water, double CutM3, double DeepestM, double RoadCutM, double LengthM, Candidate From, int Start, int End);

        /// <summary>The field with its ditches cut: the water left in metres over one cell, and the pools it stands in.</summary>
        private sealed record Drained(double[] Ground, bool[] Dug, double Water, List<DrainDitch> Ditches, Pool[] Pools)
        {
            public double CutM3 => Ditches.Sum(Ditch => Ditch.CutM3);

            public double LengthM => Ditches.Sum(Ditch => Ditch.LengthM);
        }

        private readonly FieldDrainage _Field;
        private readonly bool[] _Closed;
        private readonly bool[]? _Road;
        private readonly double _RunoffM;
        private readonly double _BladeM;
        private readonly double _CellM;
        private readonly int[] _WaysOut;
        private readonly Track[] _Tracks;

        /// <summary>
        /// Takes over a field.
        /// </summary>
        /// <param name="Grid">Ground, with the field exits.</param>
        /// <param name="Closed">True for each cell no ditch may cross.</param>
        /// <param name="RunoffM">Runoff of the storm, in metres.</param>
        /// <param name="BladeM">Blade width in metres.</param>
        /// <param name="Road">True for each cell of a road or pad, finished or not, or null for none.</param>
        /// <param name="NewExit">Cell of one more exit at the field edge, or -1.</param>
        public DitchPlanner
            (
            WaterElevationGridBuilder.ElevationGrid Grid,
            bool[] Closed,
            double RunoffM,
            double BladeM,
            bool[]? Road = null,
            int NewExit = -1
            )
        {
            _Field = new FieldDrainage(Grid);
            if (NewExit >= 0)
                _Field.AddExit(NewExit);
            _Closed = Closed;
            _Road = Road;
            _RunoffM = RunoffM;
            _BladeM = BladeM;
            _CellM = Grid.CellSizeM;
            _WaysOut = NarrowWaysOut().ToArray();
            _Tracks = FindTracks();
        }

        /// <summary>
        /// Picks the ditches, and looks whether one more exit would do much better.
        /// </summary>
        /// <param name="HaulsDone">Hauls done by then.</param>
        /// <param name="Progress">Receives how much is done, 0 to 1.</param>
        /// <param name="CancellationToken">Stops the work.</param>
        /// <returns>The ditches in the order to cut them.</returns>
        public DrainPlan Plan
            (
            int HaulsDone,
            IProgress<double>? Progress,
            CancellationToken CancellationToken
            )
        {
            double CellM2 = _CellM * _CellM;
            float[] AtFirst = Storm(_Field.Ground);
            double Before = FieldOpening.Volume(AtFirst) * CellM2;
            Drained Done = CutAll(Progress == null ? null : Share => Progress.Report(Share * PLAN_SHARE), CancellationToken);
            Candidate[] Ways = FindRoutes(Done.Ground, Done.Pools, Done.Dug, CHECKED, _Field.Drains, OptionsFor(CancellationToken));
            double NoRoute = Ways.Zip(Done.Pools).Where(Pair => Pair.First.Route == null).Sum(Pair => Pair.Second.Water) * CellM2;
            List<NewExit> NewExits = new List<NewExit>();
            if (_Field.Grid.Exits.AreMarked)
            {
                // Before any ditch is cut, for exits that save work, and after, for water that is still held.
                int[] Places = PlacesForExits(_Field.Ground, PoolsOf(_Field.Ground, AtFirst), new bool[AtFirst.Length], CancellationToken)
                    .Concat(PlacesForExits(Done.Ground, Done.Pools, Done.Dug, CancellationToken))
                    .ToArray();
                List<int> Kept = new List<int>();
                foreach (int Place in Places)
                {
                    if (Kept.All(Other => DistanceM(Other, Place) >= SAME_EXIT_M))
                        Kept.Add(Place);
                }

                for (int Index = 0; Index < Kept.Count; Index++)
                {
                    double Start = PLAN_SHARE + ((1.0 - PLAN_SHARE) * Index / Kept.Count);
                    Drained With = new DitchPlanner(_Field.Grid, _Closed, _RunoffM, _BladeM, _Road, Kept[Index]).CutAll(
                        Progress == null ? null : Share => Progress.Report(Start + ((1.0 - PLAN_SHARE) * Share / Kept.Count)),
                        CancellationToken);
                    double Less = (Done.Water - With.Water) * CellM2;
                    bool SavesWork = (With.CutM3 <= Done.CutM3 * LESS_WORK) && (Less >= 0.0);
                    if ((Less >= Math.Max(SMALLEST_M3, Before * NEW_EXIT_SHARE)) || SavesWork)
                        NewExits.Add(new NewExit(PlaceOf(Kept[Index]), With.Water * CellM2, With.LengthM, With.CutM3, With.Ground[Kept[Index]]));
                }
            }

            return new DrainPlan(HaulsDone, Before, Done.Ditches, NoRoute, NewExits.OrderBy(Each => Each.LeftM3).ToList());
        }

        /// <summary>
        /// Picks ditches one at a time, each on the ground with the ones before it cut.
        /// </summary>
        private Drained CutAll
            (
            Action<double>? Progress,
            CancellationToken CancellationToken
            )
        {
            double CellM2 = _CellM * _CellM;
            double[] Ground = _Field.Ground;
            float[] DepthM = Storm(Ground);
            double Water = FieldOpening.Volume(DepthM);
            double Least = Math.Max(SMALLEST_M3, Water * CellM2 * SMALLEST_SHARE);
            bool[] Dug = new bool[Ground.Length];
            List<DrainDitch> Ditches = new List<DrainDitch>();
            while (Ditches.Count < MOST_DITCHES)
            {
                Laid? Best = FindBest(Ground, DepthM, Water, Dug, Least, CancellationToken);
                if (Best == null)
                    break;

                Ditches.Add(new DrainDitch(
                    PathOf(Best),
                    ProfileOf(Best, Ground),
                    Best.LengthM,
                    Best.DeepestM,
                    Best.RoadCutM,
                    Best.CutM3,
                    (Water - Best.Water) * CellM2,
                    Best.From.IsBranch));
                Ground = Best.Ground;
                DepthM = Best.DepthM;
                Water = Best.Water;
                foreach (int Cell in Best.Cells)
                    Dug[Cell] = true;
                Progress?.Invoke(Ditches.Count / (double)MOST_DITCHES);
            }

            return new Drained(Ground, Dug, Water, Ditches, PoolsOf(Ground, DepthM));
        }

        /// <summary>
        /// Lists the pools worth a ditch, the largest first.
        /// </summary>
        private Pool[] PoolsOf
            (
            double[] Ground,
            float[] DepthM
            )
        {
            return FindPools(Ground, DepthM).Pools
                .Where(Each => Each.Water * _CellM * _CellM >= SMALLEST_M3)
                .OrderByDescending(Each => Each.Water)
                .ThenBy(Each => Each.Start)
                .Take(CHECKED)
                .ToArray();
        }

        private static ParallelOptions OptionsFor
            (
            CancellationToken CancellationToken
            )
        {
            return new ParallelOptions { CancellationToken = CancellationToken, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
        }

        private double DistanceM
            (
            int From,
            int To
            )
        {
            return Math.Sqrt(Math.Pow((To / _Field.Cols) - (From / _Field.Cols), 2.0) + Math.Pow((To % _Field.Cols) - (From % _Field.Cols), 2.0)) * _CellM;
        }

        /// <summary>
        /// Looks for places at the field edge where one more exit would let out the most water.
        /// </summary>
        /// <param name="Ground">Ground to look on.</param>
        /// <param name="Left">Pools on it, largest first.</param>
        /// <param name="Dug">Cells of the ditches in it.</param>
        /// <param name="CancellationToken">Stops the work.</param>
        /// <returns>The edge cells, the one that lets out the most water first.</returns>
        private List<int> PlacesForExits
            (
            double[] Ground,
            Pool[] Left,
            bool[] Dug,
            CancellationToken CancellationToken
            )
        {
            bool[] Anywhere = (bool[])_Field.Drains.Clone();
            foreach (int Cell in _Field.Edge)
                Anywhere[Cell] |= !_Closed[Cell];

            ParallelOptions Options = OptionsFor(CancellationToken);
            Candidate[] Ways = FindRoutes(Ground, Left, Dug, ROUTED, Anywhere, Options)
                .Where(Each => (Each.Route != null) && !Each.IsBranch && !_Field.Drains[Each.Route[^1].Cell])
                .ToArray();
            double[] Water = new double[Ways.Length];
            Parallel.For(0, Ways.Length, Options, Index =>
            {
                bool[] Drains = (bool[])_Field.Drains.Clone();
                foreach (int Cell in _Field.OpeningAt(Ways[Index].Route![^1].Cell))
                    Drains[Cell] = true;
                Water[Index] = Lay(Ways[Index], Ground, Drains).Water;
            });
            List<int> Found = new List<int>();
            foreach (int Cell in Ways.Select((Each, Index) => (Each.Route![^1].Cell, Water: Water[Index])).OrderBy(Each => Each.Water).Select(Each => Each.Cell))
            {
                if ((Found.Count < MOST_NEW_EXITS) && Found.All(Other => DistanceM(Other, Cell) >= SAME_EXIT_M))
                    Found.Add(Cell);
            }

            return Found;
        }

        private float[] Storm
            (
            double[] Ground,
            bool[]? Drains = null
            )
        {
            return new PondSimulator(Ground, _Field.Valid, Drains ?? _Field.Drains, _Field.Rows, _Field.Cols).Run(_RunoffM);
        }

        /// <summary>
        /// Lists the ends of a ditch and the places where it bends.
        /// </summary>
        private IReadOnlyList<FeatureVertex> PathOf
            (
            Laid Ditch
            )
        {
            return CornersOf(Ditch).Select(PlaceOf).ToList();
        }

        private static List<int> CornersOf
            (
            Laid Ditch
            )
        {
            return Ditch.From.Corners ?? [Ditch.Start, Ditch.End];
        }

        /// <summary>
        /// Lists where a ditch runs and how deep it is there.
        /// </summary>
        /// <param name="Ditch">The ditch.</param>
        /// <param name="Before">Ground before it was cut.</param>
        /// <returns>Places from the start to the end.</returns>
        private IReadOnlyList<DitchPoint> ProfileOf
            (
            Laid Ditch,
            double[] Before
            )
        {
            List<(int Cell, double AtM)> Line = Ditch.From.Route ?? CellsOf(_Tracks[Ditch.From.Track]);
            Line = Line.GetRange(Ditch.From.From, Ditch.From.To - Ditch.From.From + 1);
            double[] BottomM = new double[Line.Count];
            for (int Index = 0; Index < BottomM.Length; Index++)
            {
                double Falling = Index == 0 ? double.PositiveInfinity : BottomM[Index - 1] - (FALL * (Line[Index].AtM - Line[Index - 1].AtM));
                BottomM[Index] = Math.Min(Falling, Before[Line[Index].Cell]);
            }

            // The places are on the straight line between two bends, not on the middles of the cells it crosses.
            List<int> Corners = CornersOf(Ditch);
            double Legs = Corners.Zip(Corners.Skip(1)).Sum(Leg => DistanceM(Leg.First, Leg.Second));
            double Scale = Legs > 0.0 ? Ditch.LengthM / Legs : 1.0;
            List<DitchPoint> Places = new List<DitchPoint>();
            double LegStart = 0.0;
            int Nearest = 0;
            for (int Leg = 0; Leg < Corners.Count; Leg++)
            {
                int From = Corners[Math.Max(0, Leg - 1)];
                int To = Corners[Leg];
                double Length = DistanceM(From, To) * Scale;
                int Steps = Math.Max(1, (int)Math.Ceiling(Length / PROFILE_M));
                for (int Step = 1; Step <= Steps; Step++)
                {
                    double Share = (double)Step / Steps;
                    double At = LegStart + (Length * Share);
                    while ((Nearest + 1 < Line.Count) && (Math.Abs(Line[Nearest + 1].AtM - Line[0].AtM - At) <= Math.Abs(Line[Nearest].AtM - Line[0].AtM - At)))
                        Nearest++;
                    (double Latitude, double Longitude) = _Field.Grid.ToLatLon(
                        (From / _Field.Cols) + (((To / _Field.Cols) - (From / _Field.Cols)) * Share),
                        (From % _Field.Cols) + (((To % _Field.Cols) - (From % _Field.Cols)) * Share));
                    Places.Add(new DitchPoint(Latitude, Longitude, At, Before[Line[Nearest].Cell] - BottomM[Nearest], BottomM[Nearest]));
                }

                LegStart += Length;
            }

            return Places;
        }

        private FeatureVertex PlaceOf
            (
            int Cell
            )
        {
            (double Latitude, double Longitude) = _Field.Grid.ToLatLon(Cell / _Field.Cols, Cell % _Field.Cols);
            return new FeatureVertex(Latitude, Longitude);
        }

        /// <summary>
        /// Finds the ditch that lets out the most water for its work.
        /// </summary>
        private Laid? FindBest
            (
            double[] Ground,
            float[] DepthM,
            double Water,
            bool[] Dug,
            double LeastM3,
            CancellationToken CancellationToken
            )
        {
            double CellM2 = _CellM * _CellM;
            (int[] PoolOf, Pool[] Pools) = FindPools(Ground, DepthM);
            ParallelOptions Options = new ParallelOptions
            {
                CancellationToken = CancellationToken,
                MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1),
            };
            List<Candidate> Found = new List<Candidate>();
            Parallel.For(0, _Tracks.Length, Options, () => new List<Candidate>(), (Line, _, Mine) =>
            {
                Walk(CellsOf(_Tracks[Line]), Line, Ground, DepthM, PoolOf, Pools, Dug, LeastM3 / CellM2, Mine);
                return Mine;
            }, Mine =>
            {
                lock (Found)
                    Found.AddRange(Mine);
            });

            // Lines side by side do much the same, so only one of each bunch is tried.
            HashSet<(int, int)> Bunches = new HashSet<(int, int)>();
            Candidate[] Trying = Found
                .OrderByDescending(Each => Each.Score)
                .ThenBy(Each => (Each.Track, Each.From))
                .Where(Each => Bunches.Add((_Tracks[Each.Track].Bunch, Each.From / 60)))
                .Take(TRIED)
                .Concat(FindRoutes(Ground, Pools, Dug, ROUTED, _Field.Drains, Options).Where(Each => Each.Route != null))
                .ToArray();
            Laid[] Tried = new Laid[Trying.Length];
            Options.MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2);
            Parallel.For(0, Trying.Length, Options, Index => Tried[Index] = Lay(Trying[Index], Ground));
            return Tried
                .Where(Each => (Water - Each.Water) * CellM2 >= Math.Max(LeastM3, WORTH * Work(Each.CutM3, Each.LengthM)))
                .MaxBy(Each => (Water - Each.Water) * CellM2 / Work(Each.CutM3, Each.LengthM));
        }

        /// <summary>
        /// Lists the lines to look along: side by side in many directions, and straight at each narrow way out.
        /// </summary>
        private Track[] FindTracks
            (
            )
        {
            List<Track> Tracks = new List<Track>();
            double Across = Math.Sqrt(((double)_Field.Rows * _Field.Rows) + ((double)_Field.Cols * _Field.Cols));
            int Offsets = (int)Math.Ceiling(Across / 2.0 * _CellM / LINE_GAP_M);
            int Bunches = (Offsets / 3) + 1;
            for (int Heading = 0; Heading < 2 * HEADINGS; Heading++)
            {
                double Angle = Math.PI * Heading / HEADINGS;
                for (int Offset = -Offsets; Offset <= Offsets; Offset++)
                {
                    double Side = Offset * LINE_GAP_M / _CellM;
                    Tracks.Add(new Track(
                        (_Field.Rows / 2.0) + (Math.Cos(Angle) * Side),
                        (_Field.Cols / 2.0) - (Math.Sin(Angle) * Side),
                        Angle,
                        EndsThere: false,
                        (Heading * 2 * Bunches) + Bunches + (int)Math.Floor(Offset / 3.0)));
                }
            }

            int Bunch = 4 * HEADINGS * Bunches;
            foreach (int Way in _WaysOut)
            {
                for (int Aim = 0; Aim < AIMS; Aim++)
                    Tracks.Add(new Track((Way / _Field.Cols) + 0.5, (Way % _Field.Cols) + 0.5, 2.0 * Math.PI * Aim / AIMS, EndsThere: true, Bunch + (Aim / 3)));
                Bunch += AIMS / 3;
            }

            return Tracks.ToArray();
        }

        /// <summary>
        /// Finds the middle of each narrow place water can leave from.
        /// </summary>
        private IEnumerable<int> NarrowWaysOut
            (
            )
        {
            bool[] Seen = new bool[_Field.Drains.Length];
            for (int Start = 0; Start < Seen.Length; Start++)
            {
                if (!_Field.Drains[Start] || Seen[Start])
                    continue;

                List<int> Cells = new List<int> { Start };
                Seen[Start] = true;
                for (int Index = 0; Index < Cells.Count; Index++)
                {
                    for (int Row = Math.Max(0, (Cells[Index] / _Field.Cols) - 1); Row <= Math.Min(_Field.Rows - 1, (Cells[Index] / _Field.Cols) + 1); Row++)
                    {
                        for (int Col = Math.Max(0, (Cells[Index] % _Field.Cols) - 1); Col <= Math.Min(_Field.Cols - 1, (Cells[Index] % _Field.Cols) + 1); Col++)
                        {
                            int Beside = (Row * _Field.Cols) + Col;
                            if (_Field.Drains[Beside] && !Seen[Beside])
                            {
                                Seen[Beside] = true;
                                Cells.Add(Beside);
                            }
                        }
                    }
                }

                double MiddleRow = Cells.Average(Cell => Cell / _Field.Cols);
                double MiddleCol = Cells.Average(Cell => Cell % _Field.Cols);
                double Away(int Cell) => Math.Sqrt(Math.Pow((Cell / _Field.Cols) - MiddleRow, 2.0) + Math.Pow((Cell % _Field.Cols) - MiddleCol, 2.0));
                if (Cells.Max(Away) * 2.0 * _CellM <= NARROW_M)
                    yield return Cells.MinBy(Away);
            }
        }

        private double DeepestAt
            (
            int Cell
            )
        {
            return _Road?[Cell] == true ? DEEPEST_ROAD_M : DEEPEST_M;
        }

        private static double Work
            (
            double CutM3,
            double LengthM
            )
        {
            return (CutM3 * HANDLED) + SETUP_M3 + (DRIVE_M3_PER_M * LengthM);
        }

        /// <summary>
        /// Lists the cells along a line, and how far along each is. Where the line may not go there is -1.
        /// </summary>
        private List<(int Cell, double AtM)> CellsOf
            (
            Track Line
            )
        {
            double StepCol = Math.Cos(Line.Angle);
            double StepRow = Math.Sin(Line.Angle);
            double Across = Math.Sqrt(((double)_Field.Rows * _Field.Rows) + ((double)_Field.Cols * _Field.Cols));
            double Before = Line.EndsThere ? Across : Across / 2.0;
            double After = Line.EndsThere ? 0.0 : Across / 2.0;
            List<(int Cell, double AtM)> Cells = new List<(int Cell, double AtM)>();
            int Last = int.MinValue;
            for (double Along = -Before; Along <= After; Along += 0.5)
            {
                int Col = (int)Math.Floor(Line.Col + (StepCol * Along));
                int Row = (int)Math.Floor(Line.Row + (StepRow * Along));
                int Cell = (Row < 0) || (Col < 0) || (Row >= _Field.Rows) || (Col >= _Field.Cols) ? -1 : (Row * _Field.Cols) + Col;
                // The mouth of a pipe is at the foot of its road.
                if ((Cell >= 0) && (!_Field.Valid[Cell] || (_Closed[Cell] && !_Field.IsPipe[Cell])))
                    Cell = -1;
                if (Cell != Last)
                    Cells.Add((Cell, (Along + Before) * _CellM));
                Last = Cell;
            }

            return Cells;
        }

        /// <summary>
        /// Walks down a line from many starting places and notes the ditches that reach a way out.
        /// </summary>
        private void Walk
            (
            List<(int Cell, double AtM)> Line,
            int Track,
            double[] Ground,
            float[] DepthM,
            int[] PoolOf,
            Pool[] Pools,
            bool[] Dug,
            double LeastWater,
            List<Candidate> Found
            )
        {
            HashSet<int> Reached = new HashSet<int>();
            double NextStart = double.NegativeInfinity;
            for (int From = 0; From < Line.Count; From++)
            {
                if ((Line[From].Cell < 0) || (Line[From].AtM < NextStart))
                    continue;

                NextStart = Line[From].AtM + START_GAP_M;
                Reached.Clear();
                double Bottom = double.PositiveInfinity;
                double Cut = 0.0;
                double Gain = 0.0;
                double Deep = 0.0;
                bool IsBranch = false;
                int To = -1;
                for (int At = From; At < Line.Count; At++)
                {
                    int Cell = Line[At].Cell;
                    double Step = At > From ? Line[At].AtM - Line[At - 1].AtM : 0.0;
                    double Height = Ground[Cell];
                    Bottom = Math.Min(Bottom - (FALL * Step), Height);
                    if (Dug[Cell])
                    {
                        // A ditch that would cross another is no use to the driver. It ends there, if water can run in.
                        IsBranch = Height <= Bottom + SAME_M;
                        To = IsBranch ? At : -1;
                        break;
                    }

                    double Depth = Height - Bottom;
                    Deep += Depth > DEEPEST_M ? Step : 0.0;
                    if ((Depth > DeepestAt(Cell)) || (Deep > MOST_ROAD_M))
                        break;

                    Cut += (_BladeM + Depth) * Depth * Step;
                    int In = PoolOf[Cell];
                    if ((In >= 0) && Reached.Add(In))
                    {
                        double Level = Height + DepthM[Cell];
                        double Share = (Level - Math.Max(Bottom, Pools[In].BottomM)) / (Level - Pools[In].BottomM + 1e-6);
                        Gain += Pools[In].Water * Math.Max(0.0, Share);
                    }

                    if ((At + 1 == Line.Count) || (Line[At + 1].Cell < 0) || _Field.IsPipe[Cell])
                    {
                        if (_Field.Drains[Cell] && (Depth <= _Field.EndDepthM[Cell]))
                            To = At;
                        break;
                    }
                }

                double Length = To < 0 ? 0.0 : Line[To].AtM - Line[From].AtM;
                if ((Length >= (IsBranch ? SHORTEST_BRANCH_M : SHORTEST_M)) && (Gain >= LeastWater))
                    Found.Add(new Candidate(Gain * _CellM * _CellM / Work(Cut, Length), Track, From, To, IsBranch));
            }
        }

        /// <summary>
        /// Finds the cheapest way out of each of the largest pools. It may bend, but a bend costs as much as cutting dirt.
        /// </summary>
        /// <returns>One for each pool, largest first. Those without a way out have no route.</returns>
        private Candidate[] FindRoutes
            (
            double[] Ground,
            Pool[] Pools,
            bool[] Dug,
            int Most,
            bool[] Drains,
            ParallelOptions Options
            )
        {
            Pool[] Largest = Pools.OrderByDescending(Each => Each.Water).ThenBy(Each => Each.Start).Take(Most).ToArray();
            Candidate[] Found = new Candidate[Largest.Length];
            Parallel.For(0, Largest.Length, Options, Index => Found[Index] = Largest[Index].Start < 0 ? default : RouteFrom(Largest[Index], Ground, Dug, Drains));
            return Found;
        }

        /// <summary>
        /// Finds the cheapest way for water from the bottom of a pool to a way out or a ditch.
        /// </summary>
        private Candidate RouteFrom
            (
            Pool From,
            double[] Ground,
            bool[] Dug,
            bool[] Drains
            )
        {
            int Stride = Math.Max(1, (int)Math.Round(STRIDE_M / _CellM));
            int Row0 = (From.Start / _Field.Cols) % Stride;
            int Col0 = (From.Start % _Field.Cols) % Stride;
            int NodeRows = ((_Field.Rows - 1 - Row0) / Stride) + 1;
            int NodeCols = ((_Field.Cols - 1 - Col0) / Stride) + 1;
            int Ways = Steps.Length;
            double[] Cost = new double[NodeRows * NodeCols * Ways];
            double[] Bottom = new double[Cost.Length];
            double[] Deep = new double[Cost.Length];
            int[] Before = new int[Cost.Length];
            Array.Fill(Cost, double.PositiveInfinity);
            PriorityQueue<int, double> Next = new PriorityQueue<int, double>();
            int StartNode = ((From.Start / _Field.Cols / Stride) * NodeCols) + (From.Start % _Field.Cols / Stride);
            for (int Way = 0; Way < Ways; Way++)
            {
                int State = (StartNode * Ways) + Way;
                Cost[State] = 0.0;
                Bottom[State] = Ground[From.Start];
                Before[State] = -1;
                Next.Enqueue(State, 0.0);
            }

            int CellAt(int State) => ((Row0 + (State / Ways / NodeCols * Stride)) * _Field.Cols) + Col0 + (State / Ways % NodeCols * Stride);
            double BestCost = double.PositiveInfinity;
            int Last = -1;
            int End = -1;
            bool IntoDitch = false;
            void Reach(int State, double At, int Cell, bool IsDitch)
            {
                if (At >= BestCost)
                    return;

                BestCost = At;
                Last = State;
                End = Cell;
                IntoDitch = IsDitch;
            }

            while (Next.TryDequeue(out int State, out double Sofar) && (Sofar < BestCost))
            {
                if (Sofar > Cost[State])
                    continue;

                int Here = CellAt(State);
                foreach (int Out in _WaysOut)
                {
                    // Nodes and steps can miss a narrow way out, so from close by it goes straight there.
                    double Away = Math.Sqrt(Math.Pow((Out / _Field.Cols) - (Here / _Field.Cols), 2.0) + Math.Pow((Out % _Field.Cols) - (Here % _Field.Cols), 2.0)) * _CellM;
                    if ((Away <= CLOSE_M) && (Away > 0.0))
                    {
                        (double Cut, _, _, int Goal, bool IsDitch) = Dig(Here, Out, Bottom[State], Deep[State], Ground, Dug, Drains);
                        if (Goal >= 0)
                            Reach(State, Sofar + Cut + (DRIVE_M3_PER_M * Away) + BEND_M3, Goal, IsDitch);
                    }
                }

                int Heading = State % Ways;
                for (int Turn = -2; Turn <= 2; Turn++)
                {
                    int Way = (Heading + Turn + Ways) % Ways;
                    if ((Before[State] < 0) && (Turn != 0))
                        continue;

                    // The last step before the side of the grid is a short one, as far as the way out there.
                    int Reached = Stride;
                    int Row;
                    int Col;
                    do
                    {
                        Row = (Here / _Field.Cols) + (Steps[Way].Row * Reached);
                        Col = (Here % _Field.Cols) + (Steps[Way].Col * Reached);
                    }
                    while (((Row < 0) || (Col < 0) || (Row >= _Field.Rows) || (Col >= _Field.Cols)) && (--Reached > 0));
                    if (Reached == 0)
                        continue;

                    int To = (Row * _Field.Cols) + Col;
                    (double Cut, double Down, double DeepM, int Goal, bool IsDitch) = Dig(Here, To, Bottom[State], Deep[State], Ground, Dug, Drains);
                    double Length = Math.Sqrt((Steps[Way].Row * Steps[Way].Row) + (Steps[Way].Col * Steps[Way].Col)) * Reached * _CellM;
                    double At = Sofar + Cut + (DRIVE_M3_PER_M * Length) + (Turn == 0 ? 0.0 : BEND_M3);
                    if (Goal >= 0)
                    {
                        Reach(State, At, Goal, IsDitch);
                        continue;
                    }

                    if (Reached < Stride)
                        continue;

                    int There = ((((Row - Row0) / Stride * NodeCols) + ((Col - Col0) / Stride)) * Ways) + Way;
                    if (double.IsNaN(Down) || (At >= Cost[There]))
                        continue;

                    Cost[There] = At;
                    Bottom[There] = Down;
                    Deep[There] = DeepM;
                    Before[There] = State;
                    Next.Enqueue(There, At);
                }
            }

            if (Last < 0)
                return default;

            List<int> Corners = new List<int> { End };
            for (int State = Last; State >= 0; State = Before[State])
                Corners.Add(CellAt(State));
            Corners.Reverse();
            List<(int Cell, double AtM)> Route = new List<(int Cell, double AtM)> { (Corners[0], 0.0) };
            for (int Index = 1; Index < Corners.Count; Index++)
            {
                double Start = Route[^1].AtM;
                double Length = Math.Sqrt(
                    Math.Pow((Corners[Index] / _Field.Cols) - (Corners[Index - 1] / _Field.Cols), 2.0) +
                    Math.Pow((Corners[Index] % _Field.Cols) - (Corners[Index - 1] % _Field.Cols), 2.0)) * _CellM;
                foreach ((int Cell, double Share) in Between(Corners[Index - 1], Corners[Index]))
                    Route.Add((Cell, Start + (Length * Share)));
            }

            return new Candidate(From.Water * _CellM * _CellM / (BestCost + SETUP_M3), -1, 0, Route.Count - 1, IntoDitch, Route, Straighten(Corners));
        }

        /// <summary>
        /// Leaves out the places where a line does not bend.
        /// </summary>
        private List<int> Straighten
            (
            List<int> Corners
            )
        {
            return Corners.Where((Cell, Index) =>
            {
                if ((Index == 0) || (Index == Corners.Count - 1))
                    return true;

                (int Row, int Col) Way(int From, int To) => ((To / _Field.Cols) - (From / _Field.Cols), (To % _Field.Cols) - (From % _Field.Cols));
                (int Row, int Col) In = Way(Corners[Index - 1], Cell);
                (int Row, int Col) Out = Way(Cell, Corners[Index + 1]);
                return (In.Row * Out.Col) != (In.Col * Out.Row);
            }).ToList();
        }

        /// <summary>
        /// Digs straight from one cell to another.
        /// </summary>
        /// <returns>
        /// The dirt, the bottom at the far end or NaN when it cannot get there, how much is cut deep through a road by then, and
        /// the way out or ditch met on the way, or -1.
        /// </returns>
        private (double Cut, double BottomM, double DeepM, int Goal, bool IsDitch) Dig
            (
            int From,
            int To,
            double BottomM,
            double DeepM,
            double[] Ground,
            bool[] Dug,
            bool[] Drains
            )
        {
            double Length = Math.Sqrt(
                Math.Pow((To / _Field.Cols) - (From / _Field.Cols), 2.0) + Math.Pow((To % _Field.Cols) - (From % _Field.Cols), 2.0)) * _CellM;
            double Cut = 0.0;
            double Done = 0.0;
            foreach ((int Cell, double Share) in Between(From, To))
            {
                if (!_Field.Valid[Cell] || (_Closed[Cell] && !_Field.IsPipe[Cell]))
                    return (Cut, double.NaN, DeepM, -1, false);

                double Step = Length * (Share - Done);
                Done = Share;
                BottomM = Math.Min(BottomM - (FALL * Step), Ground[Cell]);
                if (Dug[Cell])
                    return (Cut, double.NaN, DeepM, Ground[Cell] <= BottomM + SAME_M ? Cell : -1, true);

                double Depth = Ground[Cell] - BottomM;
                DeepM += Depth > DEEPEST_M ? Step : 0.0;
                if ((Depth > DeepestAt(Cell)) || (DeepM > MOST_ROAD_M))
                    return (Cut, double.NaN, DeepM, -1, false);

                Cut += (_BladeM + Depth) * Depth * Step * HANDLED;
                if (Drains[Cell] && (Depth <= (_Field.Drains[Cell] ? _Field.EndDepthM[Cell] : FieldExitFeature.DEFAULT_DEPTH_M)))
                    return (Cut, BottomM, DeepM, Cell, false);
            }

            return (Cut, BottomM, DeepM, -1, false);
        }

        /// <summary>
        /// Lists the cells on a straight line after the first one, and what share of the line each is at.
        /// </summary>
        private IEnumerable<(int Cell, double Share)> Between
            (
            int From,
            int To
            )
        {
            int Rows = (To / _Field.Cols) - (From / _Field.Cols);
            int Cols = (To % _Field.Cols) - (From % _Field.Cols);
            int Count = Math.Max(Math.Abs(Rows), Math.Abs(Cols));
            for (int Index = 1; Index <= Count; Index++)
            {
                int Row = (From / _Field.Cols) + (int)Math.Round((double)Rows * Index / Count);
                int Col = (From % _Field.Cols) + (int)Math.Round((double)Cols * Index / Count);
                yield return ((Row * _Field.Cols) + Col, (double)Index / Count);
            }
        }

        /// <summary>
        /// Cuts a ditch a blade wide and lets the storm run over the ground with it.
        /// </summary>
        private Laid Lay
            (
            Candidate Pick,
            double[] Before,
            bool[]? Drains = null
            )
        {
            List<(int Cell, double AtM)> Line = Pick.Route ?? CellsOf(_Tracks[Pick.Track]);
            double[] Ground = (double[])Before.Clone();
            List<int> Cells = new List<int>();
            double Bottom = double.PositiveInfinity;
            double Cut = 0.0;
            double Deepest = 0.0;
            double RoadCut = 0.0;
            double Half = _BladeM / 2.0 / _CellM;
            int Reach = (int)Half;
            for (int At = Pick.From; At <= Pick.To; At++)
            {
                int Middle = Line[At].Cell;
                Bottom = Math.Min(Bottom - (At > Pick.From ? FALL * (Line[At].AtM - Line[At - 1].AtM) : 0.0), Before[Middle]);
                double Depth = Before[Middle] - Bottom;
                if (Depth > DEEPEST_M)
                    RoadCut += At > Pick.From ? Line[At].AtM - Line[At - 1].AtM : 0.0;
                else
                    Deepest = Math.Max(Deepest, Depth);
                for (int RowOff = -Reach; RowOff <= Reach; RowOff++)
                {
                    for (int ColOff = -Reach; ColOff <= Reach; ColOff++)
                    {
                        int Row = (Middle / _Field.Cols) + RowOff;
                        int Col = (Middle % _Field.Cols) + ColOff;
                        int Cell = (Row * _Field.Cols) + Col;
                        if (((RowOff * RowOff) + (ColOff * ColOff) > Half * Half) ||
                            (Row < 0) || (Col < 0) || (Row >= _Field.Rows) || (Col >= _Field.Cols) || !_Field.Valid[Cell])
                        {
                            continue;
                        }

                        if (Ground[Cell] > Bottom)
                        {
                            Cut += (Ground[Cell] - Bottom) * _CellM * _CellM;
                            Ground[Cell] = Bottom;
                        }

                        Cells.Add(Cell);
                    }
                }
            }

            float[] DepthM = Storm(Ground, Drains);
            return new Laid(
                Ground,
                Cells,
                DepthM,
                FieldOpening.Volume(DepthM),
                Cut,
                Deepest,
                RoadCut,
                Line[Pick.To].AtM - Line[Pick.From].AtM,
                Pick,
                Line[Pick.From].Cell,
                Line[Pick.To].Cell);
        }

        /// <summary>
        /// Finds the pools the storm leaves.
        /// </summary>
        /// <returns>Pool of each cell, or -1, and the pools.</returns>
        private (int[] PoolOf, Pool[] Pools) FindPools
            (
            double[] Ground,
            float[] DepthM
            )
        {
            int[] PoolOf = new int[DepthM.Length];
            Array.Fill(PoolOf, -1);
            List<Pool> Pools = new List<Pool>();
            Stack<int> Next = new Stack<int>();
            for (int Start = 0; Start < DepthM.Length; Start++)
            {
                if ((PoolOf[Start] >= 0) || !(DepthM[Start] > SHALLOW_M))
                    continue;

                double Water = 0.0;
                double Bottom = Ground[Start];
                int Lowest = -1;
                PoolOf[Start] = Pools.Count;
                Next.Push(Start);
                while (Next.Count > 0)
                {
                    int Cell = Next.Pop();
                    Water += DepthM[Cell];
                    Bottom = Math.Min(Bottom, Ground[Cell]);
                    if (!_Closed[Cell] && ((Lowest < 0) || (Ground[Cell] < Ground[Lowest])))
                        Lowest = Cell;
                    for (int Row = Math.Max(0, (Cell / _Field.Cols) - 1); Row <= Math.Min(_Field.Rows - 1, (Cell / _Field.Cols) + 1); Row++)
                    {
                        for (int Col = Math.Max(0, (Cell % _Field.Cols) - 1); Col <= Math.Min(_Field.Cols - 1, (Cell % _Field.Cols) + 1); Col++)
                        {
                            int Beside = (Row * _Field.Cols) + Col;
                            if ((PoolOf[Beside] < 0) && (DepthM[Beside] > SHALLOW_M))
                            {
                                PoolOf[Beside] = Pools.Count;
                                Next.Push(Beside);
                            }
                        }
                    }
                }

                Pools.Add(new Pool(Water, Bottom, Lowest));
            }

            return (PoolOf, Pools.ToArray());
        }
    }
}
