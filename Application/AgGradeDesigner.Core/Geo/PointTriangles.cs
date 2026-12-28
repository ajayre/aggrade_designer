using NetTopologySuite.Triangulate;
using NtsCoordinate = NetTopologySuite.Geometries.Coordinate;

namespace AgGradeDesigner.Core.Geo
{
    /// <summary>
    /// Where the middle of a grid cell lies in the triangle around it.
    /// </summary>
    /// <param name="Column">Cell column.</param>
    /// <param name="Row">Cell row.</param>
    /// <param name="A">Number of the point at the first corner.</param>
    /// <param name="B">Number of the point at the second corner.</param>
    /// <param name="C">Number of the point at the third corner.</param>
    /// <param name="WeightA">Share of the first corner. The three shares add up to one.</param>
    /// <param name="WeightB">Share of the second corner.</param>
    /// <param name="WeightC">Share of the third corner.</param>
    /// <param name="LongestSide">Longest side of the triangle in cell widths.</param>
    internal readonly record struct TriangleHit
        (
        int Column,
        int Row,
        int A,
        int B,
        int C,
        double WeightA,
        double WeightB,
        double WeightC,
        double LongestSide
        );

    /// <summary>
    /// Joins scattered points into triangles and finds the triangle under each cell of a grid.
    /// It suits any spacing and any direction of the points.
    /// </summary>
    static internal class PointTriangles
    {
        /// <summary>Rounding allowance, so that a cell on the line between two triangles is in one of them.</summary>
        private const double EDGE_TOLERANCE = 1e-9;

        /// <summary>Triangles with less than this area, in cells, have no usable slope.</summary>
        private const double MIN_AREA_CELLS = 1e-6;

        /// <summary>Corners of a triangle.</summary>
        private const int CORNERS = 3;

        /// <summary>Distance from the edge of a cell to its middle.</summary>
        private const double CELL_MIDDLE = 0.5;

        /// <summary>
        /// Calls back for every cell whose middle lies in a triangle.
        /// </summary>
        /// <param name="Points">Points in cells from the grid origin. The middle of the first cell is at 0.5, 0.5.</param>
        /// <param name="CellAspect">Height of a cell divided by its width.</param>
        /// <param name="Width">Grid width in cells.</param>
        /// <param name="Height">Grid height in cells.</param>
        /// <param name="Visit">Receives each cell.</param>
        static public void VisitCells
            (
            IReadOnlyList<(double X, double Y)> Points,
            double CellAspect,
            int Width,
            int Height,
            Action<TriangleHit> Visit
            )
        {
            // The triangles are made in true proportion, so that they join the nearest points.
            Dictionary<(double X, double Y), int> Numbers = new Dictionary<(double X, double Y), int>(Points.Count);
            for (int Number = 0; Number < Points.Count; Number++)
                Numbers.TryAdd((Points[Number].X, Points[Number].Y * CellAspect), Number);

            if (Numbers.Count < CORNERS)
                return;

            DelaunayTriangulationBuilder Builder = new DelaunayTriangulationBuilder();
            Builder.SetSites(Numbers.Keys.Select(Position => new NtsCoordinate(Position.X, Position.Y)).ToList());
            foreach (NtsCoordinate[] Corners in Builder.GetSubdivision().GetTriangleCoordinates(false))
            {
                int A = Numbers[(Corners[0].X, Corners[0].Y)];
                int B = Numbers[(Corners[1].X, Corners[1].Y)];
                int C = Numbers[(Corners[2].X, Corners[2].Y)];
                double LongestSide = Math.Max(
                    Corners[0].Distance(Corners[1]),
                    Math.Max(Corners[1].Distance(Corners[2]), Corners[2].Distance(Corners[0])));
                (double Ax, double Ay) = Points[A];
                (double Bx, double By) = Points[B];
                (double Cx, double Cy) = Points[C];
                double DoubleArea = ((By - Cy) * (Ax - Cx)) + ((Cx - Bx) * (Ay - Cy));
                if (Math.Abs(DoubleArea) < 2.0 * MIN_AREA_CELLS)
                    continue;

                int FirstColumn = Math.Max(0, (int)Math.Floor(Math.Min(Ax, Math.Min(Bx, Cx)) - CELL_MIDDLE));
                int FirstRow = Math.Max(0, (int)Math.Floor(Math.Min(Ay, Math.Min(By, Cy)) - CELL_MIDDLE));
                int LastColumn = Math.Min(Width - 1, (int)Math.Ceiling(Math.Max(Ax, Math.Max(Bx, Cx))));
                int LastRow = Math.Min(Height - 1, (int)Math.Ceiling(Math.Max(Ay, Math.Max(By, Cy))));
                for (int Row = FirstRow; Row <= LastRow; Row++)
                {
                    double Y = Row + CELL_MIDDLE;
                    for (int Column = FirstColumn; Column <= LastColumn; Column++)
                    {
                        double X = Column + CELL_MIDDLE;
                        double WeightA = (((By - Cy) * (X - Cx)) + ((Cx - Bx) * (Y - Cy))) / DoubleArea;
                        double WeightB = (((Cy - Ay) * (X - Cx)) + ((Ax - Cx) * (Y - Cy))) / DoubleArea;
                        double WeightC = 1.0 - WeightA - WeightB;
                        if (WeightA >= -EDGE_TOLERANCE && WeightB >= -EDGE_TOLERANCE && WeightC >= -EDGE_TOLERANCE)
                            Visit(new TriangleHit(Column, Row, A, B, C, WeightA, WeightB, WeightC, LongestSide));
                    }
                }
            }
        }
    }
}
