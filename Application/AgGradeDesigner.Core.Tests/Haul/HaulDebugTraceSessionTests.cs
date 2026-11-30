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
        /// Verifies an enabled session copies the full file path onto haul options.
        /// </summary>
        [Fact]
        public void Build_CopiesEnabledTracePath
            (
            )
        {
            string TracePath = HaulDebugTraceSession.CreateFilePath();
            HaulDebugTraceSession.SetEnabled(true, TracePath);

            HaulBuilder.HaulBuilderOptions Options = HaulOptionsBuilder.Build(
                new ProjectDocument { DesignParameters = new DesignParameters() },
                new HaulSettings(),
                "unused.agd");

            Assert.True(Options.EnableDebugTrace);
            Assert.Equal(Path.GetFullPath(TracePath), Options.DebugTracePath);
            Assert.False(string.IsNullOrEmpty(Path.GetFileName(Options.DebugTracePath)));
            Assert.Contains(
                HaulDebugTraceSession.FILE_NAME_TOKEN,
                Path.GetFileName(Options.DebugTracePath),
                StringComparison.Ordinal);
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
            Assert.Throws<ArgumentException>(() => HaulDebugTraceSession.SetEnabled(true, Folder));
            Assert.False(HaulDebugTraceSession.IsEnabled);

            // intent: a path that is turned into a directory after the toggle must still fail before planning
            string FilePath = HaulDebugTraceSession.CreateFilePath();
            HaulDebugTraceSession.SetEnabled(true, FilePath);
            Directory.CreateDirectory(FilePath);
            try
            {
                ArgumentException Ex = Assert.Throws<ArgumentException>(() =>
                    HaulOptionsBuilder.Build(
                        new ProjectDocument { DesignParameters = new DesignParameters() },
                        new HaulSettings(),
                        "unused.agd"));
                Assert.Contains("file name", Ex.Message, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                if (Directory.Exists(FilePath))
                    Directory.Delete(FilePath);
            }
        }

        /// <summary>
        /// Verifies turning the settings toggle on allocates a haulbuilder temp file, and cancel discards it.
        /// </summary>
        [Fact]
        public void SettingsDialog_TurnOnAllocatesFileAndCancelDiscardsIt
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
                string First = Dialog.HaulDebugTraceFilePath;
                Assert.Contains(
                    HaulDebugTraceSession.FILE_NAME_TOKEN,
                    Path.GetFileName(First),
                    StringComparison.Ordinal);
                Assert.Equal(HaulDebugTraceSession.FolderPath, Path.GetDirectoryName(First));

                Dialog.HaulDebugTraceEnabled = false;
                Assert.Equal(string.Empty, Dialog.HaulDebugTraceFilePath);
                Dialog.HaulDebugTraceEnabled = true;
                Assert.NotEqual(First, Dialog.HaulDebugTraceFilePath);

                Dialog.CancelCommand.Execute(null);
                Assert.False(Dialog.Confirmed);
                Assert.False(HaulDebugTraceSession.IsEnabled);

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
        /// Verifies OK keeps the generated file and later haul options use that full path.
        /// </summary>
        [Fact]
        public void SettingsDialog_OkUsesGeneratedTraceFile
            (
            )
        {
            string SettingsPath = TempFile.Path(".json");
            try
            {
                UserSettingsService Service = new UserSettingsService(new UserSettingsStore(SettingsPath));
                SettingsDialogViewModel Dialog = new SettingsDialogViewModel(Service);
                Dialog.HaulDebugTraceEnabled = true;
                string TracePath = Dialog.HaulDebugTraceFilePath;
                Dialog.OkCommand.Execute(null);

                Assert.True(Dialog.Confirmed);
                Assert.True(HaulDebugTraceSession.IsEnabled);
                Assert.Equal(Path.GetFullPath(TracePath), HaulDebugTraceSession.FilePath);

                SettingsDialogViewModel Reopened = new SettingsDialogViewModel(Service);
                Assert.True(Reopened.HaulDebugTraceEnabled);
                Assert.Equal(Path.GetFullPath(TracePath), Reopened.HaulDebugTraceFilePath);

                HaulBuilder.HaulBuilderOptions Options = HaulOptionsBuilder.Build(
                    new ProjectDocument { DesignParameters = new DesignParameters() },
                    new HaulSettings(),
                    "unused.agd");
                Assert.True(Options.EnableDebugTrace);
                Assert.Equal(HaulDebugTraceSession.FilePath, Options.DebugTracePath);
            }
            finally
            {
                TempFile.DeleteIfExists(SettingsPath);
            }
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
