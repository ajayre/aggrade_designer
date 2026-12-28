namespace TestFieldGenerator
{
    /// <summary>
    /// Application entry point.
    /// </summary>
    static internal class Program
    {
        /// <summary>
        /// Starts the application
        /// </summary>
        [STAThread]
        static private void Main
            (
            )
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
        }
    }
}
