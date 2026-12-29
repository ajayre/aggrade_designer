using AgGradeDesigner.Core.Lidar;

namespace AgGradeDesigner.Core.Tests.Lidar
{
    /// <summary>
    /// Tests outline validation and measurement.
    /// </summary>
    public class FieldBoundaryTests
    {
        /// <summary>
        /// The area of an irregular outline matches its hand-calculated size
        /// </summary>
        [Fact]
        public void LShape_HasExpectedAcres
            (
            )
        {
            // 400 x 200 less a 200 x 100 notch is 60,000 square metres.
            Assert.Equal(60000 / LidarUnits.SQUARE_METERS_PER_ACRE, TestFields.LShape().Acres, 2);
        }

        /// <summary>
        /// The notch of a concave field is outside it
        /// </summary>
        [Fact]
        public void LShape_NotchIsOutside
            (
            )
        {
            FieldBoundary Boundary = TestFields.LShape();
            Assert.True(Boundary.Contains(new PlanePoint(-100, 50)));
            Assert.False(Boundary.Contains(new PlanePoint(100, 50)));
        }

        /// <summary>
        /// A bow-tie outline is refused
        /// </summary>
        [Fact]
        public void CrossedOutline_IsRefused
            (
            )
        {
            FieldException Failure = Assert.Throws<FieldException>(() => TestFields.Outline((-100, -100), (100, 100), (100, -100), (-100, 150)));
            Assert.Contains("crosses itself", Failure.Message);
        }

        /// <summary>
        /// A repeated closing corner and a double-clicked corner are cleaned up
        /// </summary>
        [Fact]
        public void RepeatedCorners_AreRemoved
            (
            )
        {
            FieldBoundary Boundary = TestFields.Outline((-100, -100), (100, -100), (100, -100), (100, 100), (-100, 100), (-100, -100));
            Assert.Equal(4, Boundary.Vertices.Count);
        }

        /// <summary>
        /// Two corners do not make a field
        /// </summary>
        [Fact]
        public void TwoCorners_AreRefused
            (
            )
        {
            Assert.Throws<FieldException>(() => TestFields.Outline((0, 0), (100, 0)));
        }
    }
}
