using AgGradeDesigner.Core.Features;

namespace AgGradeDesigner.Core.Water
{
    /// <summary>
    /// The ground as the water sees it: its heights, the field edge, and where water can leave.
    /// Without current exits water leaves at every edge. With them it leaves only there, and the rest of the edge holds it.
    /// A road on the edge holds water by its height either way. Once the pipe of a final exit is there, the rest of the edge
    /// holds water too: it has a berm, or high ground outside.
    /// </summary>
    internal sealed class FieldDrainage
    {
        /// <summary>Half the width of a single opening, in metres. A scraper blade is 8.5 ft wide.</summary>
        public const double HALF_OPENING_M = 1.3;

        /// <summary>Farthest the middle of a berm can be from the field edge for the ground between them to be outside it, in metres.</summary>
        private const double STRIP_M = 12.0;

        /// <summary>A berm lies between the edge and the field when it is this much straight in, 1 being exactly. About 45 degrees.</summary>
        private const double INWARD_SHARE = 0.7;

        /// <summary>How far round an edge cell the way into the field is looked for, in metres.</summary>
        private const double WAY_IN_M = 4.0;

        /// <summary>
        /// Half the width of berm that is closed where the ground along its line is lower than the berm beside it, how far
        /// along it that berm is looked for, and how much lower the ground has to be, in metres.
        /// </summary>
        private const double GAP_HALF_M = 1.0;
        private const double GAP_REACH_M = 3.0;
        private const double GAP_DROP_M = 0.15;

        /// <summary>Farthest the field boundary can lie outside the surveyed ground, in metres.</summary>
        private const double OUTSIDE_M = 8.0;

        /// <summary>Eight-connected neighbour offsets.</summary>
        private static readonly (int Row, int Col)[] Around =
        [
            (-1, -1), (-1, 0), (-1, 1),
            (0, -1),           (0, 1),
            (1, -1),  (1, 0),  (1, 1),
        ];

        /// <summary>
        /// Reads a grid.
        /// </summary>
        /// <param name="Grid">Heights, ignored areas and field exits.</param>
        public FieldDrainage
            (
            WaterElevationGridBuilder.ElevationGrid Grid
            )
        {
            this.Grid = Grid;
            Rows = Grid.Rows;
            Cols = Grid.Cols;
            int Size = Rows * Cols;
            Valid = new bool[Size];
            Ground = new double[Size];
            for (int Index = 0; Index < Size; Index++)
            {
                float Height = Grid.Dem[Index / Cols, Index % Cols];
                Valid[Index] = float.IsFinite(Height);
                Ground[Index] = Valid[Index] ? Height : 0.0;
            }

            bool[] Outside = FindOutside();
            Edge = Enumerable.Range(0, Size).Where(Index => Valid[Index] && IsEdge(Outside, Index)).ToArray();
            EndDepthM = new double[Size];
            IsPipe = new bool[Size];
            Drains = new bool[Size];
            if (Grid.Exits.AreMarked)
                FindExits();
            else if (Grid.Exits.Pipes.Count == 0)
            {
                foreach (int Cell in Edge)
                    Open(Cell, FieldExitFeature.DEFAULT_DEPTH_M);
            }

            foreach (FinalExitPipe Pipe in Grid.Exits.Pipes)
            {
                int Inlet = PipeInlet(Pipe);
                foreach (int Cell in Inlet < 0 ? Enumerable.Empty<int>() : CellsWithinOpening(Inlet))
                {
                    Open(Cell, Pipe.DepthM);
                    IsPipe[Cell] = true;
                }
            }

            if ((Grid.Exits.Pipes.Count > 0) && (Grid.Exits.Berms.Count > 0))
            {
                CloseBermGaps();
                DrainOutsideBerms();
            }
        }

        public WaterElevationGridBuilder.ElevationGrid Grid { get; }

        public int Rows { get; }

        public int Cols { get; }

        /// <summary>True for each cell in the field, row by row from the north.</summary>
        public bool[] Valid { get; }

        /// <summary>Height of each cell in metres.</summary>
        public double[] Ground { get; }

        /// <summary>Cells at the field edge.</summary>
        public int[] Edge { get; }

        /// <summary>True for each cell water can leave the field from.</summary>
        public bool[] Drains { get; }

