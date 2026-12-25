using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Diagnostics;
using AgGradeDesigner.Services;
using AgGradeDesigner.ViewModels;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Tests for the haul debug output switch, from the settings dialog to the engine options.
    /// </summary>
    public sealed class HaulDebugTraceSessionTests : IDisposable
    {
        /// <summary>Settings file used by the dialog in these tests.</summary>
        private readonly string _SettingsPath = TempFile.Path(".json");

        /// <summary>Starts each test with the switch off.</summary>
        public HaulDebugTraceSessionTests
            (
            )
        {
            HaulDebugTraceSession.SetEnabled(false);
        }

        /// <summary>Leaves the switch off for the other tests.</summary>
        public void Dispose
            (
            )
        {
            HaulDebugTraceSession.SetEnabled(false);
            TempFile.DeleteIfExists(_SettingsPath);
        }

        /// <summary>Nothing is written unless the user asks for it.</summary>
        [Fact]
        public void Off_NoFileIsNamed
            (
            )
        {
            Assert.Equal(string.Empty, BuildOptions().DebugTracePath);
        }

        /// <summary>Each calculation gets its own file, in the folder that Settings opens.</summary>
        [Fact]
        public void On_EachCalculationGetsItsOwnFile
            (
            )
        {
            HaulDebugTraceSession.SetEnabled(true);
            string First = BuildOptions().DebugTracePath;
            string Second = BuildOptions().DebugTracePath;
            Assert.NotEqual(First, Second);
            Assert.StartsWith(HaulDebugTraceSession.FILE_NAME_PREFIX, Path.GetFileName(First), StringComparison.Ordinal);
            Assert.Equal(ImportDiagnosticsLog.FolderPath, Path.GetDirectoryName(First));
        }

        /// <summary>OK applies the switch without turning on the Designer log. Cancel leaves it alone.</summary>
        [Fact]
        public void SettingsDialog_OkAppliesAndCancelDoesNot
            (
            )
        {
            UserSettingsService Service = new UserSettingsService(new UserSettingsStore(_SettingsPath));
            SettingsDialogViewModel Canceled = new SettingsDialogViewModel(Service) { HaulDebugTraceEnabled = true };
            Canceled.CancelCommand.Execute(null);
            Assert.False(HaulDebugTraceSession.IsEnabled);

            SettingsDialogViewModel Accepted = new SettingsDialogViewModel(Service) { HaulDebugTraceEnabled = true };
            Accepted.OkCommand.Execute(null);
            Assert.True(HaulDebugTraceSession.IsEnabled);
            Assert.False(ImportDiagnosticsLog.IsEnabled);
            Assert.True(new SettingsDialogViewModel(Service).HaulDebugTraceEnabled);
        }

        /// <summary>A real field with a pivot, planned with the switch on, leaves a finished file behind.</summary>
        [Fact]
        public void On_PlanningAFieldWritesTheFile
            (
            )
        {
            ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
            UTM.ToLatLon(15, true, 704105.1, 4035948.8, out double Latitude, out double Longitude);
            Project.HaulSettings.Pivot = true;
            Project.HaulSettings.PivotLatitudeDeg = Latitude;
            Project.HaulSettings.PivotLongitudeDeg = Longitude;
            HashSet<string> Before = TraceFiles().ToHashSet();
            HaulDebugTraceSession.SetEnabled(true);
            HaulData Data = HaulEngineService.Generate(Project, Project.HaulSettings);
            HaulDebugTraceSession.SetEnabled(false);

            // Another test may have been planning at the same moment, so look for the one with a pivot.
            string File = Assert.Single(TraceFiles(), Path => !Before.Contains(Path) && System.IO.File.ReadAllText(Path).Contains("Arm parked at", StringComparison.Ordinal));
            string Text = System.IO.File.ReadAllText(File);
            System.IO.File.Delete(File);
            Assert.True(Data.IsValid);
            Assert.Contains("Status: completed", Text);
            Assert.Contains($"Route written: {Data.Payload.OrderedPasses.Count} hauls", Text);
        }

        /// <summary>Lists the haul debug files.</summary>
        /// <returns>Full paths. Empty when the folder has not been made.</returns>
        private static string[] TraceFiles
            (
            )
        {
            return Directory.Exists(HaulDebugTraceSession.FolderPath)
                ? Directory.GetFiles(HaulDebugTraceSession.FolderPath, HaulDebugTraceSession.FILE_NAME_PREFIX + "*.txt")
                : Array.Empty<string>();
        }

        /// <summary>Builds engine options for a project with nothing in it.</summary>
        /// <returns>The options a haul calculation would use.</returns>
        private static HaulBuilder.HaulBuilderOptions BuildOptions
            (
            )
        {
            return HaulOptionsBuilder.Build(
                new ProjectDocument { DesignParameters = new DesignParameters() },
                new HaulSettings(),
                "unused.agd");
        }
    }
}
