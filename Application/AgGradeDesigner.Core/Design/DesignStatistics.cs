using AgGradeDesigner.Core.Export.CutSheet;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Units;

namespace AgGradeDesigner.Core.Design
{
    /// <summary>
    /// One line in the design statistics panel.
    /// </summary>
    /// <param name="Name">What it is.</param>
    /// <param name="Value">Value with its unit.</param>
    public sealed record DesignStatisticsRow(string Name, string Value);

    /// <summary>
    /// Totals of a design. They are measured on the same ground as the cut sheet, without roads and well pads.
    /// </summary>
    public sealed class DesignStatistics
    {
        /// <summary>Largest slope that is written as level, in percent.</summary>
        private const double LEVEL_PERCENT = 0.0005;

        /// <summary>Turn to the opposite direction in degrees.</summary>
        private const double OPPOSITE_TURN_DEG = 180.0;

        /// <summary>Line of the panel with the total cut.</summary>
        private const int CUT_ROW = 1;

        /// <summary>Shown when there is no value.</summary>
        private const string NO_VALUE = "–";

        private readonly DesignParameters _Design;

        /// <summary>Cut and fill on each side of the ridge. Only filled in for a design with a ridge.</summary>
        private (double CutA, double FillA, double CutB, double FillB) _AreaVolumesM3;

        private DesignStatistics
            (
            DesignParameters Design
            )
        {
            _Design = Design;
        }

        /// <summary>Dirt the field is short of because of a pipeline under the ridge, or null when it balances.</summary>
        public PipelineShortage? Shortage { get; private set; }

        /// <summary>Highest fill on the ridge top in metres. Only filled in for a ridge over a pipeline.</summary>
        public double PipelineFillM { get; private set; }

        /// <summary>Field area in square metres.</summary>
        public double AreaM2 { get; private set; }

        /// <summary>Cut in cubic metres.</summary>
        public double CutM3 { get; private set; }

        /// <summary>Fill in cubic metres.</summary>
        public double FillM3 { get; private set; }

        /// <summary>Cut in cubic metres that the design was balanced without, because the scraper cannot reach it.</summary>
        public double UnworkedCutM3 { get; private set; }

        /// <summary>Fill in cubic metres that the design was balanced without.</summary>
        public double UnworkedFillM3 { get; private set; }

        /// <summary>Deepest cut in metres.</summary>
        public double MaxCutM { get; private set; }

        /// <summary>Highest fill in metres.</summary>
        public double MaxFillM { get; private set; }

        /// <summary>Whether one slope and direction describe the whole design.</summary>
        public bool IsPlane { get; private set; }

        /// <summary>
        /// Adds up a design.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <returns>Totals, or null when there is no design with ground in it.</returns>
        static public DesignStatistics? Build
            (
            ProjectDocument Project
            )
        {
            if (Project.DesignGrid is not DesignGrid Grid || Project.DesignParameters is not DesignParameters Design ||
                !Grid.Bins.Any(Bin => Bin.Valid && Bin.ExistingM != FieldConstants.BIN_NO_DATA_SENTINEL))
                return null;

            CutSheetSurface Surface = CutSheetSurface.WithoutFeatures(Project);
            DesignStatistics Totals = new DesignStatistics(Design.Clone())
            {
                IsPlane = !Design.HasRidge && DesignPlaneFitter.FitsPlane(Grid)
            };
            if (Design.HasRidge)
            {
                RidgeSurface Ridge = new RidgeSurface(Design);
                Totals._AreaVolumesM3 = Ridge.MeasureAreas(Grid);
                Totals.PipelineFillM = Design.Ridge!.IsPipeline ? Ridge.HighestFillOnTopM(Grid) : 0.0;
                Totals.Shortage = PipelineShortage.Find(Design, Grid);
            }

            // Inside an obstruction there is no cut or fill at all, so only the ground out of reach is counted here.
            double BinM2 = Grid.BinSizeM * Grid.BinSizeM;
            foreach (GridBinData Bin in Grid.Bins)
            {
                if (!Bin.Valid || !Bin.IsUnworked || Bin.ExistingM == FieldConstants.BIN_NO_DATA_SENTINEL || Surface.Obstructions.ContainsBin(Grid, Bin))
                    continue;

                Totals.UnworkedCutM3 += Math.Max(0.0, Bin.ExistingM - Bin.ProposedM) * BinM2;
                Totals.UnworkedFillM3 += Math.Max(0.0, Bin.ProposedM - Bin.ExistingM) * BinM2;
            }

            double CellM2 = Surface.CellM * Surface.CellM;
            for (int Row = 0; Row < Surface.Rows; Row++)
            {
                for (int Col = 0; Col < Surface.Cols; Col++)
                {
                    if (!Surface.Valid[Row, Col])
                        continue;

                    double FillM = Surface.Proposed[Row, Col] - Surface.Existing[Row, Col];
                    Totals.AreaM2 += CellM2;
                    Totals.CutM3 += Math.Max(0.0, -FillM) * CellM2;
                    Totals.FillM3 += Math.Max(0.0, FillM) * CellM2;
                    Totals.MaxCutM = Math.Max(Totals.MaxCutM, -FillM);
                    Totals.MaxFillM = Math.Max(Totals.MaxFillM, FillM);
                }
            }

            return Totals;
        }

