namespace AgGradeDesigner.Core.Water
{
    /// <summary>
    /// Works out where runoff stands on the ground. Every hollow fills from its own catchment. When it is full it spills
    /// over its lowest side, into the next hollow or off the field, and two full hollows side by side rise as one.
    /// </summary>
    internal sealed class PondSimulator
    {
        /// <summary>Marks a cell that belongs to no hollow yet, or a hollow without parts.</summary>
        private const int NONE = -1;

        /// <summary>Everything that has run off the field.</summary>
        private const int OFF_FIELD = 0;

        /// <summary>Less water than this, in metres over one cell, is not moved any further.</summary>
        private const double TINY_M = 1e-12;

        /// <summary>Shallower water than this is rounding, not water.</summary>
        private const double DRY_M = 1e-6;

        /// <summary>Eight-connected neighbour offsets.</summary>
        private static readonly (int Row, int Col)[] Around =
        [
            (0, 1), (0, -1), (1, 0), (-1, 0), (1, 1), (-1, 1), (1, -1), (-1, -1),
        ];

        private readonly double[] _Ground;
        private readonly bool[] _Valid;
        private readonly bool[] _Drains;
        private readonly int _Rows;
        private readonly int _Cols;
        private readonly List<Hollow> _Hollows = new List<Hollow>();

        /// <summary>Hollow whose bottom the water of each cell runs to.</summary>
        private readonly int[] _BottomOf;

        /// <summary>Hollow each cell was added to.</summary>
        private readonly int[] _HollowOf;

        /// <summary>Next cell added to the same hollow.</summary>
        private readonly int[] _NextCell;

        /// <summary>
        /// Takes over a field.
        /// </summary>
        /// <param name="Ground">Height of each cell in metres, row by row.</param>
        /// <param name="Valid">True for each cell in the field.</param>
        /// <param name="Drains">True for each cell water can leave the field from.</param>
        /// <param name="Rows">Grid row count.</param>
        /// <param name="Cols">Grid column count.</param>
        public PondSimulator
            (
            double[] Ground,
            bool[] Valid,
            bool[] Drains,
            int Rows,
            int Cols
            )
        {
            _Ground = Ground;
            _Valid = Valid;
            _Drains = Drains;
            _Rows = Rows;
            _Cols = Cols;
            _BottomOf = new int[Ground.Length];
            _HollowOf = new int[Ground.Length];
            _NextCell = new int[Ground.Length];
        }

        /// <summary>
        /// Lets the same runoff come from every cell.
        /// </summary>
        /// <param name="RunoffM">Runoff in metres.</param>
        /// <returns>Water depth in metres on each cell, or NaN where it is dry.</returns>
        public float[] Run
            (
            double RunoffM
            )
        {
            FindHollows(RunoffM);
            for (int Bottom = OFF_FIELD + 1; Bottom < _Hollows.Count; Bottom++)
                Pour(Bottom, _Hollows[Bottom].Runoff);

            return Depths();
        }

        /// <summary>
        /// Adds the cells from the lowest up. A cell with nothing lower beside it starts a hollow, and a cell between two
        /// hollows is where they join.
        /// </summary>
        /// <param name="RunoffM">Runoff in metres.</param>
        private void FindHollows
            (
            double RunoffM
            )
        {
            int[] Order = Enumerable.Range(0, _Ground.Length).Where(Cell => _Valid[Cell]).ToArray();
            Array.Sort(Order.Select(Cell => _Ground[Cell]).ToArray(), Order);
            Array.Fill(_HollowOf, NONE);
            Array.Fill(_BottomOf, NONE);
            _Hollows.Clear();
            _Hollows.Add(new Hollow());
            Span<int> Beside = stackalloc int[Around.Length + 1];
            Span<int> BottomBeside = stackalloc int[Around.Length + 1];
            foreach (int Cell in Order)
            {
                int Count = 0;
                int Lowest = NONE;
                foreach ((int Row, int Col) in Around)
                {
                    int NearRow = (Cell / _Cols) + Row;
                    int NearCol = (Cell % _Cols) + Col;
                    int Near = (NearRow * _Cols) + NearCol;
                    if ((NearRow < 0) || (NearRow >= _Rows) || (NearCol < 0) || (NearCol >= _Cols) || (_HollowOf[Near] == NONE))
                        continue;

                    if ((Lowest == NONE) || (_Ground[Near] < _Ground[Lowest]))
                        Lowest = Near;

                    int Whole = WholeOf(_HollowOf[Near]);
                    if (!Beside[..Count].Contains(Whole))
                    {
                        Beside[Count] = Whole;
                        BottomBeside[Count] = _BottomOf[Near];
                        Count++;
                    }
                }

                if (_Drains[Cell] && !Beside[..Count].Contains(OFF_FIELD))
                {
                    Beside[Count] = OFF_FIELD;
                    BottomBeside[Count] = OFF_FIELD;
                    Count++;
                }

                int Joined;
                if (Count == 0)
                {
                    Joined = AddHollow(new Hollow());
                    _BottomOf[Cell] = Joined;
                }
                else
                {
                    Joined = Join(Beside[..Count], BottomBeside[..Count], _Ground[Cell]);
                    _BottomOf[Cell] = _Drains[Cell] ? OFF_FIELD : _BottomOf[Lowest];
                }

                _HollowOf[Cell] = Joined;
                if (Joined != OFF_FIELD)
                {
                    Hollow Into = _Hollows[Joined];
                    _NextCell[Cell] = Into.FirstCell;
                    Into.FirstCell = Cell;
                    Into.GroundSum += _Ground[Cell];
                    Into.Cells++;
                }

                _Hollows[_BottomOf[Cell]].Runoff += RunoffM;
            }

            // What a hollow holds on top of the two it is made of. Parts always come before the whole.
            foreach (Hollow Each in _Hollows)
            {
                double InParts = Each.HasParts ? _Hollows[Each.PartA].HoldsInAll + _Hollows[Each.PartB].HoldsInAll : 0.0;
                Each.Holds = Math.Max(0.0, Each.HoldsInAll - InParts);
            }
        }

