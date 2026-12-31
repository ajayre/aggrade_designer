namespace AgGradeDesigner.Core.Water
{
    /// <summary>
    /// A place at the field edge where a storm leaves water standing, and what an opening there would do.
    /// </summary>
    /// <param name="Latitude">Latitude of the best place for an opening.</param>
    /// <param name="Longitude">Longitude of the best place for an opening.</param>
    /// <param name="ReleasedM3">Water an opening there would let out, in cubic metres.</param>
    public sealed record FieldOpening(double Latitude, double Longitude, double ReleasedM3)
    {
        /// <summary>Most places looked at.</summary>
        private const int MOST = 6;

        /// <summary>Water shallower than this does not join two pools, in metres.</summary>
        private const double SHALLOW_M = 0.01;

        /// <summary>An opening has to let out at least this share of all the water to be worth naming.</summary>
        private const double SMALLEST_SHARE = 0.03;

        /// <summary>And at least this much, in cubic metres. About 2,600 gallons.</summary>
        private const double SMALLEST_M3 = 10.0;

        /// <summary>
        /// Finds where water stands against the field edge, and tries an opening at the lowest place of each pool.
        /// </summary>
        /// <param name="Grid">Ground, with the field exits.</param>
        /// <param name="Settings">Storm.</param>
        /// <param name="CancellationToken">Stops the work.</param>
        /// <returns>The places worth an opening, the best first. None when no exits are marked, because every edge drains then.</returns>
        public static IReadOnlyList<FieldOpening> Find
            (
            WaterElevationGridBuilder.ElevationGrid Grid,
            WaterSettings Settings,
            CancellationToken CancellationToken = default
            )
        {
            if (!Grid.Exits.AreMarked)
                return Array.Empty<FieldOpening>();

            FieldDrainage Field = new FieldDrainage(Grid);
            double RunoffM = PondingAnalysisEngine.RunoffM(Settings);
            float[] DepthM = Field.Flood(RunoffM);
            double CellM2 = Grid.CellSizeM * Grid.CellSizeM;
            double Standing = Volume(DepthM) * CellM2;
            int[] Places = LowestAtEdge(Field, DepthM);
            FieldOpening[] Tried = new FieldOpening[Places.Length];
            ParallelOptions Options = new ParallelOptions { CancellationToken = CancellationToken, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
            Parallel.For(0, Places.Length, Options, Index =>
            {
                bool[] Drains = (bool[])Field.Drains.Clone();
                foreach (int Cell in Field.OpeningAt(Places[Index]))
                    Drains[Cell] = true;

                float[] Left = new PondSimulator(Field.Ground, Field.Valid, Drains, Field.Rows, Field.Cols).Run(RunoffM);
                (double Latitude, double Longitude) = Grid.ToLatLon(Places[Index] / Field.Cols, Places[Index] % Field.Cols);
                Tried[Index] = new FieldOpening(Latitude, Longitude, Standing - (Volume(Left) * CellM2));
            });
            return Tried
                .Where(Each => Each.ReleasedM3 >= Math.Max(SMALLEST_M3, Standing * SMALLEST_SHARE))
                .OrderByDescending(Each => Each.ReleasedM3)
                .ToList();
        }

        /// <summary>
        /// Adds up the water, in metres over one cell.
        /// </summary>
        internal static double Volume
            (
            float[] DepthM
            )
        {
            double Sum = 0.0;
            foreach (float Depth in DepthM)
            {
                if (Depth > 0.0f)
                    Sum += Depth;
            }

            return Sum;
        }

        /// <summary>
        /// Finds the lowest edge cell of each pool that stands against the edge, the largest pools first.
        /// </summary>
        private static int[] LowestAtEdge
            (
            FieldDrainage Field,
            float[] DepthM
            )
        {
            bool[] IsEdge = new bool[DepthM.Length];
            foreach (int Cell in Field.Edge)
                IsEdge[Cell] = true;

            bool[] Seen = new bool[DepthM.Length];
            Stack<int> Next = new Stack<int>();
            List<(int Cell, double Water)> Found = new List<(int Cell, double Water)>();
            foreach (int Start in Field.Edge)
            {
                if (Seen[Start] || !(DepthM[Start] > SHALLOW_M))
                    continue;

                int Lowest = Start;
                double Water = 0.0;
                Seen[Start] = true;
                Next.Push(Start);
                while (Next.Count > 0)
                {
                    int Cell = Next.Pop();
                    Water += DepthM[Cell];
                    if (IsEdge[Cell] && (Field.Ground[Cell] < Field.Ground[Lowest]))
                        Lowest = Cell;

                    for (int Row = Math.Max(0, (Cell / Field.Cols) - 1); Row <= Math.Min(Field.Rows - 1, (Cell / Field.Cols) + 1); Row++)
                    {
                        for (int Col = Math.Max(0, (Cell % Field.Cols) - 1); Col <= Math.Min(Field.Cols - 1, (Cell % Field.Cols) + 1); Col++)
                        {
                            int Beside = (Row * Field.Cols) + Col;
                            if (!Seen[Beside] && (DepthM[Beside] > SHALLOW_M))
                            {
                                Seen[Beside] = true;
                                Next.Push(Beside);
                            }
                        }
                    }
                }

                Found.Add((Lowest, Water));
            }

            return Found.OrderByDescending(Each => Each.Water).Take(MOST).Select(Each => Each.Cell).ToArray();
        }
    }
}
