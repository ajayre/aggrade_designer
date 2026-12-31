using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Tests.Integration;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Core.Water;
using AgGradeDesigner.Rendering;
using AgGradeDesigner.ViewModels;
using SkiaSharp;

namespace AgGradeDesigner.Core.Tests.Water
{
    /// <summary>
    /// The toggle that shows and hides the ditches, and their depth colors in 3D.
    /// </summary>
    public sealed class DitchesToggleTests
    {
        /// <summary>
        /// The toggle can only be used in the haul view with ditches. The key to the colors needs the 3D view too.
        /// </summary>
        [Fact]
        public async Task Toggle_NeedsDitchesInTheHaulView
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(() =>
            {
                MainWindowViewModel ViewModel = new MainWindowViewModel();
                ViewModel.TopoCutFillOpacity = 50.0;
                DrainDitch Ditch = new DrainDitch([], [], 10.0, 0.2, 0.0, 5.0, 100.0, false);
                foreach (int Ditches in new[] { 0, 1 })
                {
                    ViewModel.Project.Water.DrainPlan = new DrainPlan(1, 100.0, Enumerable.Repeat(Ditch, Ditches).ToList(), 0.0, []);
                    ViewModel.HasDrainPlan = true;
                    foreach ((bool Haul, bool ThreeD) in new[] { (false, false), (false, true), (true, false), (true, true) })
                    {
                        ViewModel.IsHaulActive = Haul;
                        ViewModel.IsThreeD = ThreeD;
                        Assert.Equal(Ditches > 0 && Haul, ViewModel.DitchesToggleEnabled);
                        Assert.Equal(Ditches > 0 && Haul && ThreeD, ViewModel.ShowDitchKey);
                    }
                }

                ViewModel.TopoCutFillOpacity = 100.0;
                Assert.False(ViewModel.ShowDitchKey);
                ViewModel.TopoCutFillOpacity = 50.0;
                Assert.True(ViewModel.ShowDitchKey);
                ViewModel.DitchesToggle = false;
                Assert.False(ViewModel.Display.Ditches);
                Assert.True(ViewModel.DitchesToggleEnabled);
                Assert.False(ViewModel.ShowDitchKey);
                ViewModel.ClearDrainPlanCommand.Execute(null);
                Assert.False(ViewModel.DitchesToggleEnabled);
                return Task.FromResult(true);
            });
        }

        /// <summary>
        /// From a low angle hills hide some of the ground behind them. From straight above everything shows.
        /// </summary>
        [Theory]
        [InlineData(15.0, true)]
        [InlineData(90.0, false)]
        public void Hills_HideTheGroundBehindThem
            (
            double PitchDeg,
            bool IsSomeHidden
            )
        {
            (FieldSurfaceSampler Surface, _) = FieldRenderer3DBenchmark.BuildFakeField01Scene();
            SKRect Viewport = SKRect.Create(0, 0, 1000, 800);
            FieldCamera3D Camera = new FieldCamera3D(Surface, 180.0, PitchDeg, 3000.0, 2.0);
            MeshDepthBuffer Ground = FieldRenderer.BuildTopoDepthBufferForOcclusion(Viewport, Surface, FieldContentView.Existing, Camera);
            int Shown = 0;
            int Hidden = 0;
            for (int Row = 1; Row < 40; Row++)
            {
                for (int Column = 1; Column < 40; Column++)
                {
                    double Latitude = Surface.MinLat + ((Surface.MaxLat - Surface.MinLat) * Row / 40.0);
                    double Longitude = Surface.MinLon + ((Surface.MaxLon - Surface.MinLon) * Column / 40.0);
                    double HeightM = Surface.SampleScalar(FieldContentView.Existing, Latitude, Longitude);
                    if (!double.IsFinite(HeightM))
                        continue;

                    Camera.Project(Latitude, Longitude, HeightM, Viewport, FlatPlane: false, out float X, out float Y, out double Depth);
                    if (!Viewport.Contains(X, Y))
                        continue;

                    if (Ground.IsVisible(X, Y, Depth + (Camera.DistanceM * 0.01)))
                        Shown++;
                    else
                        Hidden++;
                }
            }

            Assert.True(Shown > 0);
            Assert.Equal(IsSomeHidden, Hidden > 0);
        }

        /// <summary>
        /// The walls of the ditches fade in as the surface fades out.
        /// </summary>
        [Theory]
        [InlineData(100.0, 0.0)]
        [InlineData(75.0, 0.25)]
        [InlineData(0.0, 1.0)]
        public void Walls_FadeInAsTheSurfaceFadesOut
            (
            double OpacityPercent,
            double Share
            )
        {
            Assert.Equal(Share, new DisplaySettings { TopoCutFillOpacityPercent = OpacityPercent }.BelowSurfaceShare, 6);
        }

        /// <summary>
        /// Every half foot has its own color, up to the deepest a ditch may be. Only a cut through a road is deeper.
        /// </summary>
        [Theory]
        [InlineData(0.0, 0)]
        [InlineData(0.15, 0)]
        [InlineData(0.2, 1)]
        [InlineData(0.4, 2)]
        [InlineData(0.46, 2)]
        [InlineData(0.6, 3)]
        public void Color_FollowsDepth
            (
            double DepthM,
            int Band
            )
        {
            Assert.Equal(Band, DitchDepthColors.BandOf(DepthM));
            IReadOnlyList<DitchDepthKey> Key = DitchDepthColors.KeyFor(DisplayUnitSystem.Imperial);
            Assert.Equal(DitchDepthColors.Fills.Count, Key.Count);
            Assert.Equal("0.5 to 1 ft", Key[1].Text);
        }
    }
}