        /// <summary>
        /// Joins the hollows that meet at a cell. One that meets ground draining off the field can never get any deeper.
        /// </summary>
        /// <param name="Beside">Hollows beside the cell, or <see cref="OFF_FIELD"/>.</param>
        /// <param name="BottomBeside">Where water that spills into each of them runs to.</param>
        /// <param name="LevelM">Height of the cell.</param>
        /// <returns>The hollow the cell belongs to, or <see cref="OFF_FIELD"/>.</returns>
        private int Join
            (
            ReadOnlySpan<int> Beside,
            ReadOnlySpan<int> BottomBeside,
            double LevelM
            )
        {
            int Joined = Beside[0];
            int JoinedBottom = BottomBeside[0];
            for (int Index = 1; Index < Beside.Length; Index++)
            {
                int Other = Beside[Index];
                if ((Joined == OFF_FIELD) || (Other == OFF_FIELD))
                {
                    int Full = Joined == OFF_FIELD ? Other : Joined;
                    _Hollows[Full].CloseAt(LevelM, OFF_FIELD);
                    Joined = OFF_FIELD;
                    JoinedBottom = OFF_FIELD;
                    continue;
                }

                Hollow A = _Hollows[Joined];
                Hollow B = _Hollows[Other];
                int Both = AddHollow(new Hollow
                {
                    PartA = Joined,
                    PartB = Other,
                    BottomInA = JoinedBottom,
                    BottomInB = BottomBeside[Index],
                    GroundSum = A.GroundSum + B.GroundSum,
                    Cells = A.Cells + B.Cells,
                });
                A.CloseAt(LevelM, Both);
                B.CloseAt(LevelM, Both);
                Joined = Both;
            }

            return Joined;
        }

        private int AddHollow
            (
            Hollow Added
            )
        {
            _Hollows.Add(Added);
            return _Hollows.Count - 1;
        }

        /// <summary>
        /// Finds the largest hollow so far that a hollow has become part of.
        /// </summary>
        private int WholeOf
            (
            int Index
            )
        {
            while (_Hollows[Index].Whole != NONE)
            {
                // Pointing past the next one keeps the way short.
                int Next = _Hollows[Index].Whole;
                if (_Hollows[Next].Whole != NONE)
                    _Hollows[Index].Whole = _Hollows[Next].Whole;
                Index = Next;
            }

            return Index;
        }

        /// <summary>
        /// Pours water into a hollow, and follows what does not fit until it stands somewhere or leaves the field.
        /// </summary>
        /// <param name="Bottom">Hollow the water runs into first.</param>
        /// <param name="Water">Water, in metres over one cell.</param>
        private void Pour
            (
            int Bottom,
            double Water
            )
        {
            int At = Bottom;
            while (Water > TINY_M)
            {
                while ((At != OFF_FIELD) && _Hollows[At].IsFull)
                    At = SpillFrom(At);
                if (At == OFF_FIELD)
                    return;

                Hollow Into = _Hollows[At];
                if (Into.HasParts && !(_Hollows[Into.PartA].IsFull && _Hollows[Into.PartB].IsFull))
                {
                    At = _Hollows[Into.PartA].IsFull ? Into.PartB : Into.PartA;
                    continue;
                }

                double Fits = Math.Min(Water, Into.Holds - Into.Water);
                Into.Water += Fits;
                Water -= Fits;
                Into.IsFull = Into.Water >= Into.Holds - TINY_M;
            }
        }

