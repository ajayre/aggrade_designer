using Avalonia.Controls;
using Avalonia.Interactivity;

using AgGradeDesigner.ViewModels;

namespace AgGradeDesigner.Controls
{
    /// <summary>
    /// Slice lines and their cross section, docked under the field viewer.
    /// </summary>
    public partial class SlicePalettePanel : UserControl
    {
        /// <summary>
        /// Creates the panel.
        /// </summary>
        public SlicePalettePanel
            (
            )
        {
            InitializeComponent();
        }

        /// <summary>
        /// Selects a slice when its name is clicked. The box takes the click, so the list does not see it.
        /// </summary>
        /// <param name="Sender">Name box.</param>
        /// <param name="Args">Event arguments.</param>
        private void OnNameGotFocus
            (
            object? Sender,
            RoutedEventArgs Args
            )
        {
            if (DataContext is SlicePaletteViewModel Panel && (Sender as Control)?.DataContext is SliceRowViewModel Row)
                Panel.SelectedRow = Row;
        }

        /// <summary>
        /// Puts the old name back when the box is left blank.
        /// </summary>
        /// <param name="Sender">Name box.</param>
        /// <param name="Args">Event arguments.</param>
        private void OnNameLostFocus
            (
            object? Sender,
            RoutedEventArgs Args
            )
        {
            ((Sender as Control)?.DataContext as SliceRowViewModel)?.RestoreBlankName();
        }
    }
}
