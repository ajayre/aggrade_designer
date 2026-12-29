using AgGradeDesigner.Core.Export.Generic;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// Asks how detailed the generic export should be, and whether to include the haul routes.
    /// </summary>
    public sealed partial class GenericExportDialogViewModel : ViewModelBase
    {
        /// <summary>
        /// Starts with the usual choices.
        /// </summary>
        /// <param name="HasHaul">Whether the project has a haul plan.</param>
        public GenericExportDialogViewModel
            (
            bool HasHaul
            )
        {
            this.HasHaul = HasHaul;
            _IncludeHaulRoutes = HasHaul;
        }

        /// <summary>Surface tolerances to choose from, in feet.</summary>
        public IReadOnlyList<double> ToleranceOptions { get; } = new[] { 0.01, GenericExportOptions.DEFAULT_TOLERANCE_FT, 0.05, 0.1 };

        /// <summary>Point spacings to choose from, in feet.</summary>
        public IReadOnlyList<double> SpacingOptions { get; } = new[] { 2.0, 4.0, GenericExportOptions.DEFAULT_SPACING_FT, 20.0, 50.0 };

        /// <summary>Whether the project has a haul plan.</summary>
        public bool HasHaul { get; }

        /// <summary>Most the surfaces may differ from the full grid, in feet.</summary>
        [ObservableProperty]
        private double _ToleranceFt = GenericExportOptions.DEFAULT_TOLERANCE_FT;

        /// <summary>Distance between the points, in feet.</summary>
        [ObservableProperty]
        private double _SpacingFt = GenericExportOptions.DEFAULT_SPACING_FT;

        /// <summary>Whether to write the haul routes.</summary>
        [ObservableProperty]
        private bool _IncludeHaulRoutes;

        /// <summary>True when the user went on with the export.</summary>
        [ObservableProperty]
        private bool _Confirmed;

        /// <summary>
        /// Incremented to signal the view to close the dialog.
        /// </summary>
        [ObservableProperty]
        private int _CloseToken;

        /// <summary>
        /// Gives the choices to the exporter.
        /// </summary>
        /// <returns>Export options.</returns>
        public GenericExportOptions ToOptions
            (
            )
        {
            return new GenericExportOptions(ToleranceFt, SpacingFt, IncludeHaulRoutes);
        }

        /// <summary>
        /// Goes on with the export.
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
