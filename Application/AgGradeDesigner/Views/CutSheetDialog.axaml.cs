using AgGradeDesigner.ViewModels;

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AgGradeDesigner.Views
{
    /// <summary>
    /// Cut sheet dialog code-behind; closes when the view model signals completion.
    /// </summary>
    public partial class CutSheetDialog : Window
    {
        /// <summary>
        /// Initializes dialog XAML.
        /// </summary>
        public CutSheetDialog
            (
            )
        {
            InitializeComponent();
        }

        /// <summary>
        /// Subscribes to the view model close token after load.
        /// </summary>
        /// <param name="e">Load event arguments.</param>
        protected override void OnLoaded
            (
            RoutedEventArgs e
            )
        {
            base.OnLoaded(e);
            if (DataContext is CutSheetDialogViewModel Vm)
            {
                // Close the modal when Export or Cancel is chosen.
                Vm.PropertyChanged += (_, Args) =>
                {
                    if (Args.PropertyName == nameof(CutSheetDialogViewModel.CloseToken))
                        Close();
                };
            }
        }
    }
}