        /// <summary>
        /// Writes the totals for the panel.
        /// </summary>
        /// <param name="System">Shown units.</param>
        /// <returns>Lines from top to bottom.</returns>
        public IReadOnlyList<DesignStatisticsRow> ToRows
            (
            DisplayUnitSystem System
            )
        {
            CutSheetUnits Units = new CutSheetUnits(System);
            bool IsMetric = System == DisplayUnitSystem.Metric;
            double WorkedFillM3 = FillM3 - UnworkedFillM3;
            double CutPerArea = Units.ToVolume(CutM3) / Units.ToArea(AreaM2);
            List<DesignStatisticsRow> Rows = new List<DesignStatisticsRow>
            {
                new DesignStatisticsRow("Field area", Units.FormatArea(AreaM2) + " " + (IsMetric ? "ha" : "acres")),
                new DesignStatisticsRow("Total cut", FormatVolume(CutM3 * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER, System)),
                new DesignStatisticsRow("Total fill", FormatVolume(FillM3 * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER, System)),
                new DesignStatisticsRow("Cut to fill", WorkedFillM3 > 0.0 ? CutSheetUnits.Format((CutM3 - UnworkedCutM3) / WorkedFillM3, "F2") : NO_VALUE),
                new DesignStatisticsRow(IsMetric ? "Cut per hectare" : "Cut per acre", CutSheetUnits.Format(CutPerArea, "N0") + (IsMetric ? " m³" : " CY")),
                new DesignStatisticsRow("Deepest cut", Units.FormatHeight(MaxCutM) + " " + Units.Length),
                new DesignStatisticsRow("Highest fill", Units.FormatHeight(MaxFillM) + " " + Units.Length)
            };

            if (UnworkedCutM3 > 0.0)
                Rows.Insert(CUT_ROW + 1, new DesignStatisticsRow("Cut out of reach", FormatVolume(UnworkedCutM3 * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER, System)));

            if (_Design.HasRidge)
            {
                AddRidgeRows(Rows, Units, System);
                return Rows;
            }

            // A design that copies the ground has no slope of its own. The one in its settings was not used.
            if (!_Design.UseExistingTopology)
            {
                Rows.Add(new DesignStatisticsRow(
                    IsPlane ? "Main slope" : "Average slope",
                    FormatSlope(_Design.MainSlopePercent, _Design.MainSlopeDirectionDeg)));
                if (IsPlane && Math.Abs(_Design.CrossSlopePercent) >= LEVEL_PERCENT)
                {
                    Rows.Add(new DesignStatisticsRow(
                        "Cross slope",
                        FormatSlope(_Design.CrossSlopePercent, _Design.MainSlopeDirectionDeg + DesignParameters.CROSS_TURN_DEG)));
                }
            }

            if (_Design.ImportToFieldCy > 0.0)
                Rows.Add(new DesignStatisticsRow("Import to field", FormatVolume(_Design.ImportToFieldCy, System)));
            if (_Design.ExportFromFieldCy > 0.0)
                Rows.Add(new DesignStatisticsRow("Export from field", FormatVolume(_Design.ExportFromFieldCy, System)));
            return Rows;
        }

