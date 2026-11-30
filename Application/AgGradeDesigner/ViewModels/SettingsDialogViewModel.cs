using System.Collections.ObjectModel;
using System.Diagnostics;

using AgGradeDesigner.Core.Ai;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Diagnostics;
using AgGradeDesigner.Services;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// View model for the settings dialog.
    /// </summary>
    public sealed partial class SettingsDialogViewModel : ViewModelBase
    {
        /// <summary>User settings service supplying persisted AI configuration.</summary>
        private readonly UserSettingsService _SettingsService;

        /// <summary>Working copy of AI settings edited in the dialog session.</summary>
        private AiSettings _SessionAiSettings;

        /// <summary>Working copy of display unit settings edited in the dialog session.</summary>
        private DisplayUnitsSettings _SessionDisplayUnitsSettings;

        /// <summary>Working copy of the Designer debug log state edited in the dialog session.</summary>
        private bool _SessionDebugLogEnabled;

        /// <summary>
        /// Trace file chosen when the haul debug toggle was turned on. Empty while the toggle is off.
        /// </summary>
        private string _DraftTracePath = string.Empty;

        /// <summary>
        /// True while session state is being copied into the toggle, so that load does not allocate a new file.
        /// </summary>
        private bool _LoadingHaulDebugTrace;

        /// <summary>
        /// Open project's haul settings. Equipment and diesel edits are written here on OK.
        /// Null when the dialog is opened without a project, as in the unit tests.
        /// </summary>
        private readonly HaulSettings? _ProjectHaulSettings;

        /// <summary>
        /// Identifies a settings dialog content section.
        /// </summary>
        public enum SettingsSectionKind
        {
            /// <summary>AI provider and model settings section.</summary>
            Ai,

            /// <summary>Display unit preferences section.</summary>
            Units,

            /// <summary>Scraper, blade, depth, equipment size, tractor fuel, and pass limits.</summary>
            Equipment,

            /// <summary>Diesel price used to cost a haul.</summary>
            Diesel,

            /// <summary>Miscellaneous session-only settings section.</summary>
            Misc
        }

        /// <summary>
        /// Initializes sidebar sections, provider options, and loads persisted settings.
        /// The AI section stays in this view model but is omitted from the sidebar until that feature is offered again.
        /// </summary>
        /// <param name="SettingsService">User settings service; defaults to the app singleton.</param>
        /// <param name="ProjectHaulSettings">Open project's haul settings. Equipment and diesel edits are written here on OK.</param>
        public SettingsDialogViewModel
            (
            UserSettingsService? SettingsService = null,
            HaulSettings? ProjectHaulSettings = null
            )
        {
            _SettingsService = SettingsService ?? UserSettingsService.Instance;
            _ProjectHaulSettings = ProjectHaulSettings;
            // AI provider controls remain implemented below, but are not listed while the AI panel is hidden.
            SettingsSectionItemViewModel UnitsSection = new SettingsSectionItemViewModel(this, SettingsSectionKind.Units, "Units");
            SettingsSectionItemViewModel EquipmentSection = new SettingsSectionItemViewModel(this, SettingsSectionKind.Equipment, "Equipment");
            SettingsSectionItemViewModel DieselSection = new SettingsSectionItemViewModel(this, SettingsSectionKind.Diesel, "Diesel");
            SettingsSectionItemViewModel MiscSection = new SettingsSectionItemViewModel(this, SettingsSectionKind.Misc, "Misc");
            Sections = new ReadOnlyCollection<SettingsSectionItemViewModel>([UnitsSection, EquipmentSection, DieselSection, MiscSection]);
            SelectedSection = SettingsSectionKind.Units;
            UnitsSection.IsSelected = true;

            ProviderOptions = new ReadOnlyCollection<AiProviderOptionViewModel>(
            [
                new AiProviderOptionViewModel(AiProviderKind.GoogleGemini, "Google Gemini"),
                new AiProviderOptionViewModel(AiProviderKind.OpenAi, "OpenAI"),
                new AiProviderOptionViewModel(AiProviderKind.OpenRouter, "OpenRouter"),
                new AiProviderOptionViewModel(AiProviderKind.CustomOpenAiCompatible, "Custom (OpenAI-compatible)")
            ]);

            DisplayUnitOptions = new ReadOnlyCollection<DisplayUnitOptionViewModel>(
            [
                new DisplayUnitOptionViewModel(DisplayUnitSystem.Imperial, "Imperial"),
                new DisplayUnitOptionViewModel(DisplayUnitSystem.Metric, "Metric")
            ]);

            _SessionAiSettings = _SettingsService.LoadAiSettingsForDialog();
            _SessionDisplayUnitsSettings = _SettingsService.LoadDisplayUnitsSettingsForDialog();
            ApplySessionToBindings();

            // intent: a project shows the equipment and diesel price it will haul with; otherwise show the user defaults
            HaulSettings EquipmentSeed = _ProjectHaulSettings ?? _SettingsService.LoadHaulSettingsForDialog();
            Equipment.Load(EquipmentSeed, SelectedDisplayUnitSystem);
            Diesel.Load(EquipmentSeed);
        }

        /// <summary>
        /// Equipment and pass-limit editors for the Equipment section.
        /// </summary>
        public EquipmentSettingsEditor Equipment { get; } = new EquipmentSettingsEditor();

        /// <summary>
        /// Diesel price editor for the Diesel section.
        /// </summary>
        public DieselSettingsEditor Diesel { get; } = new DieselSettingsEditor();

        /// <summary>
        /// Sidebar entries for choosing a settings section.
        /// </summary>
        public ReadOnlyCollection<SettingsSectionItemViewModel> Sections { get; }

        /// <summary>
        /// Phase 1 provider choices shown in the AI section combo box.
        /// </summary>
        public ReadOnlyCollection<AiProviderOptionViewModel> ProviderOptions { get; }

        /// <summary>
        /// Display unit choices shown in the Units section combo box.
        /// </summary>
        public ReadOnlyCollection<DisplayUnitOptionViewModel> DisplayUnitOptions { get; }

        /// <summary>
        /// Currently displayed settings section.
        /// </summary>
        [ObservableProperty]
        private SettingsSectionKind _SelectedSection;

        /// <summary>
        /// Whether the AI section is currently displayed.
        /// </summary>
        public bool IsAiSectionSelected => SelectedSection == SettingsSectionKind.Ai;

        /// <summary>
        /// Whether the Units section is currently displayed.
        /// </summary>
        public bool IsUnitsSectionSelected => SelectedSection == SettingsSectionKind.Units;

        /// <summary>
        /// Whether the Equipment section is currently displayed.
        /// </summary>
        public bool IsEquipmentSectionSelected => SelectedSection == SettingsSectionKind.Equipment;

        /// <summary>
        /// Whether the Diesel section is currently displayed.
        /// </summary>
        public bool IsDieselSectionSelected => SelectedSection == SettingsSectionKind.Diesel;

        /// <summary>
        /// Whether the Misc section is currently displayed.
        /// </summary>
        public bool IsMiscSectionSelected => SelectedSection == SettingsSectionKind.Misc;

        /// <summary>
        /// Whether AgGrade Designer debug logging is enabled for the current application session.
        /// Files are written to the same folder as the haul debug trace.
        /// </summary>
        [ObservableProperty]
        private bool _DebugLogEnabled;

        /// <summary>
        /// Whether the next haul runs write a HaulBuilder debug trace file.
        /// Off until the user turns it on. The choice lasts for this application session only.
        /// </summary>
        [ObservableProperty]
        private bool _HaulDebugTraceEnabled;

        /// <summary>
        /// Folder where Designer debug logs and haul debug trace files are written.
        /// </summary>
        public string HaulDebugTraceFolderPath => HaulDebugTraceSession.FolderPath;

        /// <summary>
        /// Full debug trace file path for this dialog session, including the file name.
        /// Empty until the toggle is turned on.
        /// </summary>
        public string HaulDebugTraceFilePath => _DraftTracePath;

        /// <summary>
        /// Selected display unit option row for the combo box.
        /// </summary>
        [ObservableProperty]
        private DisplayUnitOptionViewModel? _SelectedDisplayUnitOption;

        /// <summary>
        /// Selected display unit system.
        /// </summary>
        [ObservableProperty]
        private DisplayUnitSystem _SelectedDisplayUnitSystem;

        /// <summary>
        /// Selected provider option row for the combo box.
        /// </summary>
        [ObservableProperty]
        private AiProviderOptionViewModel? _SelectedProviderOption;

        /// <summary>
        /// Selected AI provider kind.
        /// </summary>
        [ObservableProperty]
        private AiProviderKind _SelectedProvider;

        /// <summary>
        /// Optional model override for named remote providers.
        /// </summary>
        [ObservableProperty]
        private string _ModelOverride = string.Empty;

        /// <summary>
        /// API key for remote providers.
        /// </summary>
        [ObservableProperty]
        private string _ApiKey = string.Empty;

        /// <summary>
        /// Base URL for custom OpenAI-compatible endpoints.
        /// </summary>
        [ObservableProperty]
        private string _CustomBaseUrl = string.Empty;

        /// <summary>
        /// Model identifier for custom OpenAI-compatible endpoints.
        /// </summary>
        [ObservableProperty]
        private string _CustomModel = string.Empty;

        /// <summary>
        /// Whether the optional model field is visible for the current provider.
        /// </summary>
        public bool ShowNamedProviderModel =>
            SelectedProvider == AiProviderKind.GoogleGemini ||
            SelectedProvider == AiProviderKind.OpenAi ||
            SelectedProvider == AiProviderKind.OpenRouter;

        /// <summary>
        /// Whether the API key field is visible for the current provider.
        /// </summary>
        public bool ShowApiKeyField => SelectedProvider != AiProviderKind.None;

        /// <summary>
        /// Whether custom endpoint fields are visible.
        /// </summary>
        public bool ShowCustomFields => SelectedProvider == AiProviderKind.CustomOpenAiCompatible;

        /// <summary>
        /// Whether the user accepted the dialog.
        /// </summary>
        [ObservableProperty]
        private bool _Confirmed;

        /// <summary>
        /// Incremented to signal the view to close the dialog.
        /// </summary>
        [ObservableProperty]
        private int _CloseToken;

        /// <summary>
        /// Switches the visible settings section and updates sidebar selection.
        /// </summary>
        /// <param name="Kind">Section to display.</param>
        internal void SelectSection
            (
            SettingsSectionKind Kind
            )
        {
            SelectedSection = Kind;
            foreach (SettingsSectionItemViewModel Section in Sections)
                Section.IsSelected = Section.Kind == Kind;
            OnPropertyChanged(nameof(IsAiSectionSelected));
            OnPropertyChanged(nameof(IsUnitsSectionSelected));
            OnPropertyChanged(nameof(IsEquipmentSectionSelected));
            OnPropertyChanged(nameof(IsDieselSectionSelected));
            OnPropertyChanged(nameof(IsMiscSectionSelected));
        }

        /// <summary>
        /// Accepts session edits, persists AI, units, equipment, and diesel settings, applies the haul debug trace choice, and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void Ok
            (
            )
        {
            CopyBindingsToSession();
            _SettingsService.SaveAiSettings(_SessionAiSettings);
            _SettingsService.SaveDisplayUnitsSettings(_SessionDisplayUnitsSettings);
            ImportDiagnosticsLog.SetEnabled(_SessionDebugLogEnabled, "Settings");
            CommitHaulDebugTrace();

            // intent: equipment and the diesel price are shared by haul and the next new project, without rewriting travel or guidance
            HaulSettings UserHaul = _SettingsService.LoadHaulSettingsForDialog();
            Equipment.ApplyTo(UserHaul);
            Diesel.ApplyTo(UserHaul);
            _SettingsService.SaveHaulSettings(UserHaul);
            if (_ProjectHaulSettings != null)
            {
                Equipment.ApplyTo(_ProjectHaulSettings);
                Diesel.ApplyTo(_ProjectHaulSettings);
            }

            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Cancels session edits without persisting and closes the dialog.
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
        /// Copies persisted settings into dialog bindings when the provider option changes.
        /// </summary>
        /// <param name="Value">New provider option.</param>
        partial void OnSelectedProviderOptionChanged
            (
            AiProviderOptionViewModel? Value
            )
        {
            if (Value != null)
                SelectedProvider = Value.Kind;
            NotifyProviderFieldVisibility();
        }

        /// <summary>
        /// Copies persisted settings into dialog bindings when the provider changes.
        /// </summary>
        /// <param name="Value">New provider selection.</param>
        partial void OnSelectedProviderChanged
            (
            AiProviderKind Value
            )
        {
            NotifyProviderFieldVisibility();
        }

        /// <summary>
        /// Copies persisted settings into dialog bindings when the display unit option changes.
        /// </summary>
        /// <param name="Value">New display unit option.</param>
        partial void OnSelectedDisplayUnitOptionChanged
            (
            DisplayUnitOptionViewModel? Value
            )
        {
            if (Value != null)
                SelectedDisplayUnitSystem = Value.System;
        }

        /// <summary>
        /// Redisplays equipment numbers when the user picks a different unit system.
        /// </summary>
        /// <param name="Value">Newly selected display units.</param>
        partial void OnSelectedDisplayUnitSystemChanged
            (
            DisplayUnitSystem Value
            )
        {
            Equipment.UseDisplayUnits(Value);
        }

        /// <summary>
        /// Applies the session AI settings snapshot to dialog bindings.
        /// </summary>
        private void ApplySessionToBindings
            (
            )
        {
            SelectedProvider = _SessionAiSettings.ResolvePhase12Provider();
            SelectedProviderOption = ProviderOptions.First(O => O.Kind == SelectedProvider);
            ModelOverride = _SessionAiSettings.ModelOverride;
            ApiKey = _SessionAiSettings.ApiKey;
            CustomBaseUrl = _SessionAiSettings.CustomBaseUrl;
            CustomModel = _SessionAiSettings.CustomModel;
            NotifyProviderFieldVisibility();

            SelectedDisplayUnitSystem = _SessionDisplayUnitsSettings.System;
            SelectedDisplayUnitOption = DisplayUnitOptions.First(O => O.System == SelectedDisplayUnitSystem);

            _SessionDebugLogEnabled = ImportDiagnosticsLog.IsEnabled;
            DebugLogEnabled = _SessionDebugLogEnabled;

            // intent: opening the dialog must not replace the trace file already chosen for this session
            _LoadingHaulDebugTrace = true;
            try
            {
                _DraftTracePath = HaulDebugTraceSession.FilePath;
                HaulDebugTraceEnabled = HaulDebugTraceSession.IsEnabled;
            }
            finally
            {
                _LoadingHaulDebugTrace = false;
            }

            OnPropertyChanged(nameof(HaulDebugTraceFilePath));
            OnPropertyChanged(nameof(HaulDebugTraceFolderPath));
        }

        /// <summary>
        /// Allocates a new temporary trace file when the user turns haul debug output on.
        /// </summary>
        /// <param name="Value">Whether the toggle is on.</param>
        partial void OnHaulDebugTraceEnabledChanged
            (
            bool Value
            )
        {
            if (_LoadingHaulDebugTrace)
                return;

            if (!Value)
            {
                _DraftTracePath = string.Empty;
                OnPropertyChanged(nameof(HaulDebugTraceFilePath));
                return;
            }

            // intent: each time tracing is switched on, keep the previous file and start a new one
            _DraftTracePath = HaulDebugTraceSession.CreateFilePath();
            OnPropertyChanged(nameof(HaulDebugTraceFilePath));
        }

        /// <summary>
        /// Stores the haul debug trace choice for later haul runs.
        /// The choice is not written to the user settings file.
        /// </summary>
        private void CommitHaulDebugTrace
            (
            )
        {
            if (!HaulDebugTraceEnabled)
            {
                HaulDebugTraceSession.SetEnabled(false);
                return;
            }

            // intent: the toggle allocates the path; OK still fills one in if that step was skipped
            if (string.IsNullOrWhiteSpace(_DraftTracePath))
                _DraftTracePath = HaulDebugTraceSession.CreateFilePath();

            HaulDebugTraceSession.SetEnabled(true, _DraftTracePath);
        }

        /// <summary>
        /// Opens the haul debug output folder in Windows Explorer.
        /// The folder is created when it is missing.
        /// </summary>
        [RelayCommand]
        private void OpenHaulDebugTraceFolder
            (
            )
        {
            string Folder = HaulDebugTraceSession.EnsureFolder();
            // intent: a trailing separator makes explorer treat the closing quote as escaped
            Folder = Path.TrimEndingDirectorySeparator(Folder);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "\"" + Folder + "\"",
                UseShellExecute = false
            });
        }

        /// <summary>
        /// Copies dialog bindings into the session AI settings snapshot.
        /// </summary>
        private void CopyBindingsToSession
            (
            )
        {
            _SessionAiSettings.Provider = SelectedProvider;
            _SessionAiSettings.ModelOverride = ModelOverride;
            _SessionAiSettings.ApiKey = ApiKey;
            _SessionAiSettings.CustomBaseUrl = CustomBaseUrl;
            _SessionAiSettings.CustomModel = CustomModel;

            _SessionDisplayUnitsSettings.System = SelectedDisplayUnitSystem;
            _SessionDebugLogEnabled = DebugLogEnabled;
        }

        /// <summary>
        /// Raises visibility change notifications for provider-dependent fields.
        /// </summary>
        private void NotifyProviderFieldVisibility
            (
            )
        {
            OnPropertyChanged(nameof(ShowNamedProviderModel));
            OnPropertyChanged(nameof(ShowApiKeyField));
            OnPropertyChanged(nameof(ShowCustomFields));
        }
    }
}
