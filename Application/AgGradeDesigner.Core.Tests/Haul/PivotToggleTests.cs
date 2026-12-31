using AgGradeDesigner.Core.Tests.Integration;
using AgGradeDesigner.ViewModels;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// The toggle that shows and hides the center pivot.
    /// </summary>
    public sealed class PivotToggleTests
    {
        /// <summary>
        /// The toggle can only be used in the haul 2D view of a project with a pivot, and placing a pivot turns it on.
        /// </summary>
        [Fact]
        public async Task Toggle_EnabledOnlyInHaulTwoDWithAPivot
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(() =>
            {
                MainWindowViewModel ViewModel = new MainWindowViewModel();
                Assert.True(ViewModel.PivotToggle);
                foreach (bool Pivot in new[] { false, true })
                {
                    if (Pivot)
                    {
                        ViewModel.PivotToggle = false;
                        Assert.False(ViewModel.Display.Pivot);
                        ViewModel.SetPivot(36.4476, -90.7239);
                        Assert.True(ViewModel.PivotToggle);
                        Assert.True(ViewModel.Display.Pivot);
                    }

                    foreach ((bool Haul, bool ThreeD) in new[] { (false, false), (false, true), (true, false), (true, true) })
                    {
                        ViewModel.IsHaulActive = Haul;
                        ViewModel.IsThreeD = ThreeD;
                        Assert.Equal(Pivot && Haul && !ThreeD, ViewModel.PivotToggleEnabled);
                    }
                }

                ViewModel.IsHaulActive = true;
                ViewModel.IsThreeD = false;
                ViewModel.RemovePivot();
                Assert.False(ViewModel.PivotToggleEnabled);
                return Task.FromResult(true);
            });
        }
    }
}
