using SkiaSharp;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// One colour on a cut sheet map, with the ground it covers.
    /// </summary>
    public sealed class CutSheetBand
    {
        /// <summary>Lowest value in metres, or minus infinity.</summary>
        public double LowM { get; init; }

        /// <summary>Highest value in metres, or infinity.</summary>
        public double HighM { get; init; }

        /// <summary>Text for the legend.</summary>
        public string Label { get; init; } = string.Empty;

        /// <summary>Fill colour.</summary>
        public SKColor Color { get; init; }

        /// <summary>Area in square metres.</summary>
        public double AreaM2 { get; set; }

        /// <summary>Cut in cubic metres.</summary>
        public double CutM3 { get; set; }

        /// <summary>Fill in cubic metres.</summary>
        public double FillM3 { get; set; }

        /// <summary>
        /// Finds the band a value is in.
        /// </summary>
        /// <param name="Bands">Bands from low to high.</param>
        /// <param name="ValueM">Value in metres.</param>
        /// <returns>Position in the list.</returns>
        static public int Find
            (
            IReadOnlyList<CutSheetBand> Bands,
            double ValueM
            )
        {
            for (int Index = 0; Index < Bands.Count - 1; Index++)
            {
                if (ValueM < Bands[Index].HighM)
                    return Index;
            }

            return Bands.Count - 1;
        }
    }
}
