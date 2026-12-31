using System.Globalization;

using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Core.Water;
using AgGradeDesigner.Services;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>One soil in the list.</summary>
    /// <param name="Soil">Soil.</param>
    /// <param name="Text">What the list shows.</param>
    public sealed record SoilOption(SoilType Soil, string Text)
    {
        /// <inheritdoc/>
        public override string ToString
            (
            )
        {
            return Text;
        }
    }

    /// <summary>One wetness in the list.</summary>
    /// <param name="Wetness">Wetness.</param>
    /// <param name="Text">What the list shows.</param>
    public sealed record WetnessOption(SoilWetness Wetness, string Text)
    {
        /// <inheritdoc/>
        public override string ToString
            (
            )
        {
            return Text;
        }
    }

    /// <summary>
    /// View model for the Water dialog (WATER-SPEC §7.1).
    /// </summary>
    public sealed partial class WaterDialogViewModel : ViewModelBase
    {
        /// <summary>Working copy of water settings edited in the dialog session.</summary>
        private WaterSettings _SessionSettings = new WaterSettings();

        /// <summary>Display unit system used for rainfall labels and conversions.</summary>
        private DisplayUnitSystem _DisplayUnitSystem;

        /// <summary>
        /// Initializes water settings bindings from the active project.
        /// </summary>
        /// <param name="ProjectSettings">Project water settings to edit.</param>
        /// <param name="DisplayUnitSystem">Active display unit system.</param>
        public WaterDialogViewModel
            (
            WaterSettings ProjectSettings,
            DisplayUnitSystem DisplayUnitSystem
            )
        {
            _DisplayUnitSystem = DisplayUnitSystem;
            _SessionSettings = ProjectSettings.Clone();
            ApplySessionToBindings();
        }

        /// <summary>True while code fills the soil, the wetness or the curve number, so they do not set each other.</summary>
        private bool _IsFilling;

        /// <summary>Soils to choose from.</summary>
        public IReadOnlyList<SoilOption> SoilOptions { get; } =
        [
            new SoilOption(SoilType.Sand, "Sand"),
            new SoilOption(SoilType.LoamySand, "Loamy sand"),
            new SoilOption(SoilType.SandyLoam, "Sandy loam"),
            new SoilOption(SoilType.Loam, "Loam"),
            new SoilOption(SoilType.SiltLoam, "Silt loam"),
            new SoilOption(SoilType.SandyClayLoam, "Sandy clay loam"),
            new SoilOption(SoilType.ClayLoam, "Clay loam"),
            new SoilOption(SoilType.SiltyClayLoam, "Silty clay loam"),
            new SoilOption(SoilType.SandyClay, "Sandy clay"),
            new SoilOption(SoilType.SiltyClay, "Silty clay"),
            new SoilOption(SoilType.Clay, "Clay"),
        ];

        /// <summary>How wet the ground can be.</summary>
        public IReadOnlyList<WetnessOption> WetnessOptions { get; } =
        [
            new WetnessOption(SoilWetness.Dry, "Dry"),
            new WetnessOption(SoilWetness.Normal, "Normal"),
            new WetnessOption(SoilWetness.Wet, "Wet from earlier rain"),
        ];

        /// <summary>Chosen soil, or null when the curve number is no choice of the list.</summary>
        [ObservableProperty]
        private SoilOption? _Soil;

        /// <summary>Chosen wetness, or null when the curve number is no choice of the list.</summary>
        [ObservableProperty]
        private WetnessOption? _Wetness;

        /// <summary>How much of the rain runs off, or empty while an input cannot be read.</summary>
        [ObservableProperty]
        private string _RunoffText = string.Empty;

        /// <summary>True when the user clicked OK.</summary>
        [ObservableProperty]
        private bool _Confirmed;

        /// <summary>Incremented to request dialog close from the view.</summary>
        [ObservableProperty]
        private int _CloseToken;

        /// <summary>Ponding rainfall shown in display units.</summary>
        [ObservableProperty]
        private string _PondingRainfallDisplay = "0";

        /// <summary>Ponding curve number shown as a whole number.</summary>
        [ObservableProperty]
        private string _PondingCurveNumberDisplay = "0";

        /// <summary>Minimum pond depth shown in display units.</summary>
        [ObservableProperty]
        private string _MinimumPondDepthDisplay = "0";

        /// <summary>Unit suffix for ponding rainfall labels.</summary>
        public string RainfallUnitSuffix => WaterDisplayUnitConverter.RainfallUnitSuffix(_DisplayUnitSystem);

        /// <summary>Unit suffix for minimum pond depth labels.</summary>
        public string DepthUnitSuffix => WaterDisplayUnitConverter.DepthUnitSuffix(_DisplayUnitSystem);

        /// <summary>
        /// Loads dialog controls from the active project's water settings.
        /// </summary>
        /// <param name="ProjectSettings">Project water settings.</param>
        /// <param name="DisplayUnitSystem">Active display unit system.</param>
        public void LoadFrom
            (
            WaterSettings ProjectSettings,
            DisplayUnitSystem DisplayUnitSystem
            )
        {
            _DisplayUnitSystem = DisplayUnitSystem;
            _SessionSettings = ProjectSettings.Clone();
            ApplySessionToBindings();
        }

        /// <summary>
        /// Returns accepted water settings after successful validation.
        /// </summary>
        /// <returns>Canonical water settings written to the project on OK.</returns>
        public WaterSettings ToWaterSettings
            (
            )
        {
            return _SessionSettings.Clone();
        }

        /// <summary>
        /// Validates inputs and closes the dialog with accepted settings.
        /// </summary>
        [RelayCommand]
        private void Ok
            (
            )
        {
            if (!TryReadAndValidateInputs(out string ErrorMessage))
            {
                _ = DialogService.ShowMessageAsync("Water settings", ErrorMessage);
                return;
            }

            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Closes the dialog without applying session edits.
        /// </summary>
        [RelayCommand]
        private void Cancel
            (
            )
        {
            Confirmed = false;
            CloseToken++;
        }

        /// <summary>
        /// Copies session settings into bound display strings.
        /// </summary>
        private void ApplySessionToBindings
            (
            )
        {
            PondingRainfallDisplay = WaterDisplayUnitConverter.FormatRainfall(_SessionSettings.PondingRainfallMm, _DisplayUnitSystem);
            PondingCurveNumberDisplay = _SessionSettings.PondingCurveNumber.ToString(CultureInfo.InvariantCulture);
            uint DisplayDepth = WaterDisplayUnitConverter.ToDisplayDepth(
                _SessionSettings.MinimumPondDepthMm,
                _DisplayUnitSystem);
            MinimumPondDepthDisplay = DisplayDepth.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Reads the rain in millimetres.
        /// </summary>
        private bool TryReadRainfall
            (
            out double RainfallMm
            )
        {
            string Text = PondingRainfallDisplay?.Trim() ?? "";
            RainfallMm = _SessionSettings.PondingRainfallMm;
            // Text that was not changed keeps the exact amount.
            if (Text == WaterDisplayUnitConverter.FormatRainfall(RainfallMm, _DisplayUnitSystem))
                return true;

            if (!double.TryParse(Text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double Shown) || !double.IsFinite(Shown))
                return false;

            RainfallMm = WaterDisplayUnitConverter.FromDisplayRainfall(Shown, _DisplayUnitSystem);
            return true;
        }

        partial void OnPondingRainfallDisplayChanged
            (
            string Value
            )
        {
            ShowRunoff();
        }

        partial void OnPondingCurveNumberDisplayChanged
            (
            string Value
            )
        {
            if (!_IsFilling)
            {
                (SoilType Soil, SoilWetness Wetness)? Found = uint.TryParse(Value?.Trim(), out uint CurveNumber) ? SoilRunoff.Find(CurveNumber) : null;
                // Several soils share a number, so the one the project was saved with goes first.
                if ((_SessionSettings.Soil is SoilType Saved) && (_SessionSettings.Wetness is SoilWetness SavedWetness) &&
                    (Found != null) && (SoilRunoff.CurveNumber(Saved, SavedWetness) == CurveNumber))
                {
                    Found = (Saved, SavedWetness);
                }

                ShowChoice(Found);
            }

            ShowRunoff();
        }

        private void ShowChoice
            (
            (SoilType Soil, SoilWetness Wetness)? Choice
            )
        {
            _IsFilling = true;
            Soil = SoilOptions.FirstOrDefault(Each => Each.Soil == Choice?.Soil);
            Wetness = WetnessOptions.FirstOrDefault(Each => Each.Wetness == Choice?.Wetness);
            _IsFilling = false;
        }

        partial void OnSoilChanged
            (
            SoilOption? Value
            )
        {
            ChooseCurveNumber();
        }

        partial void OnWetnessChanged
            (
            WetnessOption? Value
            )
        {
            ChooseCurveNumber();
        }

        /// <summary>
        /// Sets the curve number to that of the chosen soil and wetness.
        /// </summary>
        private void ChooseCurveNumber
            (
            )
        {
            if (_IsFilling || ((Soil == null) && (Wetness == null)))
                return;

            _IsFilling = true;
            Soil ??= SoilOptions.First(Each => Each.Soil == SoilType.Loam);
            Wetness ??= WetnessOptions.First(Each => Each.Wetness == SoilWetness.Normal);
            PondingCurveNumberDisplay = SoilRunoff.CurveNumber(Soil.Soil, Wetness.Wetness).ToString(CultureInfo.InvariantCulture);
            _IsFilling = false;
        }

        /// <summary>
        /// Says how much of the rain runs off instead of soaking in.
        /// </summary>
        private void ShowRunoff
            (
            )
        {
            if (!TryReadRainfall(out double RainfallMm) || (RainfallMm <= 0.0) || !uint.TryParse(PondingCurveNumberDisplay?.Trim(), out uint CurveNumber))
            {
                RunoffText = string.Empty;
                return;
            }

            double RunoffMm = 1000.0 * PondingAnalysisEngine.RunoffM(new WaterSettings { PondingRainfallMm = RainfallMm, PondingCurveNumber = CurveNumber });
            string Share = (100.0 * RunoffMm / RainfallMm).ToString("0", CultureInfo.InvariantCulture);
            RunoffText = RunoffMm <= 0.0
                ? "All of this rain soaks in."
                : $"About {Share}% of this rain runs off: {WaterDisplayUnitConverter.FormatRainfall(RunoffMm, _DisplayUnitSystem)} {RainfallUnitSuffix}. The rest soaks in.";
        }

        /// <summary>
        /// Reads and checks the inputs.
        /// </summary>
        /// <param name="ErrorMessage">Validation message when parsing fails.</param>
        /// <returns>True when every control holds a valid number.</returns>
        private bool TryReadAndValidateInputs
            (
            out string ErrorMessage
            )
        {
            ErrorMessage = string.Empty;
            if (!TryReadRainfall(out double RainfallMm))
            {
                ErrorMessage = "Rain must be a number, zero or more.";
                return false;
            }

            if (!uint.TryParse(PondingCurveNumberDisplay.Trim(), out uint CurveNumber))
            {
                ErrorMessage = "The curve number must be a whole number greater than or equal to zero.";
                return false;
            }

            if (!uint.TryParse(MinimumPondDepthDisplay.Trim(), out uint DisplayDepth))
            {
                ErrorMessage = "Minimum pond depth must be a whole number greater than or equal to zero.";
                return false;
            }

            _SessionSettings.PondingRainfallMm = RainfallMm;
            _SessionSettings.PondingCurveNumber = CurveNumber;
            _SessionSettings.Soil = Soil?.Soil;
            _SessionSettings.Wetness = Wetness?.Wetness;
            _SessionSettings.MinimumPondDepthMm = WaterDisplayUnitConverter.FromDisplayDepth(DisplayDepth, _DisplayUnitSystem);
            return true;
        }
    }
}
