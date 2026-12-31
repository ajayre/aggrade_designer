using System.Reflection;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Water;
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
        /// Drawing, moving, or deleting an exclusion builds the proposed ground again, and a new name does not.
        /// </summary>
        [Fact]
        public async Task Exclusion_RebuildsTheProposedGround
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
                ViewModel.Features.AddExclusionCommand.Execute(null);
                ViewModel.FeatureEdits.AppendExclusionVertex(Lat, Lon);
                ViewModel.FeatureEdits.AppendExclusionVertex(Lat, Lon + 0.001);
                ViewModel.FeatureEdits.AppendExclusionVertex(Lat + 0.001, Lon);
                Assert.Equal(0, Rebuilds);
                ViewModel.Features.SaveCommand.Execute(null);
                await WaitAsync(() => Rebuilds == 1 && !ViewModel.IsViewerBusy);
                Assert.Equal(Ground + 1, ViewModel.Project.TopoGeometryDirty.GroundRevision);

                ExclusionFeature Saved = Assert.Single(ViewModel.Project.Features.Exclusions);
                ViewModel.FeatureEdits.BeginEditExclusion(Saved);
                ViewModel.FeatureEdits.SetExclusionName("Shed");
                ViewModel.Features.SaveCommand.Execute(null);
                Assert.Equal("Shed", ViewModel.Project.Features.Exclusions[0].Name);
                Assert.False(ViewModel.IsViewerBusy);
                Assert.Equal(Ground + 1, ViewModel.Project.TopoGeometryDirty.GroundRevision);

                ViewModel.FeatureEdits.BeginEditExclusion(ViewModel.Project.Features.Exclusions[0]);
                Assert.True(ViewModel.FeatureEdits.TryMoveEditableVertex(0, Lat - 0.001, Lon));
                ViewModel.Features.SaveCommand.Execute(null);
                await WaitAsync(() => Rebuilds == 2 && !ViewModel.IsViewerBusy);
                return true;
            });
        }

        /// <summary>
        /// A calculated design is balanced again when an exclusion is saved, and again when it is deleted. Its settings stay.
        /// </summary>
        [Fact]
        public async Task Exclusion_BalancesACalculatedDesignAgain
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
                ViewModel.Features.AddExclusionCommand.Execute(null);
                foreach (FeatureVertex Corner in Calculated.Features.Exclusions[0].Vertices)
                    ViewModel.FeatureEdits.AppendExclusionVertex(Corner.Latitude, Corner.Longitude);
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
        /// The Ignore box takes the area out of a calculated design and rebuilds every view, and turning it off puts it back.
        /// </summary>
        /// <param name="HasDesign">False for a survey without a design.</param>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task IgnoreBox_TakesTheAreaOutOfTheField
            (
            bool HasDesign
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                MainWindowViewModel ViewModel = new MainWindowViewModel();
                Load(ViewModel, "Shop Test Area C.agd");
                ProjectDocument Calculated = Design.DesignBalancerTests.Calculated();
                ViewModel.Project.DesignParameters = HasDesign ? Calculated.DesignParameters : null;
                ViewModel.Project.DesignGrid = HasDesign ? Calculated.DesignGrid : null;
                Design.DesignBalancerTests.BlockTheCut(Calculated);
                ViewModel.Project.Features.AddExclusion(Calculated.Features.Exclusions[0].Vertices, "Yard");
                Call(ViewModel, "RefreshAll");
                ViewModel.Features.Reload();
                int Rebuilds = 0;
                ViewModel.PrepareViewerAsync = (_, _) =>
                {
                    Rebuilds++;
                    return Task.FromResult(false);
                };

                int Points = ViewModel.Project.Survey!.UsedInteriorPoints.Count;
                int Bins = ViewModel.Project.DesignGrid?.Bins.Count(Bin => Bin.Valid) ?? 0;
                ExclusionFeatureRowViewModel Row = Assert.Single(ViewModel.Features.Exclusions);
                Assert.False(Row.IsIgnored);
                Row.IsIgnored = true;
                await WaitAsync(() => Rebuilds == 1 && !ViewModel.IsProjectPanelBusy && !ViewModel.IsViewerBusy);
                Assert.True(ViewModel.Project.Features.Exclusions[0].IsIgnored);
                Assert.True(ViewModel.Project.IsModified);
                Assert.True(ViewModel.Project.Survey.UsedInteriorPoints.Count < Points);
                if (HasDesign)
                {
                    Assert.True(ViewModel.Project.DesignGrid!.Bins.Count(Bin => Bin.Valid) < Bins);
                    Assert.True(DesignBalancer.IsAsCalculated(ViewModel.Project.DesignGrid, ViewModel.Project.DesignParameters!));
                }

                ViewModel.Features.Exclusions[0].IsIgnored = false;
                await WaitAsync(() => Rebuilds == 2 && !ViewModel.IsProjectPanelBusy && !ViewModel.IsViewerBusy);
                Assert.Equal(Points, ViewModel.Project.Survey.UsedInteriorPoints.Count);
                Assert.Equal(Bins, ViewModel.Project.DesignGrid?.Bins.Count(Bin => Bin.Valid) ?? 0);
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

        /// <summary>
        /// With the water turned on, stopping the haul slider shows the water for that haul, before the button is released too.
        /// </summary>
        [Fact]
        public async Task HaulSlider_ShowsTheWaterWhereItStops
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                MainWindowViewModel ViewModel = new MainWindowViewModel();
                Load(ViewModel, "Shop Test Area C.agd");
                ViewModel.Project.HaulData = HaulEngineService.Generate(ViewModel.Project, new HaulSettings());
                bool HasWater(int Step) => WaterLayerResolver.HasWaterLayerToShow(ViewModel.Project, FieldContentView.Haul, Step);
                Call(ViewModel, "RefreshHaulState");
                await (Task)typeof(MainWindowViewModel).GetMethod("ActivateHaulViewAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(ViewModel, new object[] { true })!;
                Assert.True(ViewModel.WaterToggleEnabled);
                await Task.Delay(600);
                Assert.False(HasWater(0));

                ViewModel.WaterToggle = true;
                await WaitAsync(() => HasWater(0) && ViewModel.ShowPondList);

                // The slider passes the first two and rests on the third.
                ViewModel.HandleRouteScrubSliderChanged(5);
                ViewModel.HandleRouteScrubSliderChanged(9);
                ViewModel.HandleRouteScrubSliderChanged(12);
                Assert.False(ViewModel.ShowPondList);
                await WaitAsync(() => HasWater(12) && ViewModel.ShowPondList);
                Assert.False(HasWater(5) || HasWater(9));
                ViewModel.CommitRouteScrubFromSlider();
                ViewModel.StepHaulRouteScrub(3);
                await WaitAsync(() => HasWater(15) && ViewModel.ShowPondList);
                Assert.True(ViewModel.WaterToggle);

                ViewModel.WaterToggle = false;
                ViewModel.StepHaulRouteScrub(1);
                await Task.Delay(600);
                Assert.False(HasWater(16) || ViewModel.ShowPondList);
                WaterSessionCache.DiscardAllHaulCaches();
                return true;
            });
        }

        /// <summary>
        /// The first haul frame can be finished before anything waits for it, while the window is too busy to show it.
        /// The wait must end at once and not run into its time limit.
        /// </summary>
        [Fact]
        public async Task FirstHaulFrame_FinishedEarly_IsNotWaitedFor
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                MainWindowViewModel ViewModel = new MainWindowViewModel();
                Load(ViewModel, "Shop Test Area C.agd");
                HaulData Data = HaulEngineService.Generate(ViewModel.Project, new HaulSettings());
                ViewModel.Project.HaulData = Data;
                HaulScrubController Controller = (HaulScrubController)typeof(MainWindowViewModel)
                    .GetField("_HaulScrubController", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(ViewModel)!;
                Controller.Attach(ViewModel.Project, Data);

                // Sleeping keeps this thread from showing the frame.
                for (int Try = 0; Try < 300 && (!Controller.Cache.IsCached(0) || Controller.IsDrawingFrame); Try++)
                    Thread.Sleep(50);
                Assert.True(Controller.Cache.IsCached(0));
                Assert.Null(ViewModel.HaulFramePngBytes);
                Task Wait = (Task)Call(ViewModel, "WaitForFirstHaulFrameAsync")!;
                Assert.Same(Wait, await Task.WhenAny(Wait, Task.Delay(5000)));
                Controller.Clear();
                return true;
            });
        }

        /// <summary>
        /// Marking a field exit works the water out again, names the places where water is held, and adding an exit there helps.
        /// Then the ditches for the haul on the slider are listed.
        /// </summary>
        [Fact]
        public async Task FieldExit_ChangesTheWater_AndDitchesAreListed
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                MainWindowViewModel ViewModel = new MainWindowViewModel();
                Load(ViewModel, "Shop Test Area C.agd");
                ViewModel.Project.HaulData = HaulEngineService.Generate(ViewModel.Project, new HaulSettings());
                Call(ViewModel, "RefreshHaulState");
                await (Task)typeof(MainWindowViewModel).GetMethod("ActivateHaulViewAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(ViewModel, new object[] { true })!;
                await WaitAsync(() => ViewModel.ShowRainRisk && ViewModel.RainStrip.Count > 0);
                Assert.True(ViewModel.ShowNoExitsNote);
                Assert.False(ViewModel.Features.IsHaulPlanBehindExits);

                await WaitAsync(() => ViewModel.CanOpenFeaturesPanel && ViewModel.Features.AddExitCommand.CanExecute(null));
                ViewModel.ToggleFeaturesPanelCommand.Execute(null);
                ViewModel.Features.AddExitCommand.Execute(null);
                Assert.Equal(FeaturesPaletteViewModel.EXIT_TAB, ViewModel.Features.SelectedTabIndex);
                (double Latitude, double Longitude) = FieldBoundaryResolver.Resolve(ViewModel.Project.Survey, ViewModel.Project.DesignGrid)![0];
                ViewModel.FeatureEdits.AddExitClick(Latitude, Longitude);
                ViewModel.Features.SaveCommand.Execute(null);
                Assert.False(ViewModel.ShowNoExitsNote);
                Assert.True(ViewModel.Features.IsHaulPlanBehindExits);
                await WaitAsync(() => ViewModel.Features.OpeningRows.Count > 0);
                int Before = ViewModel.Project.Features.Exits.Count;
                double Held = ViewModel.Project.Water.Openings[0].ReleasedM3;
                ViewModel.Features.OpeningRows[0].AddCommand.Execute(null);
                Assert.Equal(Before + 1, ViewModel.Project.Features.Exits.Count);
                await WaitAsync(() => ViewModel.Features.OpeningStatus.Length > 0 && !ViewModel.Features.OpeningStatus.StartsWith("Looking", StringComparison.Ordinal));
                Assert.True(ViewModel.Project.Water.Openings.Count == 0 || ViewModel.Project.Water.Openings[0].ReleasedM3 < Held);

                ViewModel.HandleRouteScrubSliderChanged(100);
                ViewModel.CommitRouteScrubFromSlider();
                await ViewModel.DrainBeforeRainCommand.ExecuteAsync(null);
                Assert.True(ViewModel.DrainStatus.Contains("after haul", StringComparison.Ordinal), ViewModel.DrainStatus);
                Assert.True(ViewModel.HasDrainPlan);
                Assert.Equal(ViewModel.Project.Water.DrainPlan!.NewExits.Count, ViewModel.NewExitRows.Count);
                ViewModel.ClearDrainPlanCommand.Execute(null);
                Assert.Null(ViewModel.Project.Water.DrainPlan);

                // Ditches are for one haul, so they go when the slider leaves it, by dragging or by key.
                ViewModel.HandleRouteScrubSliderChanged(20);
                ViewModel.CommitRouteScrubFromSlider();
                await ViewModel.DrainBeforeRainCommand.ExecuteAsync(null);
                ViewModel.StepHaulRouteScrub(0);
                Assert.NotNull(ViewModel.Project.Water.DrainPlan);
                ViewModel.HandleRouteScrubSliderChanged(21);
                Assert.Null(ViewModel.Project.Water.DrainPlan);
                Assert.False(ViewModel.HasDrainPlan);
                Assert.Empty(ViewModel.DrainRows);
                Assert.Equal(string.Empty, ViewModel.DrainStatus);
                ViewModel.CommitRouteScrubFromSlider();
                await ViewModel.DrainBeforeRainCommand.ExecuteAsync(null);
                Assert.NotNull(ViewModel.Project.Water.DrainPlan);
                ViewModel.StepHaulRouteScrub(1);
                Assert.Null(ViewModel.Project.Water.DrainPlan);

                // A search for the haul before does not put its ditches on this one.
                Task Search = ViewModel.DrainBeforeRainCommand.ExecuteAsync(null);
                ViewModel.StepHaulRouteScrub(1);
                await Search;
                Assert.Null(ViewModel.Project.Water.DrainPlan);
                Assert.Equal(string.Empty, ViewModel.DrainStatus);
                WaterSessionCache.DiscardAllHaulCaches();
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
