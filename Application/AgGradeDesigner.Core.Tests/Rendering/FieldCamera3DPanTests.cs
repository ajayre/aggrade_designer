using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Rendering;

using SkiaSharp;

namespace AgGradeDesigner.Core.Tests.Rendering
{
    /// <summary>
    /// Checks that a right-button drag in the 3D view moves the ground with the pointer.
    /// </summary>
    public sealed class FieldCamera3DPanTests
    {
        /// <summary>
        /// Allowed difference in pixels between the drag and the ground movement.
        /// </summary>
        private const double TOLERANCE_PX = 0.5;

        /// <summary>
        /// The ground point at the orbit pivot must move by the same screen distance as the pointer.
        /// </summary>
        [Theory]
        [InlineData(180.0, 40.0, 0.0)]
        [InlineData(180.0, -40.0, 0.0)]
        [InlineData(180.0, 0.0, 30.0)]
        [InlineData(0.0, 40.0, 30.0)]
        [InlineData(45.0, 40.0, -30.0)]
        [InlineData(270.0, -40.0, 30.0)]
        public void ScreenPan_GroundFollowsPointer
            (
            double HeadingDeg,
            double DxPx,
            double DyPx
            )
        {
            (FieldSurfaceSampler Surface, _) = FieldRenderer3DBenchmark.BuildFakeField01Scene();
            SKRect Viewport = SKRect.Create(0, 0, 1000, 800);
            FieldCamera3D Before = new FieldCamera3D(Surface, HeadingDeg, 45.0, 500.0, 1.0);

            (double DeltaLat, double DeltaLon) = Before.ComputeScreenPanLatLonDelta(DxPx, DyPx, Viewport);
            FieldCamera3D After = new FieldCamera3D(
                Surface,
                HeadingDeg,
                45.0,
                500.0,
                1.0,
                Before.CentreLat + DeltaLat,
                Before.CentreLon + DeltaLon);

            Before.Project(Before.CentreLat, Before.CentreLon, 0.0, Viewport, true, out float X0, out float Y0, out _);
            After.Project(Before.CentreLat, Before.CentreLon, 0.0, Viewport, true, out float X1, out float Y1, out _);

            Assert.InRange(X1 - X0, DxPx - TOLERANCE_PX, DxPx + TOLERANCE_PX);
            Assert.InRange(Y1 - Y0, DyPx - TOLERANCE_PX, DyPx + TOLERANCE_PX);
        }
    }
}
