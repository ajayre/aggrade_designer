using AgGradeDesigner.Core.Export.CutSheet;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Units;

namespace AgGradeDesigner.Core.Design
{
    /// <summary>
    /// Dirt that the areas beside a pipeline ridge are short of. It happens when the banks take up so much of an area that too little is left to cut.
    /// </summary>
    public sealed class PipelineShortage
    {
        /// <summary>Smallest shortage that is reported, in cubic yards. Less than this is only rounding.</summary>
        private const double SMALLEST_CY = 1.0;

        private PipelineShortage
            (
            double AreaACy,
            double AreaBCy
            )
        {
            this.AreaACy = AreaACy;
            this.AreaBCy = AreaBCy;
        }

        /// <summary>Import that is missing in area A, in cubic yards. Zero when it balances.</summary>
        public double AreaACy { get; }

        /// <summary>Import that is missing in area B, in cubic yards. Zero when it balances.</summary>
        public double AreaBCy { get; }

        /// <summary>
        /// Measures the shortage of a calculated design.
        /// </summary>
        /// <param name="Design">Settings the design was calculated from.</param>
        /// <param name="Grid">Calculated design.</param>
        /// <returns>The shortage, or null when both areas balance or the ridge does not cover a pipeline.</returns>
        static public PipelineShortage? Find
            (
            DesignParameters Design,
            DesignGrid Grid
            )
        {
            if (!Design.HasRidge || !Design.Ridge!.IsPipeline || Design.UseExistingTopology)
                return null;

            (double CutA, double FillA, double CutB, double FillB) = new RidgeSurface(Design).MeasureAreas(Grid);
            double ShortA = MissingCy(Design.ToAreaA(), CutA, FillA);
            double ShortB = MissingCy(Design.AreaB!, CutB, FillB);
            return ShortA > 0.0 || ShortB > 0.0 ? new PipelineShortage(ShortA, ShortB) : null;
        }

        /// <summary>
        /// Explains the shortage and what would balance the areas.
        /// </summary>
        /// <param name="System">Shown units.</param>
        /// <returns>Text for the Design panel.</returns>
        public string Describe
            (
            DisplayUnitSystem System
            )
        {
            List<string> Parts = new List<string>();
            if (AreaACy > 0.0)
                Parts.Add("Area A is short " + FormatVolume(AreaACy, System));
            if (AreaBCy > 0.0)
                Parts.Add("Area B is short " + FormatVolume(AreaBCy, System));
            return string.Join(" and ", Parts) + " to cover the pipeline and build the banks. Import that much more, or make the bank slope steeper.";
        }

        /// <summary>
        /// Finds the import an area is missing.
        /// </summary>
        /// <param name="Area">Settings of the area.</param>
        /// <param name="CutM3">Cut in cubic metres.</param>
        /// <param name="FillM3">Fill in cubic metres.</param>
        /// <returns>Cubic yards, or zero when the area balances.</returns>
        static private double MissingCy
            (
            DesignArea Area,
            double CutM3,
            double FillM3
            )
        {
            double MissingCy = (((FillM3 * RidgeSurface.RatioOf(Area)) - CutM3) * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER) -
                Area.ImportToFieldCy + Area.ExportFromFieldCy;
            return MissingCy >= SMALLEST_CY ? MissingCy : 0.0;
        }

        /// <summary>
        /// Writes a volume, rounded up so the area balances when it is imported.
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
            return CutSheetUnits.Format(Math.Ceiling(DisplayUnitFormatter.CubicYardsToDisplayVolume(VolumeCy, System)), "N0") +
                (System == DisplayUnitSystem.Metric ? " m³" : " CY");
        }
    }
}
