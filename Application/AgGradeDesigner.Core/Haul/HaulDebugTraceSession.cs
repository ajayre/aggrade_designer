namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Session-only haul debug trace switch. Off until the settings dialog turns it on.
    /// The choice is not stored in the project or the user settings file.
    /// While it is on, each haul calculation gets a new file under <see cref="FolderPath"/>.
    /// <see cref="FilePath"/> is the file from the latest calculation.
    /// </summary>
    public static class HaulDebugTraceSession
    {
        /// <summary>Token that must appear in the generated trace file name.</summary>
        public const string FILE_NAME_TOKEN = "haulbuilder";

        /// <summary>Extension of the text trace file, including the leading dot.</summary>
        public const string TRACE_EXTENSION = ".txt";

        /// <summary>Guards the enabled flag and the file path.</summary>
        private static readonly object Gate = new object();

        /// <summary>Whether the next haul run writes a debug trace.</summary>
        private static bool _Enabled;

        /// <summary>Full trace file path from the latest haul calculation. Empty until that calculation runs.</summary>
        private static string _FilePath = string.Empty;

        /// <summary>
        /// Whether haul debug tracing is on for this application session.
        /// </summary>
        public static bool IsEnabled
        {
            get
            {
                lock (Gate)
                    return _Enabled;
            }
        }

        /// <summary>
        /// Full path of the trace file from the latest haul calculation, including the file name.
        /// Empty until a calculation runs with tracing on, and empty again when tracing is turned off.
        /// </summary>
        public static string FilePath
        {
            get
            {
                lock (Gate)
                    return _FilePath;
            }
        }

        /// <summary>
        /// Folder that receives haul debug trace files.
        /// </summary>
        public static string FolderPath => Path.Combine(Path.GetTempPath(), FILE_NAME_TOKEN);

        /// <summary>
        /// Turns tracing on or off for the rest of this application session.
        /// The trace file name is not chosen here. Each haul calculation allocates its own file.
        /// </summary>
        /// <param name="Enabled">Whether later haul calculations write a debug trace.</param>
        public static void SetEnabled
            (
            bool Enabled
            )
        {
            lock (Gate)
            {
                _Enabled = Enabled;
                // intent: a file chosen for an earlier run must not be reused after the switch changes
                _FilePath = string.Empty;
            }
        }

        /// <summary>
        /// Creates the debug output folder if it is missing.
        /// </summary>
        /// <returns>Full path of the debug output folder.</returns>
        public static string EnsureFolder
            (
            )
        {
            string Folder = FolderPath;
            Directory.CreateDirectory(Folder);
            return Folder;
        }

        /// <summary>
        /// Allocates a new temporary trace file path whose name contains <see cref="FILE_NAME_TOKEN"/>.
        /// The folder is created when it is missing. The file itself is not created.
        /// </summary>
        /// <returns>Full path of a new trace file.</returns>
        public static string CreateFilePath
            (
            )
        {
            string Folder = EnsureFolder();
            string Name = FILE_NAME_TOKEN + "-" + Guid.NewGuid().ToString("N") + TRACE_EXTENSION;
            return Path.Combine(Folder, Name);
        }

        /// <summary>
        /// Copies the session switch onto engine options for one haul calculation.
        /// Tracing stays off unless this session turned it on.
        /// When it is on, this allocates a new trace file so the previous calculation is kept.
        /// An empty path or a folder path is rejected here, before the engine starts planning.
        /// </summary>
        /// <param name="Options">Options about to be planned.</param>
        /// <exception cref="ArgumentException">
        /// Tracing is on and the new path is empty, a folder, or has no file name.
        /// </exception>
        public static void ApplyTo
            (
            HaulBuilder.HaulBuilderOptions Options
            )
        {
            bool Enabled;
            lock (Gate)
                Enabled = _Enabled;

            if (!Enabled)
            {
                Options.EnableDebugTrace = false;
                Options.DebugTracePath = string.Empty;
                return;
            }

            // intent: one file per calculation; reusing the last path overwrites that trace
            string Full = RequireFilePath(CreateFilePath());
            lock (Gate)
            {
                if (!_Enabled)
                {
                    Options.EnableDebugTrace = false;
                    Options.DebugTracePath = string.Empty;
                    return;
                }

                _FilePath = Full;
            }

            Options.DebugTracePath = Full;
            Options.EnableDebugTrace = true;
        }

        /// <summary>
        /// Rejects an empty path or a folder path before a haul run starts.
        /// </summary>
        /// <param name="PathText">Candidate trace file path.</param>
        /// <returns>The full file path.</returns>
        /// <exception cref="ArgumentException">
        /// The path is empty, not a file path, names a folder, or has no file name.
        /// </exception>
        public static string RequireFilePath
            (
            string? PathText
            )
        {
            if (string.IsNullOrWhiteSpace(PathText))
                throw new ArgumentException("Haul debug trace path is empty.", nameof(PathText));

            string Full;
            try
            {
                Full = Path.GetFullPath(PathText);
            }
            catch (Exception Ex) when (Ex is ArgumentException or NotSupportedException)
            {
                throw new ArgumentException("Haul debug trace path is not a file path.", nameof(PathText), Ex);
            }

            // intent: "C:\folder\" has no file name, and an existing directory is not a trace file
            if (string.IsNullOrWhiteSpace(Path.GetFileName(Full)) || Directory.Exists(Full))
                throw new ArgumentException("Haul debug trace path must include a file name.", nameof(PathText));

            return Full;
        }
    }
}
