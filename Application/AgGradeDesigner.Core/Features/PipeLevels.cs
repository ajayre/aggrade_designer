using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// Heights to lay the pipe of a final exit at, in metres in the survey's own datum.
    /// </summary>
    /// <param name="FieldM">Finished field where the pipe starts.</param>
    /// <param name="InletM">Bottom of the pipe where it starts.</param>
    /// <param name="OutletM">Bottom of the pipe where it comes out, or null when no road is over it.</param>
    /// <param name="LengthM">Length across the road, or null when no road is over it.</param>
    /// <param name="RoadTopM">Top of the road over the pipe, or null when it is not known.</param>
    public sealed record PipeLevels(double FieldM, double InletM, double? OutletM, double? LengthM, double? RoadTopM)
    {
        /// <summary>Fall of the pipe, 6 in for 100 ft.</summary>
        public const double FALL = 0.005;

        /// <summary>The height at a place is the average this near, in metres. Half a scraper blade.</summary>
        private const double AROUND_M = 1.3;

        /// <summary>Farthest the field boundary can lie outside the surveyed ground, in metres.</summary>
        private const double OUTSIDE_M = 8.0;

        /// <summary>
        /// Works out the heights from the finished field. The bottom of the pipe is the depth of the exit below the field.
        /// </summary>
        /// <param name="Project">Open project.</param>
        /// <param name="Exit">Final exit.</param>
        /// <returns>The heights, or null without a design or away from the field.</returns>
        public static PipeLevels? Find
            (
            ProjectDocument Project,
            FieldExitFeature Exit
            )
        {
            if ((Exit.Path.Count == 0) || (Project.DesignGrid is not DesignGrid Design))
                return null;

            FinalExitPipe Pipe = ExitRoads.PipeOf(Exit, Project.Features.Roads);
            HaulGrid? Finished = Project.ShownFinishedGround;
            double? HeightAt((double X, double Y) At) => Finished != null
                ? Average(Finished.MinX, Finished.MinY, Finished.GridSizeM, At, (Col, Row) =>
                    (Row >= 0) && (Col >= 0) && (Row < Finished.Height) && (Col < Finished.Width) && Finished.Valid[Row, Col] ? Finished.Target[Row, Col] : null)
                : Average(Design.OriginEastingM, Design.OriginNorthingM, Design.BinSizeM, At, (Col, Row) =>
                    Design.TryGetValidBin(Col, Row, out GridBinData Bin) ? Bin.ProposedM : null);

            // The water comes to the lower side.
            (double X, double Y)? Start = null;
            double FieldM = double.PositiveInfinity;
            foreach ((double X, double Y) Mouth in Pipe.Mouths)
            {
                if ((HeightAt(Mouth) is double HeightM) && (HeightM < FieldM))
                {
                    FieldM = HeightM;
                    Start = Mouth;
                }
            }

            if (Start is not (double X, double Y) From)
                return null;

            double InletM = FieldM - Exit.DepthM;
            double HalfM = Math.Sqrt(((From.X - Pipe.Under.X) * (From.X - Pipe.Under.X)) + ((From.Y - Pipe.Under.Y) * (From.Y - Pipe.Under.Y)));
            return HalfM <= 0.0
                ? new PipeLevels(FieldM, InletM, null, null, null)
                : new PipeLevels(FieldM, InletM, InletM - (2.0 * HalfM * FALL), 2.0 * HalfM, Finished == null ? null : HeightAt(Pipe.Under));
        }

        /// <summary>
        /// Averages the heights round a place. When there are none, it takes the nearest one.
        /// </summary>
        private static double? Average
            (
            double West,
            double South,
            double CellM,
            (double X, double Y) At,
            Func<int, int, double?> Height
            )
        {
            double MidCol = ((At.X - West) / CellM) - 0.5;
            double MidRow = ((At.Y - South) / CellM) - 0.5;
            int Reach = (int)Math.Ceiling(OUTSIDE_M / CellM);
            double Sum = 0.0;
            int Count = 0;
            double? Nearest = null;
            double NearestM = OUTSIDE_M;
            for (int Row = (int)MidRow - Reach; Row <= MidRow + Reach; Row++)
            {
                for (int Col = (int)MidCol - Reach; Col <= MidCol + Reach; Col++)
                {
                    double AwayM = Math.Sqrt(((Row - MidRow) * (Row - MidRow)) + ((Col - MidCol) * (Col - MidCol))) * CellM;
                    if ((AwayM > OUTSIDE_M) || (Height(Col, Row) is not double HeightM))
                        continue;

                    if (AwayM <= AROUND_M)
                    {
                        Sum += HeightM;
                        Count++;
                    }

                    if (AwayM < NearestM)
                    {
                        Nearest = HeightM;
                        NearestM = AwayM;
                    }
                }
            }

            return Count > 0 ? Sum / Count : Nearest;
        }
    }
}
