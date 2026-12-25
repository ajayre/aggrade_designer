namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// The haul debug output switch. It is off when Designer starts, and is not saved in the project or the user settings.
    /// While it is on, each haul calculation writes its own file.
    /// </summary>
    public static class HaulDebugTraceSession
    {
        /// <summary>Start of every haul debug file name.</summary>
        public const string FILE_NAME_PREFIX = "haulbuilder_";

        /// <summary>Whether haul calculations write a debug file.</summary>
        public static bool IsEnabled { get; private set; }

        /// <summary>Folder that receives the haul debug files, and the Designer debug logs.</summary>
        public static string FolderPath => Path.Combine(Path.GetTempPath(), "aggrade");

        /// <summary>
        /// Turns haul debug output on or off until Designer closes.
        /// </summary>
        /// <param name="Enabled">Whether later haul calculations write a debug file.</param>
        public static void SetEnabled
            (
            bool Enabled
            )
        {
            IsEnabled = Enabled;
        }

        /// <summary>
        /// Names the file for the next haul calculation. Every call gives a new name, so no earlier file is lost.
        /// </summary>
        /// <returns>Full path of a file that does not exist yet, or an empty string when the switch is off.</returns>
        public static string NextFilePath
            (
            )
        {
            if (!IsEnabled)
                return string.Empty;

            // The time sorts the files. The rest keeps two calculations in the same moment apart.
            string Unique = Guid.NewGuid().ToString("N")[..6];
            return Path.Combine(FolderPath, $"{FILE_NAME_PREFIX}{DateTime.Now:yyyyMMdd_HHmmss}_{Unique}.txt");
        }
    }
}
