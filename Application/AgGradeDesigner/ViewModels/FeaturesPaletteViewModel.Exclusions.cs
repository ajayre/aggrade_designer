using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using AgGradeDesigner.Core;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Services;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// Exclusions list of the Features palette, including add and edit mode.
    /// </summary>
    public sealed partial class FeaturesPaletteViewModel
    {
        /// <summary>Tab index for the Exclusions list.</summary>
        private const int EXCLUSION_TAB = 3;

        /// <summary>Row token of the exclusion being drawn, which has no id yet.</summary>
        private const string DRAFT_EXCLUSION_ID = "draft-exclusion";

        /// <summary>Areas below this many acres are shown in square feet or square metres.</summary>
        private const double SMALLEST_SHOWN_ACRES = 0.1;

        /// <summary>Square metres in one hectare.</summary>
        private const double SQUARE_METRES_PER_HECTARE = 10000.0;

        /// <summary>True while code is filling the exclusion name, so the write-back is skipped.</summary>
        private bool _SuppressExclusionNameWrite;

        /// <summary>Exclusion rows, including the unsaved one while adding.</summary>
        public ObservableCollection<ExclusionFeatureRowViewModel> Exclusions { get; } = new ObservableCollection<ExclusionFeatureRowViewModel>();

        /// <summary>True when Save, the name, and the hint are shown on the Exclusions tab.</summary>
        [ObservableProperty]
        private bool _ShowExclusionSave;

        /// <summary>True when the Exclusions list has at least one row.</summary>
        [ObservableProperty]
        private bool _HasExclusions;

        /// <summary>What to click while an exclusion is being drawn or edited.</summary>
        [ObservableProperty]
        private string _ExclusionHint = "";

        /// <summary>True when the haul plan was made around other exclusions than the project has now.</summary>
        [ObservableProperty]
        private bool _IsHaulPlanBehindExclusions;

        /// <summary>Name being typed for the exclusion that is being drawn or edited.</summary>
        [ObservableProperty]
        private string _ExclusionNameText = "";

        /// <summary>
        /// Starts drawing an exclusion. Each map click appends a corner until Save.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanAddFeature))]
        private void AddExclusion
            (
            )
        {
            if (!CanAddFeature())
                return;

            SelectTab(EXCLUSION_TAB);
            _Session.BeginAddExclusion(ExclusionFeature.DefaultName(_Project().Features.NextExclusionNumber));
        }

        /// <summary>
        /// Copies one committed exclusion into the editor.
        /// </summary>
        /// <param name="Id">Exclusion identifier.</param>
        private void EditExclusion
            (
            string Id
            )
        {
            if (_Session.IsActive)
                return;

            ExclusionFeature? Exclusion = _Project().Features.FindExclusion(Id);
            if (Exclusion == null)
                return;

            SelectTab(EXCLUSION_TAB);
            _Session.BeginEditExclusion(Exclusion);
        }

        /// <summary>
        /// Asks before removing one saved exclusion, then drops it from the project.
        /// </summary>
        /// <param name="Id">Exclusion identifier.</param>
        private async Task DeleteExclusionAsync
            (
            string Id
            )
        {
            if (_Session.IsActive || _IsBusy())
                return;

            ExclusionFeature? Exclusion = _Project().Features.FindExclusion(Id);
            if (Exclusion == null)
                return;

            bool Confirmed = await DialogService.ShowConfirmAsync(
                "Delete exclusion",
                $"Delete {Exclusion.Name}?");
            // The list may have changed while the dialog was open.
            if (!Confirmed || _Session.IsActive || _IsBusy())
                return;

            if (!_Project().Features.RemoveExclusion(Id))
                return;

            _MarkModified();
            _ExclusionsMoved();
            Reload();
        }

        /// <summary>
        /// Takes the area of an exclusion out of the field, or puts it back.
        /// </summary>
        /// <param name="Id">Exclusion identifier.</param>
        /// <param name="IsIgnored">True to take it out.</param>
        private void SetExclusionIgnored
            (
            string Id,
            bool IsIgnored
            )
        {
            ExclusionFeature? Exclusion = _Project().Features.FindExclusion(Id);
            if (_Session.IsActive || _IsBusy() || Exclusion == null)
            {
                // Shows the box as it was.
                Reload();
                return;
            }

            Exclusion.IsIgnored = IsIgnored;
            _MarkModified();
            _ExclusionsMoved();
            UpdateExclusionFlags();
        }

        /// <summary>
        /// Rebuilds the Exclusions list from committed exclusions and the unsaved one.
        /// </summary>
        private void RebuildExclusions
            (
            )
        {
            Exclusions.Clear();
            foreach (ExclusionFeature Exclusion in _Project().Features.Exclusions)
            {
                bool Live = (_Session.Mode == FeatureEditMode.EditExclusion) &&
                    string.Equals(Exclusion.Id, _Session.EditingFeatureId, StringComparison.Ordinal);
                Exclusions.Add(new ExclusionFeatureRowViewModel(
                    Exclusion.Id,
                    Live ? _Session.ExclusionName : Exclusion.Name,
                    Live ? DraftExclusionSize() : FormatExclusionSize(Exclusion.Vertices.Select(Corner => (Corner.Latitude, Corner.Longitude)).ToList()),
                    ShowEditButton: !_Session.IsActive,
                    IsLiveEdit: Live,
                    IsAlternate: (Exclusions.Count % 2) == 1,
                    Edit: EditExclusion,
                    Delete: DeleteExclusionAsync,
                    IsIgnored: Exclusion.IsIgnored,
                    SetIgnored: SetExclusionIgnored));
            }

            if ((_Session.Mode == FeatureEditMode.AddExclusion) && (_Session.EditableVertices.Count > 0))
            {
                Exclusions.Add(new ExclusionFeatureRowViewModel(
                    DRAFT_EXCLUSION_ID,
                    _Session.ExclusionName,
                    DraftExclusionSize(),
                    ShowEditButton: false,
                    IsLiveEdit: true,
                    IsAlternate: (Exclusions.Count % 2) == 1,
                    Edit: _ => { },
                    Delete: _ => Task.CompletedTask,
                    IsIgnored: false,
                    SetIgnored: (_, _) => { }));
            }
        }

        /// <summary>
        /// Updates what the Exclusions tab shows for the current mode and haul plan.
        /// </summary>
        private void UpdateExclusionFlags
            (
            )
        {
            ShowExclusionSave = _Session.IsDrawingExclusion;
            HasExclusions = Exclusions.Count > 0;
            ExclusionHint = _Session.Mode == FeatureEditMode.EditExclusion
                ? "Drag a corner to move it."
                : "Click each corner of the area to avoid. Double-click the last one to finish. Hold Shift to line up a side.";
            ProjectDocument Project = _Project();
            // A plan made before this change would still drive through a new exclusion, and nothing else would say so.
            IsHaulPlanBehindExclusions = (Project.HaulData != null) &&
                !Project.HaulData.Payload.PlannedExclusions().Equals(ExclusionRings.FromFeatures(Project.Features));
            AddExclusionCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// Refreshes the row of the exclusion being drawn or edited.
        /// </summary>
        private void UpdateLiveExclusion
            (
            )
        {
            foreach (ExclusionFeatureRowViewModel Row in Exclusions)
            {
                if (!Row.IsLiveEdit)
                    continue;

                Row.NameText = _Session.ExclusionName;
                Row.SizeText = DraftExclusionSize();
            }
        }

        /// <summary>
        /// Fills the name box from the session without writing that value back.
        /// </summary>
        private void SeedExclusionNameText
            (
            )
        {
            _SuppressExclusionNameWrite = true;
            ExclusionNameText = _Session.ExclusionName;
            _SuppressExclusionNameWrite = false;
        }

        /// <summary>
        /// Stores a name typed while an exclusion is being drawn or edited.
        /// </summary>
        /// <param name="Value">New text box contents.</param>
        partial void OnExclusionNameTextChanged
            (
            string Value
            )
        {
            if (!_SuppressExclusionNameWrite)
                _Session.SetExclusionName(Value);
        }

        /// <summary>
        /// Describes the size of the exclusion being drawn or edited.
        /// </summary>
        /// <returns>Area and number of corners.</returns>
        private string DraftExclusionSize
            (
            )
        {
            return FormatExclusionSize(_Session.EditableVertices.Select(Corner => (Corner.Latitude, Corner.Longitude)).ToList());
        }

        /// <summary>
        /// Describes the size of an exclusion in display units.
        /// </summary>
        /// <param name="Corners">Corners in decimal degrees.</param>
        /// <returns>Text such as "0.45 acres, 5 corners".</returns>
        private string FormatExclusionSize
            (
            IReadOnlyList<(double Lat, double Lon)> Corners
            )
        {
            string Count = Corners.Count == 1 ? "1 corner" : $"{Corners.Count} corners";
            if (Corners.Count < FieldFeatureSet.MIN_EXCLUSION_VERTICES)
                return Count;

            double Acres = PolygonArea.ComputeAreaAcresFromLatLonRing(Corners);
            double SquareMetres = Acres * FieldConstants.SQUARE_METERS_PER_ACRE;
            bool Imperial = _Units() == DisplayUnitSystem.Imperial;
            // A power pole or a standpipe would come out as 0.00 acres.
            string Area = Acres < SMALLEST_SHOWN_ACRES
                ? Imperial
                    ? string.Format(CultureInfo.InvariantCulture, "{0:N0} sq ft", SquareMetres / (FieldConstants.METERS_PER_FOOT * FieldConstants.METERS_PER_FOOT))
                    : string.Format(CultureInfo.InvariantCulture, "{0:N0} m²", SquareMetres)
                : Imperial
                    ? string.Format(CultureInfo.InvariantCulture, "{0:F2} acres", Acres)
                    : string.Format(CultureInfo.InvariantCulture, "{0:F2} ha", SquareMetres / SQUARE_METRES_PER_HECTARE);
            return $"{Area}, {Count}";
        }
    }
}