        /// <summary>How far below the ground a ditch may end in each cell water can leave from, in metres.</summary>
        public double[] EndDepthM { get; }

        /// <summary>True for each cell in front of a pipe under a road.</summary>
        public bool[] IsPipe { get; }

        /// <summary>
        /// Lets a storm run over the ground.
        /// </summary>
        /// <param name="RunoffM">Runoff from every cell, in metres.</param>
        /// <returns>Water depth in metres on each cell, or NaN where it is dry.</returns>
        public float[] Flood
            (
            double RunoffM
            )
        {
            return new PondSimulator(Ground, Valid, Drains, Rows, Cols).Run(RunoffM);
        }

        /// <summary>
        /// Lists the edge cells one opening takes up.
        /// </summary>
        /// <param name="At">Middle of the opening.</param>
        /// <returns>The cells, the middle one included.</returns>
        public IEnumerable<int> OpeningAt
            (
            int At
            )
        {
            double Reach = (HALF_OPENING_M / Grid.CellSizeM) + 0.5;
            return Edge.Where(Cell =>
            {
                int RowsAway = (Cell / Cols) - (At / Cols);
                int ColsAway = (Cell % Cols) - (At % Cols);
                return (RowsAway * RowsAway) + (ColsAway * ColsAway) <= Reach * Reach;
            });
        }

        /// <summary>
        /// Finds the lowest place where a pipe can start.
        /// </summary>
        /// <param name="Pipe">Pipe of a final exit.</param>
        /// <returns>The cell, or -1 when none is in the field.</returns>
        private int PipeInlet
            (
            FinalExitPipe Pipe
            )
        {
            int Lowest = -1;
            foreach ((double X, double Y) in Pipe.Mouths)
            {
                int Cell = NearestCell(X, Y);
                if ((Cell >= 0) && ((Lowest < 0) || (Ground[Cell] < Ground[Lowest])))
                    Lowest = Cell;
            }

            return Lowest;
        }

        /// <summary>
        /// Finds the cell of the field nearest to a place. The field boundary can lie a little outside the surveyed ground.
        /// </summary>
        /// <returns>The cell, or -1 when the field is farther away than <see cref="OUTSIDE_M"/>.</returns>
        private int NearestCell
            (
            double X,
            double Y
            )
        {
            (double Row, double Col) = Grid.ToCell(X, Y);
            double Reach = OUTSIDE_M / Grid.CellSizeM;
            int Best = -1;
            double BestAway = Reach * Reach;
            for (int R = Math.Max(0, (int)Math.Ceiling(Row - Reach)); R <= Math.Min(Rows - 1, Math.Floor(Row + Reach)); R++)
            {
                for (int C = Math.Max(0, (int)Math.Ceiling(Col - Reach)); C <= Math.Min(Cols - 1, Math.Floor(Col + Reach)); C++)
                {
                    double Away = ((R - Row) * (R - Row)) + ((C - Col) * (C - Col));
                    if (Valid[(R * Cols) + C] && (Away < BestAway))
                    {
                        Best = (R * Cols) + C;
                        BestAway = Away;
                    }
                }
            }

            return Best;
        }

        /// <summary>
        /// Lists the cells of the field within half an opening of a cell.
        /// </summary>
        private IEnumerable<int> CellsWithinOpening
            (
            int At
            )
        {
            double Reach = HALF_OPENING_M / Grid.CellSizeM;
            for (int Row = -(int)Reach; Row <= Reach; Row++)
            {
                for (int Col = -(int)Reach; Col <= Reach; Col++)
                {
                    int Cell = At + (Row * Cols) + Col;
                    if ((Row * Row) + (Col * Col) <= Reach * Reach && InBounds((At / Cols) + Row, (At % Cols) + Col) && Valid[Cell])
                        yield return Cell;
                }
            }
        }

        /// <summary>
        /// Adds one opening of the usual depth at the field edge.
        /// </summary>
        /// <param name="At">Middle of the opening.</param>
        public void AddExit
            (
            int At
            )
        {
            foreach (int Cell in OpeningAt(At).ToArray())
                Open(Cell, FieldExitFeature.DEFAULT_DEPTH_M);
        }

