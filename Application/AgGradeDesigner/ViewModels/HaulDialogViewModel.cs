using System.Globalization;
using System.Text;

using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Services;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// View model for the haul dialog. Groups, order, labels and tooltips come from <see cref="HaulSettingCatalogue"/>.
    /// The machine and the diesel price are edited in the Settings dialog, because they are shared by every project.
    /// </summary>
    public sealed partial class HaulDialogViewModel : ViewModelBase
    {
        private readonly HaulSettings _SessionHaulSettings;
        private readonly DisplayUnitSystem _DisplayUnitSystem;
        private readonly Dictionary<string, HaulSettingRowViewModel> _Rows = new Dictionary<string, HaulSettingRowViewModel>(StringComparer.Ordinal);

        /// <summary>
        /// Creates the dialog state from the project's settings.
        /// </summary>
        /// <param name="ProjectSettings">Settings to edit. They are copied.</param>
        /// <param name="DisplayUnitSystem">Units shown in the boxes.</param>
        public HaulDialogViewModel
            (
            HaulSettings ProjectSettings,
            DisplayUnitSystem DisplayUnitSystem
            )
        {
            _DisplayUnitSystem = DisplayUnitSystem;
            _SessionHaulSettings = ProjectSettings.Clone();
            Groups = HaulSettingCatalogue.Entries
                .Where(Entry => Entry.Group.Length > 0)
                .GroupBy(Entry => Entry.Group)
                .Select(Group => new HaulSettingGroupViewModel(this, Group.Key, Group.Select(CreateRow).ToList()))
                .ToList();
            SelectGroup(Groups[0]);
        }

        /// <summary>Sidebar groups in catalogue order.</summary>
        public IReadOnlyList<HaulSettingGroupViewModel> Groups { get; }

        /// <summary>Group shown in the content pane.</summary>
        [ObservableProperty]
        private HaulSettingGroupViewModel? _SelectedGroup;

        /// <summary>True after OK.</summary>
        [ObservableProperty]
        private bool _Confirmed;

        /// <summary>True when the haul should be planned after the dialog closes.</summary>
        [ObservableProperty]
        private bool _RunHaulAfterClose;

        /// <summary>Changes when the dialog should close.</summary>
        [ObservableProperty]
        private int _CloseToken;

        /// <summary>
        /// Returns the row of a setting.
        /// </summary>
        /// <param name="CatalogueName">Setting name.</param>
        /// <returns>The row.</returns>
        public HaulSettingRowViewModel Row
            (
            string CatalogueName
            )
        {
            return _Rows[CatalogueName];
        }

        /// <summary>
        /// Shows one group in the content pane.
        /// </summary>
        /// <param name="Group">Group to show.</param>
        internal void SelectGroup
            (
            HaulSettingGroupViewModel Group
            )
        {
            SelectedGroup = Group;
            foreach (HaulSettingGroupViewModel Item in Groups)
                Item.IsSelected = ReferenceEquals(Item, Group);
        }

        /// <summary>
        /// Lists the dialog's groups and rows as text.
        /// </summary>
        /// <returns>One line for each group and row.</returns>
        public string DescribeLayout
            (
            )
        {
            StringBuilder Text = new StringBuilder();
            foreach (HaulSettingGroupViewModel Group in Groups)
            {
                Text.AppendLine(Group.Title);
                foreach (HaulSettingRowViewModel Row in Group.Rows)
                    Text.AppendLine("  " + Row.Caption + " — " + Row.Description);
            }

            return Text.ToString();
        }

        /// <summary>
        /// Returns the settings as edited.
        /// </summary>
        /// <returns>Independent copy.</returns>
        public HaulSettings ToHaulSettings
            (
            )
        {
            return _SessionHaulSettings.Clone();
        }

        /// <summary>
        /// Keeps the edits and closes.
        /// </summary>
        [RelayCommand]
        private void Ok
            (
            )
        {
            Finish(Run: false);
        }

        /// <summary>
        /// Keeps the edits, closes, and plans the haul.
        /// </summary>
        [RelayCommand]
        private void OkAndRun
            (
            )
        {
            Finish(Run: true);
        }

        /// <summary>
        /// Closes without keeping the edits.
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
        /// Checks the edits, and closes when they are usable.
        /// </summary>
        /// <param name="Run">Whether to plan the haul after closing.</param>
        private void Finish
            (
            bool Run
            )
        {
            string? Problem = TryCommit();
            if (Problem != null)
            {
                _ = DialogService.ShowMessageAsync("Haul settings", Problem);
                return;
            }

            Confirmed = true;
            RunHaulAfterClose = Run;
            CloseToken++;
        }

        /// <summary>
        /// Stores the edited rows. An untouched row keeps its exact stored value.
        /// </summary>
        /// <returns>What is wrong with the values, or null when they are usable.</returns>
        internal string? TryCommit
            (
            )
        {
            foreach (HaulSettingRowViewModel Row in _Rows.Values)
            {
                if (!Row.Edited)
                    continue;
                if (Row.IsSwitch)
                {
                    _SessionHaulSettings.Pivot = Row.IsOn;
                    continue;
                }

                if (!double.TryParse(Row.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double Shown) || !double.IsFinite(Shown))
                    return Row.Label + " needs a number.";

                Write(Row.CatalogueName, Shown);
            }

            return _SessionHaulSettings.FindProblem();
        }

        /// <summary>
        /// Creates the row of one setting.
        /// </summary>
        /// <param name="Entry">Setting.</param>
        /// <returns>Row showing the stored value.</returns>
        private HaulSettingRowViewModel CreateRow
            (
            HaulSettingEntry Entry
            )
        {
            HaulSettingRowViewModel Row = new HaulSettingRowViewModel(
                Entry.Name,
                Entry.Label,
                DisplayUnit(Entry.Units),
                Entry.Description,
                Entry.Name == "Pivot" ? string.Empty : Read(Entry.Name).ToString("0.########", CultureInfo.InvariantCulture),
                Entry.Name == "Pivot" ? _SessionHaulSettings.Pivot : null);
            _Rows.Add(Entry.Name, Row);
            return Row;
        }

        /// <summary>
        /// Returns the unit shown for a stored unit.
        /// </summary>
        /// <param name="Units">Stored unit.</param>
        /// <returns>Shown unit.</returns>
        private string DisplayUnit
            (
            string Units
            )
        {
            bool Metric = _DisplayUnitSystem == DisplayUnitSystem.Metric;
            return Units switch
            {
                "ft" => Metric ? "m" : "ft",
                "mm" => Metric ? "mm" : "in",
                "mph" => Metric ? "km/h" : "mph",
                _ => Units
            };
        }

        /// <summary>
        /// Reads a setting in shown units.
        /// </summary>
        /// <param name="Name">Setting name.</param>
        /// <returns>Shown value.</returns>
        private double Read
            (
            string Name
            )
        {
            HaulSettings Settings = _SessionHaulSettings;
            DisplayUnitSystem Units = _DisplayUnitSystem;
            return Name switch
            {
                "ToleranceMm" => HaulDisplayUnits.DepthToDisplay(Settings.ToleranceMm, Units),
                "StopBcyPerAcre" => Settings.StopBcyPerAcre,
                "SmallestLoadPct" => Settings.SmallestLoadPct,
                "MaxStepMm" => HaulDisplayUnits.DepthToDisplay(Settings.MaxStepMm, Units),
                "LeaveFieldFt" => HaulDisplayUnits.LengthToDisplay(Settings.LeaveFieldFt, Units),
                "SwellFactor" => Settings.SwellFactor,
                // An imported design gives a long decimal. A row that is not edited keeps the exact value.
                "CutFillRatio" => Math.Round(Settings.CutFillRatio, 3),
                "CutSpeedMph" => ShownSpeed(Settings.LoadingSpeedMph),
                "LoadedTravelSpeedMph" => ShownSpeed(Settings.HaulSpeedMph),
                "FillSpeedMph" => ShownSpeed(Settings.DumpingSpeedMph),
                "GradeSpeedMph" => ShownSpeed(Settings.GradeSpeedMph),
                "UnloadedTravelSpeedMph" => ShownSpeed(Settings.ReturnSpeedMph),
                "TurnSpeedMph" => ShownSpeed(Settings.TurnSpeedMph),
                "FieldEfficiency" => Settings.FieldEfficiency,
                "PivotLatitudeDeg" => Settings.PivotLatitudeDeg,
                "PivotLongitudeDeg" => Settings.PivotLongitudeDeg,
                "PivotArmLengthFt" => HaulDisplayUnits.LengthToDisplay(Settings.PivotArmLengthFt, Units),
                "PivotWheelbaseFt" => HaulDisplayUnits.LengthToDisplay(Settings.PivotWheelbaseFt, Units),
                "PivotClearanceFt" => HaulDisplayUnits.LengthToDisplay(Settings.PivotClearanceFt, Units),
                _ => throw new InvalidOperationException("Unknown haul setting: " + Name)
            };
        }

        /// <summary>
        /// Stores a value typed in shown units.
        /// </summary>
        /// <param name="Name">Setting name.</param>
        /// <param name="Shown">Typed value.</param>
        private void Write
            (
            string Name,
            double Shown
            )
        {
            HaulSettings Settings = _SessionHaulSettings;
            DisplayUnitSystem Units = _DisplayUnitSystem;
            switch (Name)
            {
                case "ToleranceMm":
                    Settings.ToleranceMm = HaulDisplayUnits.DepthMmFromDisplay(Shown, Units);
                    break;
                case "StopBcyPerAcre":
                    Settings.StopBcyPerAcre = Shown;
                    break;
                case "SmallestLoadPct":
                    Settings.SmallestLoadPct = Shown;
                    break;
                case "MaxStepMm":
                    Settings.MaxStepMm = HaulDisplayUnits.DepthMmFromDisplay(Shown, Units);
                    break;
                case "LeaveFieldFt":
                    Settings.LeaveFieldFt = HaulDisplayUnits.LengthFtFromDisplay(Shown, Units);
                    break;
                case "SwellFactor":
                    Settings.SwellFactor = Shown;
                    break;
                case "CutFillRatio":
                    Settings.CutFillRatio = Shown;
                    break;
                case "CutSpeedMph":
                    Settings.LoadingSpeedMph = HaulDisplayUnits.SpeedMphFromDisplay(Shown, Units);
                    break;
                case "LoadedTravelSpeedMph":
                    Settings.HaulSpeedMph = HaulDisplayUnits.SpeedMphFromDisplay(Shown, Units);
                    break;
                case "FillSpeedMph":
                    Settings.DumpingSpeedMph = HaulDisplayUnits.SpeedMphFromDisplay(Shown, Units);
                    break;
                case "GradeSpeedMph":
                    Settings.GradeSpeedMph = HaulDisplayUnits.SpeedMphFromDisplay(Shown, Units);
                    break;
                case "UnloadedTravelSpeedMph":
                    Settings.ReturnSpeedMph = HaulDisplayUnits.SpeedMphFromDisplay(Shown, Units);
                    break;
                case "TurnSpeedMph":
                    Settings.TurnSpeedMph = HaulDisplayUnits.SpeedMphFromDisplay(Shown, Units);
                    break;
                case "FieldEfficiency":
                    Settings.FieldEfficiency = Shown;
                    break;
                case "PivotLatitudeDeg":
                    Settings.PivotLatitudeDeg = Shown;
                    break;
                case "PivotLongitudeDeg":
                    Settings.PivotLongitudeDeg = Shown;
                    break;
                case "PivotArmLengthFt":
                    Settings.PivotArmLengthFt = HaulDisplayUnits.LengthFtFromDisplay(Shown, Units);
                    break;
                case "PivotWheelbaseFt":
                    Settings.PivotWheelbaseFt = HaulDisplayUnits.LengthFtFromDisplay(Shown, Units);
                    break;
                case "PivotClearanceFt":
                    Settings.PivotClearanceFt = HaulDisplayUnits.LengthFtFromDisplay(Shown, Units);
                    break;
            }
        }

        /// <summary>
        /// Rounds a speed for its box.
        /// </summary>
        /// <param name="Mph">Stored speed.</param>
        /// <returns>Shown speed.</returns>
        private double ShownSpeed
            (
            double Mph
            )
        {
            return HaulDisplayUnits.RoundForDisplay(HaulDisplayUnits.SpeedToDisplay(Mph, _DisplayUnitSystem));
        }
    }
}
