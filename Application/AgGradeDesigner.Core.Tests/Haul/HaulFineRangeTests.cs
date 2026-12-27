using AgGradeDesigner.Core.Haul;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Checks which steps the fine haul slider covers.
    /// </summary>
    public sealed class HaulFineRangeTests
    {
        /// <summary>
        /// Verifies the range holds still inside, centers near an edge, and stops at the ends of the plan.
        /// </summary>
        /// <param name="CurrentStart">First step covered now.</param>
        /// <param name="Index">Current step.</param>
        /// <param name="MaximumIndex">Last step of the plan.</param>
        /// <param name="Expected">First step that should be covered.</param>
        [Theory]
        [InlineData(1000, 1050, 3279, 1000)]
        [InlineData(1000, 1010, 3279, 1000)]
        [InlineData(1000, 1090, 3279, 1000)]
        [InlineData(1000, 1009, 3279, 959)]
        [InlineData(1000, 1091, 3279, 1041)]
        [InlineData(1000, 2500, 3279, 2450)]
        [InlineData(0, 0, 3279, 0)]
        [InlineData(2450, 0, 3279, 0)]
        [InlineData(0, 3279, 3279, 3179)]
        [InlineData(3179, 3275, 3279, 3179)]
        [InlineData(3179, 20, 60, 0)]
        public void ResolveStart_FollowsTheCurrentStep
            (
            int CurrentStart,
            int Index,
            int MaximumIndex,
            int Expected
            )
        {
            Assert.Equal(Expected, HaulFineRange.ResolveStart(CurrentStart, Index, MaximumIndex));
        }

        /// <summary>
        /// Verifies short plans do without the fine slider.
        /// </summary>
        [Fact]
        public void IsNeeded_OnlyOnLongPlans
            (
            )
        {
            Assert.False(HaulFineRange.IsNeeded(0));
            Assert.False(HaulFineRange.IsNeeded(HaulFineRange.SPAN_STEPS));
            Assert.True(HaulFineRange.IsNeeded(HaulFineRange.SPAN_STEPS + 1));
        }
    }
}