        /// <summary>
        /// Finds where water goes from a full hollow: to the bottom of the one next to it, or up into both once that is full too.
        /// </summary>
        private int SpillFrom
            (
            int From
            )
        {
            int Parent = _Hollows[From].Parent;
            if (Parent == OFF_FIELD)
                return OFF_FIELD;

            Hollow Both = _Hollows[Parent];
            bool IsA = Both.PartA == From;
            if (_Hollows[IsA ? Both.PartB : Both.PartA].IsFull)
                return Parent;

            return IsA ? Both.BottomInB : Both.BottomInA;
        }

        /// <summary>
        /// Levels the water in every hollow.
        /// </summary>
        /// <returns>Water depth in metres on each cell, or NaN where it is dry.</returns>
        private float[] Depths
            (
            )
        {
            float[] Depth = new float[_Ground.Length];
            Array.Fill(Depth, float.NaN);
            Stack<int> ToLevel = new Stack<int>(Enumerable.Range(1, _Hollows.Count - 1).Where(Index => _Hollows[Index].Parent == OFF_FIELD));
            while (ToLevel.Count > 0)
            {
                Hollow Pool = _Hollows[ToLevel.Pop()];
                if (Pool.HasParts && !(_Hollows[Pool.PartA].IsFull && _Hollows[Pool.PartB].IsFull))
                {
                    // The water has not covered the ground between the two parts, so each has a level of its own.
                    ToLevel.Push(Pool.PartA);
                    ToLevel.Push(Pool.PartB);
                    continue;
                }

                double Water = Pool.Water + (Pool.HasParts ? _Hollows[Pool.PartA].HoldsInAll + _Hollows[Pool.PartB].HoldsInAll : 0.0);
                if (Water <= TINY_M)
                    continue;

                int[] Cells = CellsOf(Pool);
                Array.Sort(Cells.Select(Cell => _Ground[Cell]).ToArray(), Cells);
                double Sum = 0.0;
                int Wet = 0;
                while ((Wet < Cells.Length) && ((_Ground[Cells[Wet]] * Wet) - Sum < Water))
                {
                    Sum += _Ground[Cells[Wet]];
                    Wet++;
                }

                double LevelM = (Water + Sum) / Wet;
                for (int Index = 0; Index < Wet; Index++)
                {
                    double DepthM = LevelM - _Ground[Cells[Index]];
                    if (DepthM > DRY_M)
                        Depth[Cells[Index]] = (float)DepthM;
                }
            }

            return Depth;
        }

        /// <summary>
        /// Lists the cells of a hollow and of all its parts.
        /// </summary>
        private int[] CellsOf
            (
            Hollow Pool
            )
        {
            List<int> Cells = new List<int>(Pool.Cells);
            Stack<Hollow> Parts = new Stack<Hollow>();
            Parts.Push(Pool);
            while (Parts.Count > 0)
            {
                Hollow Part = Parts.Pop();
                for (int Cell = Part.FirstCell; Cell != NONE; Cell = _NextCell[Cell])
                    Cells.Add(Cell);
                if (Part.HasParts)
                {
                    Parts.Push(_Hollows[Part.PartA]);
                    Parts.Push(_Hollows[Part.PartB]);
                }
            }

            return Cells.ToArray();
        }

        /// <summary>
        /// One hollow, or two that have joined. Volumes are in metres over one cell.
        /// </summary>
        private sealed class Hollow
        {
            /// <summary>The two hollows it is made of, or <see cref="NONE"/>.</summary>
            public int PartA = NONE;
            public int PartB = NONE;

            /// <summary>Where water that spills over from the other part runs to.</summary>
            public int BottomInA;
            public int BottomInB;

            /// <summary>Hollow this one is a part of, or <see cref="OFF_FIELD"/> when it spills off the field.</summary>
            public int Parent = OFF_FIELD;

            /// <summary>A larger hollow it has become part of, or <see cref="NONE"/>.</summary>
            public int Whole = NONE;
            public int FirstCell = NONE;

            /// <summary>Number and added heights of its own cells and those of its parts.</summary>
            public int Cells;
            public double GroundSum;

            /// <summary>Water that runs into it directly.</summary>
            public double Runoff;

            /// <summary>What it holds up to where it spills, with and without its parts.</summary>
            public double HoldsInAll;
            public double Holds;
            public double Water;
            public bool IsFull;

            public bool HasParts => PartA != NONE;

            /// <summary>
            /// Fixes how much it holds, now that water has found a way over.
            /// </summary>
            public void CloseAt
                (
                double LevelM,
                int Into
                )
            {
                HoldsInAll = (LevelM * Cells) - GroundSum;
                Parent = Into;
                Whole = Into;
            }
        }
    }
}
