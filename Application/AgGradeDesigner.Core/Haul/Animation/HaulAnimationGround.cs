namespace AgGradeDesigner.Core.Haul.Animation
{
    /// <summary>
    /// Ground heights of a haul plan, step by step. Going forward only applies the new passes.
    /// Not safe for use by two threads at once.
    /// </summary>
    public sealed class HaulAnimationGround
    {
        /// <summary>Middle of a cell, in cells.</summary>
        private const double CELL_MIDDLE = 0.5;

        /// <summary>Part of the field that may lie below the low ground, and above the high ground.</summary>
        private const double EXTREME_SHARE = 0.02;

        /// <summary>Haul plan being animated.</summary>
        private readonly HaulData _Data;

        /// <summary>Every pass in driving order, landplane passes last.</summary>
        private readonly IReadOnlyList<HaulPassDto> _Passes;

        /// <summary>Heights before the first pass, in meters.</summary>
        private readonly double[] _Start;

        /// <summary>Heights after the applied passes, in meters.</summary>
        private readonly double[] _Now;

        /// <summary>Cells without survey points inside the field, and the cells each takes its height from.</summary>
        private readonly List<(int Cell, int[] Near)> _Gaps = new List<(int Cell, int[] Near)>();

        /// <summary>Number of passes in <see cref="_Now"/>.</summary>
        private int _Applied;

        /// <summary>
        /// Reads the ground of a haul plan.
        /// </summary>
        /// <param name="Data">Haul plan.</param>
        public HaulAnimationGround
            (
            HaulData Data
            )
        {
            _Data = Data;
            HaulGrid Grid = Data.Grid;
            Width = Grid.Width;
            Height = Grid.Height;
            CellM = Grid.GridSizeM;
            _Passes = Data.PassesShownAtStep(Math.Max(0, Data.RouteStepCount - 1));
            _Start = Flatten(Grid.Existing);
            Shown = Flatten(HaulSurfaceBuilder.FillInteriorGaps(Grid).Valid);
            FindGaps(Flatten(Grid.Valid));

            double[] Finished = Flatten(Grid.Target);
            FillGaps(Finished);
            FillGaps(_Start);
            Target = Array.ConvertAll(Finished, Each => (float)Each);
            _Now = (double[])_Start.Clone();

            // Ignored areas are left out of every view.
            foreach ((int Cell, int[] _) in _Gaps)
            {
                (double X, double Y) = Grid.CellCenterXy(Cell % Width, Cell / Width);
                Shown[Cell] = !Data.Ignored.Contains(X, Y);
            }

            MeasureShown();
        }

        /// <summary>Cells across, west to east.</summary>
        public int Width { get; }

        /// <summary>Cells up, south to north.</summary>
        public int Height { get; }

        /// <summary>Cell size in meters.</summary>
        public double CellM { get; }

        /// <summary>Whether each cell is drawn, row by row from the south.</summary>
        public bool[] Shown { get; }

        /// <summary>Design heights in meters, row by row from the south.</summary>
        public float[] Target { get; }

        /// <summary>Column of the field center, in cells.</summary>
        public double CenterCol { get; private set; }

        /// <summary>Row of the field center, in cells.</summary>
        public double CenterRow { get; private set; }

        /// <summary>Lowest height of the ground and the design, in meters.</summary>
        public double MinHeightM { get; private set; }

        /// <summary>Highest height of the ground and the design, in meters.</summary>
        public double MaxHeightM { get; private set; }

        /// <summary>Height of the low ground in meters, leaving out a few extreme spots such as a ditch.</summary>
        public double LowGroundM { get; private set; }

        /// <summary>Height of the high ground in meters, leaving out a few extreme spots.</summary>
        public double HighGroundM { get; private set; }

        /// <summary>First and last drawn cell of each row, from the field center in meters.</summary>
        public List<(double East, double North)> Outline { get; } = new List<(double East, double North)>();

        /// <summary>Longer side of the field in meters.</summary>
        public double SizeM => Outline.Max(Point => Math.Max(Math.Abs(Point.East), Math.Abs(Point.North))) * 2.0;

        /// <summary>
        /// Gives the ground at a step.
        /// </summary>
        /// <param name="Step">Step, from 0.</param>
        /// <returns>A new array of heights in meters, row by row from the south.</returns>
        public float[] HeightsAt
            (
            int Step
            )
        {
            int Wanted = _Data.PassesShownAtStep(Step).Count;
            if (Wanted < _Applied)
            {
                Array.Copy(_Start, _Now, _Now.Length);
                _Applied = 0;
            }

            for (; _Applied < Wanted; _Applied++)
            {
                HaulPassDto Pass = _Passes[_Applied];
                for (int Index = 0; Index < Pass.Cells.Length; Index++)
                    _Now[Pass.Cells[Index]] += Pass.ChangeM[Index];
            }

            FillGaps(_Now);
            return Array.ConvertAll(_Now, Each => (float)Each);
        }

        /// <summary>
        /// Lists the gaps from their rims inwards, so that each one has known cells beside it.
        /// </summary>
        /// <param name="Known">Cells with a height of their own. Changed by this call.</param>
        private void FindGaps
            (
            bool[] Known
            )
        {
            List<int> Left = Enumerable.Range(0, Known.Length).Where(Cell => Shown[Cell] && !Known[Cell]).ToList();
            while (Left.Count > 0)
            {
                List<(int Cell, int[] Near)> Ring = Left
                    .Select(Cell => (Cell, Near: NearCells(Cell).Where(Near => Known[Near]).ToArray()))
                    .Where(Gap => Gap.Near.Length > 0)
                    .ToList();
                if (Ring.Count == 0)
                    return;

                foreach ((int Cell, int[] _) in Ring)
                    Known[Cell] = true;
                _Gaps.AddRange(Ring);
                Left.RemoveAll(Cell => Known[Cell]);
            }
        }

        /// <summary>
        /// Lists the cells around a cell.
        /// </summary>
        /// <param name="Cell">Cell index.</param>
        /// <returns>Up to eight cell indexes.</returns>
        private IEnumerable<int> NearCells
            (
            int Cell
            )
        {
            int Row = Cell / Width;
            int Col = Cell % Width;
            for (int NearRow = Math.Max(0, Row - 1); NearRow <= Math.Min(Height - 1, Row + 1); NearRow++)
            {
                for (int NearCol = Math.Max(0, Col - 1); NearCol <= Math.Min(Width - 1, Col + 1); NearCol++)
                {
                    if ((NearRow != Row) || (NearCol != Col))
                        yield return (NearRow * Width) + NearCol;
                }
            }
        }

        /// <summary>
        /// Gives each gap the mean height of the cells beside it.
        /// </summary>
        /// <param name="Heights">Heights to complete.</param>
        private void FillGaps
            (
            double[] Heights
            )
        {
            foreach ((int Cell, int[] Near) in _Gaps)
            {
                double Sum = 0.0;
                foreach (int Each in Near)
                    Sum += Heights[Each];
                Heights[Cell] = Sum / Near.Length;
            }
        }

        /// <summary>
        /// Finds the center, the outline and the height range of the drawn cells.
        /// </summary>
        private void MeasureShown
            (
            )
        {
            int MinCol = Width;
            int MaxCol = 0;
            int MinRow = Height;
            int MaxRow = 0;
            double Low = double.MaxValue;
            double High = double.MinValue;
            List<(int Row, int First, int Last)> Rows = new List<(int Row, int First, int Last)>();
            for (int Row = 0; Row < Height; Row++)
            {
                int First = Array.IndexOf(Shown, true, Row * Width, Width);
                if (First < 0)
                    continue;

                int Last = Array.LastIndexOf(Shown, true, ((Row + 1) * Width) - 1, Width);
                for (int Cell = First; Cell <= Last; Cell++)
                {
                    if (!Shown[Cell])
                        continue;

                    Low = Math.Min(Low, Math.Min(_Start[Cell], Target[Cell]));
                    High = Math.Max(High, Math.Max(_Start[Cell], Target[Cell]));
                }

                Rows.Add((Row, First - (Row * Width), Last - (Row * Width)));
                MinCol = Math.Min(MinCol, First - (Row * Width));
                MaxCol = Math.Max(MaxCol, Last - (Row * Width));
                MinRow = Math.Min(MinRow, Row);
                MaxRow = Math.Max(MaxRow, Row);
            }

            if (Rows.Count == 0)
                return;

            CenterCol = (MinCol + MaxCol) * CELL_MIDDLE;
            CenterRow = (MinRow + MaxRow) * CELL_MIDDLE;
            MinHeightM = Low;
            MaxHeightM = High;
            double[] Sorted = Enumerable.Range(0, Shown.Length).Where(Cell => Shown[Cell]).Select(Cell => _Start[Cell]).Order().ToArray();
            int Extremes = (int)(Sorted.Length * EXTREME_SHARE);
            LowGroundM = Sorted[Extremes];
            HighGroundM = Sorted[Sorted.Length - 1 - Extremes];
            foreach ((int Row, int First, int Last) in Rows)
            {
                Outline.Add(((First - CenterCol) * CellM, (Row - CenterRow) * CellM));
                Outline.Add(((Last - CenterCol) * CellM, (Row - CenterRow) * CellM));
            }
        }

        /// <summary>
        /// Copies a grid into one array, row by row.
        /// </summary>
        /// <typeparam name="T">Cell value type.</typeparam>
        /// <param name="Cells">Grid of rows and columns.</param>
        /// <returns>The same cells in one array.</returns>
        private static T[] Flatten<T>
            (
            T[,] Cells
            )
        {
            return Cells.Cast<T>().ToArray();
        }
    }
}
