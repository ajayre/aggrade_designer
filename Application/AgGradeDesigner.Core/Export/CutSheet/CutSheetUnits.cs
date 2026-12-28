using System.Globalization;

using AgGradeDesigner.Core.Units;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// Writes the cut sheet's numbers in feet, acres and cubic yards, or in metres, hectares and cubic metres.
    /// </summary>
    public sealed class CutSheetUnits
    {
        /// <summary>Square metres in a hectare.</summary>
        private const double SQUARE_METRES_PER_HECTARE = 10000.0;

        /// <summary>Largest depth that counts as on grade, in feet.</summary>
        private const double ON_GRADE_FT = 0.1;

        /// <summary>Largest depth that counts as on grade, in metres.</summary>
        private const double ON_GRADE_M = 0.03;

        /// <summary>Round steps for depths, contours and elevations. Each is tried in turn, in feet or metres.</summary>
        static private readonly double[] RoundSteps = { 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1.0, 2.0, 5.0, 10.0, 20.0, 50.0 };

        /// <summary>Distances between stakes in feet.</summary>
        static private readonly double[] StakeStepsFt = { 25.0, 50.0, 100.0, 200.0, 300.0, 400.0, 500.0, 1000.0, 2000.0 };

        /// <summary>Distances between stakes in metres.</summary>
        static private readonly double[] StakeStepsM = { 5.0, 10.0, 20.0, 25.0, 50.0, 100.0, 200.0, 500.0 };

        private readonly bool _IsImperial;

        /// <summary>
        /// Uses a unit system.
        /// </summary>
        /// <param name="System">Unit system from the user's settings.</param>
        public CutSheetUnits
            (
            DisplayUnitSystem System
            )
        {
            _IsImperial = System == DisplayUnitSystem.Imperial;
        }

        /// <summary>Metres in one foot or one metre.</summary>
        public double MetresPerLength => _IsImperial ? FieldConstants.METERS_PER_FOOT : 1.0;

        /// <summary>Largest depth that counts as on grade, in metres.</summary>
        public double OnGradeM => _IsImperial ? ON_GRADE_FT * FieldConstants.METERS_PER_FOOT : ON_GRADE_M;

        /// <summary>Unit of length.</summary>
        public string Length => _IsImperial ? "ft" : "m";

        /// <summary>Unit of area.</summary>
        public string Area => _IsImperial ? "ac" : "ha";

        /// <summary>Unit of volume.</summary>
        public string Volume => _IsImperial ? "yd³" : "m³";

        /// <summary>
        /// Converts an area.
        /// </summary>
        /// <param name="SquareMetres">Area in square metres.</param>
        /// <returns>Acres or hectares.</returns>
        public double ToArea
            (
            double SquareMetres
            )
        {
            return SquareMetres / (_IsImperial ? FieldConstants.SQUARE_METERS_PER_ACRE : SQUARE_METRES_PER_HECTARE);
        }

        /// <summary>
        /// Converts a volume.
        /// </summary>
        /// <param name="CubicMetres">Volume in cubic metres.</param>
        /// <returns>Cubic yards or cubic metres.</returns>
        public double ToVolume
            (
            double CubicMetres
            )
        {
            return _IsImperial ? CubicMetres * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER : CubicMetres;
        }

        /// <summary>
        /// Writes a height or depth.
        /// </summary>
        /// <param name="Metres">Height in metres.</param>
        /// <returns>Two decimals, without a unit.</returns>
        public string FormatHeight
            (
            double Metres
            )
        {
            return Format(Metres / MetresPerLength, "F2");
        }

        /// <summary>
        /// Writes a distance across the ground.
        /// </summary>
        /// <param name="Metres">Distance in metres.</param>
        /// <param name="Decimals">Decimals.</param>
        /// <returns>Number without a unit.</returns>
        public string FormatDistance
            (
            double Metres,
            int Decimals = 0
            )
        {
            return Format(Metres / MetresPerLength, "N" + Decimals.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Writes an area.
        /// </summary>
        /// <param name="SquareMetres">Area in square metres.</param>
        /// <returns>One decimal, or two for a small field, without a unit.</returns>
        public string FormatArea
            (
            double SquareMetres
            )
        {
            const double SMALL_AREA = 10.0;
            double Shown = ToArea(SquareMetres);
            return Format(Shown, Shown < SMALL_AREA ? "N2" : "N1");
        }

        /// <summary>
        /// Writes a volume.
        /// </summary>
        /// <param name="CubicMetres">Volume in cubic metres.</param>
        /// <returns>Whole number without a unit.</returns>
        public string FormatVolume
            (
            double CubicMetres
            )
        {
            return Format(ToVolume(CubicMetres), "N0");
        }

        /// <summary>
        /// Writes a number the same way on every computer, and never as minus zero.
        /// </summary>
        /// <param name="Value">Number.</param>
        /// <param name="Pattern">.NET number format.</param>
        /// <returns>Text.</returns>
        static public string Format
            (
            double Value,
            string Pattern
            )
        {
            string Text = Value.ToString(Pattern, CultureInfo.InvariantCulture);
            return Text.StartsWith('-') && !Text.Any(Letter => Letter >= '1' && Letter <= '9') ? Text.Substring(1) : Text;
        }

        /// <summary>
        /// Finds a round step that divides a range into no more than a number of parts.
        /// </summary>
        /// <param name="RangeM">Range in metres.</param>
        /// <param name="MostParts">Most parts allowed.</param>
        /// <returns>Step in metres.</returns>
        public double RoundStepM
            (
            double RangeM,
            int MostParts
            )
        {
            foreach (double Step in RoundSteps)
            {
                if (Step * MetresPerLength * MostParts >= RangeM)
                    return Step * MetresPerLength;
            }

            return RangeM / MostParts;
        }

        /// <summary>
        /// Finds a round distance that divides a range into no more than a number of parts.
        /// </summary>
        /// <param name="RangeM">Range in metres.</param>
        /// <param name="MostParts">Most parts allowed.</param>
        /// <returns>1, 2 or 5 times a power of ten, in feet or metres, given in metres.</returns>
        public double RoundDistanceM
            (
            double RangeM,
            double MostParts
            )
        {
            double Rough = RangeM / MetresPerLength / Math.Max(1.0, MostParts);
            double Power = Math.Pow(10.0, Math.Floor(Math.Log10(Rough)));
            double Share = Rough / Power;
            return Power * (Share <= 1.0 ? 1.0 : Share <= 2.0 ? 2.0 : Share <= 5.0 ? 5.0 : 10.0) * MetresPerLength;
        }

        /// <summary>
        /// Finds the closest stakes that still leave room to print a number at each.
        /// </summary>
        /// <param name="SmallestM">Smallest distance that leaves room, in metres.</param>
        /// <returns>Distance between stakes in metres.</returns>
        public double StakeStepM
            (
            double SmallestM
            )
        {
            double[] Steps = _IsImperial ? StakeStepsFt : StakeStepsM;
            foreach (double Step in Steps)
            {
                if (Step * MetresPerLength >= SmallestM)
                    return Step * MetresPerLength;
            }

            return Steps[Steps.Length - 1] * MetresPerLength * Math.Ceiling(SmallestM / (Steps[Steps.Length - 1] * MetresPerLength));
        }
    }
}
