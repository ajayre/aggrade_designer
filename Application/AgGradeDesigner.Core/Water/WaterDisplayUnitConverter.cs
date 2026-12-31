using System.Globalization;

using AgGradeDesigner.Core.Units;

namespace AgGradeDesigner.Core.Water
{
    /// <summary>
    /// Converts ponding rainfall between canonical millimetres and display units (WATER-SPEC §7.1.6–§7.1.8).
    /// </summary>
    public static class WaterDisplayUnitConverter
    {
        /// <summary>
        /// Converts canonical millimetres to the user's display units.
        /// </summary>
        /// <param name="RainfallMm">Canonical rainfall depth in millimetres.</param>
        /// <param name="System">Active display unit system.</param>
        /// <returns>Millimetres or inches, to two decimals.</returns>
        public static double ToDisplayRainfall
            (
            double RainfallMm,
            DisplayUnitSystem System
            )
        {
            if (System == DisplayUnitSystem.Imperial)
                return ToDisplayRainfallInches(RainfallMm);

            return Math.Round(RainfallMm, 2);
        }

        /// <summary>
        /// Converts rainfall in display units to canonical millimetres.
        /// </summary>
        /// <param name="DisplayValue">Rainfall in display units.</param>
        /// <param name="System">Active display unit system.</param>
        /// <returns>Canonical millimetres.</returns>
        public static double FromDisplayRainfall
            (
            double DisplayValue,
            DisplayUnitSystem System
            )
        {
            return Math.Round(System == DisplayUnitSystem.Imperial ? DisplayValue * WaterConstants.MM_PER_INCH : DisplayValue, 3);
        }

