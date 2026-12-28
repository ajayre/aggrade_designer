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
    /// Obstructions list of the Features palette, including add and edit mode.
    /// </summary>
    public sealed partial class FeaturesPaletteViewModel
    {
        /// <summary>Tab index for the Obstructions list.</summary>
        private const int OBSTRUCTION_TAB = 3;

        /// <summary>Row token of the obstruction being drawn, which has no id yet.</summary>
        private const string DRAFT_OBSTRUCTION_ID = "draft-obstruction";

        /// <summary>Areas below this many acres are shown in square feet or square metres.</summary>
        private const double SMALLEST_SHOWN_ACRES = 0.1;

        /// <summary>Square metres in one hectare.</summary>
        private const double SQUARE_METRES_PER_HECTARE = 10000.0;

        /// <summary>True while code is filling the obstruction name, so the write-back is skipped.</summary>
        private bool _SuppressObstructionNameWrite;

        /// <summary>Obstruction rows, including the unsaved one while adding.</summary>
        public ObservableCollection<ObstructionFeatureRowViewModel> Obstructions { get; } = new ObservableCollection<ObstructionFeatureRowViewModel>();

        /// <summary>True when Save, the name, and the hint are shown on the Obstructions tab.</summary>
        [ObservableProperty]
        private bool _ShowObstructionSave;

        /// <summary>True when the Obstructions list has at least one row.</summary>
        [ObservableProperty]
        private bool _HasObstructions;

        /// <summary>What to click while an obstruction is being drawn or edited.</summary>
        [ObservableProperty]
        private string _ObstructionHint = "";

        /// <summary>True when the haul plan was made around other obstructions than the project has now.</summary>
        [ObservableProperty]
        private bool _IsHaulPlanBehindObstructions;

        /// <summary>Name being typed for the obstruction that is being drawn or edited.</summary>
        [ObservableProperty]
        private string _ObstructionNameText = "";

        /// <summary>
        /// Starts drawing an obstruction. Each map click appends a corner until Save.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanAddFeature))]
        private void AddObstruction
            (
            )
        {
            if (!CanAddFeature())
                return;

            SelectTab(OBSTRUCTION_TAB);
            _Session.BeginAddObstruction(ObstructionFeature.DefaultName(_Project().Features.NextObstructionNumber));
        }

        /// <summary>
        /// Copies one committed obstruction into the editor.
        /// </summary>
        /// <param name="Id">Obstruction identifier.</param>
        private void EditObstruction
            (
            string Id
            )
        {
            if (_Session.IsActive)
                return;

            ObstructionFeature? Obstruction = _Project().Features.FindObstruction(Id);
            if (Obstruction == null)
                return;

            SelectTab(OBSTRUCTION_TAB);
            _Session.BeginEditObstruction(Obstruction);
        }

        /// <summary>
        /// Asks before removing one saved obstruction, then drops it from the project.
        /// </summary>
        /// <param name="Id">Obstruction identifier.</param>
        private async Task DeleteObstructionAsync
            (
            string Id
            )
        {
            if (_Session.IsActive || _IsBusy())
                return;

            ObstructionFeature? Obstruction = _Project().Features.FindObstruction(Id);
            if (Obstruction == null)
                return;

            bool Confirmed = await DialogService.ShowConfirmAsync(
                "Delete obstruction",
                $"Delete {Obstruction.Name}?");
            // The list may have changed while the dialog was open.
            if (!Confirmed || _Session.IsActive || _IsBusy())
                return;

            if (!_Project().Features.RemoveObstruction(Id))
                return;

            _MarkModified();
            _ObstructionsMoved();
            Reload();
        }

        /// <summary>
        /// Rebuilds the Obstructions list from committed obstructions and the unsaved one.
        /// </summary>
        private void RebuildObstructions
            (
            )
        {
            Obstructions.Clear();
            foreach (ObstructionFeature Obstruction in _Project().Features.Obstructions)
            {
                bool Live = (_Session.Mode == FeatureEditMode.EditObstruction) &&
                    string.Equals(Obstruction.Id, _Session.EditingFeatureId, StringComparison.Ordinal);
                Obstructions.Add(new ObstructionFeatureRowViewModel(
                    Obstruction.Id,
                    Live ? _Session.ObstructionName : Obstruction.Name,
                    Live ? DraftObstructionSize() : FormatObstructionSize(Obstruction.Vertices.Select(Corner => (Corner.Latitude, Corner.Longitude)).ToList()),
                    ShowEditButton: !_Session.IsActive,
                    IsLiveEdit: Live,
                    IsAlternate: (Obstructions.Count % 2) == 1,
                    Edit: EditObstruction,
                    Delete: DeleteObstructionAsync));
            }

            if ((_Session.Mode == FeatureEditMode.AddObstruction) && (_Session.EditableVertices.Count > 0))
            {
                Obstructions.Add(new ObstructionFeatureRowViewModel(
                    DRAFT_OBSTRUCTION_ID,
                    _Session.ObstructionName,
                    DraftObstructionSize(),
                    ShowEditButton: false,
                    IsLiveEdit: true,
                    IsAlternate: (Obstructions.Count % 2) == 1,
                    Edit: _ => { },
                    Delete: _ => Task.CompletedTask));
            }
        }

        /// <summary>
        /// Updates what the Obstructions tab shows for the current mode and haul plan.
        /// </summary>
        private void UpdateObstructionFlags
            (
            )
        {
            ShowObstructionSave = _Session.IsDrawingObstruction;
            HasObstructions = Obstructions.Count > 0;
            ObstructionHint = _Session.Mode == FeatureEditMode.EditObstruction
                ? "Drag a corner to move it."
                : "Click each corner of the area to avoid. Double-click the last one to finish. Hold Shift to line up a side.";
            ProjectDocument Project = _Project();
            // A plan made before this change would still drive through a new obstruction, and nothing else would say so.
            IsHaulPlanBehindObstructions = (Project.HaulData != null) &&
                !Project.HaulData.Payload.PlannedObstructions().Equals(ObstructionRings.FromFeatures(Project.Features));
            AddObstructionCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// Refreshes the row of the obstruction being drawn or edited.
        /// </summary>
        private void UpdateLiveObstruction
            (
            )
        {
            foreach (ObstructionFeatureRowViewModel Row in Obstructions)
            {
                if (!Row.IsLiveEdit)
                    continue;

                Row.NameText = _Session.ObstructionName;
                Row.SizeText = DraftObstructionSize();
            }
        }

        /// <summary>
        /// Fills the name box from the session without writing that value back.
        /// </summary>
        private void SeedObstructionNameText
            (
            )
        {
            _SuppressObstructionNameWrite = true;
            ObstructionNameText = _Session.ObstructionName;
            _SuppressObstructionNameWrite = false;
        }

        /// <summary>
        /// Stores a name typed while an obstruction is being drawn or edited.
        /// </summary>
        /// <param name="Value">New text box contents.</param>
        partial void OnObstructionNameTextChanged
            (
            string Value
            )
        {
            if (!_SuppressObstructionNameWrite)
                _Session.SetObstructionName(Value);
        }

        /// <summary>
        /// Describes the size of the obstruction being drawn or edited.
        /// </summary>
        /// <returns>Area and number of corners.</returns>
        private string DraftObstructionSize
            (
            )
        {
            return FormatObstructionSize(_Session.EditableVertices.Select(Corner => (Corner.Latitude, Corner.Longitude)).ToList());
        }

        /// <summary>
        /// Describes the size of an obstruction in display units.
        /// </summary>
        /// <param name="Corners">Corners in decimal degrees.</param>
        /// <returns>Text such as "0.45 acres, 5 corners".</returns>
        private string FormatObstructionSize
            (
            IReadOnlyList<(double Lat, double Lon)> Corners
            )
        {
            string Count = Corners.Count == 1 ? "1 corner" : $"{Corners.Count} corners";
            if (Corners.Count < FieldFeatureSet.MIN_OBSTRUCTION_VERTICES)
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
