using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace TestFieldGenerator
{
    /// <summary>
    /// Main window. It hosts the page in the Web folder, which holds the map and all the controls, and
    /// passes the page's requests to a <see cref="HostBridge"/>.
    /// </summary>
    internal class MainForm : Form
    {
        /// <summary>
        /// Made-up host name the page is served from. The .example ending is reserved, so it can never
        /// clash with a real site.
        /// </summary>
        private const string PAGE_HOST = "test-field-generator.example";

        /// <summary>Starting window width in pixels at 100% scaling.</summary>
        private const int START_WIDTH = 1280;

        /// <summary>Starting window height in pixels at 100% scaling.</summary>
        private const int START_HEIGHT = 820;

        /// <summary>Name of the icon stored inside the program.</summary>
        private const string ICON_RESOURCE_NAME = "TestFieldGenerator.ico";

        /// <summary>Smallest usable window width in pixels at 100% scaling.</summary>
        private const int MIN_WIDTH = 800;

        /// <summary>Smallest usable window height in pixels at 100% scaling.</summary>
        private const int MIN_HEIGHT = 560;

        /// <summary>Browser control that shows the page.</summary>
        private readonly WebView2 _Browser;

        /// <summary>Handles the page's requests. Created once the browser is ready.</summary>
        private HostBridge? _Bridge;

        /// <summary>
        /// Creates the window
        /// </summary>
        public MainForm
            (
            )
        {
            Text = "AgGrade Test Field Generator";
            Icon = LoadIcon();
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = LogicalToDeviceUnits(new Size(START_WIDTH, START_HEIGHT));
            MinimumSize = LogicalToDeviceUnits(new Size(MIN_WIDTH, MIN_HEIGHT));

            _Browser = new WebView2 { Dock = DockStyle.Fill };
            Controls.Add(_Browser);
        }

        /// <summary>
        /// Loads the window icon with all its sizes, so the title bar and taskbar each get a sharp one
        /// </summary>
        /// <returns>The program's icon</returns>
        static private Icon LoadIcon
            (
            )
        {
            using Stream Source = typeof(MainForm).Assembly.GetManifestResourceStream(ICON_RESOURCE_NAME)
                ?? throw new InvalidOperationException("The program icon is missing from the build.");
            return new Icon(Source);
        }

        /// <summary>
        /// Starts the browser once the window exists
        /// </summary>
        /// <param name="e">Event details</param>
        protected override async void OnLoad
            (
            EventArgs e
            )
        {
            base.OnLoad(e);

            try
            {
                // Keep browser data out of the program folder, which may be read-only or synced by OneDrive.
                CoreWebView2Environment BrowserEnvironment = await CoreWebView2Environment.CreateAsync(
                    userDataFolder: Path.Combine(AppSettings.DataFolder, "WebView2"));
                await _Browser.EnsureCoreWebView2Async(BrowserEnvironment);

                CoreWebView2 Core = _Browser.CoreWebView2;
                Core.Settings.AreDefaultContextMenusEnabled = false;
                Core.Settings.IsStatusBarEnabled = false;
                Core.SetVirtualHostNameToFolderMapping(
                    PAGE_HOST,
                    Path.Combine(AppContext.BaseDirectory, "Web"),
                    CoreWebView2HostResourceAccessKind.DenyCors);

                // Links such as the map credits open in the normal browser and never replace the page.
                Core.NewWindowRequested += OnNewWindowRequested;

                _Bridge = new HostBridge(this, Core);
                Core.Navigate($"https://{PAGE_HOST}/index.html");
            }
            catch (Exception Failure)
            {
                MessageBox.Show(
                    this,
                    $"The map could not start. Make sure the Microsoft Edge WebView2 Runtime is installed.\n\n{Failure.Message}",
                    Text,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                Close();
            }
        }

        /// <summary>
        /// Releases the network connection with the window
        /// </summary>
        /// <param name="disposing">True when called from Dispose</param>
        protected override void Dispose
            (
            bool disposing
            )
        {
            if (disposing) _Bridge?.Dispose();
            base.Dispose(disposing);
        }

        /// <summary>
        /// Opens a clicked link in the user's normal browser
        /// </summary>
        /// <param name="sender">Browser that raised the event</param>
        /// <param name="e">Link details</param>
        private void OnNewWindowRequested
            (
            object? sender,
            CoreWebView2NewWindowRequestedEventArgs e
            )
        {
            e.Handled = true;

            // Only web links are passed on, so nothing on the page can start a local program.
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out Uri? Link) && (Link.Scheme == Uri.UriSchemeHttps)) ShellLauncher.Open(Link.AbsoluteUri);
        }
    }
}
