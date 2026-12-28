using AgGradeDesigner.Core.Color;
using AgGradeDesigner.Core.Rendering;

namespace AgGradeDesigner.Core.Tests.Rendering
{
    /// <summary>
    /// Checks that the contour distances shown in the legend match what is drawn.
    /// </summary>
    public sealed class ContourSpacingTests
    {
        /// <summary>Lowest value of the sample range.</summary>
        private const double V_MIN = 29.355;

        /// <summary>Highest value of the sample range.</summary>
        private const double V_MAX = 31.878;

        /// <summary>
        /// Verifies the minor distance is the gap between every pair of drawn contour levels.
        /// </summary>
        [Fact]
        public void ContourSpacing_MatchesDrawnLevels
            (
            )
        {
            double[] Levels = ContourRenderer.GetContourLevels(V_MIN, V_MAX);
            double Spacing = ContourRenderer.GetContourSpacing(V_MIN, V_MAX);
            for (int Index = 1; Index < Levels.Length; Index++)
                Assert.Equal(Spacing, Levels[Index] - Levels[Index - 1], 9);
        }

        /// <summary>
        /// Verifies the major distance is the height of every interior colour band.
        /// </summary>
        [Fact]
        public void BandSpacing_MatchesInteriorBands
            (
            )
        {
            double[] Boundaries = NineBandColorScale.GetBandBoundaries(V_MIN, V_MAX);
            double Spacing = NineBandColorScale.GetBandSpacing(V_MIN, V_MAX);
            for (int Index = 2; Index < Boundaries.Length - 1; Index++)
                Assert.Equal(Spacing, Boundaries[Index - 1] - Boundaries[Index], 9);
        }

        /// <summary>
        /// Verifies a flat surface has no contour distance.
        /// </summary>
        [Fact]
        public void Spacing_FlatRange_IsZero
            (
            )
        {
            Assert.Equal(0.0, ContourRenderer.GetContourSpacing(V_MIN, V_MIN));
            Assert.Equal(0.0, NineBandColorScale.GetBandSpacing(V_MIN, V_MIN));
        }
    }
}
