namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// A low spot too deep for the landplane, to be filled with the scraper before planing.
    /// </summary>
    /// <param name="X">Easting of the middle in metres.</param>
    /// <param name="Y">Northing of the middle in metres.</param>
    /// <param name="RadiusM">Distance from the middle to the furthest part, in metres.</param>
    /// <param name="Yards">Cubic yards of finished fill it takes.</param>
    /// <param name="DepthM">Deepest place below the design, in metres.</param>
    public sealed record FillSpot
        (
        double X,
        double Y,
        double RadiusM,
        double Yards,
        double DepthM
        );

    /// <summary>
    /// Finds the low spots the landplane cannot fill, because there is not enough loose dirt near them.
    /// </summary>
    internal static class FillSpotFinder
    {
        // Ground this far below the design is part of a hole. It is 4 inches.
        private const double HOLE_M = 0.1016;

        // A hole is listed when the landplane leaves at least this much of it, counting ground still 2.4 inches low.
        private const double LEFT_LOW_M = 0.061;
        private const double LEFT_YARDS = 1.0;

        // A hole that lies mostly near the edge belongs to a corner the scraper cannot reach.
        private const double LEAST_INSIDE_SHARE = 0.5;

        // Holes this close together are filled as one. It is 20 feet.
        private const double SAME_PLACE_M = 6.1;

        // Less than about a quarter of a load is not worth a trip.
        private const double LEAST_YARDS = 4.0;

        // More than this would not be a list to work from.
        private const int MOST_SPOTS = 12;

        /// <summary>
        /// Lists the holes, the biggest first.
        /// </summary>
        /// <param name="Grid">Field.</param>
        /// <param name="Before">Ground after the last haul, in metres. NaN where the landplane may not go.</param>
        /// <param name="After">Ground after the last landplane pass, in metres.</param>
        /// <param name="Target">Design heights in metres.</param>
        /// <param name="Inside">Cells away from the field edge.</param>
        /// <returns>Holes to fill before planing.</returns>
        public static IReadOnlyList<FillSpot> Find
            (
            HaulGrid Grid,
            double[] Before,
            double[] After,
            double[] Target,
            bool[] Inside
            )
        {
            double YardsPerM = Grid.GridSizeM * Grid.GridSizeM * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER;
            bool[] Seen = new bool[Before.Length];
            List<List<int>> Holes = new List<List<int>>();
            for (int Seed = 0; Seed < Before.Length; Seed++)
            {
                if (Seen[Seed] || !IsHole(Seed))
                    continue;

                List<int> Hole = Spread(Grid, Seed, Seen, IsHole);
                double LeftYards = Hole.Sum(Cell => Target[Cell] - After[Cell] > LEFT_LOW_M ? Target[Cell] - After[Cell] : 0.0) * YardsPerM;
                if (LeftYards < LEFT_YARDS || Hole.Count(Cell => Inside[Cell]) < Hole.Count * LEAST_INSIDE_SHARE)
                    continue;

                Join(Grid, Holes, Hole);
            }

            return Holes
                .Select(Hole => Describe(Grid, Hole, Cell => Target[Cell] - Before[Cell], YardsPerM))
                .Where(Spot => Spot.Yards >= LEAST_YARDS)
                .OrderByDescending(Spot => Spot.Yards)
                .Take(MOST_SPOTS)
                .ToList();

            bool IsHole(int Cell)
            {
                // intent: a comparison with NaN is false, so ground the landplane may not touch is never a hole
                return Target[Cell] - Before[Cell] > HOLE_M;
            }
        }

        /// <summary>
        /// Collects the cells that touch each other, corners included.
        /// </summary>
        /// <param name="Grid">Field.</param>
        /// <param name="Seed">First cell.</param>
        /// <param name="Seen">Cells already collected. Updated.</param>
        /// <param name="Belongs">Tells whether a cell counts.</param>
        /// <returns>The cells.</returns>
        private static List<int> Spread
            (
            HaulGrid Grid,
            int Seed,
            bool[] Seen,
            Func<int, bool> Belongs
            )
        {
            List<int> Found = new List<int> { Seed };
            Seen[Seed] = true;
            for (int Next = 0; Next < Found.Count; Next++)
            {
                int Row = Found[Next] / Grid.Width;
                int Col = Found[Next] % Grid.Width;
                for (int R = Math.Max(0, Row - 1); R <= Math.Min(Grid.Height - 1, Row + 1); R++)
                {
                    for (int C = Math.Max(0, Col - 1); C <= Math.Min(Grid.Width - 1, Col + 1); C++)
                    {
                        int Cell = (R * Grid.Width) + C;
                        if (Seen[Cell] || !Belongs(Cell))
                            continue;

                        Seen[Cell] = true;
                        Found.Add(Cell);
                    }
                }
            }

            return Found;
        }

        /// <summary>
        /// Adds a hole to the list, together with every listed hole close to it.
        /// </summary>
        /// <param name="Grid">Field.</param>
        /// <param name="Holes">Holes so far. Updated.</param>
        /// <param name="Hole">Cells of the new hole.</param>
        private static void Join
            (
            HaulGrid Grid,
            List<List<int>> Holes,
            List<int> Hole
            )
        {
            double Reach = SAME_PLACE_M / Grid.GridSizeM;
            List<List<int>> Near = Holes.Where(Other => Hole.Any(A => Other.Any(B =>
            {
                double Rows = (A / Grid.Width) - (B / Grid.Width);
                double Cols = (A % Grid.Width) - (B % Grid.Width);
                return (Rows * Rows) + (Cols * Cols) <= Reach * Reach;
            }))).ToList();
            foreach (List<int> Other in Near)
            {
                Holes.Remove(Other);
                Hole.AddRange(Other);
            }

            Holes.Add(Hole);
        }

        /// <summary>
        /// Measures a hole.
        /// </summary>
        /// <param name="Grid">Field.</param>
        /// <param name="Hole">Its cells.</param>
        /// <param name="LowM">Depth of a cell below the design, in metres.</param>
        /// <param name="YardsPerM">Cubic yards in one metre of depth over one cell.</param>
        /// <returns>The hole.</returns>
        private static FillSpot Describe
            (
            HaulGrid Grid,
            List<int> Hole,
            Func<int, double> LowM,
            double YardsPerM
            )
        {
            double Total = Hole.Sum(LowM);
            double X = 0.0;
            double Y = 0.0;
            foreach (int Cell in Hole)
            {
                (double CellX, double CellY) = Grid.CellCenterXy(Cell % Grid.Width, Cell / Grid.Width);
                X += CellX * LowM(Cell) / Total;
                Y += CellY * LowM(Cell) / Total;
            }

            double RadiusM = Hole.Max(Cell =>
            {
                (double CellX, double CellY) = Grid.CellCenterXy(Cell % Grid.Width, Cell / Grid.Width);
                return Math.Sqrt(((CellX - X) * (CellX - X)) + ((CellY - Y) * (CellY - Y)));
            });
            return new FillSpot(X, Y, RadiusM, Total * YardsPerM, Hole.Max(LowM));
        }
    }
}
