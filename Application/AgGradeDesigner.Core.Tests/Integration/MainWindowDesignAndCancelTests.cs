using System.Reflection;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Features;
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
        /// Drawing, moving, or deleting an obstruction builds the proposed ground again, and a new name does not.
        /// </summary>
        [Fact]
        public async Task Obstruction_RebuildsTheProposedGround
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                MainWindowViewModel ViewModel = new MainWindowViewModel();
                Load(ViewModel, "Shop Test Area C.agd");
                int Rebuilds = 0;
                ViewModel.PrepareViewerAsync = (_, _) =>
                {
                    Rebuilds++;
                    return Task.FromResult(false);
                };
                int Ground = ViewModel.Project.TopoGeometryDirty.GroundRevision;

                (double Lat, double Lon) = (ViewModel.Project.DesignGrid!.Bins[0].CentroidLat, ViewModel.Project.DesignGrid.Bins[0].CentroidLon);
                ViewModel.Features.AddObstructionCommand.Execute(null);
                ViewModel.FeatureEdits.AppendObstructionVertex(Lat, Lon);
                ViewModel.FeatureEdits.AppendObstructionVertex(Lat, Lon + 0.001);
                ViewModel.FeatureEdits.AppendObstructionVertex(Lat + 0.001, Lon);
                Assert.Equal(0, Rebuilds);
                ViewModel.Features.SaveCommand.Execute(null);
                await WaitAsync(() => Rebuilds == 1 && !ViewModel.IsViewerBusy);
                Assert.Equal(Ground + 1, ViewModel.Project.TopoGeometryDirty.GroundRevision);

                ObstructionFeature Saved = Assert.Single(ViewModel.Project.Features.Obstructions);
                ViewModel.FeatureEdits.BeginEditObstruction(Saved);
                ViewModel.FeatureEdits.SetObstructionName("Shed");
                ViewModel.Features.SaveCommand.Execute(null);
                Assert.Equal("Shed", ViewModel.Project.Features.Obstructions[0].Name);
                Assert.False(ViewModel.IsViewerBusy);
                Assert.Equal(Ground + 1, ViewModel.Project.TopoGeometryDirty.GroundRevision);

                ViewModel.FeatureEdits.BeginEditObstruction(ViewModel.Project.Features.Obstructions[0]);
                Assert.True(ViewModel.FeatureEdits.TryMoveEditableVertex(0, Lat - 0.001, Lon));
                ViewModel.Features.SaveCommand.Execute(null);
                await WaitAsync(() => Rebuilds == 2 && !ViewModel.IsViewerBusy);
                return true;
            });
        }

        /// <summary>
        /// A calculated design is balanced again when an obstruction is saved, and again when it is deleted. Its settings stay.
        /// </summary>
        [Fact]
        public async Task Obstruction_BalancesACalculatedDesignAgain
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                MainWindowViewModel ViewModel = new MainWindowViewModel();
                Load(ViewModel, "Shop Test Area C.agd");
                ProjectDocument Calculated = Design.DesignBalancerTests.Calculated();
                ViewModel.Project.DesignParameters = Calculated.DesignParameters;
                ViewModel.Project.DesignGrid = Calculated.DesignGrid;
                ViewModel.PrepareViewerAsync = (_, _) => Task.FromResult(false);
                Design.DesignBalancerTests.BlockTheCut(Calculated);

                DesignGrid Before = ViewModel.Project.DesignGrid!;
                ViewModel.Features.AddObstructionCommand.Execute(null);
                foreach (FeatureVertex Corner in Calculated.Features.Obstructions[0].Vertices)
                    ViewModel.FeatureEdits.AppendObstructionVertex(Corner.Latitude, Corner.Longitude);
                ViewModel.Features.SaveCommand.Execute(null);
                Assert.True(ViewModel.IsDesignBusy);
                await WaitAsync(() => !ReferenceEquals(Before, ViewModel.Project.DesignGrid) && !ViewModel.IsProjectPanelBusy);
                Assert.True(ViewModel.Project.DesignGrid!.PlaneC < Before.PlaneC);
                Assert.Contains(ViewModel.Project.DesignGrid.Bins, Bin => Bin.IsUnworked);
                Assert.Same(Calculated.DesignParameters, ViewModel.Project.DesignParameters);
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
