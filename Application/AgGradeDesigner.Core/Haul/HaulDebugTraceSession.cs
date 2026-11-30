namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Session-only haul debug trace switch. Off until the settings dialog turns it on.
    /// The choice is not stored in the project or the user settings file.
    /// When it is on, <see cref="FilePath"/> is the trace file for the next haul runs,
    /// and <see cref="HaulOptionsBuilder"/> copies it onto <see cref="HaulBuilder.HaulBuilderOptions"/>
    /// before planning starts.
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

        /// <summary>Full trace file path while <see cref="_Enabled"/> is true. Empty when tracing is off.</summary>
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
        /// Full path of the trace file, including the file name. Empty when tracing is off.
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
        /// Turning it on stores <paramref name="FilePath"/>. A blank path gets a new temporary file name.
        /// </summary>
        /// <param name="Enabled">Whether later haul runs write a debug trace.</param>
        /// <param name="FilePath">
        /// Full trace file path. Ignored when turning tracing off.
        /// When turning tracing on, a blank value allocates a new temporary file.
        /// </param>
        /// <exception cref="ArgumentException">
        /// Tracing is being turned on and the path is empty, a folder, or has no file name.
        /// </exception>
        public static void SetEnabled
            (
            bool Enabled,
            string? FilePath = null
            )
        {
            if (!Enabled)
            {
                lock (Gate)
                {
                    _Enabled = false;
                    _FilePath = string.Empty;
                }

                return;
            }

            string PathText = string.IsNullOrWhiteSpace(FilePath) ? CreateFilePath() : FilePath;
            string Full = RequireFilePath(PathText);
            string? Folder = Path.GetDirectoryName(Full);
            if (!string.IsNullOrEmpty(Folder))
                Directory.CreateDirectory(Folder);

            lock (Gate)
            {
                _Enabled = true;
                _FilePath = Full;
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
        /// Copies the session switch onto engine options.
        /// Tracing stays off unless this session turned it on.
        /// An empty path or a folder path is rejected here, before the engine starts planning.
        /// </summary>
        /// <param name="Options">Options about to be planned.</param>
        /// <exception cref="ArgumentException">
        /// Tracing is on and the stored path is empty, a folder, or has no file name.
        /// </exception>
        public static void ApplyTo
            (
            HaulBuilder.HaulBuilderOptions Options
            )
        {
            bool Enabled;
            string PathText;
            lock (Gate)
            {
                Enabled = _Enabled;
                PathText = _FilePath;
            }

            if (!Enabled)
            {
                Options.EnableDebugTrace = false;
                Options.DebugTracePath = string.Empty;
                return;
            }

            // intent: the engine also rejects a bad path, but planning must not start with one
            Options.DebugTracePath = RequireFilePath(PathText);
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