        private void Open
            (
            int Cell,
            double DepthM
            )
        {
            EndDepthM[Cell] = Math.Max(EndDepthM[Cell], DepthM);
            Drains[Cell] = true;
        }

        /// <summary>
        /// Carries each berm on to the field edge along its line. The outermost cells of a road are often not built up, and
        /// water would run round its end there.
        /// </summary>
        private void CloseBermGaps
            (
            )
        {
            double[] Before = (double[])Ground.Clone();
            foreach (IReadOnlyList<(double X, double Y)> Berm in Grid.Exits.Berms)
            {
                foreach ((double X, double Y) in FieldExits.Walk(Berm, Grid.CellSizeM))
                {
                    (double Row, double Col) = Grid.ToCell(X, Y);
                    double Top = CellsWithin(Row, Col, GAP_REACH_M).Select(Cell => Before[Cell]).DefaultIfEmpty(double.NegativeInfinity).Max();
                    foreach (int Cell in CellsWithin(Row, Col, GAP_HALF_M))
                    {
                        if (Before[Cell] < Top - GAP_DROP_M)
                            Ground[Cell] = Math.Max(Ground[Cell], Top);
                    }
                }
            }
        }

        /// <summary>
        /// Lists the cells of the field within a distance of a place.
        /// </summary>
        private IEnumerable<int> CellsWithin
            (
            double Row,
            double Col,
            double WithinM
            )
        {
            double Reach = WithinM / Grid.CellSizeM;
            for (int R = Math.Max(0, (int)Math.Ceiling(Row - Reach)); R <= Math.Min(Rows - 1, Math.Floor(Row + Reach)); R++)
            {
                for (int C = Math.Max(0, (int)Math.Ceiling(Col - Reach)); C <= Math.Min(Cols - 1, Math.Floor(Col + Reach)); C++)
                {
                    if (Valid[(R * Cols) + C] && ((R - Row) * (R - Row)) + ((C - Col) * (C - Col)) <= Reach * Reach)
                        yield return (R * Cols) + C;
                }
            }
        }

        /// <summary>
        /// Lets water run off the field edge where a berm lies between it and the field. That ground is outside the berm.
        /// </summary>
        private void DrainOutsideBerms
            (
            )
        {
            (double Row, double Col)[][] Berms = Grid.Exits.Berms.Select(Berm => Berm.Select(Place => Grid.ToCell(Place.X, Place.Y)).ToArray()).ToArray();
            foreach (int Cell in Edge)
            {
                (double Row, double Col) In = WayIn(Cell);
                if (Berms.Any(Berm => IsBetween(Berm, Cell / Cols, Cell % Cols, In)))
                    Open(Cell, FieldExitFeature.DEFAULT_DEPTH_M);
            }
        }

        /// <summary>
        /// Finds the way from an edge cell into the field.
        /// </summary>
        /// <returns>Rows and columns of a step one cell long, or none when the field is all round it.</returns>
        private (double Row, double Col) WayIn
            (
            int Cell
            )
        {
            int Reach = (int)Math.Ceiling(WAY_IN_M / Grid.CellSizeM);
            double Row = 0.0;
            double Col = 0.0;
            for (int RowOff = -Reach; RowOff <= Reach; RowOff++)
            {
                for (int ColOff = -Reach; ColOff <= Reach; ColOff++)
                {
                    if (InBounds((Cell / Cols) + RowOff, (Cell % Cols) + ColOff) && Valid[Cell + (RowOff * Cols) + ColOff])
                    {
                        Row += RowOff;
                        Col += ColOff;
                    }
                }
            }

            double Length = Math.Sqrt((Row * Row) + (Col * Col));
            return Length > 0.0 ? (Row / Length, Col / Length) : (0.0, 0.0);
        }

        /// <summary>
        /// Tells whether a berm runs along the field just inside an edge cell. One that runs into the field from there does not
        /// count, and neither does the ground past the end of a berm.
        /// </summary>
        private bool IsBetween
            (
            (double Row, double Col)[] Berm,
            double Row,
            double Col,
            (double Row, double Col) In
            )
        {
            double Best = STRIP_M / Grid.CellSizeM;
            bool Between = false;
            for (int Index = 1; Index < Berm.Length; Index++)
            {
                (double Row, double Col) On = ExitRoads.NearestOn(Berm[Index - 1], Berm[Index], Row, Col);
                double Away = Math.Sqrt(((On.Row - Row) * (On.Row - Row)) + ((On.Col - Col) * (On.Col - Col)));
                if (Away >= Best)
                    continue;

                Best = Away;
                double Inward = ((On.Row - Row) * In.Row) + ((On.Col - Col) * In.Col);
                Between = (On != Berm[0]) && (On != Berm[^1]) && (Inward > Away * INWARD_SHARE);
            }

            return Between;
        }

