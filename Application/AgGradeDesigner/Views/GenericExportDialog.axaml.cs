using AgGradeDesigner.ViewModels;

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AgGradeDesigner.Views
{
    /// <summary>
    /// Generic export dialog code-behind; closes when the view model signals completion.
    /// </summary>
    public partial class GenericExportDialog : Window
    {
        /// <summary>
        /// Initializes dialog XAML.
        /// </summary>
        public GenericExportDialog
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
            if (DataContext is GenericExportDialogViewModel Vm)
            {
                // Close the modal when Export or Cancel is chosen.
                Vm.PropertyChanged += (_, Args) =>
                {
                    if (Args.PropertyName == nameof(GenericExportDialogViewModel.CloseToken))
                        Close();
                };
            }
        }
    }
}
