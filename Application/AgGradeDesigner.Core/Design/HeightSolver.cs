namespace AgGradeDesigner.Core.Design
{
    /// <summary>
    /// Finds how high a surface of a fixed shape has to be for its cut to make its fill.
    /// </summary>
    internal static class HeightSolver
    {
        /// <summary>Space in metres above and below the ground in the first search.</summary>
        private const double SEARCH_MARGIN_M = 1.0;

        /// <summary>Times the search range can double. A very large import or export can put the field far from the ground.</summary>
        private const int MAX_WIDENINGS = 24;

        /// <summary>Halvings of the search range. It leaves far less than a millimetre.</summary>
        private const int HALVINGS = 60;

        /// <summary>Range of heights that is small enough to stop at, in metres.</summary>
        private const double HEIGHT_TOLERANCE_M = 1e-7;

        /// <summary>
        /// Finds the height.
        /// </summary>
        /// <param name="LevelsM">Height of the surface that would leave each cell alone, in metres. Cells above the answer are cut and the others are filled.</param>
        /// <param name="Ratios">Cut needed for each unit of fill, by cell.</param>
        /// <param name="Worked">Whether each cell counts in the balance, or null when all of them do.</param>
        /// <param name="BroughtInM">Dirt brought in from outside, in metres of depth on one cell. Negative when it is taken away.</param>
        /// <returns>Height in metres.</returns>
        /// <exception cref="InvalidOperationException">There is no ground, or no height balances it.</exception>
        static public double Solve
            (
            double[] LevelsM,
            double[] Ratios,
            IReadOnlyList<bool>? Worked,
            double BroughtInM
            )
        {
            int[] Cells = Enumerable.Range(0, LevelsM.Length).Where(Cell => Worked == null || Worked[Cell]).ToArray();
            if (Cells.Length == 0)
                throw new InvalidOperationException("No valid bins available for cut/fill ratio solve.");

            // Dirt left over with the surface at a height. A higher surface always leaves less.
            double LeftOverM
                (
                double HeightM
                )
            {
                double SumM = BroughtInM;
                foreach (int Cell in Cells)
                {
                    double CutM = LevelsM[Cell] - HeightM;
                    SumM += CutM >= 0.0 ? CutM : CutM * Ratios[Cell];
                }

                return SumM;
            }

            double LowM = Cells.Min(Cell => LevelsM[Cell]) - SEARCH_MARGIN_M;
            double HighM = Cells.Max(Cell => LevelsM[Cell]) + SEARCH_MARGIN_M;
            double StepM = HighM - LowM;
            for (int Widening = 0; LeftOverM(LowM) < 0.0 || LeftOverM(HighM) > 0.0; Widening++)
            {
                if (Widening == MAX_WIDENINGS)
                    throw new InvalidOperationException("No height balances the cut and fill. Try other slopes, or less import or export.");

                LowM -= StepM;
                HighM += StepM;
                StepM *= 2.0;
            }

            for (int Halving = 0; Halving < HALVINGS && HighM - LowM > HEIGHT_TOLERANCE_M; Halving++)
            {
                double MiddleM = (LowM + HighM) * 0.5;
                if (LeftOverM(MiddleM) > 0.0)
                    LowM = MiddleM;
                else
                    HighM = MiddleM;
            }

            return (LowM + HighM) * 0.5;
        }
    }
}
