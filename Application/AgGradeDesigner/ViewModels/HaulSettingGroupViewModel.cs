using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// One catalogue group in the haul dialog sidebar. Selecting it shows that group's settings.
    /// </summary>
    public sealed partial class HaulSettingGroupViewModel : ViewModelBase
    {
        /// <summary>Dialog that owns sidebar selection.</summary>
        private readonly HaulDialogViewModel _Owner;

        /// <summary>
        /// Creates a sidebar group.
        /// </summary>
        /// <param name="Owner">Dialog that shows the selected group.</param>
        /// <param name="Title">Catalogue group heading.</param>
        /// <param name="Rows">Settings in catalogue order.</param>
        public HaulSettingGroupViewModel
            (
            HaulDialogViewModel Owner,
            string Title,
            IReadOnlyList<HaulSettingRowViewModel> Rows
            )
        {
            _Owner = Owner;
            this.Title = Title;
            this.Rows = Rows;
        }

        /// <summary>Catalogue group heading shown in the sidebar and the content pane.</summary>
        public string Title { get; }

        /// <summary>Settings in this group, in catalogue order.</summary>
        public IReadOnlyList<HaulSettingRowViewModel> Rows { get; }

        /// <summary>Whether this group is the one shown in the content pane.</summary>
        [ObservableProperty]
        private bool _IsSelected;

        /// <summary>
        /// Shows this group's settings and highlights its sidebar entry.
        /// </summary>
        [RelayCommand]
        private void Select
            (
            )
        {
            _Owner.SelectGroup(this);
        }
    }
}
