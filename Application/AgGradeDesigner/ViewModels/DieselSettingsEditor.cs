using AgGradeDesigner.Core.Haul;

using CommunityToolkit.Mvvm.ComponentModel;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// Diesel price, fuel rate, and drawbar horsepower for the settings dialog.
    /// This is the Diesel group. An empty box leaves that input unset.
    /// The price stays in dollars per gallon. Fuel stays in gallons per hour.
    /// </summary>
    public sealed partial class DieselSettingsEditor : ViewModelBase
    {
        /// <summary>Price in dollars per gallon, independent of the text box.</summary>
        private double? _PricePerGallon;

        /// <summary>Full-load fuel rate in gallons per hour, independent of the text box.</summary>
        private double? _MaxFuelGalPerHour;

        /// <summary>Maximum drawbar horsepower, independent of the text box.</summary>
        private double? _MaxDrawbarHp;

        /// <summary>True while the text boxes are being filled from the stored values.</summary>
        private bool _SuppressWrite;

        /// <summary>
        /// True after the user edits a box. OK then reads the boxes.
        /// An untouched section keeps the stored values.
        /// </summary>
        private bool _Edited;

        /// <summary>Diesel price text. Empty means the price is unset.</summary>
        [ObservableProperty]
        private string _PricePerGallonText = string.Empty;

        /// <summary>Fuel-rate text, in gallons per hour. Empty means unset.</summary>
        [ObservableProperty]
        private string _MaxFuelGalPerHourText = string.Empty;

        /// <summary>Drawbar-horsepower text. Empty means unset.</summary>
        [ObservableProperty]
        private string _MaxDrawbarHpText = string.Empty;

        /// <summary>Catalogue tooltip for the fuel rate.</summary>
        public string MaxFuelDescription => HaulCatalogueText.Description("Diesel.MaxFuelGalPerHour");

        /// <summary>Catalogue tooltip for the diesel price.</summary>
        public string PriceDescription => HaulCatalogueText.Description("Diesel.PricePerGallon");

        /// <summary>Catalogue tooltip for drawbar horsepower.</summary>
        public string DrawbarDescription => HaulCatalogueText.Description("Diesel.MaxDrawbarHp");

        /// <summary>
        /// Loads the diesel inputs into the text boxes.
        /// </summary>
        /// <param name="Source">Project or user haul settings.</param>
        public void Load
            (
            HaulSettings Source
            )
        {
            _PricePerGallon = Source.PricePerGallon;
            _MaxFuelGalPerHour = Source.MaxFuelGalPerHour;
            _MaxDrawbarHp = Source.MaxDrawbarHp;
            _Edited = false;
            PushToDisplay();
        }

        /// <summary>
        /// Writes the text boxes onto a haul settings instance.
        /// </summary>
        /// <param name="Target">Project or user settings to update.</param>
        public void ApplyTo
            (
            HaulSettings Target
            )
        {
            if (_Edited)
                PullFromDisplay();

            Target.PricePerGallon = _PricePerGallon;
            Target.MaxFuelGalPerHour = _MaxFuelGalPerHour;
            Target.MaxDrawbarHp = _MaxDrawbarHp;
        }

        /// <summary>
        /// Records a user edit of the price box.
        /// </summary>
        /// <param name="Value">New price text.</param>
        partial void OnPricePerGallonTextChanged
            (
            string Value
            )
        {
            MarkEdited();
        }

        /// <summary>
        /// Records a user edit of the fuel-rate box.
        /// </summary>
        /// <param name="Value">New fuel-rate text.</param>
        partial void OnMaxFuelGalPerHourTextChanged
            (
            string Value
            )
        {
            MarkEdited();
        }

        /// <summary>
        /// Records a user edit of the horsepower box.
        /// </summary>
        /// <param name="Value">New horsepower text.</param>
        partial void OnMaxDrawbarHpTextChanged
            (
            string Value
            )
        {
            MarkEdited();
        }

        /// <summary>
        /// Marks the section edited unless the boxes are being filled from stored values.
        /// </summary>
        private void MarkEdited
            (
            )
        {
            if (!_SuppressWrite)
                _Edited = true;
        }

        /// <summary>
        /// Copies the stored inputs into the text boxes.
        /// </summary>
        private void PushToDisplay
            (
            )
        {
            _SuppressWrite = true;
            PricePerGallonText = DieselInputFormat.Format(_PricePerGallon);
            MaxFuelGalPerHourText = DieselInputFormat.Format(_MaxFuelGalPerHour);
            MaxDrawbarHpText = DieselInputFormat.Format(_MaxDrawbarHp);
            _SuppressWrite = false;
        }

        /// <summary>
        /// Copies the text boxes into the stored inputs.
        /// </summary>
        private void PullFromDisplay
            (
            )
        {
            if (_SuppressWrite)
                return;

            _PricePerGallon = DieselInputFormat.Parse(PricePerGallonText, _PricePerGallon);
            _MaxFuelGalPerHour = DieselInputFormat.Parse(MaxFuelGalPerHourText, _MaxFuelGalPerHour);
            _MaxDrawbarHp = DieselInputFormat.Parse(MaxDrawbarHpText, _MaxDrawbarHp);
        }
    }
}
