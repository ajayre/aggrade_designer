using System.Reflection;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.ViewModels;

namespace AgGradeDesigner.Core.Tests.Integration
{
    /// <summary>
    /// Verifies the design statistics panel and the haul cancel button of the main window.
    /// </summary>
    public sealed class MainWindowDesignAndCancelTests
    {
        /// <summary>
        /// The panel shows in the proposed and cut/fill views only, and goes away with the design.
        /// </summary>
        [Fact]
        public async Task DesignStatistics_FollowTheViewAndTheDesign
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                MainWindowViewModel ViewModel = new MainWindowViewModel();
                Assert.False(ViewModel.ShowDesignStatistics);
                Load(ViewModel, "Shop Test Area C.agd");
                await WaitAsync(() => ViewModel.DesignStatisticsRows.Count > 0);

                foreach ((FieldContentView View, bool Shown) in new[]
                {
                    (FieldContentView.Existing, false), (FieldContentView.Proposed, true), (FieldContentView.CutFill, true), (FieldContentView.Haul, false)
                })
                {
                    ViewModel.Project.ViewerState.FieldContentView = View;
                    Call(ViewModel, "RefreshViewButtons");
                    Assert.Equal(Shown, ViewModel.ShowDesignStatistics);
                }

                ViewModel.Project.ResetToEmpty();
                ViewModel.Project.ViewerState.FieldContentView = FieldContentView.Proposed;
                Call(ViewModel, "RefreshAll");
                Assert.False(ViewModel.ShowDesignStatistics);
                return true;
            });
        }

        /// <summary>
        /// Cancel ends the calculation, keeps the haul that was there, and leaves the window ready to use.
        /// </summary>
        [Fact]
        public async Task CancelHaul_KeepsTheOldHaul
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                MainWindowViewModel ViewModel = new MainWindowViewModel();
                Load(ViewModel, "TheShop2_2ft.agd");
                HaulData Old = new HaulData();
                ViewModel.Project.HaulData = Old;
                Assert.False(ViewModel.CancelHaulGenerationCommand.CanExecute(null));

                Task Run = (Task)Call(ViewModel, "RunHaulGenerationAsync")!;
                Assert.True(ViewModel.CancelHaulGenerationCommand.CanExecute(null));
                await WaitAsync(() => ViewModel.DesignBusyProgress >= 10.0);
                ViewModel.CancelHaulGenerationCommand.Execute(null);
                Assert.Equal("Cancelling…", ViewModel.DesignBusyMessage);
                Assert.Equal("", ViewModel.DesignBusyDetail);
                Assert.False(ViewModel.CancelHaulGenerationCommand.CanExecute(null));
                await Run.WaitAsync(TimeSpan.FromSeconds(60));

                Assert.Same(Old, ViewModel.Project.HaulData);
                Assert.False(ViewModel.IsDesignBusy);
                Assert.False(ViewModel.CanCancelHaulGeneration);
                return true;
            });
        }

        /// <summary>
        /// The bar never moves back while a haul is generated, the line under it says what is being done, and it is gone at the end.
        /// </summary>
        [Fact]
        public async Task GenerateHaul_SaysWhatItIsDoing
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                MainWindowViewModel ViewModel = new MainWindowViewModel();
                Load(ViewModel, "Shop Test Area C.agd");
                List<double> Percents = new List<double>();
                List<string> Details = new List<string>();
                ViewModel.PropertyChanged += (_, Change) =>
                {
                    if (!ViewModel.IsDesignBusy)
                        return;
                    if (Change.PropertyName == nameof(ViewModel.DesignBusyProgress))
                        Percents.Add(ViewModel.DesignBusyProgress);
                    if (Change.PropertyName == nameof(ViewModel.DesignBusyDetail))
                        Details.Add(ViewModel.DesignBusyDetail);
                };

                await ((Task)Call(ViewModel, "RunHaulGenerationAsync")!).WaitAsync(TimeSpan.FromMinutes(3));

                Assert.Equal(Percents.Order(), Percents);
                Assert.Contains(Details, Detail => Detail.StartsWith("Matching cuts", StringComparison.Ordinal));
                Assert.Contains(Details, Detail => Detail.StartsWith("Haul 2: ", StringComparison.Ordinal));
                Assert.Contains(Details, Detail => Detail.StartsWith("Checking the route", StringComparison.Ordinal));
                Assert.Equal("", ViewModel.DesignBusyDetail);
                return true;
            });
        }

        static private void Load
            (
            MainWindowViewModel ViewModel,
            string FileName
            )
        {
            AgdImportResult Import = AgdService.Import(Path.Combine(TestDataPaths.TestDataDirectory, FileName));
            ViewModel.Project.Survey = Import.Survey;
            ViewModel.Project.DesignParameters = Import.Parameters;
            ViewModel.Project.DesignGrid = Import.Grid;
            ViewModel.Project.ViewerState.FieldContentView = FieldContentView.Proposed;
            Call(ViewModel, "RefreshAll");
        }

        static private object? Call
            (
            MainWindowViewModel ViewModel,
            string Name
            )
        {
            return typeof(MainWindowViewModel).GetMethod(Name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(ViewModel, null);
        }

        static private async Task WaitAsync
            (
            Func<bool> IsReady
            )
        {
            for (int Turn = 0; Turn < 1200 && !IsReady(); Turn++)
                await Task.Delay(50);
            Assert.True(IsReady());
        }
    }
}