        /// <summary>
        /// Opens the field edge beside each exit. The field boundary can lie a little outside the surveyed ground.
        /// </summary>
        private void FindExits
            (
            )
        {
            if (Edge.Length == 0)
                return;

            foreach (FieldExitLine Exit in Grid.Exits.Lines)
            {
                HashSet<int> Middles = new HashSet<int>();
                foreach ((double X, double Y) in FieldExits.Walk(Exit.Path, Grid.CellSizeM))
                {
                    (double Row, double Col) = Grid.ToCell(X, Y);
                    int Best = Edge[0];
                    double BestAway = double.PositiveInfinity;
                    foreach (int Cell in Edge)
                    {
                        double RowsAway = (Cell / Cols) - Row;
                        double ColsAway = (Cell % Cols) - Col;
                        double Away = (RowsAway * RowsAway) + (ColsAway * ColsAway);
                        if (Away < BestAway)
                        {
                            Best = Cell;
                            BestAway = Away;
                        }
                    }

                    Middles.Add(Best);
                }

                // The cells between the ends of a stretch follow each other, so only the ends need widening.
                foreach (int Middle in Middles)
                    Open(Middle, Exit.DepthM);
                foreach (int Middle in Exit.Path.Count == 1 ? Middles : Enumerable.Empty<int>())
                {
                    foreach (int Cell in OpeningAt(Middle).ToArray())
                        Open(Cell, Exit.DepthM);
                }
            }
        }

        private bool InBounds
            (
            int Row,
            int Col
            )
        {
            return (Row >= 0) && (Row < Rows) && (Col >= 0) && (Col < Cols);
        }

        /// <summary>
        /// Marks the cells without data that lie outside the field, as opposed to gaps enclosed by it.
        /// </summary>
        /// <returns>True for each cell without data that is joined to the grid border or an ignored area by other such cells.</returns>
        private bool[] FindOutside
            (
            )
        {
            bool[] Outside = new bool[Valid.Length];
            Stack<int> Pending = new Stack<int>();

            void Visit(int Row, int Col)
            {
                if (!InBounds(Row, Col))
                    return;

                int Index = (Row * Cols) + Col;
                if (Valid[Index] || Outside[Index])
                    return;

                Outside[Index] = true;
                Pending.Push(Index);
            }

            for (int Row = 0; Row < Rows; Row++)
            {
                Visit(Row, 0);
                Visit(Row, Cols - 1);
            }

            for (int Col = 0; Col < Cols; Col++)
            {
                Visit(0, Col);
                Visit(Rows - 1, Col);
            }

            // An ignored area is outside the field even when field surrounds it.
            for (int Row = 0; (Grid.Ignored != null) && (Row < Rows); Row++)
            {
                for (int Col = 0; Col < Cols; Col++)
                {
                    if (Grid.Ignored[Row, Col])
                        Visit(Row, Col);
                }
            }

            // Water crosses cell corners, so two field cells that meet at a corner close a gap: spread by sides only.
            while (Pending.Count > 0)
            {
                int Index = Pending.Pop();
                int Row = Index / Cols;
                int Col = Index % Cols;
                Visit(Row - 1, Col);
                Visit(Row + 1, Col);
                Visit(Row, Col - 1);
                Visit(Row, Col + 1);
            }

            return Outside;
        }

        /// <summary>
        /// Returns true when a cell is on the grid border or next to a cell outside the field.
        /// </summary>
        private bool IsEdge
            (
            bool[] Outside,
            int Cell
            )
        {
            foreach ((int RowOff, int ColOff) in Around)
            {
                int Row = (Cell / Cols) + RowOff;
                int Col = (Cell % Cols) + ColOff;
                if (!InBounds(Row, Col) || Outside[(Row * Cols) + Col])
                    return true;
            }

            return false;
        }
    }
}
