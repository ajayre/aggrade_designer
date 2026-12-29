using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// One exclusion row in the Features palette.
    /// </summary>
    public sealed partial class ExclusionFeatureRowViewModel : ViewModelBase
    {
        /// <summary>Called when the user clicks Edit for this exclusion.</summary>
        private readonly Action<string> _Edit;

        /// <summary>Called when the user clicks Delete for this exclusion.</summary>
        private readonly Func<string, Task> _Delete;

        /// <summary>Called when the user changes the Ignore box for this exclusion.</summary>
        private readonly Action<string, bool> _SetIgnored;

        /// <summary>
        /// Creates an exclusion row.
        /// </summary>
        /// <param name="Id">Committed exclusion id, or a draft token.</param>
        /// <param name="NameText">Name of the exclusion.</param>
        /// <param name="SizeText">Area and number of corners.</param>
        /// <param name="ShowEditButton">True when Edit and Delete should be shown.</param>
        /// <param name="IsLiveEdit">True when this is the exclusion being drawn or edited. The row is highlighted.</param>
        /// <param name="IsAlternate">True for the second, fourth, and later stripe.</param>
        /// <param name="Edit">Edit command handler.</param>
        /// <param name="Delete">Delete command handler. It asks the user to confirm.</param>
        /// <param name="IsIgnored">True when the area counts as outside the field.</param>
        /// <param name="SetIgnored">Ignore box handler.</param>
        public ExclusionFeatureRowViewModel
            (
            string Id,
            string NameText,
            string SizeText,
            bool ShowEditButton,
            bool IsLiveEdit,
            bool IsAlternate,
            Action<string> Edit,
            Func<string, Task> Delete,
            bool IsIgnored,
            Action<string, bool> SetIgnored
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
            _IsIgnored = IsIgnored;
            _SetIgnored = SetIgnored;
        }

        /// <summary>Committed exclusion id, or a draft token.</summary>
        public string Id { get; }

        /// <summary>True when the Edit and Delete buttons are shown.</summary>
        public bool ShowEditButton { get; }

        /// <summary>True when this is the exclusion being drawn or edited.</summary>
        public bool IsLiveEdit { get; }

        /// <summary>True when this row uses the alternate list stripe.</summary>
        public bool IsAlternate { get; }

        /// <summary>Name of the exclusion, as written on the map.</summary>
        [ObservableProperty]
        private string _NameText;

        /// <summary>Area and number of corners.</summary>
        [ObservableProperty]
        private string _SizeText;

        /// <summary>True when the area counts as outside the field, and none of its ground is used or shown.</summary>
        [ObservableProperty]
        private bool _IsIgnored;

        /// <summary>
        /// Stores a change of the Ignore box.
        /// </summary>
        /// <param name="Value">True when the area is now ignored.</param>
        partial void OnIsIgnoredChanged
            (
            bool Value
            )
        {
            _SetIgnored(Id, Value);
        }

        /// <summary>
        /// Starts edit mode for this exclusion.
        /// </summary>
        [RelayCommand]
        private void Edit
            (
            )
        {
            _Edit(Id);
        }

        /// <summary>
        /// Deletes this exclusion after the palette asks for confirmation.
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
