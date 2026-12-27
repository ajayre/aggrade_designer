namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// Traces contour lines over the cut sheet's grid.
    /// </summary>
    static public class CutSheetContours
    {
        /// <summary>Cells on each side averaged before tracing, so survey noise does not make the lines wander.</summary>
        private const int SMOOTH_REACH = 2;

        /// <summary>Times the ground is averaged.</summary>
        private const int SMOOTH_PASSES = 2;

        /// <summary>Moves a level off heights that are exactly on it, in metres.</summary>
        private const double LEVEL_NUDGE_M = 1e-7;

        /// <summary>
        /// Traces every contour.
        /// </summary>
        /// <param name="HeightM">Heights in metres.</param>
        /// <param name="Valid">Cells in the field.</param>
        /// <param name="StepM">Height between contours in metres.</param>
        /// <returns>Lines by contour number, where the height is the number times the step. Points are columns and rows.</returns>
        static public List<(int Number, List<(double Col, double Row)> Line)> Trace
            (
            double[,] HeightM,
            bool[,] Valid,
            double StepM
            )
        {
            double[,] Smooth = HeightM;
            for (int Pass = 0; Pass < SMOOTH_PASSES; Pass++)
                Smooth = Average(Smooth, Valid);

            double Low = double.PositiveInfinity;
            double High = double.NegativeInfinity;
            for (int Row = 0; Row < Valid.GetLength(0); Row++)
            {
                for (int Col = 0; Col < Valid.GetLength(1); Col++)
                {
                    if (!Valid[Row, Col])
                        continue;

                    Low = Math.Min(Low, Smooth[Row, Col]);
                    High = Math.Max(High, Smooth[Row, Col]);
                }
            }

            List<(int Number, List<(double Col, double Row)> Line)> Lines = new List<(int Number, List<(double Col, double Row)> Line)>();
            if (!(High > Low))
                return Lines;

            for (int Number = (int)Math.Ceiling(Low / StepM); Number * StepM <= High; Number++)
            {
                foreach (List<(double Col, double Row)> Line in TraceLevel(Smooth, Valid, (Number * StepM) + LEVEL_NUDGE_M))
                    Lines.Add((Number, Line));
            }

            return Lines;
        }

        /// <summary>
        /// Averages each cell with its neighbours in the field.
        /// </summary>
        /// <param name="HeightM">Heights in metres.</param>
        /// <param name="Valid">Cells in the field.</param>
        /// <returns>Averaged heights.</returns>
        static private double[,] Average
            (
            double[,] HeightM,
            bool[,] Valid
            )
        {
            int Rows = Valid.GetLength(0);
            int Cols = Valid.GetLength(1);
            double[,] Result = new double[Rows, Cols];
            Parallel.For(0, Rows, Row =>
            {
                for (int Col = 0; Col < Cols; Col++)
                {
                    if (!Valid[Row, Col])
                        continue;

                    double Sum = 0.0;
                    int Count = 0;

                    // The same reach on both sides keeps an even slope exact right up to the field edge.
                    int Up = Math.Min(SMOOTH_REACH, Math.Min(Row, Rows - 1 - Row));
                    int Across = Math.Min(SMOOTH_REACH, Math.Min(Col, Cols - 1 - Col));
                    for (int Dy = -Up; Dy <= Up; Dy++)
                    {
                        for (int Dx = -Across; Dx <= Across; Dx++)
                        {
                            if (!Valid[Row + Dy, Col + Dx] || !Valid[Row - Dy, Col - Dx])
                                continue;

                            Sum += HeightM[Row + Dy, Col + Dx];
                            Count++;
                        }
                    }

                    Result[Row, Col] = Sum / Count;
                }
            });
            return Result;
        }

        /// <summary>
        /// Traces one level and joins its pieces into lines.
        /// </summary>
        /// <param name="HeightM">Heights in metres.</param>
        /// <param name="Valid">Cells in the field.</param>
        /// <param name="LevelM">Level in metres.</param>
        /// <returns>Lines as columns and rows.</returns>
        static private List<List<(double Col, double Row)>> TraceLevel
            (
            double[,] HeightM,
            bool[,] Valid,
            double LevelM
            )
        {
            int Rows = Valid.GetLength(0);
            int Cols = Valid.GetLength(1);

            // Each crossing is named by the grid edge it is on, so pieces from neighbouring squares meet exactly.
            Dictionary<long, (long First, long Second)> Links = new Dictionary<long, (long First, long Second)>();
            for (int Row = 0; Row + 1 < Rows; Row++)
            {
                for (int Col = 0; Col + 1 < Cols; Col++)
                {
                    if (!Valid[Row, Col] || !Valid[Row, Col + 1] || !Valid[Row + 1, Col] || !Valid[Row + 1, Col + 1])
                        continue;

                    bool SouthWest = HeightM[Row, Col] >= LevelM;
                    bool SouthEast = HeightM[Row, Col + 1] >= LevelM;
                    bool NorthWest = HeightM[Row + 1, Col] >= LevelM;
                    bool NorthEast = HeightM[Row + 1, Col + 1] >= LevelM;
                    if (SouthWest == SouthEast && SouthEast == NorthWest && NorthWest == NorthEast)
                        continue;

                    long South = EdgeKey(Row, Col, Cols, false);
                    long North = EdgeKey(Row + 1, Col, Cols, false);
                    long West = EdgeKey(Row, Col, Cols, true);
                    long East = EdgeKey(Row, Col + 1, Cols, true);
                    if (SouthWest == NorthEast && SouthEast == NorthWest)
                    {
                        // A saddle has two lines. Either pairing is right, as long as they do not cross.
                        Link(Links, South, West);
                        Link(Links, North, East);
                        continue;
                    }

                    long From = -1;
                    foreach ((long Edge, bool Crossed) in new[]
                    {
                        (South, SouthWest != SouthEast), (East, SouthEast != NorthEast),
                        (North, NorthWest != NorthEast), (West, SouthWest != NorthWest)
                    })
                    {
                        if (!Crossed)
                            continue;

                        if (From < 0)
                            From = Edge;
                        else
                            Link(Links, From, Edge);
                    }
                }
            }

            List<List<(double Col, double Row)>> Lines = new List<List<(double Col, double Row)>>();
            HashSet<long> Used = new HashSet<long>();

            // Open lines first, from an end. What is left after that is closed loops.
            foreach (long Start in Links.Where(Item => Item.Value.Second < 0).Select(Item => Item.Key).Concat(Links.Keys))
            {
                if (!Used.Add(Start))
                    continue;

                List<(double Col, double Row)> Line = new List<(double Col, double Row)> { PlaceOf(Start, HeightM, Cols, LevelM) };
                long At = Start;
                while (true)
                {
                    (long First, long Second) = Links[At];
                    long Next = First >= 0 && !Used.Contains(First) ? First : Second;
                    if (Next < 0 || !Used.Add(Next))
                        break;

                    Line.Add(PlaceOf(Next, HeightM, Cols, LevelM));
                    At = Next;
                }

                (long EndFirst, long EndSecond) = Links[At];
                if (Line.Count > 2 && (EndFirst == Start || EndSecond == Start))
                    Line.Add(Line[0]);
                if (Line.Count > 1)
                    Lines.Add(Line);
            }

            return Lines;
        }

        /// <summary>
        /// Names a grid edge.
        /// </summary>
        /// <param name="Row">Row of its south or west end.</param>
        /// <param name="Col">Column of its south or west end.</param>
        /// <param name="Cols">Columns in the grid.</param>
        /// <param name="IsNorthward">Whether it runs north. Otherwise it runs east.</param>
        /// <returns>Number of the edge.</returns>
        static private long EdgeKey
            (
            int Row,
            int Col,
            int Cols,
            bool IsNorthward
            )
        {
            return ((((long)Row * Cols) + Col) << 1) | (IsNorthward ? 1L : 0L);
        }

        /// <summary>
        /// Joins two crossings.
        /// </summary>
        /// <param name="Links">Neighbours of each crossing.</param>
        /// <param name="One">First crossing.</param>
        /// <param name="Other">Second crossing.</param>
        static private void Link
            (
            Dictionary<long, (long First, long Second)> Links,
            long One,
            long Other
            )
        {
            Links[One] = Links.TryGetValue(One, out (long First, long Second) OneHas) ? (OneHas.First, Other) : (Other, -1L);
            Links[Other] = Links.TryGetValue(Other, out (long First, long Second) OtherHas) ? (OtherHas.First, One) : (One, -1L);
        }

        /// <summary>
        /// Finds where a level crosses an edge.
        /// </summary>
        /// <param name="Edge">Number of the edge.</param>
        /// <param name="HeightM">Heights in metres.</param>
        /// <param name="Cols">Columns in the grid.</param>
        /// <param name="LevelM">Level in metres.</param>
        /// <returns>Column and row.</returns>
        static private (double Col, double Row) PlaceOf
            (
            long Edge,
            double[,] HeightM,
            int Cols,
            double LevelM
            )
        {
            bool IsNorthward = (Edge & 1L) != 0L;
            int Row = (int)((Edge >> 1) / Cols);
            int Col = (int)((Edge >> 1) % Cols);
            double FromM = HeightM[Row, Col];
            double ToM = IsNorthward ? HeightM[Row + 1, Col] : HeightM[Row, Col + 1];
            double Along = (LevelM - FromM) / (ToM - FromM);
            return IsNorthward ? (Col, Row + Along) : (Col + Along, Row);
        }
    }
}
