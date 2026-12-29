using AgGradeDesigner.Core.Ai.SurfaceTools;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Design
{
    /// <summary>
    /// Balances a calculated design over the ground the scraper can work. Dirt inside an exclusion, or where there is
    /// no room to drive, never moves, so a design that counts on it comes out short.
    /// </summary>
    public static class DesignBalancer
    {
        /// <summary>Largest difference in height that still counts as the design that was calculated, in metres.</summary>
        private const double SAME_DESIGN_M = 1e-4;

        /// <summary>
        /// Moves a design up or down until the cut the scraper can reach makes the fill it can reach. The slopes stay the same.
        /// </summary>
        /// <param name="Grid">Calculated design. It is not changed.</param>
        /// <param name="Design">Settings it was calculated from.</param>
        /// <param name="FindReach">Tells for each place, in project metres, whether the scraper can work it.</param>
        /// <returns>The balanced design. One that copies the existing ground comes back as it is.</returns>
        static public DesignGrid Balance
            (
            DesignGrid Grid,
            DesignParameters Design,
            Func<IReadOnlyList<(double X, double Y)>, bool[]> FindReach
            )
        {
            if (Design.UseExistingTopology)
                return Grid;

            DesignGrid Balanced = DesignGridCloner.Clone(Grid);
            List<GridBinData> Bins = GroundBins(Balanced);
            if (Bins.Count == 0)
                return Grid;

            List<(double EastingM, double NorthingM, double ExistingM)> Ground = Places(Balanced, Bins);
            bool[] Worked = FindReach(Ground.Select(Place => (Place.EastingM, Place.NorthingM)).ToList());
            // A field too small to turn round in still gets a design.
            if (!Worked.Contains(true))
                Array.Fill(Worked, true);

            double[] TargetsM = Solve(Balanced, Design, Ground, Worked);
            for (int Index = 0; Index < Bins.Count; Index++)
            {
                Bins[Index].ProposedM = TargetsM[Index];
                Bins[Index].IsUnworked = !Worked[Index];
            }

            if (Design.HasRidge)
            {
                DesignPlaneFitter.ApplyToGrid(Balanced);
                return Balanced;
            }

            Balanced.PlaneC = TargetsM[0] - PlaneShapeM(Balanced, Design, Ground[0].EastingM, Ground[0].NorthingM);
            (Balanced.TotalCutCy, Balanced.TotalFillCy) = DesignPlaneFitter.ComputeCutFillVolumes(Balanced);
            return Balanced;
        }

        /// <summary>
        /// Checks that a design is still the one its settings give. An imported design has a shape of its own, and an edited one
        /// has changes that calculating it again would throw away.
        /// </summary>
        /// <param name="Grid">Design.</param>
        /// <param name="Design">Its settings.</param>
        /// <returns>True when it can be balanced again without losing anything.</returns>
        static public bool IsAsCalculated
            (
            DesignGrid Grid,
            DesignParameters Design
            )
        {
            List<GridBinData> Bins = GroundBins(Grid);
            if (Design.UseExistingTopology || Bins.Count == 0)
                return false;

            List<(double EastingM, double NorthingM, double ExistingM)> Ground = Places(Grid, Bins);
            double[] ExpectedM = Design.HasRidge
                ? Solve(Grid, Design, Ground, Bins.Select(Bin => !Bin.IsUnworked).ToArray())
                : Ground.Select(Place => PlaneShapeM(Grid, Design, Place.EastingM, Place.NorthingM)).ToArray();
            // A plane may have been calculated at another height, before exclusions counted. Only its shape has to match.
            double ShiftM = Design.HasRidge ? 0.0 : Bins[0].ProposedM - ExpectedM[0];
            return Enumerable.Range(0, Bins.Count).All(Index => Math.Abs(Bins[Index].ProposedM - ExpectedM[Index] - ShiftM) <= SAME_DESIGN_M);
        }

        /// <summary>
        /// Solves the proposed height of each place.
        /// </summary>
        /// <param name="Grid">Design grid.</param>
        /// <param name="Design">Settings.</param>
        /// <param name="Ground">Easting, northing and existing height of each place in metres.</param>
        /// <param name="Worked">Whether each place counts in the balance.</param>
        /// <returns>Heights in metres.</returns>
        static private double[] Solve
            (
            DesignGrid Grid,
            DesignParameters Design,
            IReadOnlyList<(double EastingM, double NorthingM, double ExistingM)> Ground,
            bool[] Worked
            )
        {
            double CellAreaM2 = Grid.BinSizeM * Grid.BinSizeM;
            if (Design.HasRidge)
                return new RidgeSurface(Design).SolveTargetsM(Ground, CellAreaM2, Worked);

            double[] ShapeM = Ground.Select(Place => PlaneShapeM(Grid, Design, Place.EastingM, Place.NorthingM)).ToArray();
            double[] Ratios = new double[Ground.Count];
            Array.Fill(Ratios, RidgeSurface.RatioOf(Design.ToAreaA()));
            double HeightM = HeightSolver.Solve(
                Ground.Select((Place, Index) => Place.ExistingM - ShapeM[Index]).ToArray(),
                Ratios,
                Worked,
                (Design.ImportToFieldCy - Design.ExportFromFieldCy) / FieldConstants.CUBIC_YARDS_PER_CUBIC_METER / CellAreaM2);
            return ShapeM.Select(Shape => Shape + HeightM).ToArray();
        }

        /// <summary>
        /// Finds how high the plane of a design is above its height at the grid origin.
        /// </summary>
        /// <param name="Grid">Design grid.</param>
        /// <param name="Design">Settings with the slopes.</param>
        /// <param name="EastingM">Easting in metres.</param>
        /// <param name="NorthingM">Northing in metres.</param>
        /// <returns>Metres, negative below it.</returns>
        static private double PlaneShapeM
            (
            DesignGrid Grid,
            DesignParameters Design,
            double EastingM,
            double NorthingM
            )
        {
            // The design is calculated with the direction in whole degrees.
            FieldCreator.ComputePlaneSlopes(Design.MainSlopePercent, Design.CrossSlopePercent, (int)Math.Round(Design.MainSlopeDirectionDeg), out double A, out double B);
            return (A * (EastingM - Grid.OriginEastingM)) + (B * (NorthingM - Grid.OriginNorthingM));
        }

        /// <summary>
        /// Lists the bins that have ground.
        /// </summary>
        /// <param name="Grid">Design grid.</param>
        /// <returns>Bins in the order of the grid.</returns>
        static private List<GridBinData> GroundBins
            (
            DesignGrid Grid
            )
        {
            return Grid.Bins.Where(Bin => Bin.Valid && Bin.ExistingM != FieldConstants.BIN_NO_DATA_SENTINEL).ToList();
        }

        /// <summary>
        /// Finds the middle and the existing height of each bin.
        /// </summary>
        /// <param name="Grid">Design grid.</param>
        /// <param name="Bins">Bins with ground.</param>
        /// <returns>Easting, northing and height in metres.</returns>
        static private List<(double EastingM, double NorthingM, double ExistingM)> Places
            (
            DesignGrid Grid,
            List<GridBinData> Bins
            )
        {
            return Bins.Select(Bin => (
                Grid.OriginEastingM + ((Bin.X + FieldConstants.BIN_CENTER_OFFSET) * Grid.BinSizeM),
                Grid.OriginNorthingM + ((Bin.Y + FieldConstants.BIN_CENTER_OFFSET) * Grid.BinSizeM),
                Bin.ExistingM)).ToList();
        }
    }
}
