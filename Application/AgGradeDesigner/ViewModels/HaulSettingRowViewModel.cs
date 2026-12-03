using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// One catalogue setting shown in the haul dialog.
    /// The tooltip is the catalogue description. The label is the catalogue name in words.
    /// </summary>
    public sealed partial class HaulSettingRowViewModel : ObservableObject
    {
        /// <summary>True while the dialog is filling the control from stored settings.</summary>
        private bool _Suppress;

        /// <summary>
        /// Creates a row for one catalogue entry.
        /// </summary>
        /// <param name="CatalogueName">Property path in <see cref="HaulBuilder.SettingCatalogue"/>.</param>
        /// <param name="Label">Words from that name.</param>
        /// <param name="UnitLabel">Unit shown beside the label. Empty when there is no unit.</param>
        /// <param name="Description">Catalogue sentence used as the tooltip.</param>
        /// <param name="Kind">Which control edits the value.</param>
        /// <param name="Placeholder">Hint when a blank box means a built-in length.</param>
        /// <param name="Choices">Combo entries. Empty unless <paramref name="Kind"/> is a choice.</param>
        public HaulSettingRowViewModel
            (
            string CatalogueName,
            string Label,
            string UnitLabel,
            string Description,
            HaulSettingEditorKind Kind,
            string Placeholder,
            IReadOnlyList<HaulSettingOptionViewModel> Choices
            )
        {
            this.CatalogueName = CatalogueName;
            this.Label = Label;
            this.UnitLabel = UnitLabel;
            this.Description = Description;
            this.Kind = Kind;
            this.Placeholder = Placeholder;
            this.Choices = new ReadOnlyCollection<HaulSettingOptionViewModel>(Choices.ToList());
            Caption = UnitLabel.Length == 0 ? Label : Label + " (" + UnitLabel + ")";
        }

        /// <summary>Catalogue property path.</summary>
        public string CatalogueName { get; }

        /// <summary>Label taken from the catalogue name.</summary>
        public string Label { get; }

        /// <summary>Unit beside the label. Display units replace ft, mm, m, and mph.</summary>
        public string UnitLabel { get; }

        /// <summary>Label plus the unit, for the row caption.</summary>
        public string Caption { get; }

        /// <summary>Catalogue description. This is the tooltip.</summary>
        public string Description { get; }

        /// <summary>Which control edits the value.</summary>
        public HaulSettingEditorKind Kind { get; }

        /// <summary>Hint for a blank length. Empty when blank is not a value.</summary>
        public string Placeholder { get; }

        /// <summary>Combo entries.</summary>
        public ReadOnlyCollection<HaulSettingOptionViewModel> Choices { get; }

        /// <summary>True when the row is a text box.</summary>
        public bool IsNumber =>
            (Kind == HaulSettingEditorKind.Number) || (Kind == HaulSettingEditorKind.BlankNumber);

        /// <summary>True when the row is a switch.</summary>
        public bool IsToggle => Kind == HaulSettingEditorKind.Toggle;

        /// <summary>True when the row is a combo box.</summary>
        public bool IsChoice => Kind == HaulSettingEditorKind.Choice;

        /// <summary>True when the row is a multiline box.</summary>
        public bool IsMultiline => Kind == HaulSettingEditorKind.Multiline;

        /// <summary>Text in the number or multiline box.</summary>
        [ObservableProperty]
        private string _Text = string.Empty;

        /// <summary>Switch value.</summary>
        [ObservableProperty]
        private bool _Toggle;

        /// <summary>Selected combo entry.</summary>
        [ObservableProperty]
        private HaulSettingOptionViewModel? _SelectedChoice;

        /// <summary>True when the pivot switch is on, or the row is not a pivot detail.</summary>
        [ObservableProperty]
        private bool _IsEnabled = true;

        /// <summary>True after the user changes the control.</summary>
        public bool Edited { get; private set; }

        /// <summary>
        /// Raised after the user changes the control.
        /// </summary>
        public event Action<HaulSettingRowViewModel>? UserEdited;

        /// <summary>
        /// Writes the number or multiline box without counting it as a user edit.
        /// </summary>
        /// <param name="Value">Text to show.</param>
        public void SetTextQuiet
            (
            string Value
            )
        {
            _Suppress = true;
            Text = Value;
            _Suppress = false;
        }

        /// <summary>
        /// Writes the switch without counting it as a user edit.
        /// </summary>
        /// <param name="Value">Switch state.</param>
        public void SetToggleQuiet
            (
            bool Value
            )
        {
            _Suppress = true;
            Toggle = Value;
            _Suppress = false;
        }

        /// <summary>
        /// Writes the combo selection without counting it as a user edit.
        /// </summary>
        /// <param name="Value">Entry to select.</param>
        public void SetChoiceQuiet
            (
            HaulSettingOptionViewModel? Value
            )
        {
            _Suppress = true;
            SelectedChoice = Value;
            _Suppress = false;
        }

        /// <summary>
        /// Clears the user-edit flag after the dialog has finished filling the row.
        /// </summary>
        public void ClearEdited
            (
            )
        {
            Edited = false;
        }

        /// <summary>
        /// Records a user edit of the text box.
        /// </summary>
        /// <param name="Value">New text.</param>
        partial void OnTextChanged
            (
            string Value
            )
        {
            MarkUserEdit();
        }

        /// <summary>
        /// Records a user edit of the switch.
        /// </summary>
        /// <param name="Value">New switch state.</param>
        partial void OnToggleChanged
            (
            bool Value
            )
        {
            MarkUserEdit();
        }

        /// <summary>
        /// Records a user edit of the combo box.
        /// </summary>
        /// <param name="Value">New selection.</param>
        partial void OnSelectedChoiceChanged
            (
            HaulSettingOptionViewModel? Value
            )
        {
            MarkUserEdit();
        }

        /// <summary>
        /// Marks the row edited and tells the dialog, unless the dialog is filling the control.
        /// </summary>
        private void MarkUserEdit
            (
            )
        {
            if (_Suppress)
                return;

            Edited = true;
            UserEdited?.Invoke(this);
        }
    }

    /// <summary>
    /// Which control a haul setting row uses.
    /// </summary>
    public enum HaulSettingEditorKind
    {
        /// <summary>A number that is always present.</summary>
        Number,

        /// <summary>A number that may be left blank.</summary>
        BlankNumber,

        /// <summary>An on or off switch.</summary>
        Toggle,

        /// <summary>A fixed list of names.</summary>
        Choice,

        /// <summary>Several lines of text.</summary>
        Multiline
    }
}
