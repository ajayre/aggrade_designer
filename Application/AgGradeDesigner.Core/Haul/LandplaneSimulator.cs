namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// One pass of the landplane over the whole field.
    /// </summary>
    public sealed class LandplanePass
    {
        /// <summary>Which way the lanes run, such as "E-W".</summary>
        public required string Direction { get; init; }

        /// <summary>What the pass does to the ground.</summary>
        public required HaulPassDto Change { get; init; }

        /// <summary>Share of the ground away from the edges that is close to the design after this pass, 0 to 1.</summary>
        public required double CloseShare { get; init; }
    }

    /// <summary>
    /// What planing does after the last haul.
    /// </summary>
    public sealed class LandplaneResult
    {
        /// <summary>Length of the landplane in feet.</summary>
        public required double LengthFt { get; init; }

        /// <summary>Width of the landplane in feet.</summary>
        public required double WidthFt { get; init; }

        /// <summary>Passes in the order they are driven.</summary>
        public required IReadOnlyList<LandplanePass> Passes { get; init; }

        /// <summary>Share of the ground away from the edges that is close to the design before planing, 0 to 1.</summary>
        public required double CloseShareBefore { get; init; }

        /// <summary>Low spots to fill with the scraper before planing, the biggest first.</summary>
        public required IReadOnlyList<FillSpot> FillFirst { get; init; }
    }

    /// <summary>
    /// Drags a landplane over the finished haul.
    /// The blade hangs halfway along a rigid frame, so it rides at the average height of the ground under the front
    /// and rear wheels. It has no bucket. It shaves off what stands above that line and drags the loose dirt along in
    /// front of the blade, until the ground is below the line and the dirt falls in. What it is still dragging at the
    /// end of a lane is left there. It knows nothing about the design. No dirt is made or lost.
    /// </summary>
    public static class LandplaneSimulator
    {
        /// <summary>Ground this close to the design counts as close, in millimetres. It is 1.2 inches.</summary>
        public const double CLOSE_MM = 30.48;

        private const double CLOSE_ROUNDING_MM = 0.01;

        // Cubic yards of loose dirt that roll along in front of each foot of blade.
        // It is a heap 18 inches high against the blade, lying at 35 degrees. More than that is left where it is.
        private const double DRAGGED_YARDS_PER_FT = 0.06;

        // The blade skims loose dirt. It cannot take more than this in one pass.
        private const double DEEPEST_CUT_M = 0.061;

        // The operator eases the blade up at the end of a lane, so what is left in front of it feathers out over this distance.
        private const double FEATHER_M = 6.0;

        // At least this share of each axle has to be on ground that may be planed.
        private const double LEAST_AXLE_SHARE = 0.5;

        private const double DIAGONAL = 1.4142135623730951;
        private const double DEGREES_BETWEEN_HEADINGS = 45.0;
        private const int HEADINGS = 4;

        // Compass headings of 0, 45, 90 and 135 degrees, as steps of one cell. Rows count north and columns count east.
        private static readonly (int Row, int Col, string Name)[] Headings =
        {
            (1, 0, "N-S"),
            (1, 1, "NE-SW"),
            (0, 1, "E-W"),
            (-1, 1, "NW-SE")
        };

        /// <summary>
        /// Planes the field four times, once in each direction. The last pass runs with the fall of the field,
        /// so the marks between lanes do not hold water back.
        /// </summary>
        /// <param name="Finished">Ground after the last haul.</param>
        /// <param name="KeepOff">Cells the landplane lifts over, such as roads and well pads, by row and column.</param>
        /// <param name="LengthFt">Length of the landplane in feet.</param>
        /// <param name="WidthFt">Width of the landplane in feet.</param>
        /// <param name="FallDeg">Compass direction the field falls, in degrees.</param>
        /// <returns>The passes and how close they bring the field to the design.</returns>
        public static LandplaneResult Run
            (
            HaulGrid Finished,
            bool[,] KeepOff,
            double LengthFt,
            double WidthFt,
            double FallDeg
            )
        {
            int Count = Finished.Width * Finished.Height;
            double[] Ground = new double[Count];
            double[] Target = new double[Count];
            for (int Row = 0; Row < Finished.Height; Row++)
            {
                for (int Col = 0; Col < Finished.Width; Col++)
                {
                    int Cell = (Row * Finished.Width) + Col;
                    // intent: NaN is ground the landplane cannot work, so every later test is one comparison
                    Ground[Cell] = Finished.Valid[Row, Col] && !KeepOff[Row, Col] ? Finished.Existing[Row, Col] : double.NaN;
                    Target[Cell] = Finished.Target[Row, Col];
                }
            }

            double LengthM = LengthFt * FieldConstants.METERS_PER_FOOT;
            bool[] Judged = AwayFromEdges(Finished, LengthM);
            double Before = CloseShare(Ground, Target, Judged);
            double[] Hauled = (double[])Ground.Clone();
            List<LandplanePass> Passes = new List<LandplanePass>();
            foreach (int Heading in PassOrder(FallDeg))
            {
                double[] Start = (double[])Ground.Clone();
                Lanes Lanes = new Lanes(Finished, Heading, LengthM, WidthFt * FieldConstants.METERS_PER_FOOT);
                Plane(Ground, Lanes, Finished.GridSizeM, WidthFt);
                Passes.Add(new LandplanePass
                {
                    Direction = Headings[Heading].Name,
                    Change = Difference(Start, Ground),
                    CloseShare = CloseShare(Ground, Target, Judged)
                });
            }

            return new LandplaneResult
            {
                LengthFt = LengthFt,
                WidthFt = WidthFt,
                Passes = Passes,
                CloseShareBefore = Before,
                FillFirst = FillSpotFinder.Find(Finished, Hauled, Ground, Target, Judged)
            };
        }

        /// <summary>
        /// Puts the pass that runs with the fall last, and the one square to it before that.
        /// </summary>
        /// <param name="FallDeg">Compass direction the field falls, in degrees.</param>
        /// <returns>Heading numbers in driving order.</returns>
        private static int[] PassOrder
            (
            double FallDeg
            )
        {
            int Turns = (int)Math.Round(FallDeg / DEGREES_BETWEEN_HEADINGS);
            int Last = ((Turns % HEADINGS) + HEADINGS) % HEADINGS;
            return new[] { (Last + 1) % HEADINGS, (Last + 3) % HEADINGS, (Last + 2) % HEADINGS, Last };
        }

        /// <summary>The field ruled into side-by-side lanes in one direction.</summary>
        private sealed class Lanes
        {
            private readonly int _Width;
            private readonly int _Height;
            private readonly int _StepRow;
            private readonly int _StepCol;
            private readonly int _FirstLine;

            /// <summary>
            /// Rules the lanes.
            /// </summary>
            /// <param name="Grid">Field.</param>
            /// <param name="Heading">Heading number.</param>
            /// <param name="LengthM">Length of the landplane in metres.</param>
            /// <param name="WidthM">Width of the landplane in metres.</param>
            public Lanes
                (
                HaulGrid Grid,
                int Heading,
                double LengthM,
                double WidthM
                )
            {
                (_StepRow, _StepCol, _) = Headings[Heading];
                _Width = Grid.Width;
                _Height = Grid.Height;
                bool Slanted = _StepRow != 0 && _StepCol != 0;
                double AlongM = Slanted ? Grid.GridSizeM * DIAGONAL : Grid.GridSizeM;
                double AcrossM = Slanted ? Grid.GridSizeM / DIAGONAL : Grid.GridSizeM;
                LinesWide = Math.Max(1, (int)Math.Round(WidthM / AcrossM));
                HalfFrame = Math.Max(1, (int)Math.Round(LengthM * 0.5 / AlongM));
                Steps = _StepRow == 0 ? _Width : _Height;
                // A slanted line is numbered by the column where it meets the first row.
                int Lines = _StepRow == 0 ? _Height : Slanted ? _Width + _Height - 1 : _Width;
                _FirstLine = Slanted && _StepCol == _StepRow ? 1 - _Height : 0;
                LaneCount = ((Lines - 1) / LinesWide) + 1;
            }

            /// <summary>Cells across one lane.</summary>
            public int LinesWide { get; }

            /// <summary>Cells from the blade to either axle.</summary>
            public int HalfFrame { get; }

            /// <summary>Cells along a lane.</summary>
            public int Steps { get; }

            /// <summary>Number of lanes.</summary>
            public int LaneCount { get; }

            /// <summary>
            /// Finds a cell.
            /// </summary>
            /// <param name="Lane">Lane number.</param>
            /// <param name="Across">Cells from the side of the lane.</param>
            /// <param name="Along">Cells from the start of the lane.</param>
            /// <returns>Row times width plus column, or -1 outside the grid.</returns>
            public int Cell
                (
                int Lane,
                int Across,
                int Along
                )
            {
                int Line = _FirstLine + (Lane * LinesWide) + Across;
                int Row = _StepRow == 0 ? Line : Along;
                int Col = _StepRow == 0 ? Along : _StepCol == 0 ? Line : Line + (_StepRow * _StepCol * Along);
                return Row < 0 || Col < 0 || Row >= _Height || Col >= _Width ? -1 : (Row * _Width) + Col;
            }
        }

        /// <summary>
        /// Drives every lane once, back and forth.
        /// </summary>
        /// <param name="Ground">Ground heights in metres. Changed as the plane goes.</param>
        /// <param name="Lanes">Lanes to drive.</param>
        /// <param name="CellM">Cell size in metres.</param>
        /// <param name="WidthFt">Width of the landplane in feet.</param>
        private static void Plane
            (
            double[] Ground,
            Lanes Lanes,
            double CellM,
            double WidthFt
            )
        {
            // Volumes are kept as metres of height over one cell.
            double Most = WidthFt * DRAGGED_YARDS_PER_FT / (FieldConstants.CUBIC_YARDS_PER_CUBIC_METER * CellM * CellM);
            int[] Under = new int[Lanes.LinesWide];
            int FeatherCells = Math.Max(1, (int)Math.Round(FEATHER_M / CellM)) * Lanes.LinesWide;
            List<int> Worked = new List<int>();
            for (int Lane = 0; Lane < Lanes.LaneCount; Lane++)
            {
                bool Back = (Lane % 2) == 1;
                double Dragged = 0.0;
                for (int Step = Lanes.HalfFrame; Step < Lanes.Steps - Lanes.HalfFrame; Step++)
                {
                    int At = Back ? Lanes.Steps - 1 - Step : Step;
                    if (!TryAxle(Ground, Lanes, Lane, At - Lanes.HalfFrame, out double RearM) ||
                        !TryAxle(Ground, Lanes, Lane, At + Lanes.HalfFrame, out double FrontM))
                    {
                        LeaveBehind(Ground, Worked, FeatherCells, Dragged);
                        Dragged = 0.0;
                        continue;
                    }

                    double BladeM = (RearM + FrontM) * 0.5;
                    double High = 0.0;
                    double Low = 0.0;
                    for (int Across = 0; Across < Under.Length; Across++)
                    {
                        int Cell = Lanes.Cell(Lane, Across, At);
                        Under[Across] = Cell >= 0 && !double.IsNaN(Ground[Cell]) ? Cell : -1;
                        if (Under[Across] < 0)
                            continue;

                        double AboveM = Ground[Cell] - BladeM;
                        High += Math.Clamp(AboveM, 0.0, DEEPEST_CUT_M);
                        Low += Math.Max(0.0, -AboveM);
                        Worked.Add(Cell);
                    }

                    // The blade rides up over what it cannot drag, so that stays where it is.
                    double CutShare = High > 0.0 ? Math.Min(1.0, (Most - Dragged + Math.Min(Low, Most)) / High) : 0.0;
                    double Loose = Dragged + (High * CutShare);
                    double FillShare = Low > 0.0 ? Math.Min(1.0, Loose / Low) : 0.0;
                    foreach (int Cell in Under)
                    {
                        if (Cell < 0)
                            continue;

                        double AboveM = Ground[Cell] - BladeM;
                        Ground[Cell] -= AboveM > 0.0 ? Math.Min(AboveM, DEEPEST_CUT_M) * CutShare : AboveM * FillShare;
                    }

                    Dragged = Loose - (Low * FillShare);
                }

                LeaveBehind(Ground, Worked, FeatherCells, Dragged);
            }
        }

        /// <summary>
        /// Feathers out the dirt in front of the blade where the landplane lifts.
        /// </summary>
        /// <param name="Ground">Ground heights in metres.</param>
        /// <param name="Worked">Cells worked since the blade went down, in driving order. Emptied.</param>
        /// <param name="FeatherCells">Most cells to spread the dirt over.</param>
        /// <param name="Dragged">Dirt in front of the blade, as metres of height over one cell.</param>
        private static void LeaveBehind
            (
            double[] Ground,
            List<int> Worked,
            int FeatherCells,
            double Dragged
            )
        {
            int Count = Math.Min(FeatherCells, Worked.Count);
            for (int Index = Worked.Count - Count; Index < Worked.Count; Index++)
                Ground[Worked[Index]] += Dragged / Count;
            Worked.Clear();
        }

        /// <summary>
        /// Averages the ground under one axle.
        /// </summary>
        /// <param name="Ground">Ground heights in metres.</param>
        /// <param name="Lanes">Lanes being driven.</param>
        /// <param name="Lane">Lane number.</param>
        /// <param name="Along">Cells from the start of the lane.</param>
        /// <param name="HeightM">Average height in metres.</param>
        /// <returns>False when too much of the axle is off the ground that may be planed.</returns>
        private static bool TryAxle
            (
            double[] Ground,
            Lanes Lanes,
            int Lane,
            int Along,
            out double HeightM
            )
        {
            double Sum = 0.0;
            int Count = 0;
            for (int Across = 0; Across < Lanes.LinesWide; Across++)
            {
                int Cell = Lanes.Cell(Lane, Across, Along);
                if (Cell < 0 || double.IsNaN(Ground[Cell]))
                    continue;

                Sum += Ground[Cell];
                Count++;
            }

            HeightM = Count > 0 ? Sum / Count : 0.0;
            return Count > 0 && Count >= Lanes.LinesWide * LEAST_AXLE_SHARE;
        }

        /// <summary>
        /// Lists the cells whose height changed.
        /// </summary>
        /// <param name="Start">Heights before the pass.</param>
        /// <param name="End">Heights after the pass.</param>
        /// <returns>The change, in the form a haul uses.</returns>
        private static HaulPassDto Difference
            (
            double[] Start,
            double[] End
            )
        {
            List<int> Cells = new List<int>();
            List<float> Changes = new List<float>();
            for (int Cell = 0; Cell < Start.Length; Cell++)
            {
                double Change = End[Cell] - Start[Cell];
                if (double.IsNaN(Change) || Change == 0.0)
                    continue;

                Cells.Add(Cell);
                Changes.Add((float)Change);
            }

            return new HaulPassDto { Cells = Cells.ToArray(), ChangeM = Changes.ToArray() };
        }

        /// <summary>
        /// Finds how much of the judged ground is close to the design.
        /// </summary>
        /// <param name="Ground">Ground heights in metres.</param>
        /// <param name="Target">Design heights in metres.</param>
        /// <param name="Judged">Cells to judge.</param>
        /// <returns>Share from 0 to 1.</returns>
        private static double CloseShare
            (
            double[] Ground,
            double[] Target,
            bool[] Judged
            )
        {
            int Close = 0;
            int All = 0;
            for (int Cell = 0; Cell < Ground.Length; Cell++)
            {
                if (!Judged[Cell] || double.IsNaN(Ground[Cell]))
                    continue;

                All++;
                if (Math.Abs(Ground[Cell] - Target[Cell]) * 1000.0 <= CLOSE_MM + CLOSE_ROUNDING_MM)
                    Close++;
            }

            return All > 0 ? (double)Close / All : 0.0;
        }

        /// <summary>
        /// Marks the cells further from the field edge than one length of the landplane.
        /// Single missing survey points inside the field are not an edge.
        /// </summary>
        /// <param name="Grid">Field.</param>
        /// <param name="LengthM">Distance to stay from the edge, in metres.</param>
        /// <returns>True for each cell away from the edge.</returns>
        private static bool[] AwayFromEdges
            (
            HaulGrid Grid,
            double LengthM
            )
        {
            // Rows and columns first, then slants: the usual two sweeps for distance on a grid.
            double[] Distance = new double[Grid.Width * Grid.Height];
            for (int Row = 0; Row < Grid.Height; Row++)
            {
                for (int Col = 0; Col < Grid.Width; Col++)
                {
                    bool Border = Row == 0 || Col == 0 || Row == Grid.Height - 1 || Col == Grid.Width - 1;
                    bool Gap = !Border && !Grid.Valid[Row, Col] &&
                        Grid.Valid[Row - 1, Col] && Grid.Valid[Row + 1, Col] && Grid.Valid[Row, Col - 1] && Grid.Valid[Row, Col + 1];
                    int Cell = (Row * Grid.Width) + Col;
                    Distance[Cell] = Grid.Valid[Row, Col] || Gap ? Border ? 1.0 : double.MaxValue : 0.0;
                    if (Border)
                        continue;

                    Distance[Cell] = Math.Min(Distance[Cell], Math.Min(Distance[Cell - 1], Distance[Cell - Grid.Width]) + 1.0);
                    Distance[Cell] = Math.Min(
                        Distance[Cell],
                        Math.Min(Distance[Cell - Grid.Width - 1], Distance[Cell - Grid.Width + 1]) + DIAGONAL);
                }
            }

            bool[] Away = new bool[Distance.Length];
            for (int Row = Grid.Height - 2; Row > 0; Row--)
            {
                for (int Col = Grid.Width - 2; Col > 0; Col--)
                {
                    int Cell = (Row * Grid.Width) + Col;
                    Distance[Cell] = Math.Min(Distance[Cell], Math.Min(Distance[Cell + 1], Distance[Cell + Grid.Width]) + 1.0);
                    Distance[Cell] = Math.Min(
                        Distance[Cell],
                        Math.Min(Distance[Cell + Grid.Width + 1], Distance[Cell + Grid.Width - 1]) + DIAGONAL);
                    Away[Cell] = Distance[Cell] * Grid.GridSizeM > LengthM;
                }
            }

            return Away;
        }
    }
}