        /// <summary>
        /// Writes the ridge, and what is done on each side of it.
        /// </summary>
        /// <param name="Rows">Lines of the panel.</param>
        /// <param name="Units">Shown lengths.</param>
        /// <param name="System">Shown units.</param>
        private void AddRidgeRows
            (
            List<DesignStatisticsRow> Rows,
            CutSheetUnits Units,
            DisplayUnitSystem System
            )
        {
            Rows.Add(new DesignStatisticsRow(
                "Ridge",
                CutSheetUnits.Format(new RidgeGeometry(_Design.Ridge!.Ends).AngleDeg, "0.0") + "°, " +
                    Units.FormatHeight(_Design.Ridge.WidthM) + " " + Units.Length + " wide"));
            if (_Design.Ridge.IsPipeline && !_Design.UseExistingTopology)
            {
                Rows.Add(new DesignStatisticsRow("Pipeline", "No cuts under ridge"));
                Rows.Add(new DesignStatisticsRow("Highest fill over pipeline", Units.FormatHeight(PipelineFillM) + " " + Units.Length));
                Rows.Add(new DesignStatisticsRow("Bank slope", CutSheetUnits.Format(_Design.Ridge.BankRun, "0.#") + ":1"));
            }

            if (Shortage != null)
                Rows.Add(new DesignStatisticsRow("Short of dirt", FormatVolume(Shortage.AreaACy + Shortage.AreaBCy, System)));
            foreach ((string Name, DesignArea Area, double CutAreaM3, double FillAreaM3) in new[]
            {
                ("Area A", _Design.ToAreaA(), _AreaVolumesM3.CutA, _AreaVolumesM3.FillA),
                ("Area B", _Design.AreaB!, _AreaVolumesM3.CutB, _AreaVolumesM3.FillB)
            })
            {
                Rows.Add(new DesignStatisticsRow(
                    Name + " cut / fill",
                    FormatVolume(CutAreaM3 * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER, System) + " / " +
                        FormatVolume(FillAreaM3 * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER, System)));
                if (_Design.UseExistingTopology)
                    continue;

                Rows.Add(new DesignStatisticsRow(Name + " main slope", FormatSlope(Area.MainSlopePercent, Area.MainSlopeDirectionDeg)));
                if (Math.Abs(Area.CrossSlopePercent) >= LEVEL_PERCENT)
                    Rows.Add(new DesignStatisticsRow(Name + " cross slope", FormatSlope(Area.CrossSlopePercent, Area.MainSlopeDirectionDeg + DesignParameters.CROSS_TURN_DEG)));
                if (Area.ImportToFieldCy > 0.0)
                    Rows.Add(new DesignStatisticsRow(Name + " import", FormatVolume(Area.ImportToFieldCy, System)));
                if (Area.ExportFromFieldCy > 0.0)
                    Rows.Add(new DesignStatisticsRow(Name + " export", FormatVolume(Area.ExportFromFieldCy, System)));
            }
        }

        /// <summary>
        /// Writes a volume the way the haul panel does.
        /// </summary>
        /// <param name="VolumeCy">Volume in cubic yards.</param>
        /// <param name="System">Shown units.</param>
        /// <returns>Volume with its unit.</returns>
        static private string FormatVolume
            (
            double VolumeCy,
            DisplayUnitSystem System
            )
        {
            return HaulPlanStatistics.FormatBankVolume(VolumeCy, System);
        }

        /// <summary>
        /// Writes a slope with its downhill direction.
        /// </summary>
        /// <param name="Percent">Slope in percent. A negative slope falls the other way.</param>
        /// <param name="HeadingDeg">Downhill direction in degrees clockwise from north.</param>
        /// <returns>Text such as "0.10% to 180° S".</returns>
        static private string FormatSlope
            (
            double Percent,
            double HeadingDeg
            )
        {
            if (Math.Abs(Percent) < LEVEL_PERCENT)
                return "Level";

            return CutSheetUnits.Format(Math.Abs(Percent), "0.00#") + "% to " +
                HaulPlanStatistics.FormatBearing(Percent < 0.0 ? HeadingDeg + OPPOSITE_TURN_DEG : HeadingDeg);
        }
    }
}
