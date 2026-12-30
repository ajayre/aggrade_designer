namespace AgGradeDesigner.Core.Water
{
    /// <summary>
    /// Water in one place after a storm. A half-done haul leaves many narrow strips side by side, which count as one pond.
    /// </summary>
    /// <param name="VolumeM3">Water in it, in cubic metres.</param>
    /// <param name="AreaM2">Ground it covers, in square metres.</param>
    /// <param name="DepthM">Deepest place, in metres.</param>
    /// <param name="Latitude">Latitude of the deepest place.</param>
    /// <param name="Longitude">Longitude of the deepest place.</param>
    public sealed record Pond
        (
        double VolumeM3,
        double AreaM2,
        double DepthM,
        double Latitude,
        double Longitude
        );

    /// <summary>
    /// The water a storm leaves on the field.
    /// </summary>
    /// <param name="VolumeM3">All of it, in cubic metres, thin films included.</param>
    /// <param name="AreaM2">Ground covered at least as deep as the smallest depth shown, in square metres.</param>
    /// <param name="Ponds">Ponds at least that deep, the largest first.</param>
    public sealed record PondSummary
        (
        double VolumeM3,
        double AreaM2,
        IReadOnlyList<Pond> Ponds
        )
    {
        /// <summary>Most ponds that get a number on the map and a line in the list.</summary>
        public const int MOST_NUMBERED = 8;

        /// <summary>Smallest share of all the water for a pond to get a number.</summary>
        private const double SMALLEST_NUMBERED_SHARE = 0.01;

        /// <summary>Water no farther apart than this, about 20 ft, is one pond.</summary>
        private const double WITHIN_M = 6.0;

        /// <summary>No water.</summary>
        public static readonly PondSummary Dry = new PondSummary(0.0, 0.0, Array.Empty<Pond>());

        /// <summary>Ponds worth a number, the largest first.</summary>
        public IReadOnlyList<Pond> Numbered { get; } = Ponds
            .Take(MOST_NUMBERED)
            .Where(Each => Each.VolumeM3 >= VolumeM3 * SMALLEST_NUMBERED_SHARE)
            .ToList();

        /// <summary>
        /// Finds the ponds in a grid of water depths.
        /// </summary>
        /// <param name="Entry">Water depths and where they are.</param>
        /// <param name="MinimumDepthMm">Smallest depth shown, in millimetres.</param>
        /// <returns>The ponds and the total.</returns>
        public static PondSummary Find
            (
            WaterLayerCacheEntry Entry,
            uint MinimumDepthMm
            )
        {
            float[] Depths = Entry.PondDepthM;
            int Rows = Entry.GridHeight;
            int Cols = Entry.GridWidth;
            double CellM2 = Entry.CellSizeM * Entry.CellSizeM;
            double MinimumM = Math.Max(MinimumDepthMm / 1000.0, double.Epsilon);
            double All = 0.0;
            foreach (float Depth in Depths)
            {
                if (Depth > 0.0f)
                    All += Depth;
            }

            bool[] Seen = new bool[Depths.Length];
            Stack<int> Next = new Stack<int>();
            List<Pond> Ponds = new List<Pond>();
            int Covered = 0;
            int Reach = Math.Max(1, (int)(WITHIN_M / Entry.CellSizeM));
            (int Row, int Col)[] Near = (
                from Row in Enumerable.Range(-Reach, (2 * Reach) + 1)
                from Col in Enumerable.Range(-Reach, (2 * Reach) + 1)
                where (Math.Max(Math.Abs(Row), Math.Abs(Col)) == 1) || ((Row * Row) + (Col * Col) <= Reach * Reach)
                select (Row, Col)).ToArray();
            for (int Start = 0; Start < Depths.Length; Start++)
            {
                if (Seen[Start] || !(Depths[Start] >= MinimumM))
                    continue;

                double Water = 0.0;
                int Cells = 0;
                int Deepest = Start;
                Seen[Start] = true;
                Next.Push(Start);
                while (Next.Count > 0)
                {
                    int Cell = Next.Pop();
                    Water += Depths[Cell];
                    Cells++;
                    if (Depths[Cell] > Depths[Deepest])
                        Deepest = Cell;

                    foreach ((int RowOff, int ColOff) in Near)
                    {
                        int Row = (Cell / Cols) + RowOff;
                        int Col = (Cell % Cols) + ColOff;
                        if ((Row < 0) || (Row >= Rows) || (Col < 0) || (Col >= Cols))
                            continue;

                        int Beside = (Row * Cols) + Col;
                        if (!Seen[Beside] && (Depths[Beside] >= MinimumM))
                        {
                            Seen[Beside] = true;
                            Next.Push(Beside);
                        }
                    }
                }

                Covered += Cells;
                Ponds.Add(new Pond(
                    Water * CellM2,
                    Cells * CellM2,
                    Depths[Deepest],
                    Entry.MaxLat - (((Deepest / Cols) + 0.5) / Rows * (Entry.MaxLat - Entry.MinLat)),
                    Entry.MinLon + (((Deepest % Cols) + 0.5) / Cols * (Entry.MaxLon - Entry.MinLon))));
            }

            return new PondSummary(All * CellM2, Covered * CellM2, Ponds.OrderByDescending(Each => Each.VolumeM3).ToList());
        }
    }
}
