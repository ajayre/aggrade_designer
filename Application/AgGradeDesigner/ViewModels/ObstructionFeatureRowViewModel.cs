using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// One obstruction row in the Features palette.
    /// </summary>
    public sealed partial class ObstructionFeatureRowViewModel : ViewModelBase
    {
        /// <summary>Called when the user clicks Edit for this obstruction.</summary>
        private readonly Action<string> _Edit;

        /// <summary>Called when the user clicks Delete for this obstruction.</summary>
        private readonly Func<string, Task> _Delete;

        /// <summary>
        /// Creates an obstruction row.
        /// </summary>
        /// <param name="Id">Committed obstruction id, or a draft token.</param>
        /// <param name="NameText">Name of the obstruction.</param>
        /// <param name="SizeText">Area and number of corners.</param>
        /// <param name="ShowEditButton">True when Edit and Delete should be shown.</param>
        /// <param name="IsLiveEdit">True when this is the obstruction being drawn or edited. The row is highlighted.</param>
        /// <param name="IsAlternate">True for the second, fourth, and later stripe.</param>
        /// <param name="Edit">Edit command handler.</param>
        /// <param name="Delete">Delete command handler. It asks the user to confirm.</param>
        public ObstructionFeatureRowViewModel
            (
            string Id,
            string NameText,
            string SizeText,
            bool ShowEditButton,
            bool IsLiveEdit,
            bool IsAlternate,
            Action<string> Edit,
            Func<string, Task> Delete
            )
        {
            this.Id = Id;
            this.ShowEditButton = ShowEditButton;
            this.IsLiveEdit = IsLiveEdit;
            this.IsAlternate = IsAlternate;
            _NameText = NameText;
            _SizeText = SizeText;
            _Edit = Edit;
            _Delete = Delete;
        }

        /// <summary>Committed obstruction id, or a draft token.</summary>
        public string Id { get; }

        /// <summary>True when the Edit and Delete buttons are shown.</summary>
        public bool ShowEditButton { get; }

        /// <summary>True when this is the obstruction being drawn or edited.</summary>
        public bool IsLiveEdit { get; }

        /// <summary>True when this row uses the alternate list stripe.</summary>
        public bool IsAlternate { get; }

        /// <summary>Name of the obstruction, as written on the map.</summary>
        [ObservableProperty]
        private string _NameText;

        /// <summary>Area and number of corners.</summary>
        [ObservableProperty]
        private string _SizeText;

        /// <summary>
        /// Starts edit mode for this obstruction.
        /// </summary>
        [RelayCommand]
        private void Edit
            (
            )
        {
            _Edit(Id);
        }

        /// <summary>
        /// Deletes this obstruction after the palette asks for confirmation.
        /// </summary>
        [RelayCommand]
        private Task Delete
            (
            )
        {
            return _Delete(Id);
        }
    }
}
