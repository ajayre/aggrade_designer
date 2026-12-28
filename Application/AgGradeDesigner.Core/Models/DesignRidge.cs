using AgGradeDesigner.Core.Slices;

namespace AgGradeDesigner.Core.Models
{
    /// <summary>
    /// A straight ridge right across the field. The ground falls away from it on both sides.
    /// Area A is to the left of the way the line runs, and area B is to the right.
    /// </summary>
    /// <param name="Ends">Where the ridge starts and ends.</param>
    /// <param name="WidthM">Width of the flat top in metres. The ridge line is in the middle of it.</param>
    /// <param name="IsPipeline">True when the ridge covers a pipeline, so nothing may be cut anywhere under its top. The top follows the ground then.</param>
    /// <param name="BankRun">Distance a bank beside a pipeline ridge needs to fall by one, so 10 is a 10:1 bank.</param>
    public sealed record DesignRidge(SliceEnds Ends, double WidthM, bool IsPipeline = false, double BankRun = DesignRidge.DEFAULT_BANK_RUN)
    {
        /// <summary>Slope of the banks beside a new pipeline ridge, as distance for a fall of one.</summary>
        public const double DEFAULT_BANK_RUN = 10.0;

        /// <summary>Steepest bank that can be asked for, as distance for a fall of one.</summary>
        public const double MIN_BANK_RUN = 1.0;

        /// <summary>Width of the flat top of a new ridge in metres. It is 10 feet.</summary>
        public const double DEFAULT_WIDTH_M = 10.0 * FieldConstants.METERS_PER_FOOT;
    }

    /// <summary>
    /// Design settings of the part of the field on one side of a ridge.
    /// </summary>
    /// <param name="MainSlopeDirectionDeg">Main slope direction in degrees clockwise from north.</param>
    /// <param name="MainSlopePercent">Main slope grade in percent.</param>
    /// <param name="CrossSlopePercent">Cross slope grade in percent. A positive one falls to the left of the main slope.</param>
    /// <param name="CutFillRatio">Target cut volume divided by fill volume.</param>
    /// <param name="ImportToFieldCy">Material brought in, in cubic yards.</param>
    /// <param name="ExportFromFieldCy">Material taken away, in cubic yards.</param>
    public sealed record DesignArea(
        double MainSlopeDirectionDeg,
        double MainSlopePercent,
        double CrossSlopePercent,
        double CutFillRatio,
        double ImportToFieldCy,
        double ExportFromFieldCy);
}
