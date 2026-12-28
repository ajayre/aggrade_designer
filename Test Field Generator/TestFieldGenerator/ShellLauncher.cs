using System.Diagnostics;

namespace TestFieldGenerator
{
    /// <summary>
    /// Opens links and folders with whatever Windows normally uses for them.
    /// </summary>
    static internal class ShellLauncher
    {
        /// <summary>
        /// Opens a link or folder
        /// </summary>
        /// <param name="Target">Web address or folder path</param>
        static public void Open
            (
            string Target
            )
        {
            using Process? Started = Process.Start(new ProcessStartInfo(Target) { UseShellExecute = true });
        }
    }
}
