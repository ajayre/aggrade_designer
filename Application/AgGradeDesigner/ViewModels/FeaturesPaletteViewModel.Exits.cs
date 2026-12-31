using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Core.Water;
using AgGradeDesigner.Services;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// Field Exits list of the Features palette, and the places where water is held for want of one.
    /// </summary>
    public sealed partial class FeaturesPaletteViewModel
    {
        /// <summary>Tab index for the Field Exits list.</summary>
        internal const int EXIT_TAB = 4;

        /// <summary>Row token of the exit being marked, which has no id yet.</summary>
        private const string DRAFT_EXIT_ID = "draft-exit";

        /// <summary>True while code is filling the name and depth, so the write-back is skipped.</summary>
        private bool _SuppressExitWrite;

        /// <summary>Called when water can leave the field in other places than before.</summary>
        private readonly Action _ExitsMoved;

        /// <summary>Called when the Field Exits tab is opened or left, or the user asks to look again.</summary>
        private readonly Action _LookForOpenings;

        /// <summary>Exit rows, including the unsaved one while adding.</summary>
        public ObservableCollection<FieldExitRowViewModel> Exits { get; } = new ObservableCollection<FieldExitRowViewModel>();

        /// <summary>Places where water is held, the best one for an opening first.</summary>
        [ObservableProperty]
        private IReadOnlyList<FieldOpeningRow> _OpeningRows = Array.Empty<FieldOpeningRow>();

        /// <summary>What was found about held water, or that it is being looked for.</summary>
        [ObservableProperty]
        private string _OpeningStatus = "";

        /// <summary>True when Save, the name, the depth, and the hint are shown.</summary>
        [ObservableProperty]
        private bool _ShowExitSave;

        /// <summary>True while no current exit is marked, so every edge is taken to drain.</summary>
        [ObservableProperty]
        private bool _ShowAllEdgesNote = true;

        /// <summary>What to click while an exit is being marked or edited.</summary>
        [ObservableProperty]
        private string _ExitHint = "";

        /// <summary>True when the haul plan was made with other exits than the project has now.</summary>
        [ObservableProperty]
        private bool _IsHaulPlanBehindExits;

        /// <summary>Name being typed.</summary>
        [ObservableProperty]
        private string _ExitNameText = "";

        /// <summary>Depth below the field edge being typed, in display units.</summary>
        [ObservableProperty]
        private string _ExitDepthText = "";

        /// <summary>True while the Field Exits tab is in front.</summary>
        internal bool IsExitTabOpen => SelectedTabIndex == EXIT_TAB;

        /// <summary>
        /// Starts marking a place where water leaves today. Each map click goes on the field edge.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanAddFeature))]
        private void AddExit
            (
            )
        {
            BeginAddExit(IsFinal: false);
        }

        /// <summary>
        /// Starts marking the pipe of the finished field.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanAddFeature))]
        private void AddFinalExit
            (
            )
        {
            BeginAddExit(IsFinal: true);
        }

        private void BeginAddExit
            (
            bool IsFinal
            )
        {
            if (!CanAddFeature() || (FieldEdgeLine.ForProject(_Project()) is not FieldEdgeLine Edge))
                return;

            SelectTab(EXIT_TAB);
            FieldFeatureSet Features = _Project().Features;
            _Session.BeginAddExit(
                Edge,
                IsFinal && !Features.Exits.Any(Exit => Exit.IsFinal) ? FieldExitFeature.FINAL_NAME : FieldExitFeature.DefaultName(Features.NextExitNumber),
                IsFinal);
        }

        /// <summary>
        /// Looks again for places where water is held.
        /// </summary>
        [RelayCommand]
        private void LookForOpenings
            (
            )
        {
            _LookForOpenings();
        }

        /// <summary>
        /// Lists the places where water is held.
        /// </summary>
        /// <param name="Found">The places.</param>
        /// <param name="Status">What to say about them.</param>
        internal void ShowOpenings
            (
            IReadOnlyList<FieldOpening> Found,
            string Status
            )
        {
            OpeningStatus = Status;
            OpeningRows = Found
                .Select((Each, Index) => new FieldOpeningRow(
                    (Index + 1).ToString(CultureInfo.InvariantCulture),
                    $"An opening here would release {WaterDisplayUnitConverter.FormatVolume(Each.ReleasedM3, _Units())}.",
                    new RelayCommand(() => AddExitAt(Each.Latitude, Each.Longitude))))
                .ToList();
        }

        /// <summary>
        /// Marks a single opening on the field edge as a current exit.
        /// </summary>
        /// <param name="Latitude">Latitude of a place near it.</param>
        /// <param name="Longitude">Longitude of a place near it.</param>
        /// <returns>True when it is marked.</returns>
        internal bool AddExitAt
            (
            double Latitude,
            double Longitude
            )
        {
            if (!CanAddFeature() || (FieldEdgeLine.ForProject(_Project()) is not FieldEdgeLine Edge))
                return false;

            FeatureVertex On = Edge.Snap(Latitude, Longitude);
            _Project().Features.AddExit([On], [On], FieldExitFeature.DEFAULT_DEPTH_M);
            AfterExitsChanged();
            return true;
        }

        /// <summary>
        /// Lets the water be worked out again after an exit, or a road over one, has changed.
        /// </summary>
        private void AfterExitsChanged
            (
            )
        {
            _MarkModified();
            Reload();
            _ExitsMoved();
        }

        private void EditExit
            (
            string Id
            )
        {
            if (_Session.IsActive ||
                (_Project().Features.FindExit(Id) is not FieldExitFeature Exit) ||
                (FieldEdgeLine.ForProject(_Project()) is not FieldEdgeLine Edge))
            {
                return;
            }

            SelectTab(EXIT_TAB);
            _Session.BeginEditExit(Edge, Exit);
        }

        private async Task DeleteExitAsync
            (
            string Id
            )
        {
            if (_Session.IsActive || _IsBusy() || (_Project().Features.FindExit(Id) is not FieldExitFeature Exit))
                return;

            bool Confirmed = await DialogService.ShowConfirmAsync("Delete field exit", $"Delete {Exit.Name}?");
            // The list may have changed while the dialog was open.
            if (!Confirmed || _Session.IsActive || _IsBusy() || !_Project().Features.RemoveExit(Id))
                return;

            AfterExitsChanged();
        }

        /// <summary>
        /// Rebuilds the exit rows from the project and the draft.
        /// </summary>
        private void RebuildExits
            (
            )
        {
            Exits.Clear();
            foreach (FieldExitFeature Exit in _Project().Features.Exits)
            {
                bool Live = (_Session.Mode == FeatureEditMode.EditExit) && string.Equals(Exit.Id, _Session.EditingFeatureId, StringComparison.Ordinal);
                string Id = Exit.Id;
                Exits.Add(new FieldExitRowViewModel
                {
                    Id = Id,
                    NameText = Live ? _Session.ExitName : Exit.Name,
                    SizeText = DescribeExit(Live ? DraftExit() : Exit),
                    LevelText = DescribePipe(Live ? DraftExit() : Exit),
                    ShowEditButton = !_Session.IsActive,
                    IsLiveEdit = Live,
                    IsAlternate = (Exits.Count % 2) == 1,
                    EditCommand = new RelayCommand(() => EditExit(Id)),
                    DeleteCommand = new AsyncRelayCommand(() => DeleteExitAsync(Id)),
                });
            }

            if ((_Session.Mode == FeatureEditMode.AddExit) && (_Session.EditableVertices.Count > 0))
            {
                Exits.Add(new FieldExitRowViewModel
                {
                    Id = DRAFT_EXIT_ID,
                    NameText = _Session.ExitName,
                    SizeText = DescribeExit(DraftExit()),
                    LevelText = DescribePipe(DraftExit()),
                    IsLiveEdit = true,
                    IsAlternate = (Exits.Count % 2) == 1,
                });
            }
        }

        private void UpdateExitFlags
            (
            )
        {
            ShowExitSave = _Session.IsMarkingExit;
            ShowAllEdgesNote = _Project().Features.Exits.All(Exit => Exit.IsFinal);
            ExitHint = _Session.IsFinalExit
                ? "Click the field edge where the pipe of the finished field will be. Click again to move it, then Save. It works from when the road or berm over it is built."
                : _Session.Mode == FeatureEditMode.EditExit
                ? "Drag an end to move it along the field edge."
                : "Click the field edge once for a pipe or a gap in a bank, then Save. For a ditch along the edge, click both ends. Double-click the last one to finish.";
            HaulPlanExits();
            AddExitCommand.NotifyCanExecuteChanged();
            AddFinalExitCommand.NotifyCanExecuteChanged();
        }

        private void HaulPlanExits
            (
            )
        {
            ProjectDocument Project = _Project();
            IsHaulPlanBehindExits = (Project.HaulData != null) &&
                !Project.HaulData.Payload.IsPlannedWith(FieldExits.FromFeatures(Project.Features));
        }

        private void UpdateLiveExit
            (
            )
        {
            foreach (FieldExitRowViewModel Row in Exits.Where(Row => Row.IsLiveEdit))
            {
                Row.NameText = _Session.ExitName;
                Row.SizeText = DescribeExit(DraftExit());
                Row.LevelText = DescribePipe(DraftExit());
            }
        }

        private void SeedExitText
            (
            )
        {
            _SuppressExitWrite = true;
            ExitNameText = _Session.ExitName;
            ExitDepthText = FeatureLengthFormat.FormatDisplay(_Session.ExitDepthM, _Units());
            _SuppressExitWrite = false;
        }

        partial void OnExitNameTextChanged
            (
            string Value
            )
        {
            if (!_SuppressExitWrite)
                _Session.SetExitName(Value);
        }

        partial void OnExitDepthTextChanged
            (
            string Value
            )
        {
            if (!_SuppressExitWrite && FeatureLengthFormat.TryParseDisplay(Value, _Units(), out double Metres))
                _Session.SetExitDepth(Metres);
        }

        /// <summary>
        /// Gives the exit being marked as it would be saved now.
        /// </summary>
        private FieldExitFeature DraftExit
            (
            )
        {
            return new FieldExitFeature(DRAFT_EXIT_ID, _Session.ExitPath, _Session.ExitPath, _Session.ExitDepthM) { IsFinal = _Session.IsFinalExit };
        }

        /// <summary>
        /// Says at which heights to lay the pipe of a final exit.
        /// </summary>
        private string DescribePipe
            (
            FieldExitFeature Exit
            )
        {
            if (!Exit.IsFinal || (Exit.Path.Count == 0))
                return "";

            if (PipeLevels.Find(_Project(), Exit) is not PipeLevels Levels)
                return "Calculate the design to get the elevation of the pipe.";

            DisplayUnitSystem Units = _Units();
            string At(double HeightM) => DisplayUnitFormatter.FormatElevation(HeightM, Units);
            string Text = $"Pipe bottom {At(Levels.InletM)} at the inlet";
            if ((Levels.OutletM is double OutletM) && (Levels.LengthM is double LengthM))
                Text += $", {At(OutletM)} at the outlet, {FeatureLengthFormat.ToDisplay(LengthM, Units).ToString("F0", CultureInfo.InvariantCulture)} {FeatureLengthFormat.UnitLabel(Units)} long";
            Text += $". Finished field {At(Levels.FieldM)}";
            return Levels.RoadTopM is double RoadTopM ? $"{Text}, road top {At(RoadTopM)}." : Text + ".";
        }

        /// <summary>
        /// Says how long an exit is, how deep, and what the road over it does to it.
        /// </summary>
        private string DescribeExit
            (
            FieldExitFeature Exit
            )
        {
            DisplayUnitSystem Units = _Units();
            string Unit = FeatureLengthFormat.UnitLabel(Units);
            string Depth = $"{FeatureLengthFormat.FormatDisplay(Exit.DepthM, Units)} {Unit} deep";
            RoadFeature? Road = Exit.Path.Count == 0 ? null : ExitRoads.FindAcross(Exit, _Project().Features.Roads);
            if (Exit.IsFinal)
                return Road == null ? $"Pipe, {Depth}. No road or berm is drawn over it" : $"Pipe under {Road.Name}, {Depth}. Works once the road is built there";

            string Length = Exit.Path.Count < 2
                ? "One opening"
                : string.Create(CultureInfo.InvariantCulture, $"{FeatureLengthFormat.ToDisplay(FieldExits.LengthM(Exit.Path), Units):N0} {Unit} of edge");
            return $"{Length}, {Depth}{(Road == null ? "" : $". Closes as {Road.Name} is built")}";
        }
    }
}
