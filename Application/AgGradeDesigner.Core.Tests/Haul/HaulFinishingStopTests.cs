using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Tests.Import;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.ViewModels;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// The six finishing stop settings: off by default, saved with the project, passed to the engine,
    /// and set together by one dialog switch. The drag coverage is shown last and is not a route.
    /// </summary>
    public sealed class HaulFinishingStopTests
    {
        /// <summary>
        /// Verifies a new project leaves every finishing stop setting off.
        /// </summary>
        [Fact]
        public void Settings_AreOffByDefault
            (
            )
        {
            AssertOff(new HaulSettings().Optimization);
            Assert.False(new HaulDialogViewModel(new HaulSettings(), DisplayUnitSystem.Imperial).FinishingStop);
        }

        /// <summary>
        /// Verifies the settings survive a project save and reach the engine options.
        /// </summary>
        [Fact]
        public void Settings_RoundTripAndReachTheEngine
            (
            )
        {
            string ProjectPath = TempFile.Path(".agproject");
            try
            {
                ProjectDocument Project = ImportHandoffProjectFactory.CreateDesignAgdProject();
                HaulOptimizationSettings Saved = Project.HaulSettings.Optimization;
                Saved.ScaleCostBaseline = true;
                Saved.LateCostRatio = 2.5;
                Saved.StopHaulingBcyPerAcre = 15.0;
                Saved.DeepSpotMm = 80.0;
                Saved.FinishDragPass = true;
                Saved.MaxLoadedDetourRatio = 4.0;
                AgDesignSerializer.Save(Project, ProjectPath);

                ProjectDocument Reloaded = AgDesignSerializer.Load(ProjectPath);
                HaulBuilder.HaulOptimizationOptions Options =
                    HaulOptionsBuilder.Build(Reloaded, Reloaded.HaulSettings, "unused.agd").Optimization;
                Assert.True(Options.ScaleCostBaseline);
                Assert.Equal(2.5, Options.LateCostRatio);
                Assert.Equal(15.0, Options.StopHaulingBcyPerAcre);
                Assert.Equal(80.0, Options.DeepSpotMm);
                Assert.True(Options.FinishDragPass);
                Assert.Equal(4.0, Options.MaxLoadedDetourRatio);
            }
            finally
            {
                TempFile.DeleteIfExists(ProjectPath);
            }
        }

        /// <summary>
        /// Verifies the dialog switch sets all six settings, and turns all six off again.
        /// </summary>
        [Fact]
        public void DialogSwitch_SetsAllSixSettings
            (
            )
        {
            HaulDialogViewModel Dialog = new HaulDialogViewModel(new HaulSettings(), DisplayUnitSystem.Imperial);
            Dialog.FinishingStop = true;
            Dialog.OkCommand.Execute(null);
            Assert.True(Dialog.Confirmed);
            HaulSettings Accepted = Dialog.ToHaulSettings();
            Assert.True(Accepted.Optimization.ScaleCostBaseline);
            Assert.Equal(HaulOptimizationSettings.FINISHING_STOP_COST_RATIO, Accepted.Optimization.LateCostRatio);
            Assert.Equal(HaulOptimizationSettings.FINISHING_STOP_BCY_PER_ACRE, Accepted.Optimization.StopHaulingBcyPerAcre);
            Assert.Equal(HaulOptimizationSettings.FINISHING_STOP_DEEP_SPOT_MM, Accepted.Optimization.DeepSpotMm, precision: 2);
            Assert.True(Accepted.Optimization.FinishDragPass);
            Assert.Equal(HaulOptimizationSettings.FINISHING_STOP_DETOUR_RATIO, Accepted.Optimization.MaxLoadedDetourRatio);

            HaulDialogViewModel Again = new HaulDialogViewModel(Accepted, DisplayUnitSystem.Imperial);
            Assert.True(Again.FinishingStop);
            Again.FinishingStop = false;
            Again.OkCommand.Execute(null);
            AssertOff(Again.ToHaulSettings().Optimization);
        }

        /// <summary>
        /// Verifies the switch reads off once one of its settings is turned off, and leaves the others alone.
        /// </summary>
        [Fact]
        public void DialogSwitch_FollowsItsRows
            (
            )
        {
            HaulDialogViewModel Dialog = new HaulDialogViewModel(new HaulSettings(), DisplayUnitSystem.Imperial);
            Dialog.FinishingStop = true;
            Dialog.Row("Optimization.FinishDragPass").Toggle = false;
            Assert.False(Dialog.FinishingStop);
            Assert.True(Dialog.Row("Optimization.ScaleCostBaseline").Toggle);
        }

        /// <summary>
        /// Verifies the last drive step shows the ground after the drag coverage, and an ordinary step is unchanged.
        /// </summary>
        [Fact]
        public void DragCoverageStep_IncludesTheCoverage
            (
            )
        {
            HaulData Data = new HaulData();
            Data.Payload.OrderedPasses.Add(new HaulPassDto { LoadBcy = 1.0 });
            Data.Payload.OrderedPasses.Add(new HaulPassDto { LoadBcy = 2.0 });
            Data.Payload.OrderedPasses.Add(new HaulPassDto { LoadBcy = 3.0, DragCoverage = true });
            Assert.Single(Data.PassesBeforeDriveStep(1));
            Assert.Equal(3, Data.PassesBeforeDriveStep(2).Count);

            Data.Payload.DriveOrder.AddRange(new[] { 1, 0, 2 });
            Assert.Single(Data.PassesBeforeDriveStep(1));
            Assert.Equal(3, Data.PassesBeforeDriveStep(2).Count);
        }

        /// <summary>
        /// Checks that every finishing stop setting is off.
        /// </summary>
        /// <param name="Optimization">Settings to check.</param>
        private static void AssertOff
            (
            HaulOptimizationSettings Optimization
            )
        {
            Assert.False(Optimization.ScaleCostBaseline);
            Assert.Equal(0.0, Optimization.LateCostRatio);
            Assert.Equal(0.0, Optimization.StopHaulingBcyPerAcre);
            Assert.Equal(0.0, Optimization.DeepSpotMm);
            Assert.False(Optimization.FinishDragPass);
            Assert.Equal(0.0, Optimization.MaxLoadedDetourRatio);
        }
    }
}
