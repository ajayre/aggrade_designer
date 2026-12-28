using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Planes the finished haul of a project. The result is worked out again when it is needed, and is not saved.
    /// </summary>
    public static class LandplaneService
    {
        // Roads and pads are built at least this far above the design surface. Rounding is far smaller.
        private const double RAISED_M = 0.025;

        /// <summary>
        /// Tells whether the planing on hand still suits the settings.
        /// </summary>
        /// <param name="Data">Haul plan.</param>
        /// <param name="Settings">Haul settings with the landplane size.</param>
        /// <returns>True when nothing has to be worked out again.</returns>
        public static bool IsCurrent
            (
            HaulData Data,
            HaulSettings Settings
            )
        {
            if (!HasLandplane(Settings))
                return Data.Landplane == null;

            return Data.Landplane != null &&
                Data.Landplane.LengthFt == Settings.LandplaneLengthFt &&
                Data.Landplane.WidthFt == Settings.LandplaneWidthFt;
        }

        /// <summary>
        /// Planes the ground the last haul leaves.
        /// </summary>
        /// <param name="Project">Project with a design and a haul plan.</param>
        /// <param name="Data">Haul plan to plane.</param>
        /// <param name="Settings">Haul settings with the landplane size.</param>
        /// <returns>The planing, or null when the settings have no landplane.</returns>
        public static LandplaneResult? Simulate
            (
            ProjectDocument Project,
            HaulData Data,
            HaulSettings Settings
            )
        {
            if (!HasLandplane(Settings))
                return null;

            return LandplaneSimulator.Run(
                HaulGridLeveling.BuildAfterPasses(Data.Grid, Data.Payload.OrderedPasses),
                FindKeepOff(Data.Grid, Project.DesignGrid, Data.Payload.Pivot, Data.Payload.PlannedObstructions()),
                Settings.LandplaneLengthFt,
                Settings.LandplaneWidthFt,
                (Project.DesignParameters ?? new DesignParameters()).MainSlopeDirectionDeg);
        }

        /// <summary>
        /// Tells whether the settings describe a landplane.
        /// </summary>
        /// <param name="Settings">Haul settings.</param>
        /// <returns>False when either size is zero.</returns>
        private static bool HasLandplane
            (
            HaulSettings Settings
            )
        {
            return Settings.LandplaneLengthFt > 0.0 && Settings.LandplaneWidthFt > 0.0;
        }

        /// <summary>
        /// Finds the roads and well pads, which the haul grades higher than the design surface, the pivot point, and the obstructions.
        /// </summary>
        /// <param name="Grid">Haul grid.</param>
        /// <param name="Design">Design without roads and pads, or null.</param>
        /// <param name="Pivot">Center pivot, or null.</param>
        /// <param name="Obstructions">Areas the haul was planned around.</param>
        /// <returns>True for each cell the landplane lifts over, by row and column.</returns>
        private static bool[,] FindKeepOff
            (
            HaulGrid Grid,
            DesignGrid? Design,
            HaulPivotDto? Pivot,
            ObstructionRings Obstructions
            )
        {
            bool[,] KeepOff = new bool[Grid.Height, Grid.Width];
            UTM.UTMCoordinate Hub = Pivot == null ? default : UTM.FromLatLon(Pivot.Latitude, Pivot.Longitude);
            for (int Row = 0; Row < Grid.Height; Row++)
            {
                for (int Col = 0; Col < Grid.Width; Col++)
                {
                    if (!Grid.Valid[Row, Col])
                        continue;

                    (double X, double Y) = Grid.CellCenterXy(Col, Row);
                    if (Pivot != null)
                    {
                        double Dx = X - Hub.Easting;
                        double Dy = Y - Hub.Northing;
                        KeepOff[Row, Col] = (Dx * Dx) + (Dy * Dy) < Pivot.KeepAwayM * Pivot.KeepAwayM;
                    }

                    KeepOff[Row, Col] |= Obstructions.Contains(X, Y);
                    if (Design == null)
                        continue;

                    int BinX = (int)Math.Floor((X - Design.OriginEastingM) / Design.BinSizeM);
                    int BinY = (int)Math.Floor((Y - Design.OriginNorthingM) / Design.BinSizeM);
                    KeepOff[Row, Col] |= Design.TryGetValidBin(BinX, BinY, out GridBinData Bin) &&
                        Grid.Target[Row, Col] - Bin.ProposedM > RAISED_M;
                }
            }

            return KeepOff;
        }
    }
}