        /// <summary>
        /// Writes rainfall in display units, without needless decimals.
        /// </summary>
        /// <param name="RainfallMm">Canonical rainfall depth in millimetres.</param>
        /// <param name="System">Active display unit system.</param>
        /// <returns>The number, without its unit.</returns>
        public static string FormatRainfall
            (
            double RainfallMm,
            DisplayUnitSystem System
            )
        {
            return ToDisplayRainfall(RainfallMm, System).ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Converts canonical millimetres to an unsigned integer depth in the user's display units.
        /// </summary>
        /// <param name="DepthMm">Canonical pond depth in millimetres.</param>
        /// <param name="System">Active display unit system.</param>
        /// <returns>Whole-number display value in millimetres or inches.</returns>
        public static uint ToDisplayDepth
            (
            uint DepthMm,
            DisplayUnitSystem System
            )
        {
            if (System == DisplayUnitSystem.Imperial)
                return ToDisplayDepthInches(DepthMm);

            return DepthMm;
        }

        /// <summary>
        /// Converts a display-unit pond depth integer to canonical millimetres.
        /// </summary>
        /// <param name="DisplayValue">Whole-number depth in display units.</param>
        /// <param name="System">Active display unit system.</param>
        /// <returns>Canonical millimetres rounded to the nearest whole millimetre.</returns>
        public static uint FromDisplayDepth
            (
            uint DisplayValue,
            DisplayUnitSystem System
            )
        {
            if (System == DisplayUnitSystem.Imperial)
            {
                double Millimetres = DisplayValue * WaterConstants.MM_PER_INCH;
                return (uint)Math.Max(0, Math.Floor(Millimetres + 1e-9));
            }

            return DisplayValue;
        }

        /// <summary>
        /// Returns the unit suffix for ponding rainfall labels.
        /// </summary>
        /// <param name="System">Active display unit system.</param>
        /// <returns><c>mm</c> or <c>in</c>.</returns>
        public static string RainfallUnitSuffix
            (
            DisplayUnitSystem System
            )
        {
            return DepthUnitSuffix(System);
        }

        /// <summary>
        /// Returns the unit suffix for pond depth labels.
        /// </summary>
        /// <param name="System">Active display unit system.</param>
        /// <returns><c>mm</c> or <c>in</c>.</returns>
        public static string DepthUnitSuffix
            (
            DisplayUnitSystem System
            )
        {
            if (System == DisplayUnitSystem.Imperial)
                return "in";

            return "mm";
        }

        /// <summary>
        /// Converts canonical millimetres to inches for imperial display.
        /// </summary>
        /// <param name="RainfallMm">Canonical rainfall depth in millimetres.</param>
        /// <returns>Inches, to two decimals.</returns>
        private static double ToDisplayRainfallInches
            (
            double RainfallMm
            )
        {
            // Whole inches used to be stored as whole millimetres, rounded down: 50 mm is 2 in.
            double Inches = RainfallMm / WaterConstants.MM_PER_INCH;
            double Whole = Math.Round(Inches);
            return Math.Floor(Whole * WaterConstants.MM_PER_INCH) == RainfallMm ? Whole : Math.Round(Inches, 2);
        }

        /// <summary>
        /// Converts canonical millimetres to the nearest whole inch for imperial pond depth display.
        /// </summary>
        /// <param name="DepthMm">Canonical pond depth in millimetres.</param>
        /// <returns>Nearest whole inch value.</returns>
        private static uint ToDisplayDepthInches
            (
            uint DepthMm
            )
        {
            double Inches = DepthMm / WaterConstants.MM_PER_INCH;
            return (uint)Math.Max(0, Math.Round(Inches, MidpointRounding.AwayFromZero));
        }

        /// <summary>
        /// Writes an amount of water in gallons or cubic metres, no finer than anyone can use.
        /// </summary>
        /// <param name="VolumeM3">Water in cubic metres.</param>
        /// <param name="System">Active display unit system.</param>
        /// <returns>Rounded amount with its unit.</returns>
        public static string FormatVolume
            (
            double VolumeM3,
            DisplayUnitSystem System
            )
        {
            bool Imperial = System == DisplayUnitSystem.Imperial;
            double Shown = Imperial ? VolumeM3 * WaterConstants.GALLONS_PER_CUBIC_METRE : VolumeM3;
            double Step = Shown >= 10000.0 ? 1000.0 : Shown >= 1000.0 ? 100.0 : Shown >= 100.0 ? 10.0 : 1.0;
            return (Math.Round(Shown / Step) * Step).ToString("N0", CultureInfo.InvariantCulture) + (Imperial ? " gal" : " m³");
        }

        /// <summary>
        /// Writes how much ground is under water, in acres or hectares.
        /// </summary>
        /// <param name="AreaM2">Ground in square metres.</param>
        /// <param name="System">Active display unit system.</param>
        /// <returns>Rounded area with its unit.</returns>
        public static string FormatArea
            (
            double AreaM2,
            DisplayUnitSystem System
            )
        {
            return System == DisplayUnitSystem.Imperial
                ? (AreaM2 / WaterConstants.SQUARE_METRES_PER_ACRE).ToString("0.0", CultureInfo.InvariantCulture) + " ac"
                : (AreaM2 / WaterConstants.SQUARE_METRES_PER_HECTARE).ToString("0.0", CultureInfo.InvariantCulture) + " ha";
        }

        /// <summary>
        /// Writes how deep a pond is.
        /// </summary>
        /// <param name="DepthM">Depth in metres.</param>
        /// <param name="System">Active display unit system.</param>
        /// <returns>Rounded depth with its unit.</returns>
        public static string FormatDepth
            (
            double DepthM,
            DisplayUnitSystem System
            )
        {
            double Millimetres = DepthM * 1000.0;
            return (System == DisplayUnitSystem.Imperial
                ? (Millimetres / WaterConstants.MM_PER_INCH).ToString("0.0", CultureInfo.InvariantCulture)
                : Millimetres.ToString("0", CultureInfo.InvariantCulture)) + " " + DepthUnitSuffix(System);
        }
    }
}
