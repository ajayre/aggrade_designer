using CommunityToolkit.Mvvm.ComponentModel;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// One number or switch in the haul dialog.
    /// </summary>
    public sealed partial class HaulSettingRowViewModel : ObservableObject
    {
        /// <summary>
        /// Creates a row.
        /// </summary>
        /// <param name="CatalogueName">Setting name.</param>
        /// <param name="Label">Text beside the box.</param>
        /// <param name="UnitLabel">Shown unit, or empty.</param>
        /// <param name="Description">Tooltip.</param>
        /// <param name="Text">Stored value in shown units.</param>
        /// <param name="Switch">Stored state of an on/off setting, or null for a number.</param>
        public HaulSettingRowViewModel
            (
            string CatalogueName,
            string Label,
            string UnitLabel,
            string Description,
            string Text,
            bool? Switch = null
            )
        {
            this.CatalogueName = CatalogueName;
            this.Label = Label;
            this.UnitLabel = UnitLabel;
            this.Description = Description;
            Caption = UnitLabel.Length == 0 ? Label : Label + " (" + UnitLabel + ")";
            _Text = Text;
            IsSwitch = Switch.HasValue;
            _IsOn = Switch ?? false;
        }

        /// <summary>Setting name.</summary>
        public string CatalogueName { get; }

        /// <summary>Text beside the box, without the unit.</summary>
        public string Label { get; }

        /// <summary>Shown unit, or empty.</summary>
        public string UnitLabel { get; }

        /// <summary>Label and unit.</summary>
        public string Caption { get; }

        /// <summary>Tooltip.</summary>
        public string Description { get; }

        /// <summary>True for an on/off setting.</summary>
        public bool IsSwitch { get; }

        /// <summary>State of an on/off setting.</summary>
        [ObservableProperty]
        private bool _IsOn;

        /// <summary>Text in the box.</summary>
        [ObservableProperty]
        private string _Text;

        /// <summary>True after the user changed the box.</summary>
        public bool Edited { get; private set; }

        /// <summary>
        /// Notes that the user changed the switch.
        /// </summary>
        /// <param name="value">New state.</param>
        partial void OnIsOnChanged
            (
            bool value
            )
        {
            Edited = true;
        }

        /// <summary>
        /// Notes that the user changed the box.
        /// </summary>
        /// <param name="value">New text.</param>
        partial void OnTextChanged
            (
            string value
            )
        {
            Edited = true;
        }
    }
}
