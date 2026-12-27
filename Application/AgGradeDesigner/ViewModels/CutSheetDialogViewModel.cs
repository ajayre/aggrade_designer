using AgGradeDesigner.Core.Models;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// Asks for the landowner and USDA numbers before a cut sheet is exported.
    /// </summary>
    public sealed partial class CutSheetDialogViewModel : ViewModelBase
    {
        /// <summary>
        /// Fills the boxes with what the project already has.
        /// </summary>
        /// <param name="Property">Details saved in the project.</param>
        public CutSheetDialogViewModel
            (
            PropertyDetails Property
            )
        {
            _Landowner = Property.Landowner;
            _County = Property.County;
            _FarmNumber = Property.FarmNumber;
            _TractNumber = Property.TractNumber;
        }

        /// <summary>Landowner's name.</summary>
        [ObservableProperty]
        private string? _Landowner;

        /// <summary>County and state.</summary>
        [ObservableProperty]
        private string? _County;

        /// <summary>USDA farm number.</summary>
        [ObservableProperty]
        private string? _FarmNumber;

        /// <summary>USDA tract number.</summary>
        [ObservableProperty]
        private string? _TractNumber;

        /// <summary>True when the user went on with the export.</summary>
        [ObservableProperty]
        private bool _Confirmed;

        /// <summary>
        /// Incremented to signal the view to close the dialog.
        /// </summary>
        [ObservableProperty]
        private int _CloseToken;

        /// <summary>
        /// Copies the boxes to the project.
        /// </summary>
        /// <param name="Property">Details saved in the project.</param>
        /// <returns>True when anything changed.</returns>
        public bool ApplyTo
            (
            PropertyDetails Property
            )
        {
            (string, string, string, string) Before = (Property.Landowner, Property.County, Property.FarmNumber, Property.TractNumber);
            Property.Landowner = Landowner ?? string.Empty;
            Property.County = County ?? string.Empty;
            Property.FarmNumber = FarmNumber ?? string.Empty;
            Property.TractNumber = TractNumber ?? string.Empty;
            return Before != (Property.Landowner, Property.County, Property.FarmNumber, Property.TractNumber);
        }

        /// <summary>
        /// Goes on with the export. Blank boxes are fine.
        /// </summary>
        [RelayCommand]
        private void Export
            (
            )
        {
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Closes the dialog without exporting.
        /// </summary>
        [RelayCommand]
        private void Cancel
            (
            )
        {
            Confirmed = false;
            CloseToken++;
        }
    }
}
