using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Design
{
    /// <summary>
    /// Proposed surface of a field with a ridge: a flat top, and one plane falling away from each edge of it.
    /// Both planes share the height of the ridge, so one height sets the whole field, and the earthwork is balanced over both areas together.
    /// </summary>
    public sealed class RidgeSurface
    {
        /// <summary>Space in metres above and below the ground in the first search for the ridge height.</summary>
        private const double SEARCH_MARGIN_M = 1.0;

        /// <summary>Times the search range can double. A very large import or export can put the field far from the ground.</summary>
        private const int MAX_WIDENINGS = 24;

        /// <summary>Halvings of the search range. It leaves far less than a millimetre.</summary>
        private const int HALVINGS = 60;

        /// <summary>Range of heights that is small enough to stop at, in metres.</summary>
        private const double HEIGHT_TOLERANCE_M = 1e-7;

        private readonly RidgeGeometry _Line;
        private readonly DesignParameters _Design;
        private readonly DesignArea _AreaA;
        private readonly DesignArea _AreaB;
        private readonly double _HalfWidthM;
        private readonly double _Along;
        private readonly double _AwayA;
        private readonly double _AwayB;

        /// <summary>
        /// Prepares the surface.
        /// </summary>
        /// <param name="Design">Design settings with a ridge.</param>
        /// <exception cref="InvalidOperationException">There is no ridge, or the areas do not meet along it.</exception>
        public RidgeSurface
            (
            DesignParameters Design
            )
        {
            if (Design.Ridge == null || Design.AreaB == null)
                throw new InvalidOperationException("The design has no ridge.");

            _Design = Design;
            _Line = new RidgeGeometry(Design.Ridge.Ends);
            _AreaA = Design.ToAreaA();
            _AreaB = Design.AreaB;
            // The banks beside a pipeline make up for any difference in height, so its areas do not have to meet.
            if (!Design.Ridge.IsPipeline && Math.Abs(_Line.MismatchPercent(_AreaA, _AreaB)) > RidgeGeometry.MATCH_TOLERANCE_PERCENT)
                throw new InvalidOperationException("Area A and Area B do not have the same grade along the ridge, so they cannot meet at one elevation.");

            (double AlongA, _AwayA) = _Line.Resolve(_AreaA, IsAreaA: true);
            (double AlongB, _AwayB) = _Line.Resolve(_AreaB, IsAreaA: false);
            // Rounding in the settings leaves the smallest of differences. One grade for both areas closes it.
            _Along = (AlongA + AlongB) * 0.5;
            _HalfWidthM = Math.Max(0.0, Design.Ridge.WidthM) * 0.5;
        }

        /// <summary>
        /// Tells which area a place is in.
        /// </summary>
        /// <param name="EastingM">Easting in metres.</param>
        /// <param name="NorthingM">Northing in metres.</param>
        /// <returns>True in area A.</returns>
        public bool IsInAreaA
            (
            double EastingM,
            double NorthingM
            )
        {
            return _Line.Measure(EastingM, NorthingM).AwayM >= 0.0;
        }

        /// <summary>
        /// Finds how high the surface is above the reference place on the ridge.
        /// </summary>
        /// <param name="EastingM">Easting in metres.</param>
        /// <param name="NorthingM">Northing in metres.</param>
        /// <returns>Metres, negative below it.</returns>
        public double ShapeM
            (
            double EastingM,
            double NorthingM
            )
        {
            (double AlongM, double AwayM) = _Line.Measure(EastingM, NorthingM);
            double PastTopM = Math.Max(0.0, Math.Abs(AwayM) - _HalfWidthM);
            return (_Along * AlongM) + (PastTopM * (AwayM >= 0.0 ? _AwayA : _AwayB));
        }

        /// <summary>
        /// Solves the proposed height of each cell.
        /// </summary>
        /// <param name="Ground">Easting, northing and existing height of each cell in metres.</param>
        /// <param name="CellAreaM2">Area of a cell in square metres.</param>
        /// <returns>Proposed heights in metres, in the order of the ground.</returns>
        /// <exception cref="InvalidOperationException">There is no ground, or no height balances it.</exception>
        public double[] SolveTargetsM
            (
            IReadOnlyList<(double EastingM, double NorthingM, double ExistingM)> Ground,
            double CellAreaM2
            )
        {
            if (_Design.Ridge!.IsPipeline)
                return new PipelineRidgeSolver(_Design, Ground, CellAreaM2).Solve();

            double HeightM = SolveHeightM(Ground, CellAreaM2);
            return Ground.Select(Cell => HeightM + ShapeM(Cell.EastingM, Cell.NorthingM)).ToArray();
        }

        /// <summary>
        /// Finds the ridge height that balances the earthwork of the whole field.
        /// Each area counts its own fill at its own cut to fill ratio, and dirt can cross the ridge.
        /// </summary>
        /// <param name="Ground">Easting, northing and existing height of each cell in metres.</param>
        /// <param name="CellAreaM2">Area of a cell in square metres.</param>
        /// <returns>Height to add to <see cref="ShapeM"/>.</returns>
        /// <exception cref="InvalidOperationException">There is no ground, or no height balances it.</exception>
        public double SolveHeightM
            (
            IReadOnlyList<(double EastingM, double NorthingM, double ExistingM)> Ground,
            double CellAreaM2
            )
        {
            if (Ground.Count == 0)
                throw new InvalidOperationException("No valid bins available for cut/fill ratio solve.");

            // The height that would leave each cell alone. Cells above the ridge height are cut and the others are filled.
            double[] LevelsM = new double[Ground.Count];
            double[] Ratios = new double[Ground.Count];
            for (int Cell = 0; Cell < Ground.Count; Cell++)
            {
                (double EastingM, double NorthingM, double ExistingM) = Ground[Cell];
                LevelsM[Cell] = ExistingM - ShapeM(EastingM, NorthingM);
                Ratios[Cell] = RatioOf(IsInAreaA(EastingM, NorthingM) ? _AreaA : _AreaB);
            }

            double BroughtInM3 = (_AreaA.ImportToFieldCy + _AreaB.ImportToFieldCy - _AreaA.ExportFromFieldCy - _AreaB.ExportFromFieldCy) /
                FieldConstants.CUBIC_YARDS_PER_CUBIC_METER;

            // Dirt left over with the ridge at a height. A higher ridge always leaves less.
            double LeftOverM3
                (
                double HeightM
                )
            {
                double SumM = 0.0;
                for (int Cell = 0; Cell < LevelsM.Length; Cell++)
                {
                    double CutM = LevelsM[Cell] - HeightM;
                    SumM += CutM >= 0.0 ? CutM : CutM * Ratios[Cell];
                }

                return (SumM * CellAreaM2) + BroughtInM3;
            }

            double LowM = LevelsM.Min() - SEARCH_MARGIN_M;
            double HighM = LevelsM.Max() + SEARCH_MARGIN_M;
            double StepM = HighM - LowM;
            for (int Widening = 0; LeftOverM3(LowM) < 0.0 || LeftOverM3(HighM) > 0.0; Widening++)
            {
                if (Widening == MAX_WIDENINGS)
                    throw new InvalidOperationException("No ridge height balances the cut and fill. Try other slopes, or less import or export.");

                LowM -= StepM;
                HighM += StepM;
                StepM *= 2.0;
            }

            for (int Halving = 0; Halving < HALVINGS && HighM - LowM > HEIGHT_TOLERANCE_M; Halving++)
            {
                double MiddleM = (LowM + HighM) * 0.5;
                if (LeftOverM3(MiddleM) > 0.0)
                    LowM = MiddleM;
                else
                    HighM = MiddleM;
            }

            return (LowM + HighM) * 0.5;
        }

        /// <summary>
        /// Finds the highest fill on the top of the ridge. Over a pipeline there can be a limit to it.
        /// </summary>
        /// <param name="Grid">Calculated design.</param>
        /// <returns>Metres, zero when there is none.</returns>
        public double HighestFillOnTopM
            (
            DesignGrid Grid
            )
        {
            double HighestM = 0.0;
            foreach (GridBinData Bin in Grid.Bins)
            {
                if (!Bin.Valid || Bin.ExistingM == FieldConstants.BIN_NO_DATA_SENTINEL)
                    continue;

                double AwayM = _Line.Measure(
                    Grid.OriginEastingM + ((Bin.X + FieldConstants.BIN_CENTER_OFFSET) * Grid.BinSizeM),
                    Grid.OriginNorthingM + ((Bin.Y + FieldConstants.BIN_CENTER_OFFSET) * Grid.BinSizeM)).AwayM;
                if (Math.Abs(AwayM) <= _HalfWidthM)
                    HighestM = Math.Max(HighestM, Bin.ProposedM - Bin.ExistingM);
            }

            return HighestM;
        }

        /// <summary>
        /// Adds up the cut and fill on each side of the ridge.
        /// </summary>
        /// <param name="Grid">Calculated design.</param>
        /// <returns>Cubic metres of cut and fill in each area.</returns>
        public (double CutAM3, double FillAM3, double CutBM3, double FillBM3) MeasureAreas
            (
            DesignGrid Grid
            )
        {
            double CellAreaM2 = Grid.BinSizeM * Grid.BinSizeM;
            double[] CutM3 = new double[2];
            double[] FillM3 = new double[2];
            foreach (GridBinData Bin in Grid.Bins)
            {
                if (!Bin.Valid || Bin.ExistingM == FieldConstants.BIN_NO_DATA_SENTINEL)
                    continue;

                int Side = IsInAreaA(
                    Grid.OriginEastingM + ((Bin.X + FieldConstants.BIN_CENTER_OFFSET) * Grid.BinSizeM),
                    Grid.OriginNorthingM + ((Bin.Y + FieldConstants.BIN_CENTER_OFFSET) * Grid.BinSizeM)) ? 0 : 1;
                double CutM = Bin.ExistingM - Bin.ProposedM;
                CutM3[Side] += Math.Max(0.0, CutM) * CellAreaM2;
                FillM3[Side] += Math.Max(0.0, -CutM) * CellAreaM2;
            }

            return (CutM3[0], FillM3[0], CutM3[1], FillM3[1]);
        }

        /// <summary>
        /// Finds the one cut to fill ratio that stands for both areas. The haul plan works the whole field with a single ratio.
        /// </summary>
        /// <param name="Grid">Calculated design.</param>
        /// <returns>Ratio of the areas, weighted by the fill in each.</returns>
        public double FieldCutFillRatio
            (
            DesignGrid Grid
            )
        {
            double RatioA = RatioOf(_AreaA);
            double RatioB = RatioOf(_AreaB);
            if (_Design.UseExistingTopology || RatioA == RatioB)
                return RatioA;

            (_, double FillA, _, double FillB) = MeasureAreas(Grid);
            return FillA + FillB > 0.0 ? ((RatioA * FillA) + (RatioB * FillB)) / (FillA + FillB) : RatioA;
        }

        /// <summary>
        /// Reads the cut to fill ratio of an area.
        /// </summary>
        /// <param name="Area">Settings of the area.</param>
        /// <returns>The ratio, or the standard one when it is not set.</returns>
        static internal double RatioOf
            (
            DesignArea Area
            )
        {
            return Area.CutFillRatio > 0.0 ? Area.CutFillRatio : FieldConstants.CUT_FILL_RATIO;
        }
    }
}
