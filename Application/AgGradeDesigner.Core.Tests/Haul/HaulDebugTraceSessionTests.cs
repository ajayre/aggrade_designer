using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Diagnostics;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Services;
using AgGradeDesigner.ViewModels;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Tests for the session haul debug trace switch, its options mapping, and the settings dialog toggle.
    /// </summary>
    public sealed class HaulDebugTraceSessionTests : IDisposable
    {
        /// <summary>
        /// Clears any trace left on by another test before this one runs.
        /// </summary>
        public HaulDebugTraceSessionTests
            (
            )
        {
            HaulDebugTraceSession.SetEnabled(false);
        }

        /// <summary>
        /// Turns tracing off so a later test does not plan with this test's file.
        /// </summary>
        public void Dispose
            (
            )
        {
            HaulDebugTraceSession.SetEnabled(false);
        }

        /// <summary>
        /// Verifies a new temporary trace file name contains "haulbuilder" and lives in the output folder.
        /// </summary>
        [Fact]
        public void CreateFilePath_IncludesHaulBuilderInTheFileName
            (
            )
        {
            string First = HaulDebugTraceSession.CreateFilePath();
            string Second = HaulDebugTraceSession.CreateFilePath();

            Assert.NotEqual(First, Second);
            Assert.Contains(
                HaulDebugTraceSession.FILE_NAME_TOKEN,
                Path.GetFileName(First),
                StringComparison.Ordinal);
            Assert.Contains(
                HaulDebugTraceSession.FILE_NAME_TOKEN,
                Path.GetFileName(Second),
                StringComparison.Ordinal);
            Assert.Equal(HaulDebugTraceSession.FolderPath, Path.GetDirectoryName(First));
            Assert.True(Directory.Exists(HaulDebugTraceSession.FolderPath));
            Assert.False(Directory.Exists(First));
        }

        /// <summary>
        /// Verifies planning stays off the debug trace until the session turns it on.
        /// </summary>
        [Fact]
        public void Build_LeavesDebugTraceOffByDefault
            (
            )
        {
            HaulBuilder.HaulBuilderOptions Options = HaulOptionsBuilder.Build(
                new ProjectDocument { DesignParameters = new DesignParameters() },
                new HaulSettings(),
                "unused.agd");

            Assert.False(Options.EnableDebugTrace);
            Assert.True(string.IsNullOrEmpty(Options.DebugTracePath));
        }

        /// <summary>
        /// Verifies each haul calculation gets a new trace file while the session switch is on.
        /// </summary>
        [Fact]
        public void Build_AllocatesANewTraceFileEachRun
            (
            )
        {
            HaulDebugTraceSession.SetEnabled(true);
            ProjectDocument Project = new ProjectDocument { DesignParameters = new DesignParameters() };

            HaulBuilder.HaulBuilderOptions First = HaulOptionsBuilder.Build(Project, new HaulSettings(), "unused.agd");
            HaulBuilder.HaulBuilderOptions Second = HaulOptionsBuilder.Build(Project, new HaulSettings(), "unused.agd");

            Assert.True(First.EnableDebugTrace);
            Assert.True(Second.EnableDebugTrace);
            Assert.NotEqual(First.DebugTracePath, Second.DebugTracePath);
            Assert.Equal(Second.DebugTracePath, HaulDebugTraceSession.FilePath);
            AssertTraceFile(First.DebugTracePath);
            AssertTraceFile(Second.DebugTracePath);
        }

        /// <summary>
        /// Verifies an empty path or a folder path is rejected before options are returned for planning.
        /// </summary>
        [Fact]
        public void Build_RejectsEmptyOrFolderPathBeforePlanning
            (
            )
        {
            Assert.Throws<ArgumentException>(() => HaulDebugTraceSession.RequireFilePath(null));
            Assert.Throws<ArgumentException>(() => HaulDebugTraceSession.RequireFilePath(""));
            Assert.Throws<ArgumentException>(() => HaulDebugTraceSession.RequireFilePath("   "));

            string Folder = HaulDebugTraceSession.EnsureFolder();
            Assert.Throws<ArgumentException>(() => HaulDebugTraceSession.RequireFilePath(Folder));
            Assert.Throws<ArgumentException>(() =>
                HaulDebugTraceSession.RequireFilePath(Folder + Path.DirectorySeparatorChar));
        }

        /// <summary>
        /// Verifies cancel leaves haul debug off and does not choose a trace file.
        /// </summary>
        [Fact]
        public void SettingsDialog_CancelLeavesHaulDebugOff
            (
            )
        {
            string SettingsPath = TempFile.Path(".json");
            try
            {
                UserSettingsService Service = new UserSettingsService(new UserSettingsStore(SettingsPath));
                SettingsDialogViewModel Dialog = new SettingsDialogViewModel(Service);
                Assert.False(Dialog.HaulDebugTraceEnabled);
                Assert.Equal(HaulDebugTraceSession.FolderPath, Dialog.HaulDebugTraceFolderPath);
                Assert.Equal(string.Empty, Dialog.HaulDebugTraceFilePath);

                Dialog.HaulDebugTraceEnabled = true;
                Assert.Equal(string.Empty, Dialog.HaulDebugTraceFilePath);
                Dialog.CancelCommand.Execute(null);

                Assert.False(Dialog.Confirmed);
                Assert.False(HaulDebugTraceSession.IsEnabled);
                Assert.Equal(string.Empty, HaulDebugTraceSession.FilePath);

                SettingsDialogViewModel Reopened = new SettingsDialogViewModel(Service);
                Assert.False(Reopened.HaulDebugTraceEnabled);
                Assert.Equal(string.Empty, Reopened.HaulDebugTraceFilePath);
            }
            finally
            {
                TempFile.DeleteIfExists(SettingsPath);
            }
        }

        /// <summary>
        /// Verifies OK turns haul debug on without choosing the trace file or enabling Designer debug.
        /// The file name is chosen when a haul calculation runs, and the next run uses a different name.
        /// </summary>
        [Fact]
        public void SettingsDialog_OkEnablesTraceWithoutReusingOneFile
            (
            )
        {
            string SettingsPath = TempFile.Path(".json");
            try
            {
                UserSettingsService Service = new UserSettingsService(new UserSettingsStore(SettingsPath));
                SettingsDialogViewModel Dialog = new SettingsDialogViewModel(Service);
                Assert.False(Dialog.DebugLogEnabled);
                Dialog.HaulDebugTraceEnabled = true;
                Assert.False(Dialog.DebugLogEnabled);
                Dialog.OkCommand.Execute(null);

                Assert.True(Dialog.Confirmed);
                Assert.False(Dialog.DebugLogEnabled);
                Assert.False(ImportDiagnosticsLog.IsEnabled);
                Assert.True(HaulDebugTraceSession.IsEnabled);
                Assert.Equal(string.Empty, HaulDebugTraceSession.FilePath);
                ViewerLifecycleDiagnostics.BeginSession("HaulView");
                ProgressiveThreeDDiagnostics.BeginSession("HaulView");
                Assert.False(ImportDiagnosticsLog.IsEnabled);

                ProjectDocument Project = new ProjectDocument { DesignParameters = new DesignParameters() };
                HaulBuilder.HaulBuilderOptions First = HaulOptionsBuilder.Build(Project, new HaulSettings(), "unused.agd");
                HaulBuilder.HaulBuilderOptions Second = HaulOptionsBuilder.Build(Project, new HaulSettings(), "unused.agd");
                Assert.NotEqual(First.DebugTracePath, Second.DebugTracePath);
                Assert.Equal(Second.DebugTracePath, HaulDebugTraceSession.FilePath);
                AssertTraceFile(First.DebugTracePath);
                AssertTraceFile(Second.DebugTracePath);

                SettingsDialogViewModel Reopened = new SettingsDialogViewModel(Service);
                Assert.True(Reopened.HaulDebugTraceEnabled);
                Assert.Equal(Second.DebugTracePath, Reopened.HaulDebugTraceFilePath);
            }
            finally
            {
                ImportDiagnosticsLog.SetEnabled(false);
                TempFile.DeleteIfExists(SettingsPath);
            }
        }

        /// <summary>
        /// Checks that a trace path is a new haulbuilder file in the debug output folder.
        /// </summary>
        /// <param name="TracePath">Full path assigned to one haul calculation.</param>
        private static void AssertTraceFile
            (
            string TracePath
            )
        {
            Assert.False(string.IsNullOrEmpty(Path.GetFileName(TracePath)));
            Assert.Contains(
                HaulDebugTraceSession.FILE_NAME_TOKEN,
                Path.GetFileName(TracePath),
                StringComparison.Ordinal);
            Assert.Equal(HaulDebugTraceSession.FolderPath, Path.GetDirectoryName(TracePath));
            Assert.False(Directory.Exists(TracePath));
        }

        /// <summary>
        /// Verifies the Designer debug log is written in the haul debug output folder.
        /// </summary>
        [Fact]
        public void DesignerDebugLog_UsesHaulDebugFolder
            (
            )
        {
            ImportDiagnosticsLog.SetEnabled(false);
            string? LogPath = null;
            string? ToolPath = null;
            try
            {
                ImportDiagnosticsLog.SetEnabled(true, "Test");
                LogPath = ImportDiagnosticsLog.LogFilePath;
                ToolPath = ImportDiagnosticsLog.ToolTraceJsonlPath;

                Assert.False(string.IsNullOrEmpty(LogPath));
                Assert.Equal(HaulDebugTraceSession.FolderPath, Path.GetDirectoryName(LogPath));
                Assert.StartsWith("aggradedesigner_", Path.GetFileName(LogPath), StringComparison.Ordinal);
                Assert.Equal(HaulDebugTraceSession.FolderPath, Path.GetDirectoryName(ToolPath));
            }
            finally
            {
                ImportDiagnosticsLog.SetEnabled(false);
                if (LogPath != null && File.Exists(LogPath))
                    File.Delete(LogPath);
                if (ToolPath != null && File.Exists(ToolPath))
                    File.Delete(ToolPath);
            }
        }
    }
}
