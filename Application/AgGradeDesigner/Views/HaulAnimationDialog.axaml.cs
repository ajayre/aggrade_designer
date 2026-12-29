using AgGradeDesigner.ViewModels;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace AgGradeDesigner.Views
{
    /// <summary>
    /// Haul animation dialog code-behind: the save picker and closing.
    /// </summary>
    public partial class HaulAnimationDialog : Window
    {
        /// <summary>File name offered when saving, without its extension.</summary>
        private const string SUGGESTED_NAME = "haul animation";

        /// <summary>
        /// Initializes dialog XAML.
        /// </summary>
        public HaulAnimationDialog
            (
            )
        {
            InitializeComponent();
            DataContextChanged += (_, _) =>
            {
                if (DataContext is HaulAnimationDialogViewModel ViewModel)
                    ViewModel.PickSavePath = PickSavePathAsync;
            };
        }

        /// <summary>
        /// Stops the work of the dialog when it closes.
        /// </summary>
        /// <param name="e">Close event arguments.</param>
        protected override void OnClosed
            (
            EventArgs e
            )
        {
            (DataContext as HaulAnimationDialogViewModel)?.Close();
            base.OnClosed(e);
        }

        /// <summary>
        /// Asks where to save the video. The picker belongs to this dialog, so it opens in front of it.
        /// </summary>
        /// <param name="Extensions">Allowed file extensions, best first.</param>
        /// <returns>Chosen path, or null.</returns>
        private async Task<string?> PickSavePathAsync
            (
            IReadOnlyList<string> Extensions
            )
        {
            IStorageFile? File = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export Animation",
                SuggestedFileName = SUGGESTED_NAME + Extensions[0],
                DefaultExtension = Extensions[0].TrimStart('.'),
                FileTypeChoices = Extensions
                    .Select(Extension => new FilePickerFileType($"{Extension.TrimStart('.').ToUpperInvariant()} video") { Patterns = new[] { "*" + Extension } })
                    .ToList()
            });
            return File?.Path.LocalPath;
        }

        /// <summary>
        /// Closes the dialog.
        /// </summary>
        /// <param name="Sender">Close button.</param>
        /// <param name="Args">Click arguments.</param>
        private void OnCloseClick
            (
            object? Sender,
            RoutedEventArgs Args
            )
        {
            Close();
        }
    }
}
