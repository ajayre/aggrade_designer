using AgGradeDesigner.ViewModels;

using Avalonia.Controls;
using Avalonia.Input;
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

        /// <summary>Whether the spacebar is held, so that its repeats do nothing.</summary>
        private bool _SpaceHeld;

        /// <summary>
        /// Initializes dialog XAML.
        /// </summary>
        public HaulAnimationDialog
            (
            )
        {
            InitializeComponent();

            // The window sees the key before the control with the focus, which would otherwise be pressed by it.
            AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
            AddHandler(KeyUpEvent, OnPreviewKeyUp, RoutingStrategies.Tunnel);
            DataContextChanged += (_, _) =>
            {
                if (DataContext is HaulAnimationDialogViewModel ViewModel)
                    ViewModel.PickSavePath = PickSavePathAsync;
            };
        }

        /// <summary>
        /// Plays or pauses with the spacebar, whichever control has the focus.
        /// </summary>
        /// <param name="Sender">This dialog.</param>
        /// <param name="Args">Key event arguments.</param>
        private void OnPreviewKeyDown
            (
            object? Sender,
            KeyEventArgs Args
            )
        {
            if ((Args.Key != Key.Space) || (Args.KeyModifiers != KeyModifiers.None))
                return;

            Args.Handled = true;
            if (!_SpaceHeld && (DataContext is HaulAnimationDialogViewModel { IsIdle: true } ViewModel))
                ViewModel.TogglePlayCommand.Execute(null);
            _SpaceHeld = true;
        }

        /// <summary>
        /// Notes that the spacebar was let go.
        /// </summary>
        /// <param name="Sender">This dialog.</param>
        /// <param name="Args">Key event arguments.</param>
        private void OnPreviewKeyUp
            (
            object? Sender,
            KeyEventArgs Args
            )
        {
            if (Args.Key != Key.Space)
                return;

            Args.Handled = true;
            _SpaceHeld = false;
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
