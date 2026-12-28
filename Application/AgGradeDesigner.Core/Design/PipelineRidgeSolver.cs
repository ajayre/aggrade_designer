using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Design
{
    /// <summary>
    /// Proposed surface of a field with a ridge over a pipeline. The top of the ridge follows the ground and is never below it.
    /// Each area is a plane of its own that balances its own dirt, and a bank joins it to the ridge where the ridge is higher.
    /// Where an area is higher than the ground over the pipeline, the ridge rises to meet it.
    /// </summary>
    public sealed class PipelineRidgeSolver
    {
        /// <summary>Distance between the places along the ridge that set its height, in metres. The top is straight in between. It is 25 feet.</summary>
        private const double NODE_SPACING_M = 25.0 * FieldConstants.METERS_PER_FOOT;

        /// <summary>Steepest grade of the ridge top where it follows the ground, in metres per metre.</summary>
        private const double MAX_TOP_GRADE = 0.05;

        /// <summary>First step of the search for the height of an area, in metres.</summary>
        private const double FIRST_STEP_M = 1.0;

        /// <summary>First step of the search once the area has been solved before, in metres.</summary>
        private const double LATER_STEP_M = 0.01;

        /// <summary>Space in metres below the lowest height that changes an area.</summary>
        private const double FLOOR_MARGIN_M = 10.0;

        /// <summary>Range of heights that is small enough to stop at, in metres.</summary>
        private const double HEIGHT_TOLERANCE_M = 1e-7;

        /// <summary>Times the search range can double upwards.</summary>
        private const int MAX_WIDENINGS = 40;

        /// <summary>Times both areas are solved in turn. They only affect each other through the top of the ridge, so a few are enough.</summary>
        private const int MAX_ROUNDS = 30;

        /// <summary>One area with its cells.</summary>
        private sealed class Side
        {
            /// <summary>Settings of the area.</summary>
            public required DesignArea Area { get; init; }

            /// <summary>Rise along the ridge in metres per metre.</summary>
            public required double Along { get; init; }

            /// <summary>Rise away from the ridge in metres per metre.</summary>
            public required double Away { get; init; }

            /// <summary>Cells of the area.</summary>
            public List<Cell> Cells { get; } = new List<Cell>();

            /// <summary>Height of the plane beside the ridge at the start of the measurements along it, in metres.</summary>
            public double HeightM { get; set; }

            /// <summary>Height at which the banks cover the whole area, so a lower one changes nothing.</summary>
            public double FloorM { get; set; }
        }

        /// <summary>
        /// One grid cell.
        /// </summary>
        /// <param name="Index">Place in the list of ground cells.</param>
        /// <param name="AlongM">Metres along the ridge.</param>
        /// <param name="PastTopM">Metres past the edge of the ridge top, zero on it.</param>
        /// <param name="ExistingM">Height of the ground.</param>
        /// <param name="TopM">Height of the ridge beside the cell where it follows the ground.</param>
        /// <param name="BankM">Fall of the bank from the ridge to the cell.</param>
        /// <param name="IsWorked">Whether the cell counts in the balance.</param>
        private readonly record struct Cell(int Index, double AlongM, double PastTopM, double ExistingM, double TopM, double BankM, bool IsWorked);

        private readonly Side _A;
        private readonly Side _B;
        private readonly double _CellAreaM2;
        private readonly int _Count;

        /// <summary>
        /// Prepares the solve.
        /// </summary>
        /// <param name="Design">Design settings with a pipeline ridge.</param>
        /// <param name="Ground">Easting, northing and existing height of each cell in metres.</param>
        /// <param name="CellAreaM2">Area of a cell in square metres.</param>
        /// <param name="Worked">Whether each cell counts in the balance, or null when all of them do.</param>
        /// <exception cref="InvalidOperationException">There is no ground.</exception>
        public PipelineRidgeSolver
            (
            DesignParameters Design,
            IReadOnlyList<(double EastingM, double NorthingM, double ExistingM)> Ground,
            double CellAreaM2,
            IReadOnlyList<bool>? Worked = null
            )
        {
            if (Ground.Count == 0)
                throw new InvalidOperationException("No valid bins available for cut/fill ratio solve.");

            RidgeGeometry Line = new RidgeGeometry(Design.Ridge!.Ends);
            _CellAreaM2 = CellAreaM2;
            _Count = Ground.Count;
            _A = MakeSide(Line, Design.ToAreaA(), IsAreaA: true);
            _B = MakeSide(Line, Design.AreaB!, IsAreaA: false);

            double HalfWidthM = Math.Max(0.0, Design.Ridge.WidthM) * 0.5;
            double ReachM = Line.CellReachM(Math.Sqrt(CellAreaM2));
            double BankRun = Math.Max(DesignRidge.MIN_BANK_RUN, Design.Ridge.BankRun);
            (double AlongM, double AwayM)[] Places = Ground.Select(Place => Line.Measure(Place.EastingM, Place.NorthingM)).ToArray();
            double StartM = Places.Min(Place => Place.AlongM);
            double[] NodesM = FindTop(Ground, Places, StartM, HalfWidthM + ReachM);
            for (int Index = 0; Index < Places.Length; Index++)
            {
                (double AlongM, double AwayM) = Places[Index];
                double PastTopM = Math.Max(0.0, Math.Abs(AwayM) - HalfWidthM);
                // A cell that is partly over the pipeline is kept as high as the top, so the bank starts beside it.
                (AwayM >= 0.0 ? _A : _B).Cells.Add(new Cell(
                    Index,
                    AlongM,
                    PastTopM,
                    Ground[Index].ExistingM,
                    TopAt(NodesM, AlongM - StartM),
                    Math.Max(0.0, PastTopM - ReachM) / BankRun,
                    Worked == null || Worked[Index]));
            }

            foreach (Side Area in new[] { _A, _B })
                SetLimits(Area);
        }

        /// <summary>
        /// Balances both areas.
        /// </summary>
        /// <returns>Proposed height of each cell in metres, in the order of the ground.</returns>
        public double[] Solve
            (
            )
        {
            // A higher area lifts the ridge, and the other area pays for its half of that. So they are solved in turn until they settle.
            for (int Round = 0; Round < MAX_ROUNDS; Round++)
            {
                double MovedM = Math.Max(Balance(_A, _B, Round == 0), Balance(_B, _A, Round == 0));
                if (MovedM <= HEIGHT_TOLERANCE_M)
                    break;
            }

            double[] TargetsM = new double[_Count];
            foreach ((Side Area, Side Other) in new[] { (_A, _B), (_B, _A) })
            {
                foreach (Cell Place in Area.Cells)
                    TargetsM[Place.Index] = ProposedM(Place, Area, Area.HeightM, Other);
            }

            return TargetsM;
        }

        /// <summary>
        /// Collects the slopes of an area.
        /// </summary>
        /// <param name="Line">Ridge line.</param>
        /// <param name="Area">Settings of the area.</param>
        /// <param name="IsAreaA">True for area A.</param>
        /// <returns>Area without cells.</returns>
        static private Side MakeSide
            (
            RidgeGeometry Line,
            DesignArea Area,
            bool IsAreaA
            )
        {
            (double Along, double Away) = Line.Resolve(Area, IsAreaA);
            return new Side { Area = Area, Along = Along, Away = Away };
        }

        /// <summary>
        /// Finds how high the ridge has to be along the pipeline so it is nowhere below the ground.
        /// </summary>
        /// <param name="Ground">Cells of the field.</param>
        /// <param name="Places">Distance of each cell along and away from the ridge line.</param>
        /// <param name="StartM">Smallest distance along the ridge.</param>
        /// <param name="ProtectedM">Distance from the ridge line within which nothing may be cut.</param>
        /// <returns>Height at each node in metres. Negative infinity everywhere when the ridge does not touch the field.</returns>
        static private double[] FindTop
            (
            IReadOnlyList<(double EastingM, double NorthingM, double ExistingM)> Ground,
            (double AlongM, double AwayM)[] Places,
            double StartM,
            double ProtectedM
            )
        {
            double[] NodesM = new double[(int)((Places.Max(Place => Place.AlongM) - StartM) / NODE_SPACING_M) + 2];
            Array.Fill(NodesM, double.NegativeInfinity);
            for (int Index = 0; Index < Places.Length; Index++)
            {
                if (Math.Abs(Places[Index].AwayM) >= ProtectedM)
                    continue;

                // Both ends of the straight piece are at least as high as the ground, so everything between them is too.
                int Node = (int)((Places[Index].AlongM - StartM) / NODE_SPACING_M);
                NodesM[Node] = Math.Max(NodesM[Node], Ground[Index].ExistingM);
                NodesM[Node + 1] = Math.Max(NodesM[Node + 1], Ground[Index].ExistingM);
            }

            // The ridge is raised beside a steep place until it can be driven.
            const double MAX_STEP_M = MAX_TOP_GRADE * NODE_SPACING_M;
            for (int Node = 1; Node < NodesM.Length; Node++)
                NodesM[Node] = Math.Max(NodesM[Node], NodesM[Node - 1] - MAX_STEP_M);
            for (int Node = NodesM.Length - 2; Node >= 0; Node--)
                NodesM[Node] = Math.Max(NodesM[Node], NodesM[Node + 1] - MAX_STEP_M);
            return NodesM;
        }

        /// <summary>
        /// Finds the height of the ridge between two nodes.
        /// </summary>
        /// <param name="NodesM">Height at each node.</param>
        /// <param name="AlongM">Metres from the first node.</param>
        /// <returns>Height in metres.</returns>
        static private double TopAt
            (
            double[] NodesM,
            double AlongM
            )
        {
            int Node = (int)(AlongM / NODE_SPACING_M);
            if (double.IsNegativeInfinity(NodesM[Node]))
                return NodesM[Node];

            double Share = (AlongM / NODE_SPACING_M) - Node;
            return NodesM[Node] + ((NodesM[Node + 1] - NodesM[Node]) * Share);
        }

        /// <summary>
        /// Finds where the search for the height of an area starts, and how low it has to go.
        /// </summary>
        /// <param name="Area">Area with its cells.</param>
        static private void SetLimits
            (
            Side Area
            )
        {
            double LowestM = double.PositiveInfinity;
            double SumM = 0.0;
            foreach (Cell Place in Area.Cells)
            {
                double PlaneM = (Area.Along * Place.AlongM) + (Area.Away * Place.PastTopM);
                SumM += Place.ExistingM - PlaneM;
                LowestM = Math.Min(LowestM, Place.ExistingM - PlaneM);
                if (double.IsFinite(Place.TopM))
                    LowestM = Math.Min(LowestM, Place.TopM - Place.BankM - PlaneM);
            }

            Area.HeightM = Area.Cells.Count > 0 ? SumM / Area.Cells.Count : double.NegativeInfinity;
            Area.FloorM = LowestM - FLOOR_MARGIN_M;
        }

        /// <summary>
        /// Finds the proposed height of a cell.
        /// </summary>
        /// <param name="Place">Cell.</param>
        /// <param name="Area">Area of the cell.</param>
        /// <param name="HeightM">Height of that area.</param>
        /// <param name="Other">Area on the other side.</param>
        /// <returns>Height in metres.</returns>
        static private double ProposedM
            (
            in Cell Place,
            Side Area,
            double HeightM,
            Side Other
            )
        {
            double EdgeM = HeightM + (Area.Along * Place.AlongM);
            double RidgeM = Math.Max(Place.TopM, Math.Max(EdgeM, Other.HeightM + (Other.Along * Place.AlongM)));
            return Math.Max(EdgeM + (Area.Away * Place.PastTopM), RidgeM - Place.BankM);
        }

        /// <summary>
        /// Finds the height of an area that balances its own earthwork while the other area stays where it is.
        /// When no height does, the area goes as low as it can and stays short of dirt.
        /// </summary>
        /// <param name="Area">Area to solve.</param>
        /// <param name="Other">Area on the other side.</param>
        /// <param name="IsFirst">True the first time, when the height is still far off.</param>
        /// <returns>How far the height moved in metres.</returns>
        private double Balance
            (
            Side Area,
            Side Other,
            bool IsFirst
            )
        {
            if (Area.Cells.Count == 0)
                return 0.0;

            double Ratio = RidgeSurface.RatioOf(Area.Area);
            double BroughtInM3 = (Area.Area.ImportToFieldCy - Area.Area.ExportFromFieldCy) / FieldConstants.CUBIC_YARDS_PER_CUBIC_METER;

            // Dirt left over with the area at a height. A higher area never leaves more.
            double LeftOverM3
                (
                double HeightM
                )
            {
                double SumM = 0.0;
                foreach (Cell Place in Area.Cells)
                {
                    if (!Place.IsWorked)
                        continue;

                    double CutM = Place.ExistingM - ProposedM(Place, Area, HeightM, Other);
                    SumM += CutM >= 0.0 ? CutM : CutM * Ratio;
                }

                return (SumM * _CellAreaM2) + BroughtInM3;
            }

            double BeforeM = Area.HeightM;
            double StepM = IsFirst ? FIRST_STEP_M : LATER_STEP_M;
            double LowM = BeforeM;
            double HighM = BeforeM;
            if (LeftOverM3(BeforeM) >= 0.0)
            {
                for (int Widening = 0; LeftOverM3(HighM) > 0.0; Widening++)
                {
                    if (Widening == MAX_WIDENINGS)
                        throw new InvalidOperationException("No height balances the cut and fill. Try other slopes, or less import.");

                    LowM = HighM;
                    HighM += StepM;
                    StepM *= 2.0;
                }
            }
            else
            {
                while (LeftOverM3(LowM) < 0.0)
                {
                    if (LowM <= Area.FloorM)
                    {
                        Area.HeightM = Area.FloorM;
                        return Math.Abs(Area.HeightM - BeforeM);
                    }

                    HighM = LowM;
                    LowM = Math.Max(Area.FloorM, LowM - StepM);
                    StepM *= 2.0;
                }
            }

            while (HighM - LowM > HEIGHT_TOLERANCE_M)
            {
                double MiddleM = (LowM + HighM) * 0.5;
                if (LeftOverM3(MiddleM) > 0.0)
                    LowM = MiddleM;
                else
                    HighM = MiddleM;
            }

            Area.HeightM = (LowM + HighM) * 0.5;
            return Math.Abs(Area.HeightM - BeforeM);
        }
    }
}
