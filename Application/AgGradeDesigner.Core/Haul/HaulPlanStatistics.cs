using System.Globalization;

using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Units;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Plan-level haul statistics derived from route-ordered cut/fill pairs.
    /// </summary>
    public sealed class HaulPlanSummary
    {
        /// <summary>Cut hauled by all routes in BCY. Cut the plan leaves behind is not in it.</summary>
        public double TotalCutBcy { get; init; }

        /// <summary>Finished fill placed by all routes in cubic yards.</summary>
        public double TotalFillCy { get; init; }

        /// <summary>Bank yards of cut for one yard of finished fill.</summary>
        public double CutFillRatio { get; init; }

        /// <summary>Total estimated plan time in seconds.</summary>
        public double TotalTimeSeconds { get; init; }

        /// <summary>Number of haul routes in the plan.</summary>
        public int RouteCount { get; init; }
    }

    /// <summary>
    /// Route-scoped haul statistics for one scrub index.
    /// </summary>
    public sealed class HaulRouteStatistics
    {
        /// <summary>Zero-based route scrub index.</summary>
        public int RouteIndex { get; init; }

        /// <summary>Cumulative time in seconds before this route starts.</summary>
        public double TimeBeforeSeconds { get; init; }

        /// <summary>Cumulative cut BCY completed before this route starts.</summary>
        public double CutBeforeBcy { get; init; }

        /// <summary>Finished fill placed before this route starts, in cubic yards.</summary>
        public double FillBeforeCy { get; init; }

        /// <summary>Load moved on this route in BCY.</summary>
        public double LoadBcy { get; init; }

        /// <summary>Estimated time for this route in seconds.</summary>
        public double RouteTimeSeconds { get; init; }

        /// <summary>Fraction of total plan cut completed before this route (0–1).</summary>
        public double CutCompleteFraction { get; init; }
    }

    /// <summary>
    /// Resolves and formats haul plan statistics from persisted or live haul data.
    /// </summary>
    public static class HaulPlanStatistics
    {
        /// <summary>Decimal places used when formatting haul volume labels.</summary>
        private const int VOLUME_DISPLAY_DECIMALS = 1;

        /// <summary>Decimal places used when formatting haul time labels in hours.</summary>
        private const int TIME_DISPLAY_DECIMALS = 2;

        /// <summary>Multiplier applied when converting a cut-complete fraction to percent display.</summary>
        private const double FRACTION_TO_PERCENT = 100.0;

        /// <summary>Millimetres per inch for the worst-cell label.</summary>
        private const double MM_PER_INCH = 25.4;

        /// <summary>Decimal places for a diesel cost in dollars.</summary>
        private const int DIESEL_COST_DECIMALS = 2;

        /// <summary>Currency prefix for the diesel cost. The price is always dollars per gallon.</summary>
        private const string DIESEL_COST_PREFIX = "$";

        /// <summary>
        /// Finds the cut to fill ratio a plan was made with.
        /// </summary>
        /// <param name="Payload">Haul plan.</param>
        /// <param name="Settings">Project's haul settings, for a plan saved without its ratio.</param>
        /// <returns>Bank yards of cut for one yard of finished fill.</returns>
        public static double ResolveCutFillRatio
            (
            HaulPersistedPayload Payload,
            HaulSettings Settings
            )
        {
            return Payload.CutFillRatio ?? Settings.CutFillRatio;
        }

        /// <summary>
        /// Finds the project's cut to fill ratio: the one its haul plan was made with, or the haul setting without a plan.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <returns>Bank yards of cut for one yard of finished fill.</returns>
        public static double ResolveCutFillRatio
            (
            ProjectDocument Project
            )
        {
            return Project.HaulData is HaulData Haul
                ? ResolveCutFillRatio(Haul.Payload, Project.HaulSettings)
                : Project.HaulSettings.CutFillRatio;
        }

        /// <summary>
        /// Converts dirt measured where it was cut to the fill it makes. Dirt packs down, so the fill is smaller.
        /// </summary>
        /// <param name="CutBcy">Bank cubic yards of cut.</param>
        /// <param name="CutFillRatio">Bank yards of cut for one yard of finished fill.</param>
        /// <returns>Cubic yards of finished fill.</returns>
        public static double ToFinishedFill
            (
            double CutBcy,
            double CutFillRatio
            )
        {
            return CutBcy / CutFillRatio;
        }

        /// <summary>
        /// Adds up all the cut in the ground a plan was made for, with its roads and well pads, the same way the cut sheet does.
        /// </summary>
        /// <param name="Grid">Ground before the first haul.</param>
        /// <returns>Bank cubic yards.</returns>
        public static double SumDesignCutBcy
            (
            HaulGrid Grid
            )
        {
            double DepthM = 0.0;
            for (int Row = 0; Row < Grid.Height; Row++)
            {
                for (int Col = 0; Col < Grid.Width; Col++)
                {
                    if (Grid.Valid[Row, Col])
                        DepthM += Math.Max(0.0, Grid.Existing[Row, Col] - Grid.Target[Row, Col]);
                }
            }

            return DepthM * Grid.GridSizeM * Grid.GridSizeM * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER;
        }

        /// <summary>
        /// Builds plan totals from route-ordered cut/fill pairs.
        /// </summary>
        /// <param name="Pairs">Route-ordered cut/fill pairs.</param>
        /// <param name="CutFillRatio">Bank yards of cut for one yard of finished fill.</param>
        /// <param name="GuidanceTotalTimeSeconds">
        /// Optional guidance-track total time that replaces the sum of pair route times when provided.
        /// </param>
        /// <returns>Plan summary, or null when no routes are present.</returns>
        public static HaulPlanSummary? BuildPlanSummary
            (
            IReadOnlyList<HaulCutFillPairDto> Pairs,
            double CutFillRatio,
            double? GuidanceTotalTimeSeconds = null
            )
        {
            if (Pairs.Count == 0)
                return null;

            HaulCutFillPairDto LastPair = Pairs[Pairs.Count - 1];
            double TotalTimeSeconds = 0.0;
            foreach (HaulCutFillPairDto Pair in Pairs)
                TotalTimeSeconds += Pair.RouteTimeSeconds;

            // intent: prefer realistic guidance-track time over coarse per-route time sums
            if (GuidanceTotalTimeSeconds.HasValue)
                TotalTimeSeconds = GuidanceTotalTimeSeconds.Value;

            return new HaulPlanSummary
            {
                TotalCutBcy = LastPair.TotalCutBcyBefore + LastPair.LoadBcy,
                TotalFillCy = ToFinishedFill(LastPair.TotalFillBcyBefore + LastPair.LoadBcy, CutFillRatio),
                CutFillRatio = CutFillRatio,
                TotalTimeSeconds = TotalTimeSeconds,
                RouteCount = Pairs.Count
            };
        }

        /// <summary>
        /// Builds route-scoped statistics for the supplied scrub index.
        /// </summary>
        /// <param name="Pairs">Route-ordered cut/fill pairs.</param>
        /// <param name="RouteScrubIndex">Zero-based route scrub index.</param>
        /// <param name="Summary">Plan summary used for cut-complete percentage.</param>
        /// <returns>Route statistics, or null when the index is out of range.</returns>
        public static HaulRouteStatistics? BuildRouteStatistics
            (
            IReadOnlyList<HaulCutFillPairDto> Pairs,
            int RouteScrubIndex,
            HaulPlanSummary Summary
            )
        {
            if (Pairs.Count == 0 || Summary.RouteCount <= 0)
                return null;

            int Index = Math.Clamp(RouteScrubIndex, 0, Pairs.Count - 1);
            HaulCutFillPairDto Pair = Pairs[Index];

            double TimeBeforeSeconds = 0.0;
            for (int Step = 0; Step < Index; Step++)
                TimeBeforeSeconds += Pairs[Step].RouteTimeSeconds;

            double CutCompleteFraction = Summary.TotalCutBcy > 0.0
                ? Pair.TotalCutBcyBefore / Summary.TotalCutBcy
                : 0.0;

            return new HaulRouteStatistics
            {
                RouteIndex = Index,
                TimeBeforeSeconds = TimeBeforeSeconds,
                CutBeforeBcy = Pair.TotalCutBcyBefore,
                FillBeforeCy = ToFinishedFill(Pair.TotalFillBcyBefore, Summary.CutFillRatio),
                LoadBcy = Pair.LoadBcy,
                RouteTimeSeconds = Pair.RouteTimeSeconds,
                CutCompleteFraction = Math.Clamp(CutCompleteFraction, 0.0, 1.0)
            };
        }

        /// <summary>
        /// Formats a bank volume in BCY for haul plan labels.
        /// </summary>
        /// <param name="VolumeBcy">Volume in bank cubic yards.</param>
        /// <param name="System">Active display unit system.</param>
        /// <returns>Formatted quantity with unit suffix.</returns>
        public static string FormatBankVolume
            (
            double VolumeBcy,
            DisplayUnitSystem System
            )
        {
            double DisplayValue = HaulDisplayUnits.BankVolumeBcyToDisplay(VolumeBcy, System);
            string Unit = System == DisplayUnitSystem.Metric ? "m³" : "CY";
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0:N" + VOLUME_DISPLAY_DECIMALS + "} {1}",
                DisplayValue,
                Unit);
        }

        /// <summary>
        /// Formats a duration in seconds as hours for haul plan labels.
        /// </summary>
        /// <param name="TimeSeconds">Duration in seconds.</param>
        /// <returns>Formatted hours label.</returns>
        public static string FormatHours
            (
            double TimeSeconds
            )
        {
            double Hours = TimeSeconds / 3600.0;
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0:N" + TIME_DISPLAY_DECIMALS + "} h",
                Hours);
        }

        /// <summary>
        /// Formats a cut-complete fraction as a percentage label.
        /// </summary>
        /// <param name="CutCompleteFraction">Fraction complete (0–1).</param>
        /// <returns>Formatted percent label.</returns>
        public static string FormatCutCompletePercent
            (
            double CutCompleteFraction
            )
        {
            double Percent = Math.Clamp(CutCompleteFraction, 0.0, 1.0) * FRACTION_TO_PERCENT;
            return string.Format(CultureInfo.InvariantCulture, "{0:N1}%", Percent);
        }

        /// <summary>
        /// Formats a diesel cost in dollars for the haul plan panel.
        /// </summary>
        /// <param name="CostUsd">Total diesel cost in dollars.</param>
        /// <returns>Dollar label.</returns>
        public static string FormatDieselCost
            (
            double CostUsd
            )
        {
            return DIESEL_COST_PREFIX + string.Format(
                CultureInfo.InvariantCulture,
                "{0:N" + DIESEL_COST_DECIMALS + "}",
                CostUsd);
        }

        /// <summary>
        /// Names the grade tolerance beside the share of the field that meets it.
        /// </summary>
        /// <param name="ToleranceMm">Grade tolerance in millimetres.</param>
        /// <param name="System">Shown units.</param>
        /// <returns>Caption such as "Within 0.39 in".</returns>
        public static string FormatToleranceCaption
            (
            double ToleranceMm,
            DisplayUnitSystem System
            )
        {
            return System == DisplayUnitSystem.Metric
                ? string.Format(CultureInfo.InvariantCulture, "Within {0:0.#} mm", ToleranceMm)
                : string.Format(CultureInfo.InvariantCulture, "Within {0:0.##} in", ToleranceMm / MM_PER_INCH);
        }

        /// <summary>
        /// Formats the cut left on the finished field, such as "495.9 CY (24.4 CY/acre)".
        /// </summary>
        /// <param name="Finish">What the haul engine measured.</param>
        /// <param name="System">Shown units.</param>
        /// <returns>Total and amount per acre, or only the amount per acre for a plan saved without the total.</returns>
        public static string FormatLeftToCut
            (
            HaulFinishDto Finish,
            DisplayUnitSystem System
            )
        {
            string PerAcre = FormatBankVolume(Finish.LeftPerAcreBcy, System) + "/acre";
            return Finish.LeftToCutBcy is double Total ? $"{FormatBankVolume(Total, System)} ({PerAcre})" : PerAcre;
        }

        /// <summary>
        /// Tells whether hauling ended with more cut left than the stop point allows.
        /// </summary>
        /// <param name="Finish">What the haul engine measured.</param>
        /// <returns>True when the plan ended early. False for a plan saved without its stop point.</returns>
        public static bool StoppedEarly
            (
            HaulFinishDto Finish
            )
        {
            return Finish.StopBcyPerAcre is double Stop && Finish.LeftPerAcreBcy > Stop;
        }

        /// <summary>
        /// Says how much dirt the field is short of and what that does to it.
        /// </summary>
        /// <param name="Finish">What the haul engine measured.</param>
        /// <param name="System">Shown units.</param>
        /// <returns>Text for the haul plan panel, or empty when there is enough dirt.</returns>
        public static string FormatShortage
            (
            HaulFinishDto Finish,
            DisplayUnitSystem System
            )
        {
            if (Finish.ShortBcy <= 0.0)
                return string.Empty;

            string Low = System == DisplayUnitSystem.Metric
                ? string.Format(CultureInfo.InvariantCulture, "{0:0} mm", Finish.LeftLowMm)
                : string.Format(CultureInfo.InvariantCulture, "{0:0.0} in", Finish.LeftLowMm / MM_PER_INCH);
            return $"Short {FormatBankVolume(Finish.ShortBcy, System)} of cut the machine can reach. The low ground is left up to {Low} below the design. Calculate the design again, or import dirt.";
        }

        /// <summary>
        /// Formats a compass direction, such as "280° W".
        /// </summary>
        /// <param name="BearingDeg">Degrees clockwise from north.</param>
        /// <returns>Degrees and the nearest of eight compass points.</returns>
        public static string FormatBearing
            (
            double BearingDeg
            )
        {
            string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            int Whole = (((int)Math.Round(BearingDeg) % 360) + 360) % 360;
            return string.Format(CultureInfo.InvariantCulture, "{0}° {1}", Whole, Points[(int)Math.Round(Whole / 45.0) % Points.Length]);
        }

        /// <summary>
        /// Says how to turn the pivot arm to a new place.
        /// </summary>
        /// <param name="Stop">The new place.</param>
        /// <returns>Text such as "Turn the arm 140° counterclockwise".</returns>
        public static string FormatPivotTurn
            (
            HaulPivotStopDto Stop
            )
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "Turn the arm {0:0}° {1}",
                Math.Abs(Stop.TurnDeg),
                Stop.TurnDeg >= 0.0 ? "clockwise" : "counterclockwise");
        }
    }
}
