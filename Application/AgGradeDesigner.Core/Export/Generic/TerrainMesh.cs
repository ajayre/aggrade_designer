namespace AgGradeDesigner.Core.Export.Generic
{
    /// <summary>
    /// Triangles over a height grid: large where the ground is even, small where it is not, and with no cracks.
    /// Every grid height is within the tolerance of the triangles. Ground outside the field is left open.
    /// </summary>
    /// <remarks>
    /// The grid is covered by right triangles that are split in half at the middle of their longest side.
    /// Both triangles on a side share the decision to split it, which is what prevents cracks.
    /// </remarks>
    public sealed class TerrainMesh
    {
        /// <summary>Heights in metres, by row from the south and column from the west.</summary>
        private readonly double[,] _Heights;

        /// <summary>Cells that are part of the surface.</summary>
        private readonly bool[,] _Valid;

        /// <summary>Largest height error allowed in metres.</summary>
        private readonly double _ToleranceM;

        /// <summary>Cells along one side of the square that covers the grid. A power of two.</summary>
        private readonly int _Size;

        /// <summary>For each place that can split a triangle, the largest error if it does not. Infinite beside open ground.</summary>
        private readonly float[] _Errors;

        /// <summary>Vertex number of each grid cell in use.</summary>
        private readonly Dictionary<int, int> _VertexOfCell = new Dictionary<int, int>();

        /// <summary>Vertices in the order they were first used.</summary>
        private readonly List<(int Col, int Row)> _Vertices = new List<(int Col, int Row)>();

        /// <summary>Triangles as vertex numbers from zero.</summary>
        private readonly List<(int A, int B, int C)> _Triangles = new List<(int A, int B, int C)>();

        /// <summary>
        /// Prepares a mesh.
        /// </summary>
        /// <param name="Heights">Heights in metres, by row and column.</param>
        /// <param name="Valid">Cells that are part of the surface.</param>
        /// <param name="ToleranceM">Largest height error allowed in metres.</param>
        private TerrainMesh
            (
            double[,] Heights,
            bool[,] Valid,
            double ToleranceM
            )
        {
            _Heights = Heights;
            _Valid = Valid;
            _ToleranceM = ToleranceM;
            _Size = 1;
            while (_Size < Math.Max(Heights.GetLength(0), Heights.GetLength(1)) - 1)
                _Size *= 2;
            _Errors = new float[checked((_Size + 1) * (_Size + 1))];
        }

        /// <summary>Grid cell under each vertex.</summary>
        public IReadOnlyList<(int Col, int Row)> Vertices => _Vertices;

        /// <summary>Triangles as vertex numbers from zero, counterclockwise from above.</summary>
        public IReadOnlyList<(int A, int B, int C)> Triangles => _Triangles;

        /// <summary>
        /// Builds the triangles for a grid.
        /// </summary>
        /// <param name="Heights">Heights in metres, by row from the south and column from the west.</param>
        /// <param name="Valid">Cells that are part of the surface.</param>
        /// <param name="ToleranceM">Largest height error allowed in metres.</param>
        /// <returns>The mesh. It has no triangles when no three neighbouring cells are valid.</returns>
        static public TerrainMesh Build
            (
            double[,] Heights,
            bool[,] Valid,
            double ToleranceM
            )
        {
            TerrainMesh Mesh = new TerrainMesh(Heights, Valid, ToleranceM);
            Mesh.MeasureErrors();
            Mesh.Split(0, 0, Mesh._Size, Mesh._Size, Mesh._Size, 0);
            Mesh.Split(Mesh._Size, Mesh._Size, 0, 0, 0, Mesh._Size);
            return Mesh;
        }

        /// <summary>
        /// Works out the error of leaving each triangle whole, from the smallest triangles up.
        /// </summary>
        private void MeasureErrors
            (
            )
        {
            for (int Half = 1; Half <= _Size / 2; Half *= 2)
            {
                int Reach = Half;
                int Whole = Half * 2;

                // Longest side along a row or column. The two triangles on it point to either side.
                Parallel.For(0, (_Size / Reach) + 1, Line =>
                {
                    int Row = Line * Reach;
                    for (int Col = Line % 2 == 0 ? Reach : 0; Col <= _Size; Col += Whole)
                    {
                        bool IsAlongRow = Line % 2 == 0;
                        int Dx = IsAlongRow ? Reach : 0;
                        int Dy = IsAlongRow ? 0 : Reach;
                        SetError(Col, Row, Dx, Dy, Reach / 2);
                    }
                });

                // Longest side across a square. It runs to the middle of the next larger square, so its direction alternates.
                Parallel.For(0, _Size / Whole, SquareRow =>
                {
                    for (int SquareCol = 0; SquareCol < _Size / Whole; SquareCol++)
                    {
                        int Dy = (SquareRow + SquareCol) % 2 == 0 ? Reach : -Reach;
                        SetError((SquareCol * Whole) + Reach, (SquareRow * Whole) + Reach, Reach, Dy, Reach);
                    }
                });
            }
        }

        /// <summary>
        /// Stores the error of not splitting the triangles whose longest side has its middle at a cell.
        /// </summary>
        /// <param name="Col">Column of the middle.</param>
        /// <param name="Row">Row of the middle.</param>
        /// <param name="Dx">Columns from the middle to one end of the side.</param>
        /// <param name="Dy">Rows from the middle to the same end.</param>
        /// <param name="ChildReach">Cells from here to the middles of the halves' longest sides, or zero for the smallest triangles.</param>
        private void SetError
            (
            int Col,
            int Row,
            int Dx,
            int Dy,
            int ChildReach
            )
        {
            // The two triangles have their third corner a quarter turn from the side.
            bool IsOpen = !IsValid(Col, Row) || !IsValid(Col + Dx, Row + Dy) || !IsValid(Col - Dx, Row - Dy) ||
                IsOpenCorner(Col - Dy, Row + Dx) || IsOpenCorner(Col + Dy, Row - Dx);
            float Error = float.PositiveInfinity;
            if (!IsOpen)
            {
                double Between = (_Heights[Row + Dy, Col + Dx] + _Heights[Row - Dy, Col - Dx]) * 0.5;
                Error = (float)Math.Abs(Between - _Heights[Row, Col]);
            }

            if (ChildReach > 0)
            {
                bool IsDiagonal = Dx != 0 && Dy != 0;
                float Largest = 0.0f;
                foreach ((int X, int Y) in IsDiagonal ? new[] { (1, 0), (-1, 0), (0, 1), (0, -1) } : new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
                {
                    int ChildCol = Col + (X * ChildReach);
                    int ChildRow = Row + (Y * ChildReach);
                    if (ChildCol >= 0 && ChildRow >= 0 && ChildCol <= _Size && ChildRow <= _Size)
                        Largest = Math.Max(Largest, _Errors[(ChildRow * (_Size + 1)) + ChildCol]);
                }

                // intent: the errors are added, not compared, so the tolerance holds at every cell inside
                Error += Largest;
            }

            _Errors[(Row * (_Size + 1)) + Col] = Error;
        }

        /// <summary>
        /// Tells whether a corner is inside the covering square but not on the surface.
        /// </summary>
        /// <param name="Col">Column.</param>
        /// <param name="Row">Row.</param>
        /// <returns>False outside the square, where there is no triangle.</returns>
        private bool IsOpenCorner
            (
            int Col,
            int Row
            )
        {
            return Col >= 0 && Row >= 0 && Col <= _Size && Row <= _Size && !IsValid(Col, Row);
        }

        /// <summary>
        /// Tells whether a cell is part of the surface.
        /// </summary>
        /// <param name="Col">Column.</param>
        /// <param name="Row">Row.</param>
        /// <returns>True when it has a height to use.</returns>
        private bool IsValid
            (
            int Col,
            int Row
            )
        {
            return Col >= 0 && Row >= 0 && Row < _Valid.GetLength(0) && Col < _Valid.GetLength(1) && _Valid[Row, Col];
        }

        /// <summary>
        /// Keeps a triangle, or splits it when it is not close enough to the ground.
        /// </summary>
        /// <param name="Ax">Column where the longest side starts.</param>
        /// <param name="Ay">Row where the longest side starts.</param>
        /// <param name="Bx">Column where the longest side ends.</param>
        /// <param name="By">Row where the longest side ends.</param>
        /// <param name="Cx">Column of the third corner.</param>
        /// <param name="Cy">Row of the third corner.</param>
        private void Split
            (
            int Ax,
            int Ay,
            int Bx,
            int By,
            int Cx,
            int Cy
            )
        {
            int Mx = (Ax + Bx) / 2;
            int My = (Ay + By) / 2;
            bool CanSplit = Math.Abs(Ax - Cx) + Math.Abs(Ay - Cy) > 1;
            if (CanSplit && _Errors[(My * (_Size + 1)) + Mx] > _ToleranceM)
            {
                Split(Cx, Cy, Ax, Ay, Mx, My);
                Split(Bx, By, Cx, Cy, Mx, My);
                return;
            }

            if (!IsValid(Ax, Ay) || !IsValid(Bx, By) || !IsValid(Cx, Cy))
                return;

            int A = VertexAt(Ax, Ay);
            int B = VertexAt(Bx, By);
            int C = VertexAt(Cx, Cy);
            bool IsCounterclockwise = ((Bx - Ax) * (Cy - Ay)) - ((By - Ay) * (Cx - Ax)) > 0;
            _Triangles.Add(IsCounterclockwise ? (A, B, C) : (A, C, B));
        }

        /// <summary>
        /// Numbers a vertex the first time it is used.
        /// </summary>
        /// <param name="Col">Column.</param>
        /// <param name="Row">Row.</param>
        /// <returns>Vertex number from zero.</returns>
        private int VertexAt
            (
            int Col,
            int Row
            )
        {
            int Cell = (Row * (_Size + 1)) + Col;
            if (!_VertexOfCell.TryGetValue(Cell, out int Vertex))
            {
                Vertex = _Vertices.Count;
                _VertexOfCell.Add(Cell, Vertex);
                _Vertices.Add((Col, Row));
            }

            return Vertex;
        }
    }
}
