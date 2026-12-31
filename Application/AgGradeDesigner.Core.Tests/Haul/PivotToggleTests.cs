using AgGradeDesigner.Core.Features;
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
        /// The toggle can only be used in the haul view when the hauls work around a pivot, and placing a pivot turns it on.
        /// </summary>
        [Fact]
        public async Task Toggle_EnabledOnlyInHaulViewWithAPivotInTheHauls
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
                        ViewModel.FeaturesToggle = false;
                        ViewModel.IsHaulActive = true;
                        ViewModel.FeatureEdits.BeginAddPivot(new FieldEdgeLine(
                            [(36.44, -90.73), (36.44, -90.72), (36.45, -90.72), (36.45, -90.73)],
                            ExclusionRings.None));
                        ViewModel.FeatureEdits.PlacePivotAt(36.4476, -90.7239);
                        ViewModel.Features.SaveCommand.Execute(null);
                        Assert.True(ViewModel.FeaturesToggle);
                        // Placing the pivot does not change the haul settings.
                        Assert.False(ViewModel.PivotToggleEnabled);
                        ViewModel.Project.HaulSettings.Pivot = true;
                        Assert.True(ViewModel.PivotToggle);
                        Assert.True(ViewModel.Display.Pivot);
                    }

                    foreach ((bool Haul, bool ThreeD) in new[] { (false, false), (false, true), (true, false), (true, true) })
                    {
                        ViewModel.IsHaulActive = Haul;
                        ViewModel.IsThreeD = ThreeD;
                        Assert.Equal(Pivot && Haul, ViewModel.PivotToggleEnabled);
                    }
                }

                ViewModel.IsHaulActive = true;
                ViewModel.IsThreeD = false;
                ViewModel.Features.RemovePivot();
                Assert.False(ViewModel.PivotToggleEnabled);
                return Task.FromResult(true);
            });
        }
    }
}
