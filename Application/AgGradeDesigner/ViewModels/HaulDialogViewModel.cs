using System.Globalization;
using System.Text;

using AgGradeDesigner.Core;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Helpers;
using AgGradeDesigner.Services;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// View model for the haul dialog. Groups, order, tooltips, and units come from the haul library catalogue.
    /// Plan, Field, Machine, Optimization, Pivot, and Ponding are sidebar groups. One group is shown at a time.
    /// A profile field shows the profile value until the user types one. The typed value wins.
    /// </summary>
    public sealed partial class HaulDialogViewModel : ViewModelBase
    {
        /// <summary>Shortest entry the library accepts, in feet. One metre.</summary>
        private const double MIN_ENTRY_FT = 3.28;

        /// <summary>Millimetres per inch. Design rainfall is stored in inches and shown as a depth.</summary>
        private const double MM_PER_INCH = 25.4;

        /// <summary>
        /// Catalogue names edited in this dialog. Anything else has another home or is not a Designer setting.
        /// </summary>
        private static readonly HashSet<string> DialogNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "PlanProfile",
            "GradeToleranceMm",
            "MinTripLoadPct",
            "ResidueSweep",
            "MaxBladeUpTransitM",
            "AllowLeaveField",
            "GridSizeFt",
            "ToleranceMm",
            "SwellFactor",
            "CutSpeedMph",
            "LoadedTravelSpeedMph",
            "FillSpeedMph",
            "UnloadedTravelSpeedMph",
            "TurnSpeedMph",
            "GradeSpeedMph",
            "AccelerationTimeS",
            "DecelerationTimeS",
            "EntryLineupFt",
            "ExitStraightFt",
            "FieldEfficiency",
            "MinimumWorkLengthFt",
            "Optimization.RouteReorderWindow",
            "Optimization.EnableEarlyFullStripBanding",
            "Optimization.OptimizeRouteOrderByDistance",
            "Optimization.ClusterModeLoadFraction",
            "Optimization.PackingMinLoadPct",
            "Optimization.ScaleCostBaseline",
            "Optimization.LateCostRatio",
            "Optimization.StopHaulingBcyPerAcre",
            "Optimization.DeepSpotMm",
            "Optimization.FinishDragPass",
            "Optimization.MaxLoadedDetourRatio",
            "EnablePivot",
            "PivotCenter",
            "PivotWheelbaseFt",
            "PivotClearanceFt",
            "PivotMoveCost",
            "Ponding.Optimize",
            "Ponding.ObjectiveMode",
            "Ponding.Audit",
            "Ponding.NoImplicitAudit",
            "Ponding.TargetSpillOutlets",
            "Ponding.SpillToleranceFt",
            "Ponding.Weight",
            "Ponding.CheckpointInterval",
            "Ponding.WarnDepthFt",
            "Ponding.WarnVolumeBcy",
            "Ponding.DesignRainfallIn",
            "Ponding.FailOnWarn",
            "Ponding.IncludeMap",
            "Ponding.MapPixelsPerCell",
            "Ponding.OutletSpecs",
            "Ponding.OutletPolygonSpecs"
        };

        /// <summary>The settings the finishing stop switch turns on together.</summary>
        private static readonly HashSet<string> FinishingStopNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "Optimization.ScaleCostBaseline",
            "Optimization.LateCostRatio",
            "Optimization.StopHaulingBcyPerAcre",
            "Optimization.DeepSpotMm",
            "Optimization.FinishDragPass",
            "Optimization.MaxLoadedDetourRatio"
        };

        /// <summary>Profile fields whose box follows the preset until the user sets them.</summary>
        private static readonly HashSet<string> ProfileNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "GradeToleranceMm",
            "MinTripLoadPct",
            "ResidueSweep",
            "MaxBladeUpTransitM",
            "AllowLeaveField",
            "EntryLineupFt",
            "ExitStraightFt"
        };

        /// <summary>Working copy of haul settings edited in the dialog session.</summary>
        private readonly HaulSettings _SessionHaulSettings;

        /// <summary>Display unit system used for length, depth, and speed.</summary>
        private readonly DisplayUnitSystem _DisplayUnitSystem;

        /// <summary>Active project used to validate pivot centre against the field boundary.</summary>
        private readonly ProjectDocument? _Project;

        /// <summary>Rows keyed by catalogue name.</summary>
        private readonly Dictionary<string, HaulSettingRowViewModel> _Rows = new Dictionary<string, HaulSettingRowViewModel>(StringComparer.Ordinal);

        /// <summary>True while the finishing stop switch is being set from its six rows, or is setting them.</summary>
        private bool _SyncingFinishingStop;

        /// <summary>
        /// Initializes haul bindings from the active project.
        /// </summary>
        /// <param name="ProjectSettings">Project haul settings to edit.</param>
        /// <param name="DisplayUnitSystem">Active display unit system.</param>
        /// <param name="Project">Optional project used to validate pivot centre on OK &amp; Run.</param>
        public HaulDialogViewModel
            (
            HaulSettings ProjectSettings,
            DisplayUnitSystem DisplayUnitSystem,
            ProjectDocument? Project = null
            )
        {
            _DisplayUnitSystem = DisplayUnitSystem;
            _SessionHaulSettings = ProjectSettings.Clone();
            _Project = Project;
            Groups = BuildGroups();
            if (Groups.Count > 0)
                SelectGroup(Groups[0]);
            FillAllRows();
            foreach (HaulSettingRowViewModel Row in _Rows.Values)
                Row.ClearEdited();
            UpdatePivotRowEnabled();
            ShowFinishingStopState();
        }

        /// <summary>Sidebar groups, in catalogue order.</summary>
        public IReadOnlyList<HaulSettingGroupViewModel> Groups { get; }

        /// <summary>Group whose settings are shown beside the sidebar.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowsFinishingStop))]
        private HaulSettingGroupViewModel? _SelectedGroup;

        /// <summary>True when the shown group holds the finishing stop settings.</summary>
        public bool ShowsFinishingStop =>
            SelectedGroup != null && SelectedGroup.Rows.Any(Row => FinishingStopNames.Contains(Row.CatalogueName));

        /// <summary>
        /// One switch for the six finishing stop settings. On writes the tested values. Off turns each one off.
        /// It reads on only while all six are on.
        /// </summary>
        [ObservableProperty]
        private bool _FinishingStop;

        /// <summary>Whether the user accepted the edited haul settings.</summary>
        [ObservableProperty]
        private bool _Confirmed;

        /// <summary>When true, the caller should run haul generation after the dialog closes.</summary>
        [ObservableProperty]
        private bool _RunHaulAfterClose;

        /// <summary>Incremented to signal the view to close the dialog.</summary>
        [ObservableProperty]
        private int _CloseToken;

        /// <summary>
        /// Finds a row by its catalogue name.
        /// </summary>
        /// <param name="CatalogueName">Property path.</param>
        /// <returns>The row.</returns>
        public HaulSettingRowViewModel Row
            (
            string CatalogueName
            )
        {
            return _Rows[CatalogueName];
        }

        /// <summary>
        /// Writes the six settings when the user moves the finishing stop switch.
        /// </summary>
        /// <param name="value">New switch state.</param>
        partial void OnFinishingStopChanged
            (
            bool value
            )
        {
            if (_SyncingFinishingStop)
                return;

            _SyncingFinishingStop = true;
            try
            {
                // intent: these are user edits, so OK stores them. A value typed afterwards still wins.
                Row("Optimization.ScaleCostBaseline").Toggle = value;
                Row("Optimization.FinishDragPass").Toggle = value;
                Row("Optimization.LateCostRatio").Text = FormatPlain(value ? HaulOptimizationSettings.FINISHING_STOP_COST_RATIO : 0.0);
                Row("Optimization.StopHaulingBcyPerAcre").Text = FormatPlain(value ? HaulOptimizationSettings.FINISHING_STOP_BCY_PER_ACRE : 0.0);
                Row("Optimization.DeepSpotMm").Text = FormatDepth(value ? HaulOptimizationSettings.FINISHING_STOP_DEEP_SPOT_MM : 0.0);
                Row("Optimization.MaxLoadedDetourRatio").Text = FormatPlain(value ? HaulOptimizationSettings.FINISHING_STOP_DETOUR_RATIO : 0.0);
            }
            finally
            {
                _SyncingFinishingStop = false;
            }
        }

        /// <summary>
        /// Sets the finishing stop switch from its six rows without writing back to them.
        /// </summary>
        private void ShowFinishingStopState
            (
            )
        {
            if (_SyncingFinishingStop)
                return;

            _SyncingFinishingStop = true;
            try
            {
                FinishingStop = FinishingStopNames.All(Name => IsRowOn(Row(Name)));
            }
            finally
            {
                _SyncingFinishingStop = false;
            }
        }

        /// <summary>
        /// True when a switch is on, or a number box holds more than zero.
        /// </summary>
        /// <param name="Row">Row to read.</param>
        /// <returns>True when the setting is on.</returns>
        private static bool IsRowOn
            (
            HaulSettingRowViewModel Row
            )
        {
            return Row.IsToggle ? Row.Toggle : TryParse(Row.Text, out double Value) && Value > 0.0;
        }

        /// <summary>
        /// Shows one sidebar group and clears the highlight on the others.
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
        /// Text dump of the group structure: heading and each row's catalogue name and tooltip.
        /// </summary>
        /// <returns>One group per block.</returns>
        public string DescribeLayout
            (
            )
        {
            StringBuilder Text = new StringBuilder();
            foreach (HaulSettingGroupViewModel Group in Groups)
            {
                Text.AppendLine(Group.Title);
                foreach (HaulSettingRowViewModel Row in Group.Rows)
                    Text.AppendLine("  " + Row.CatalogueName + " — " + Row.Description);
            }

            return Text.ToString();
        }

        /// <summary>
        /// Returns accepted haul settings after successful validation.
        /// </summary>
        /// <returns>Canonical haul settings written to the project on OK.</returns>
        public HaulSettings ToHaulSettings
            (
            )
        {
            return _SessionHaulSettings.Clone();
        }

        /// <summary>
        /// Commits edited haul settings and closes the dialog without running haul generation.
        /// </summary>
        [RelayCommand]
        private void Ok
            (
            )
        {
            if (!TryCommit())
                return;

            Confirmed = true;
            RunHaulAfterClose = false;
            CloseToken++;
        }

        /// <summary>
        /// Commits edited haul settings, closes the dialog, and requests haul generation.
        /// </summary>
        [RelayCommand]
        private void OkAndRun
            (
            )
        {
            if (!TryCommit())
                return;

            if (!HaulPivotOverlay.TryValidatePivotCenterForRun(
                    _SessionHaulSettings,
                    _Project,
                    out string ErrorMessage))
            {
                _ = DialogService.ShowMessageAsync("Haul settings", ErrorMessage);
                return;
            }

            Confirmed = true;
            RunHaulAfterClose = true;
            CloseToken++;
        }

        /// <summary>
        /// Discards edits and closes the dialog.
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
        /// Copies edited rows onto the session. An entry under 1 m or a negative exit stays in the dialog.
        /// </summary>
        /// <returns>True when the session is safe to keep.</returns>
        private bool TryCommit
            (
            )
        {
            foreach (HaulSettingRowViewModel Row in _Rows.Values)
            {
                if (Row.Edited)
                    ApplyRow(Row);
            }

            if (_SessionHaulSettings.EntryLineupWasSet
                && _SessionHaulSettings.EntryLineupFt is double Entry
                && Entry < MIN_ENTRY_FT)
            {
                _ = DialogService.ShowMessageAsync(
                    "Haul settings",
                    "Entry lineup must be at least 3.28 ft (1 m). Leave it blank to use the equipment length.");
                return false;
            }

            if (_SessionHaulSettings.ExitStraightWasSet
                && _SessionHaulSettings.ExitStraightFt is double Exit
                && Exit < 0.0)
            {
                _ = DialogService.ShowMessageAsync(
                    "Haul settings",
                    "Exit straight must be zero or greater. Leave it blank to use the equipment length.");
                return false;
            }

            HaulOptimizationSettings Optimization = _SessionHaulSettings.Optimization;
            if (!IsOffOrAtLeast(Optimization.LateCostRatio, 1.0) || !IsOffOrAtLeast(Optimization.MaxLoadedDetourRatio, 1.0))
            {
                _ = DialogService.ShowMessageAsync(
                    "Haul settings",
                    "Late cost ratio and max loaded detour ratio must be 1 or more. Use 0 to turn either one off.");
                return false;
            }

            if (Optimization.StopHaulingBcyPerAcre < 0.0 || Optimization.DeepSpotMm < 0.0)
            {
                _ = DialogService.ShowMessageAsync(
                    "Haul settings",
                    "The stop hauling and deep spot limits must be zero or greater. Use 0 to turn either one off.");
                return false;
            }

            return true;
        }

        /// <summary>
        /// True when a limit is off, or is at least the smallest value the library accepts.
        /// </summary>
        /// <param name="Value">Limit to check. Zero is off.</param>
        /// <param name="Smallest">Smallest value that is not off.</param>
        /// <returns>True when the library accepts it.</returns>
        private static bool IsOffOrAtLeast
            (
            double Value,
            double Smallest
            )
        {
            return Value == 0.0 || Value >= Smallest;
        }

        /// <summary>
        /// Builds the groups from the catalogue, skipping settings that are not edited here.
        /// </summary>
        /// <returns>Groups in catalogue order.</returns>
        private IReadOnlyList<HaulSettingGroupViewModel> BuildGroups
            (
            )
        {
            List<HaulSettingGroupViewModel> Groups = new List<HaulSettingGroupViewModel>();
            HaulBuilder.SettingGroup? Current = null;
            List<HaulSettingRowViewModel> Rows = new List<HaulSettingRowViewModel>();
            foreach (HaulBuilder.SettingCatalogueEntry Entry in HaulBuilder.SettingCatalogue.Entries)
            {
                if (!DialogNames.Contains(Entry.Name))
                    continue;

                if (Current != Entry.Group)
                {
                    FlushGroup(Groups, Current, Rows);
                    Current = Entry.Group;
                    Rows = new List<HaulSettingRowViewModel>();
                }

                HaulSettingRowViewModel Row = CreateRow(Entry);
                Row.UserEdited += OnRowEdited;
                Rows.Add(Row);
                _Rows.Add(Entry.Name, Row);
            }

            FlushGroup(Groups, Current, Rows);
            return Groups;
        }

        /// <summary>
        /// Adds a finished group to the list.
        /// </summary>
        /// <param name="Groups">Groups built so far.</param>
        /// <param name="Group">Group that just finished, or null before the first row.</param>
        /// <param name="Rows">Rows in that group.</param>
        private void FlushGroup
            (
            List<HaulSettingGroupViewModel> Groups,
            HaulBuilder.SettingGroup? Group,
            List<HaulSettingRowViewModel> Rows
            )
        {
            if (Group is not HaulBuilder.SettingGroup Named || Rows.Count == 0)
                return;

            Groups.Add(new HaulSettingGroupViewModel(
                this,
                HaulCatalogueText.GroupTitle(Named),
                Rows));
        }

        /// <summary>
        /// Creates the control for one catalogue row.
        /// </summary>
        /// <param name="Entry">Catalogue row.</param>
        /// <returns>The dialog row.</returns>
        private HaulSettingRowViewModel CreateRow
            (
            HaulBuilder.SettingCatalogueEntry Entry
            )
        {
            HaulSettingEditorKind Kind = KindFor(Entry.Name);
            string Placeholder = Entry.Name switch
            {
                "EntryLineupFt" or "ExitStraightFt" => "Equipment length",
                "MinimumWorkLengthFt" => "Half the equipment length",
                _ => string.Empty
            };
            IReadOnlyList<HaulSettingOptionViewModel> Choices = ChoicesFor(Entry.Name);
            return new HaulSettingRowViewModel(
                Entry.Name,
                HaulCatalogueText.Label(Entry),
                DisplayUnit(Entry.Units),
                Entry.Description,
                Kind,
                Placeholder,
                Choices);
        }

        /// <summary>
        /// Chooses the control from the catalogue name.
        /// </summary>
        /// <param name="Name">Catalogue property path.</param>
        /// <returns>The editor kind.</returns>
        private static HaulSettingEditorKind KindFor
            (
            string Name
            )
        {
            return Name switch
            {
                "PlanProfile" or "Ponding.ObjectiveMode" => HaulSettingEditorKind.Choice,
                "ResidueSweep" or "AllowLeaveField" or "EnablePivot"
                    or "Optimization.EnableEarlyFullStripBanding"
                    or "Optimization.OptimizeRouteOrderByDistance"
                    or "Optimization.ScaleCostBaseline"
                    or "Optimization.FinishDragPass"
                    or "Ponding.Optimize" or "Ponding.Audit" or "Ponding.NoImplicitAudit"
                    or "Ponding.TargetSpillOutlets" or "Ponding.FailOnWarn" or "Ponding.IncludeMap"
                    => HaulSettingEditorKind.Toggle,
                "EntryLineupFt" or "ExitStraightFt" or "MinimumWorkLengthFt"
                    => HaulSettingEditorKind.BlankNumber,
                "Ponding.OutletSpecs" or "Ponding.OutletPolygonSpecs"
                    => HaulSettingEditorKind.Multiline,
                _ => HaulSettingEditorKind.Number
            };
        }

        /// <summary>
        /// Combo entries for a choice row.
        /// </summary>
        /// <param name="Name">Catalogue property path.</param>
        /// <returns>Entries, or an empty list.</returns>
        private static IReadOnlyList<HaulSettingOptionViewModel> ChoicesFor
            (
            string Name
            )
        {
            if (Name == "PlanProfile")
            {
                return
                [
                    new HaulSettingOptionViewModel(HaulBuilder.PlanProfile.Finish.ToString(), "Finish"),
                    new HaulSettingOptionViewModel(HaulBuilder.PlanProfile.Intermediate.ToString(), "Intermediate")
                ];
            }

            if (Name == "Ponding.ObjectiveMode")
            {
                return
                [
                    new HaulSettingOptionViewModel(HaulBuilder.PondingObjectiveMode.PeakVolume.ToString(), "Peak volume"),
                    new HaulSettingOptionViewModel(HaulBuilder.PondingObjectiveMode.AverageDepth.ToString(), "Average depth")
                ];
            }

            return Array.Empty<HaulSettingOptionViewModel>();
        }

        /// <summary>
        /// Unit word for the caption. Length, depth, and speed follow the user's display units.
        /// </summary>
        /// <param name="CatalogueUnits">Unit word from the catalogue.</param>
        /// <returns>The unit to show. Empty when the catalogue has none.</returns>
        private string DisplayUnit
            (
            string CatalogueUnits
            )
        {
            bool Metric = _DisplayUnitSystem == DisplayUnitSystem.Metric;
            if (CatalogueUnits is "ft" or "m")
                return Metric ? "m" : "ft";
            if (CatalogueUnits is "mm" or "in")
                return Metric ? "mm" : "in";
            if (CatalogueUnits == "mph")
                return Metric ? "km/h" : "mph";
            if (CatalogueUnits == "BCY")
                return Metric ? "m³" : "BCY";
            return CatalogueUnits;
        }

        /// <summary>
        /// Fills every row from the session, including profile defaults for fields the user has not set.
        /// </summary>
        private void FillAllRows
            (
            )
        {
            foreach (HaulSettingRowViewModel Row in _Rows.Values)
                FillRow(Row);
        }

        /// <summary>
        /// Reacts to a user edit. A new plan profile refreshes the fields the user has not set.
        /// The pivot switch enables the rest of that group.
        /// </summary>
        /// <param name="Row">Row the user changed.</param>
        private void OnRowEdited
            (
            HaulSettingRowViewModel Row
            )
        {
            if (Row.CatalogueName == "PlanProfile" && Row.SelectedChoice != null
                && Enum.TryParse(Row.SelectedChoice.Value, out HaulBuilder.PlanProfile Profile))
            {
                _SessionHaulSettings.PlanProfile = Profile;
                RefreshUnsetProfileRows();
            }

            if (Row.CatalogueName == "EnablePivot")
                UpdatePivotRowEnabled();

            if (FinishingStopNames.Contains(Row.CatalogueName))
                ShowFinishingStopState();
        }

        /// <summary>
        /// Shows the new profile value in each profile field the user has not set.
        /// </summary>
        private void RefreshUnsetProfileRows
            (
            )
        {
            foreach (string Name in ProfileNames)
            {
                HaulSettingRowViewModel Row = _Rows[Name];
                if (Row.Edited || IsExplicit(Name))
                    continue;

                FillRow(Row);
                Row.ClearEdited();
            }
        }

        /// <summary>
        /// Enables the pivot detail rows only while pivot analysis is on.
        /// </summary>
        private void UpdatePivotRowEnabled
            (
            )
        {
            bool On = _Rows["EnablePivot"].Toggle;
            foreach (string Name in new[] { "PivotCenter", "PivotWheelbaseFt", "PivotClearanceFt", "PivotMoveCost" })
                _Rows[Name].IsEnabled = On;
        }

        /// <summary>
        /// True when the user, or a loaded file, has set this profile field.
        /// </summary>
        /// <param name="Name">Catalogue property path.</param>
        /// <returns>True when the profile must not replace the stored value.</returns>
        private bool IsExplicit
            (
            string Name
            )
        {
            HaulSettings Settings = _SessionHaulSettings;
            return Name switch
            {
                "GradeToleranceMm" => Settings.GradeToleranceMm.HasValue,
                "MinTripLoadPct" => Settings.MinTripLoadPct.HasValue,
                "ResidueSweep" => Settings.ResidueSweep.HasValue,
                "MaxBladeUpTransitM" => Settings.MaxBladeUpTransitM.HasValue,
                "AllowLeaveField" => Settings.AllowLeaveField.HasValue,
                "EntryLineupFt" => Settings.EntryLineupWasSet,
                "ExitStraightFt" => Settings.ExitStraightWasSet,
                _ => false
            };
        }

        /// <summary>
        /// Writes one row's display from the session.
        /// </summary>
        /// <param name="Row">Row to fill.</param>
        private void FillRow
            (
            HaulSettingRowViewModel Row
            )
        {
            HaulSettings Settings = _SessionHaulSettings;
            HaulOptimizationSettings Optimization = Settings.Optimization;
            HaulPondingSettings Ponding = Settings.Ponding;
            DisplayUnitSystem Units = _DisplayUnitSystem;
            switch (Row.CatalogueName)
            {
                case "PlanProfile":
                    Row.SetChoiceQuiet(FindChoice(Row, Settings.PlanProfile.ToString()));
                    break;
                case "GradeToleranceMm":
                    Row.SetTextQuiet(FormatDepth(Settings.ShownGradeToleranceMm()));
                    break;
                case "MinTripLoadPct":
                    Row.SetTextQuiet(FormatPlain(Settings.ShownMinTripLoadPct()));
                    break;
                case "ResidueSweep":
                    Row.SetToggleQuiet(Settings.ShownResidueSweep());
                    break;
                case "MaxBladeUpTransitM":
                    Row.SetTextQuiet(FormatLength(MetresToFeet(Settings.ShownMaxBladeUpTransitM())));
                    break;
                case "AllowLeaveField":
                    Row.SetToggleQuiet(Settings.ShownAllowLeaveField());
                    break;
                case "GridSizeFt":
                    Row.SetTextQuiet(FormatLength(Settings.GridSizeFt));
                    break;
                case "ToleranceMm":
                    Row.SetTextQuiet(FormatDepth(Settings.ToleranceMm));
                    break;
                case "SwellFactor":
                    Row.SetTextQuiet(FormatPlain(Settings.SwellFactor));
                    break;
                case "CutSpeedMph":
                    Row.SetTextQuiet(FormatSpeed(Settings.LoadingSpeedMph));
                    break;
                case "LoadedTravelSpeedMph":
                    Row.SetTextQuiet(FormatSpeed(Settings.HaulSpeedMph));
                    break;
                case "FillSpeedMph":
                    Row.SetTextQuiet(FormatSpeed(Settings.DumpingSpeedMph));
                    break;
                case "UnloadedTravelSpeedMph":
                    Row.SetTextQuiet(FormatSpeed(Settings.ReturnSpeedMph));
                    break;
                case "TurnSpeedMph":
                    Row.SetTextQuiet(FormatSpeed(Settings.TurnSpeedMph));
                    break;
                case "GradeSpeedMph":
                    Row.SetTextQuiet(FormatSpeed(Settings.GradeSpeedMph));
                    break;
                case "AccelerationTimeS":
                    Row.SetTextQuiet(FormatPlain(Settings.AccelTimeS));
                    break;
                case "DecelerationTimeS":
                    Row.SetTextQuiet(FormatPlain(Settings.DecelTimeS));
                    break;
                case "EntryLineupFt":
                    Row.SetTextQuiet(FormatOptionalLength(Settings.ShownEntryLineupFt()));
                    break;
                case "ExitStraightFt":
                    Row.SetTextQuiet(FormatOptionalLength(Settings.ShownExitStraightFt()));
                    break;
                case "FieldEfficiency":
                    Row.SetTextQuiet(FormatPlain(Settings.FieldEfficiency));
                    break;
                case "MinimumWorkLengthFt":
                    Row.SetTextQuiet(FormatOptionalLength(Settings.MinimumWorkLengthFt));
                    break;
                case "Optimization.RouteReorderWindow":
                    Row.SetTextQuiet(Optimization.RouteReorderWindow.ToString(CultureInfo.InvariantCulture));
                    break;
                case "Optimization.EnableEarlyFullStripBanding":
                    Row.SetToggleQuiet(Optimization.EnableEarlyFullStripBanding);
                    break;
                case "Optimization.OptimizeRouteOrderByDistance":
                    Row.SetToggleQuiet(Optimization.OptimizeRouteOrderByDistance);
                    break;
                case "Optimization.ClusterModeLoadFraction":
                    Row.SetTextQuiet(FormatPlain(Optimization.ClusterModeLoadFraction));
                    break;
                case "Optimization.PackingMinLoadPct":
                    Row.SetTextQuiet(FormatPlain(Optimization.PackingMinLoadPct));
                    break;
                case "Optimization.ScaleCostBaseline":
                    Row.SetToggleQuiet(Optimization.ScaleCostBaseline);
                    break;
                case "Optimization.LateCostRatio":
                    Row.SetTextQuiet(FormatPlain(Optimization.LateCostRatio));
                    break;
                case "Optimization.StopHaulingBcyPerAcre":
                    Row.SetTextQuiet(FormatPlain(Optimization.StopHaulingBcyPerAcre));
                    break;
                case "Optimization.DeepSpotMm":
                    Row.SetTextQuiet(FormatDepth(Optimization.DeepSpotMm));
                    break;
                case "Optimization.FinishDragPass":
                    Row.SetToggleQuiet(Optimization.FinishDragPass);
                    break;
                case "Optimization.MaxLoadedDetourRatio":
                    Row.SetTextQuiet(FormatPlain(Optimization.MaxLoadedDetourRatio));
                    break;
                case "EnablePivot":
                    Row.SetToggleQuiet(Settings.Pivot);
                    break;
                case "PivotCenter":
                    Row.SetTextQuiet(FormatLatLon(Settings.PivotLatitudeDeg, Settings.PivotLongitudeDeg));
                    break;
                case "PivotWheelbaseFt":
                    Row.SetTextQuiet(FormatLength(Settings.PivotWheelbaseFt));
                    break;
                case "PivotClearanceFt":
                    Row.SetTextQuiet(FormatLength(Settings.PivotClearanceFt));
                    break;
                case "PivotMoveCost":
                    Row.SetTextQuiet(FormatPlain(Settings.PivotMoveCost));
                    break;
                case "Ponding.Optimize":
                    Row.SetToggleQuiet(Ponding.Optimize);
                    break;
                case "Ponding.ObjectiveMode":
                    Row.SetChoiceQuiet(FindChoice(Row, Ponding.ObjectiveMode.ToString()));
                    break;
                case "Ponding.Audit":
                    Row.SetToggleQuiet(Ponding.Audit);
                    break;
                case "Ponding.NoImplicitAudit":
                    Row.SetToggleQuiet(Ponding.NoImplicitAudit);
                    break;
                case "Ponding.TargetSpillOutlets":
                    Row.SetToggleQuiet(Ponding.TargetSpillOutlets);
                    break;
                case "Ponding.SpillToleranceFt":
                    Row.SetTextQuiet(FormatLength(Ponding.SpillToleranceFt));
                    break;
                case "Ponding.Weight":
                    Row.SetTextQuiet(FormatPlain(Ponding.Weight));
                    break;
                case "Ponding.CheckpointInterval":
                    Row.SetTextQuiet((Ponding.CheckpointInterval ?? 0).ToString(CultureInfo.InvariantCulture));
                    break;
                case "Ponding.WarnDepthFt":
                    Row.SetTextQuiet(FormatLength(Ponding.WarnDepthFt));
                    break;
                case "Ponding.WarnVolumeBcy":
                    Row.SetTextQuiet(FormatPlain(HaulDisplayUnits.ScraperCapacityToDisplay(Ponding.WarnVolumeBcy, Units)));
                    break;
                case "Ponding.DesignRainfallIn":
                    Row.SetTextQuiet(FormatDepth(Ponding.DesignRainfallIn * MM_PER_INCH));
                    break;
                case "Ponding.FailOnWarn":
                    Row.SetToggleQuiet(Ponding.FailOnWarn);
                    break;
                case "Ponding.IncludeMap":
                    Row.SetToggleQuiet(Ponding.IncludeMap);
                    break;
                case "Ponding.MapPixelsPerCell":
                    Row.SetTextQuiet(Ponding.MapPixelsPerCell.ToString(CultureInfo.InvariantCulture));
                    break;
                case "Ponding.OutletSpecs":
                    Row.SetTextQuiet(string.Join(Environment.NewLine, Ponding.OutletSpecs));
                    break;
                case "Ponding.OutletPolygonSpecs":
                    Row.SetTextQuiet(string.Join(Environment.NewLine, Ponding.OutletPolygonSpecs));
                    break;
            }
        }

        /// <summary>
        /// Copies one edited row onto the session. A blank lineup or minimum-work box stores null.
        /// A number that does not parse leaves the stored value alone.
        /// </summary>
        /// <param name="Row">Row the user changed.</param>
        private void ApplyRow
            (
            HaulSettingRowViewModel Row
            )
        {
            HaulSettings Settings = _SessionHaulSettings;
            HaulOptimizationSettings Optimization = Settings.Optimization;
            HaulPondingSettings Ponding = Settings.Ponding;
            DisplayUnitSystem Units = _DisplayUnitSystem;
            switch (Row.CatalogueName)
            {
                case "PlanProfile":
                    if (Row.SelectedChoice != null && Enum.TryParse(Row.SelectedChoice.Value, out HaulBuilder.PlanProfile Profile))
                        Settings.PlanProfile = Profile;
                    break;
                case "GradeToleranceMm":
                    if (TryParse(Row.Text, out double Grade))
                        Settings.GradeToleranceMm = DepthMm(Grade);
                    break;
                case "MinTripLoadPct":
                    if (TryParse(Row.Text, out double Floor))
                        Settings.MinTripLoadPct = Floor;
                    break;
                case "ResidueSweep":
                    Settings.ResidueSweep = Row.Toggle;
                    break;
                case "MaxBladeUpTransitM":
                    if (TryParse(Row.Text, out double Blade))
                        Settings.MaxBladeUpTransitM = FeetToMetres(HaulDisplayUnits.LengthFtFromDisplay(Blade, Units));
                    break;
                case "AllowLeaveField":
                    Settings.AllowLeaveField = Row.Toggle;
                    break;
                case "GridSizeFt":
                    if (TryParse(Row.Text, out double Grid))
                        Settings.GridSizeFt = HaulDisplayUnits.LengthFtFromDisplay(Grid, Units);
                    break;
                case "ToleranceMm":
                    if (TryParse(Row.Text, out double Tolerance))
                        Settings.ToleranceMm = DepthMm(Tolerance);
                    break;
                case "SwellFactor":
                    if (TryParse(Row.Text, out double Swell))
                        Settings.SwellFactor = Swell;
                    break;
                case "CutSpeedMph":
                    if (TryParse(Row.Text, out double Cut))
                        Settings.LoadingSpeedMph = HaulDisplayUnits.SpeedMphFromDisplay(Cut, Units);
                    break;
                case "LoadedTravelSpeedMph":
                    if (TryParse(Row.Text, out double Haul))
                        Settings.HaulSpeedMph = HaulDisplayUnits.SpeedMphFromDisplay(Haul, Units);
                    break;
                case "FillSpeedMph":
                    if (TryParse(Row.Text, out double Fill))
                        Settings.DumpingSpeedMph = HaulDisplayUnits.SpeedMphFromDisplay(Fill, Units);
                    break;
                case "UnloadedTravelSpeedMph":
                    if (TryParse(Row.Text, out double Return))
                        Settings.ReturnSpeedMph = HaulDisplayUnits.SpeedMphFromDisplay(Return, Units);
                    break;
                case "TurnSpeedMph":
                    if (TryParse(Row.Text, out double Turn))
                        Settings.TurnSpeedMph = HaulDisplayUnits.SpeedMphFromDisplay(Turn, Units);
                    break;
                case "GradeSpeedMph":
                    if (TryParse(Row.Text, out double GradeSpeed))
                        Settings.GradeSpeedMph = HaulDisplayUnits.SpeedMphFromDisplay(GradeSpeed, Units);
                    break;
                case "AccelerationTimeS":
                    if (TryParse(Row.Text, out double Accel))
                        Settings.AccelTimeS = Accel;
                    break;
                case "DecelerationTimeS":
                    if (TryParse(Row.Text, out double Decel))
                        Settings.DecelTimeS = Decel;
                    break;
                case "EntryLineupFt":
                    Settings.EntryLineupWasSet = true;
                    Settings.EntryLineupFt = ParseOptionalLength(Row.Text);
                    break;
                case "ExitStraightFt":
                    Settings.ExitStraightWasSet = true;
                    Settings.ExitStraightFt = ParseOptionalLength(Row.Text);
                    break;
                case "FieldEfficiency":
                    if (TryParse(Row.Text, out double Efficiency))
                        Settings.FieldEfficiency = Efficiency;
                    break;
                case "MinimumWorkLengthFt":
                    Settings.MinimumWorkLengthFt = ParseOptionalLength(Row.Text);
                    break;
                case "Optimization.RouteReorderWindow":
                    if (int.TryParse(Row.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int Window))
                        Optimization.RouteReorderWindow = Math.Max(0, Window);
                    break;
                case "Optimization.EnableEarlyFullStripBanding":
                    Optimization.EnableEarlyFullStripBanding = Row.Toggle;
                    break;
                case "Optimization.OptimizeRouteOrderByDistance":
                    Optimization.OptimizeRouteOrderByDistance = Row.Toggle;
                    break;
                case "Optimization.ClusterModeLoadFraction":
                    if (TryParse(Row.Text, out double Cluster))
                        Optimization.ClusterModeLoadFraction = Cluster;
                    break;
                case "Optimization.PackingMinLoadPct":
                    if (TryParse(Row.Text, out double Packing))
                        Optimization.PackingMinLoadPct = Packing;
                    break;
                case "Optimization.ScaleCostBaseline":
                    Optimization.ScaleCostBaseline = Row.Toggle;
                    break;
                case "Optimization.LateCostRatio":
                    if (TryParse(Row.Text, out double LateRatio))
                        Optimization.LateCostRatio = LateRatio;
                    break;
                case "Optimization.StopHaulingBcyPerAcre":
                    if (TryParse(Row.Text, out double StopRate))
                        Optimization.StopHaulingBcyPerAcre = StopRate;
                    break;
                case "Optimization.DeepSpotMm":
                    if (TryParse(Row.Text, out double DeepSpot))
                        Optimization.DeepSpotMm = DepthMm(DeepSpot);
                    break;
                case "Optimization.FinishDragPass":
                    Optimization.FinishDragPass = Row.Toggle;
                    break;
                case "Optimization.MaxLoadedDetourRatio":
                    if (TryParse(Row.Text, out double DetourRatio))
                        Optimization.MaxLoadedDetourRatio = DetourRatio;
                    break;
                case "EnablePivot":
                    Settings.Pivot = Row.Toggle;
                    break;
                case "PivotCenter":
                    if (TryParseLatLon(Row.Text, out double Latitude, out double Longitude))
                    {
                        Settings.PivotLatitudeDeg = CoordinateFormat.RoundCoordinate(Latitude);
                        Settings.PivotLongitudeDeg = CoordinateFormat.RoundCoordinate(Longitude);
                    }
                    break;
                case "PivotWheelbaseFt":
                    if (TryParse(Row.Text, out double Wheelbase))
                        Settings.PivotWheelbaseFt = HaulDisplayUnits.LengthFtFromDisplay(Wheelbase, Units);
                    break;
                case "PivotClearanceFt":
                    if (TryParse(Row.Text, out double Clearance))
                        Settings.PivotClearanceFt = HaulDisplayUnits.LengthFtFromDisplay(Clearance, Units);
                    break;
                case "PivotMoveCost":
                    if (TryParse(Row.Text, out double Cost))
                        Settings.PivotMoveCost = Cost;
                    break;
                case "Ponding.Optimize":
                    Ponding.Optimize = Row.Toggle;
                    break;
                case "Ponding.ObjectiveMode":
                    if (Row.SelectedChoice != null
                        && Enum.TryParse(Row.SelectedChoice.Value, out HaulBuilder.PondingObjectiveMode Mode))
                        Ponding.ObjectiveMode = Mode;
                    break;
                case "Ponding.Audit":
                    Ponding.Audit = Row.Toggle;
                    break;
                case "Ponding.NoImplicitAudit":
                    Ponding.NoImplicitAudit = Row.Toggle;
                    break;
                case "Ponding.TargetSpillOutlets":
                    Ponding.TargetSpillOutlets = Row.Toggle;
                    break;
                case "Ponding.SpillToleranceFt":
                    if (TryParse(Row.Text, out double Spill))
                        Ponding.SpillToleranceFt = HaulDisplayUnits.LengthFtFromDisplay(Spill, Units);
                    break;
                case "Ponding.Weight":
                    if (TryParse(Row.Text, out double Weight))
                        Ponding.Weight = Weight;
                    break;
                case "Ponding.CheckpointInterval":
                    // intent: zero in the dialog means the engine chooses the interval
                    if (string.IsNullOrWhiteSpace(Row.Text)
                        || !int.TryParse(Row.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int Interval)
                        || Interval <= 0)
                        Ponding.CheckpointInterval = null;
                    else
                        Ponding.CheckpointInterval = Interval;
                    break;
                case "Ponding.WarnDepthFt":
                    if (TryParse(Row.Text, out double WarnDepth))
                        Ponding.WarnDepthFt = HaulDisplayUnits.LengthFtFromDisplay(WarnDepth, Units);
                    break;
                case "Ponding.WarnVolumeBcy":
                    if (TryParse(Row.Text, out double WarnVolume))
                        Ponding.WarnVolumeBcy = HaulDisplayUnits.ScraperCapacityLcyFromDisplay(WarnVolume, Units);
                    break;
                case "Ponding.DesignRainfallIn":
                    if (TryParse(Row.Text, out double Rain))
                        Ponding.DesignRainfallIn = DepthMm(Rain) / MM_PER_INCH;
                    break;
                case "Ponding.FailOnWarn":
                    Ponding.FailOnWarn = Row.Toggle;
                    break;
                case "Ponding.IncludeMap":
                    Ponding.IncludeMap = Row.Toggle;
                    break;
                case "Ponding.MapPixelsPerCell":
                    if (int.TryParse(Row.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int Pixels))
                        Ponding.MapPixelsPerCell = Math.Max(1, Pixels);
                    break;
                case "Ponding.OutletSpecs":
                    Ponding.OutletSpecs = SplitSpecLines(Row.Text);
                    break;
                case "Ponding.OutletPolygonSpecs":
                    Ponding.OutletPolygonSpecs = SplitSpecLines(Row.Text);
                    break;
            }
        }

        /// <summary>
        /// Formats a depth in millimetres for the active display units.
        /// </summary>
        /// <param name="Millimetres">Depth in millimetres.</param>
        /// <returns>Display text.</returns>
        private string FormatDepth
            (
            double Millimetres
            )
        {
            return FormatNumber(HaulDisplayUnits.DepthToDisplay(Millimetres, _DisplayUnitSystem));
        }

        /// <summary>
        /// Reads a depth box back to millimetres.
        /// </summary>
        /// <param name="Display">Number in the box.</param>
        /// <returns>Millimetres.</returns>
        private double DepthMm
            (
            double Display
            )
        {
            return HaulDisplayUnits.DepthMmFromDisplay(Display, _DisplayUnitSystem);
        }

        /// <summary>
        /// Formats a length in feet for the active display units.
        /// </summary>
        /// <param name="Feet">Length in feet.</param>
        /// <returns>Display text.</returns>
        private string FormatLength
            (
            double Feet
            )
        {
            return FormatNumber(HaulDisplayUnits.LengthToDisplay(Feet, _DisplayUnitSystem));
        }

        /// <summary>
        /// Formats an optional length. Null is a blank box.
        /// </summary>
        /// <param name="Feet">Length in feet, or null.</param>
        /// <returns>Display text, or empty.</returns>
        private string FormatOptionalLength
            (
            double? Feet
            )
        {
            return Feet is double Value ? FormatLength(Value) : string.Empty;
        }

        /// <summary>
        /// Reads a blankable length box. Blank is null. A number is feet.
        /// </summary>
        /// <param name="Text">Box contents.</param>
        /// <returns>Feet, or null when the box is blank or not a number.</returns>
        private double? ParseOptionalLength
            (
            string Text
            )
        {
            if (string.IsNullOrWhiteSpace(Text))
                return null;
            if (!TryParse(Text, out double Display))
                return null;

            return HaulDisplayUnits.LengthFtFromDisplay(Display, _DisplayUnitSystem);
        }

        /// <summary>
        /// Formats a speed in miles per hour for the active display units.
        /// </summary>
        /// <param name="Mph">Speed in miles per hour.</param>
        /// <returns>Display text.</returns>
        private string FormatSpeed
            (
            double Mph
            )
        {
            return FormatNumber(HaulDisplayUnits.RoundForDisplay(HaulDisplayUnits.SpeedToDisplay(Mph, _DisplayUnitSystem)));
        }

        /// <summary>
        /// Formats a plain number at display precision.
        /// </summary>
        /// <param name="Value">Canonical number that is not converted.</param>
        /// <returns>Display text.</returns>
        private static string FormatPlain
            (
            double Value
            )
        {
            return FormatNumber(HaulDisplayUnits.RoundForDisplay(Value));
        }

        /// <summary>
        /// Formats a display number so a five-decimal length round-trips.
        /// </summary>
        /// <param name="Value">Number already in display units.</param>
        /// <returns>Invariant text.</returns>
        private static string FormatNumber
            (
            double Value
            )
        {
            return Value.ToString("0.#####", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Parses a display number.
        /// </summary>
        /// <param name="Text">Box contents.</param>
        /// <param name="Value">Parsed number.</param>
        /// <returns>True when the text is a finite number.</returns>
        private static bool TryParse
            (
            string Text,
            out double Value
            )
        {
            return double.TryParse(Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out Value)
                && double.IsFinite(Value);
        }

        /// <summary>
        /// Formats a pivot centre the way the catalogue writes it.
        /// </summary>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <returns><c>lat,lon</c> text.</returns>
        private static string FormatLatLon
            (
            double Latitude,
            double Longitude
            )
        {
            return Latitude.ToString("G17", CultureInfo.InvariantCulture)
                + ","
                + Longitude.ToString("G17", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Parses a <c>lat,lon</c> pivot centre.
        /// </summary>
        /// <param name="Text">Box contents.</param>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <returns>True when both numbers parse.</returns>
        private static bool TryParseLatLon
            (
            string Text,
            out double Latitude,
            out double Longitude
            )
        {
            Latitude = 0.0;
            Longitude = 0.0;
            string[] Parts = Text.Split(',');
            if (Parts.Length != 2)
                return false;

            return TryParse(Parts[0], out Latitude) && TryParse(Parts[1], out Longitude);
        }

        /// <summary>
        /// Finds a combo entry by its stored value.
        /// </summary>
        /// <param name="Row">Choice row.</param>
        /// <param name="Value">Stored enum name.</param>
        /// <returns>The matching entry, or the first entry.</returns>
        private static HaulSettingOptionViewModel FindChoice
            (
            HaulSettingRowViewModel Row,
            string Value
            )
        {
            foreach (HaulSettingOptionViewModel Choice in Row.Choices)
            {
                if (string.Equals(Choice.Value, Value, StringComparison.Ordinal))
                    return Choice;
            }

            return Row.Choices[0];
        }

        /// <summary>
        /// Splits a multiline spec box into trimmed non-empty lines.
        /// </summary>
        /// <param name="Text">Raw text box contents.</param>
        /// <returns>One spec per non-empty line.</returns>
        private static List<string> SplitSpecLines
            (
            string? Text
            )
        {
            List<string> Lines = new List<string>();
            if (string.IsNullOrWhiteSpace(Text))
                return Lines;

            foreach (string Line in Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                string Trimmed = Line.Trim();
                if (Trimmed.Length > 0)
                    Lines.Add(Trimmed);
            }

            return Lines;
        }

        /// <summary>
        /// Converts metres to feet for the length display helpers.
        /// </summary>
        /// <param name="Metres">Length in metres.</param>
        /// <returns>The same length in feet.</returns>
        private static double MetresToFeet
            (
            double Metres
            )
        {
            return Metres / FieldConstants.METERS_PER_FOOT;
        }

        /// <summary>
        /// Converts feet to metres.
        /// </summary>
        /// <param name="Feet">Length in feet.</param>
        /// <returns>The same length in metres.</returns>
        private static double FeetToMetres
            (
            double Feet
            )
        {
            return Feet * FieldConstants.METERS_PER_FOOT;
        }
    }
}
