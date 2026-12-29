using System.Diagnostics;

using AgGradeDesigner.Core.Lidar;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Services;

using Avalonia.Controls;

using Microsoft.Web.WebView2.Core;

namespace AgGradeDesigner.Views
{
    /// <summary>
    /// Lets the user outline a field on a map and generate a survey of it from USGS elevations. The page in the
    /// Web folder holds the map and all the controls, and a <see cref="LidarPageBridge"/> answers its requests.
    /// </summary>
    public partial class UsgsLidarDialog : Window
    {
        /// <summary>
        /// Made-up host name the page is served from. The .example ending is reserved, so it can never
        /// clash with a real site.
        /// </summary>
        private const string PAGE_HOST = "aggrade-designer.example";

        /// <summary>Folder beside the program that holds the page.</summary>
        private const string PAGE_FOLDER = "Web";

        /// <summary>Folder for the browser's private files, under local application data.</summary>
        private const string BROWSER_DATA_FOLDER = "WebView2";

        /// <summary>Answers the page's requests. Created once the browser is ready.</summary>
        private LidarPageBridge? _Bridge;

        /// <summary>True once the window has closed.</summary>
        private bool _IsClosed;

        /// <summary>
        /// Initializes dialog XAML.
        /// </summary>
        public UsgsLidarDialog
            (
            )
        {
            InitializeComponent();
        }

        /// <summary>Generated survey, or null when the user closed the window without generating one.</summary>
        public GeneratedSurvey? Result { get; private set; }

        /// <summary>Why the map could not start, or null when it did.</summary>
        public string? StartError { get; private set; }

        /// <summary>
        /// Starts the browser once the window exists.
        /// </summary>
        /// <param name="e">Event details.</param>
        protected override async void OnOpened
            (
            EventArgs e
            )
        {
            base.OnOpened(e);

            try
            {
                // Browser data stays out of the program folder, which is read-only when installed.
                string DataFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    UserSettingsStore.APPLICATION_FOLDER_NAME,
                    BROWSER_DATA_FOLDER);
                CoreWebView2? Browser = await Page.StartAsync(DataFolder);
                if ((Browser == null) || _IsClosed) return;

                Browser.Settings.AreDefaultContextMenusEnabled = false;
                Browser.Settings.IsStatusBarEnabled = false;
                Browser.SetVirtualHostNameToFolderMapping(
                    PAGE_HOST,
                    Path.Combine(AppContext.BaseDirectory, PAGE_FOLDER),
                    CoreWebView2HostResourceAccessKind.DenyCors);

                // Links such as the map credits open in the normal browser and never replace the page.
                Browser.NewWindowRequested += OnNewWindowRequested;

                _Bridge = new LidarPageBridge(this, Browser, OnGenerated);
                Browser.Navigate($"https://{PAGE_HOST}/index.html");
            }
            catch (Exception Failure)
            {
                // Closing the window early also makes the browser fail to start, and that is not an error.
                if (_IsClosed) return;
                StartError = $"The map could not start. Make sure the Microsoft Edge WebView2 Runtime is installed.\n\n{Failure.Message}";
                Close();
            }
        }

        /// <summary>
        /// Stops any download that is still running.
        /// </summary>
        /// <param name="e">Event details.</param>
        protected override void OnClosed
            (
            EventArgs e
            )
        {
            _IsClosed = true;
            _Bridge?.Dispose();
            base.OnClosed(e);
        }

        /// <summary>
        /// Keeps the finished survey for the caller and closes the window.
        /// </summary>
        /// <param name="Generated">Generated survey.</param>
        private void OnGenerated
            (
            GeneratedSurvey Generated
            )
        {
            Result = Generated;
            Close();
        }

        /// <summary>
        /// Opens a clicked link in the user's normal browser.
        /// </summary>
        /// <param name="sender">Browser that raised the event.</param>
        /// <param name="e">Link details.</param>
        private void OnNewWindowRequested
            (
            object? sender,
            CoreWebView2NewWindowRequestedEventArgs e
            )
        {
            e.Handled = true;

            // Only web links are passed on, so nothing on the page can start a local program.
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out Uri? Link) && (Link.Scheme == Uri.UriSchemeHttps))
            {
                using Process? Started = Process.Start(new ProcessStartInfo(Link.AbsoluteUri) { UseShellExecute = true });
            }
        }
    }
}
