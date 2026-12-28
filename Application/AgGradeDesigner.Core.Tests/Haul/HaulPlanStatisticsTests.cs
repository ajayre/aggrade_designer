using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Units;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Unit tests for haul plan statistics formatting and route scrub calculations.
    /// </summary>
    public sealed class HaulPlanStatisticsTests
    {
        /// <summary>
        /// Verifies plan totals are derived from the final route cumulative values.
        /// </summary>
        [Fact]
        public void BuildPlanSummary_UsesFinalRouteTotals
            (
            )
        {
            List<HaulCutFillPairDto> Pairs =
            [
                new HaulCutFillPairDto
                {
                    Order = 1,
                    LoadBcy = 10.0,
                    TotalCutBcyBefore = 0.0,
                    TotalFillBcyBefore = 0.0,
                    RouteTimeSeconds = 1800.0
                },
                new HaulCutFillPairDto
                {
                    Order = 2,
                    LoadBcy = 15.0,
                    TotalCutBcyBefore = 10.0,
                    TotalFillBcyBefore = 10.0,
                    RouteTimeSeconds = 3600.0
                }
            ];

            HaulPlanSummary? Summary = HaulPlanStatistics.BuildPlanSummary(Pairs, 1.25);

            Assert.NotNull(Summary);
            Assert.Equal(25.0, Summary.TotalCutBcy, precision: 6);
            Assert.Equal(20.0, Summary.TotalFillCy, precision: 6);
            Assert.Equal(5400.0, Summary.TotalTimeSeconds, precision: 6);
            Assert.Equal(2, Summary.RouteCount);
        }

        /// <summary>
        /// Verifies guidance-track total time replaces the sum of pair route times when supplied.
        /// </summary>
        [Fact]
        public void BuildPlanSummary_PrefersGuidanceTotalTime
            (
            )
        {
            List<HaulCutFillPairDto> Pairs =
            [
                new HaulCutFillPairDto
                {
                    Order = 1,
                    LoadBcy = 10.0,
                    TotalCutBcyBefore = 0.0,
                    TotalFillBcyBefore = 0.0,
                    RouteTimeSeconds = 1800.0
                }
            ];

            const double GuidanceTotalSeconds = 7200.0;
            HaulPlanSummary? Summary = HaulPlanStatistics.BuildPlanSummary(Pairs, 1.25, GuidanceTotalSeconds);

            Assert.NotNull(Summary);
            Assert.Equal(GuidanceTotalSeconds, Summary.TotalTimeSeconds, precision: 6);
        }

        /// <summary>
        /// Verifies route statistics reflect cumulative values before the active scrub index.
        /// </summary>
        [Fact]
        public void BuildRouteStatistics_ReportsBeforeRouteValues
            (
            )
        {
            List<HaulCutFillPairDto> Pairs =
            [
                new HaulCutFillPairDto
                {
                    Order = 1,
                    LoadBcy = 10.0,
                    TotalCutBcyBefore = 0.0,
                    TotalFillBcyBefore = 0.0,
                    RouteTimeSeconds = 1800.0
                },
                new HaulCutFillPairDto
                {
                    Order = 2,
                    LoadBcy = 15.0,
                    TotalCutBcyBefore = 10.0,
                    TotalFillBcyBefore = 10.0,
                    RouteTimeSeconds = 3600.0
                }
            ];

            HaulPlanSummary Summary = HaulPlanStatistics.BuildPlanSummary(Pairs, 1.25)!;
            HaulRouteStatistics? RouteStats = HaulPlanStatistics.BuildRouteStatistics(Pairs, 1, Summary);

            Assert.NotNull(RouteStats);
            Assert.Equal(1800.0, RouteStats.TimeBeforeSeconds, precision: 6);
            Assert.Equal(10.0, RouteStats.CutBeforeBcy, precision: 6);
            Assert.Equal(8.0, RouteStats.FillBeforeCy, precision: 6);
            Assert.Equal(15.0, RouteStats.LoadBcy, precision: 6);
            Assert.Equal(3600.0, RouteStats.RouteTimeSeconds, precision: 6);
            Assert.Equal(0.4, RouteStats.CutCompleteFraction, precision: 6);
        }

        /// <summary>
        /// Verifies a plan keeps the ratio it was made with, and one saved without it uses the project's.
        /// </summary>
        [Fact]
        public void ResolveCutFillRatio_PrefersThePlan
            (
            )
        {
            HaulSettings Settings = new HaulSettings { CutFillRatio = 1.3 };

            Assert.Equal(1.1, HaulPlanStatistics.ResolveCutFillRatio(new HaulPersistedPayload { CutFillRatio = 1.1 }, Settings));
            Assert.Equal(1.3, HaulPlanStatistics.ResolveCutFillRatio(new HaulPersistedPayload(), Settings));
        }

        /// <summary>
        /// Verifies the design cut counts only cut, and only in the field.
        /// </summary>
        [Fact]
        public void SumDesignCutBcy_CountsOnlyCutInTheField
            (
            )
        {
            HaulGrid Grid = new HaulGrid(
                2.0,
                3,
                1,
                0.0,
                0.0,
                15,
                true,
                new double[,] { { 10.5, 10.0, 12.0 } },
                new double[,] { { 10.0, 11.0, 10.0 } },
                new bool[,] { { true, true, false } });

            Assert.Equal(2.0 * HaulBuilder.Constants.M3_TO_CY, HaulPlanStatistics.SumDesignCutBcy(Grid), precision: 3);
        }

        /// <summary>
        /// Verifies imperial bank volumes are shown as cubic yards.
        /// </summary>
        [Fact]
        public void FormatBankVolume_Imperial_UsesCubicYards
            (
            )
        {
            string Label = HaulPlanStatistics.FormatBankVolume(1234.5, DisplayUnitSystem.Imperial);

            Assert.Equal("1,234.5 CY", Label);
        }

        /// <summary>
        /// Verifies metric bank volumes are converted to cubic metres.
        /// </summary>
        [Fact]
        public void FormatBankVolume_Metric_UsesCubicMetres
            (
            )
        {
            string Label = HaulPlanStatistics.FormatBankVolume(
                HaulBuilder.Constants.M3_TO_CY,
                DisplayUnitSystem.Metric);

            Assert.Equal("1.0 m³", Label);
        }

        /// <summary>
        /// Verifies the diesel cost is shown in dollars.
        /// </summary>
        [Fact]
        public void FormatDieselCost_UsesDollars
            (
            )
        {
            Assert.Equal("$4.82", HaulPlanStatistics.FormatDieselCost(4.82));
            Assert.Equal("$1,234.50", HaulPlanStatistics.FormatDieselCost(1234.5));
        }

        /// <summary>
        /// Verifies the finished field says how much cut is left and whether hauling ended early.
        /// </summary>
        [Fact]
        public void FinishedField_SaysWhatIsLeft_AndWhetherItStoppedEarly()
        {
            HaulFinishDto Early = new HaulFinishDto { LeftPerAcreBcy = 24.4, LeftToCutBcy = 495.9, StopBcyPerAcre = 20.0 };
            Assert.Equal("495.9 CY (24.4 CY/acre)", HaulPlanStatistics.FormatLeftToCut(Early, DisplayUnitSystem.Imperial));
            Assert.True(HaulPlanStatistics.StoppedEarly(Early));

            HaulFinishDto Reached = new HaulFinishDto { LeftPerAcreBcy = 19.8, LeftToCutBcy = 402.0, StopBcyPerAcre = 20.0 };
            Assert.False(HaulPlanStatistics.StoppedEarly(Reached));

            // Plans saved before the total and the stop point were kept.
            HaulFinishDto Old = new HaulFinishDto { LeftPerAcreBcy = 24.4 };
            Assert.Equal("24.4 CY/acre", HaulPlanStatistics.FormatLeftToCut(Old, DisplayUnitSystem.Imperial));
            Assert.False(HaulPlanStatistics.StoppedEarly(Old));
        }
    }
}
