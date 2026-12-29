using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Units;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// The Slice panel: the list of slice lines, and the cross section of the selected one.
    /// </summary>
    public sealed partial class SlicePaletteViewModel : ViewModelBase
    {
        private const int LIST_TAB = 0;

        private readonly Func<ProjectDocument> _Project;
        private readonly SliceEditSession _Session;
        private readonly Func<int> _HaulStep;
        private readonly Func<DisplayUnitSystem> _Units;
        private readonly Func<bool> _IsBusy;

        private bool _SyncingRows;
        private IReadOnlyList<(double Lat, double Lon)>? _Boundary;

        // The ground is only read again when what it came from has changed.
        private SliceGround? _Ground;
        private (SurveyModel? Survey, DesignGrid? Design, HaulGrid? Finished, ExclusionRings Exclusions)? _GroundSource;
        private SliceGround? _HaulGround;
        private (HaulData Data, LandplaneResult? Landplane, int Step)? _HaulGroundSource;
        private bool _HaulGroundRunning;

        /// <summary>
        /// Creates the panel.
        /// </summary>
        /// <param name="Project">Returns the open project.</param>
        /// <param name="Session">Slice session shared with the map.</param>
        /// <param name="HaulStep">Returns the haul slider step.</param>
        /// <param name="Units">Returns the display units.</param>
        /// <param name="IsBusy">Returns true while project actions are blocked.</param>
        public SlicePaletteViewModel
            (
            Func<ProjectDocument> Project,
            SliceEditSession Session,
            Func<int> HaulStep,
            Func<DisplayUnitSystem> Units,
            Func<bool> IsBusy
            )
        {
            _Project = Project;
            _Session = Session;
            _HaulStep = HaulStep;
            _Units = Units;
            _IsBusy = IsBusy;
            _Session.Changed += OnSessionChanged;
        }

        /// <summary>Slice lines.</summary>
        public ObservableCollection<SliceRowViewModel> Rows { get; } = new ObservableCollection<SliceRowViewModel>();

        /// <summary>Selected line. The map draws it highlighted, and the cross section follows it.</summary>
        [ObservableProperty]
        private SliceRowViewModel? _SelectedRow;

        /// <summary>Open tab: the list, or the cross section.</summary>
        [ObservableProperty]
        private int _SelectedTabIndex;

        /// <summary>True when there is a line to cut a cross section along.</summary>
        [ObservableProperty]
        private bool _HasSlices;

        /// <summary>True while two points are being picked on the map.</summary>
        [ObservableProperty]
        private bool _IsDrawing;

        /// <summary>What to do next.</summary>
        [ObservableProperty]
        private string _Hint = string.Empty;

        /// <summary>Cross section of the selected line, or null when there is none to show.</summary>
        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(FlipCommand))]
        private SliceProfile? _Profile;

        /// <summary>True when the cross section has the ground at the haul on the slider.</summary>
        [ObservableProperty]
        private bool _ShowCurrent;

        /// <summary>True when the cross section has the proposed ground.</summary>
        [ObservableProperty]
        private bool _ShowProposed;

        /// <summary>True when the axes stay the same wherever the slice is dragged. False fits them to the ground on the slice.</summary>
        [ObservableProperty]
        private bool _LockAxes = true;

        /// <summary>Units of the cross section.</summary>
        [ObservableProperty]
        private DisplayUnitSystem _DisplayUnits;

        /// <summary>
        /// Shows or hides the panel's lines.
        /// </summary>
        /// <param name="Open">True when the panel opens.</param>
        public void SetOpen
            (
            bool Open
            )
        {
            _Session.SetOpen(Open);
        }

        /// <summary>
        /// Shows the lines of the project after it was opened, imported or designed again.
        /// </summary>
        public void Reload
            (
            )
        {
            ProjectDocument Project = _Project();
            _Ground = null;
            _GroundSource = null;
            DisplayUnits = _Units();
            _Boundary = SliceGeometry.BoundaryOf(Project);
            _Session.Attach(Project.Slices, _Boundary == null ? null : new SliceGeometry(_Boundary));
            LockAxes = Project.Slices.LockAxes;
        }

        /// <summary>
        /// Refreshes the buttons after the view or a busy overlay changed.
        /// </summary>
        public void NotifyAvailability
            (
            )
        {
            AddNorthSouthCommand.NotifyCanExecuteChanged();
            AddEastWestCommand.NotifyCanExecuteChanged();
            ToggleDrawingCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// Cuts the cross section again. Called when the line, the view, the display options or the haul on the slider changes.
        /// </summary>
        public void RefreshProfile
            (
            )
        {
            SliceProfile? Cut = null;
            if (_Session.IsOpen && _Session.Selected != null && _Boundary != null)
                Cut = ResolveGround()?.Cut(_Session.Selected.Ends, SlicePlace.ShownOnMap(_Project()));

            Profile = _Session.Selected?.IsFlipped == true ? Cut?.Flip() : Cut;
            ShowCurrent = Cut?.CurrentM != null;
            ShowProposed = Cut?.ProposedM != null;
        }

        /// <summary>
        /// Adds a north-south slice.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanAdd))]
        private void AddNorthSouth
            (
            )
        {
            _Session.AddThroughMiddle(SliceKind.NorthSouth);
        }

        /// <summary>
        /// Adds an east-west slice.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanAdd))]
        private void AddEastWest
            (
            )
        {
            _Session.AddThroughMiddle(SliceKind.EastWest);
        }

        /// <summary>
        /// Starts drawing a slice, or stops when one is being drawn.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanAdd))]
        private void ToggleDrawing
            (
            )
        {
            if (_Session.IsDrawing)
                _Session.CancelDrawing();
            else
                _Session.BeginDrawing();
        }

        /// <summary>
        /// Removes a slice.
        /// </summary>
        /// <param name="Row">Row of the slice.</param>
        [RelayCommand]
        private void Delete
            (
            SliceRowViewModel? Row
            )
        {
            if (Row != null)
                _Session.Remove(Row.Id);
        }

        /// <summary>
        /// Views the cross section from the opposite side.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanFlip))]
        private void Flip
            (
            )
        {
            _Session.FlipSelected();
            RefreshProfile();
        }

        /// <summary>
        /// Tells whether there is a cross section to flip.
        /// </summary>
        /// <returns>True when one is shown.</returns>
        private bool CanFlip
            (
            )
        {
            return Profile != null;
        }

        /// <summary>
        /// Tells whether a slice can be added.
        /// </summary>
        /// <returns>True when there is a field and nothing is running.</returns>
        private bool CanAdd
            (
            )
        {
            return _Session.Geometry != null && !_IsBusy();
        }

        /// <summary>
        /// Saves the axis choice with the project.
        /// </summary>
        /// <param name="value">New choice.</param>
        partial void OnLockAxesChanged
            (
            bool value
            )
        {
            _Session.SetLockAxes(value);
        }

        /// <summary>
        /// Highlights the selected line on the map.
        /// </summary>
        /// <param name="value">Selected row.</param>
        partial void OnSelectedRowChanged
            (
            SliceRowViewModel? value
            )
        {
            if (!_SyncingRows && value != null)
                _Session.Select(value.Id);
        }

        /// <summary>
        /// Follows a change made on the map or in the panel.
        /// </summary>
        /// <param name="Kind">What changed.</param>
        private void OnSessionChanged
            (
            SliceChangeKind Kind
            )
        {
            if (Kind == SliceChangeKind.Geometry)
            {
                // The line being drawn is not a slice yet.
                if (_Session.IsDrawing)
                    return;

                SelectedRow?.RefreshDirection();
                RefreshProfile();
                return;
            }

            SyncRows();
            IsDrawing = _Session.IsDrawing;
            Hint = DescribeNextStep();
            NotifyAvailability();
            RefreshProfile();
        }

        /// <summary>
        /// Makes the rows match the lines. Rows that stay are kept, so typing in one is not interrupted.
        /// </summary>
        private void SyncRows
            (
            )
        {
            _SyncingRows = true;
            try
            {
                List<SliceRowViewModel> Wanted = _Session.Lines
                    .Select(Line => Rows.FirstOrDefault(Row => Row.IsFor(Line)) ?? new SliceRowViewModel(_Session, Line))
                    .ToList();
                SliceRowViewModel? Selected = Wanted.Find(Row => Row.Id == _Session.Selected?.Id);
                foreach (SliceRowViewModel Row in Wanted.Except(Rows).ToList())
                    Rows.Add(Row);

                // The selection moves before its row goes, so the lists never see an empty selection.
                SelectedRow = Selected;
                foreach (SliceRowViewModel Row in Rows.Except(Wanted).ToList())
                    Rows.Remove(Row);

                foreach (SliceRowViewModel Row in Rows)
                    Row.RefreshDirection();

                HasSlices = Rows.Count > 0;
                if (!HasSlices)
                    SelectedTabIndex = LIST_TAB;
                SelectedRow = Selected;
            }
            finally
            {
                _SyncingRows = false;
            }
        }

        /// <summary>
        /// Says what to do next.
        /// </summary>
        /// <returns>Hint under the buttons.</returns>
        private string DescribeNextStep
            (
            )
        {
            if (_Session.IsDrawing)
            {
                return _Session.FirstPoint == null
                    ? "Click the first point on the map. Esc cancels."
                    : "Click the second point. The line is extended across the whole field. Esc cancels.";
            }

            return _Session.Selected?.Kind switch
            {
                null => "Add a slice to see a cross section of the field.",
                SliceKind.Custom => "Drag the line on the map to move it, or drag a round handle at its end to turn it.",
                _ => "Drag the line on the map to move it."
            };
        }

        /// <summary>
        /// Finds the ground for the view on screen.
        /// </summary>
        /// <returns>Ground to slice, or null while the ground after a haul is worked out for the first time.</returns>
        private SliceGround? ResolveGround
            (
            )
        {
            ProjectDocument Project = _Project();
            FieldContentView View = Project.ViewerState.FieldContentView;
            if (View == FieldContentView.Haul && Project.HaulData is HaulData Data && Data.IsValid && Data.Payload.Grid != null)
                return ResolveHaulGround(Data);

            (SurveyModel? Survey, DesignGrid? Design, HaulGrid? Finished, ExclusionRings Exclusions) Source =
                (Project.Survey, Project.HasDesign ? Project.DesignGrid : null, Project.ShownFinishedGround, ExclusionRings.FromFeatures(Project.Features));
            // Equals looks at the outlines themselves. The != operator would find a new copy different every time.
            if (Source.Design == null && Source.Survey!.UsedInteriorPoints.Count + Source.Survey.UsedBoundaryPoints.Count == 0)
                return null;

            if (_Ground == null || !Source.Equals(_GroundSource))
            {
                _Ground = Source.Finished != null
                    ? SliceGround.FromFinished(Source.Finished, Source.Exclusions)
                    : Source.Design != null
                    ? SliceGround.FromDesign(Source.Design, _Boundary!, Source.Exclusions)
                    : SliceGround.FromSurvey(Project.Survey!, _Boundary!);
                _GroundSource = Source;
            }

            return _Ground;
        }

        /// <summary>
        /// Finds the ground at the haul on the slider. The last one worked out is used until the new one is ready.
        /// </summary>
        /// <param name="Data">Haul plan.</param>
        /// <returns>Ground to slice, or null when none is ready.</returns>
        private SliceGround? ResolveHaulGround
            (
            HaulData Data
            )
        {
            (HaulData Data, LandplaneResult? Landplane, int Step) Wanted = (Data, Data.Landplane, _HaulStep());
            if (_HaulGroundSource != Wanted && !_HaulGroundRunning)
                _ = BuildHaulGroundAsync(Wanted);

            return ReferenceEquals(_HaulGroundSource?.Data, Data) ? _HaulGround : null;
        }

        /// <summary>
        /// Works out the ground after some hauls without holding up the slider.
        /// </summary>
        /// <param name="Wanted">Haul plan and slider step.</param>
        private async Task BuildHaulGroundAsync
            (
            (HaulData Data, LandplaneResult? Landplane, int Step) Wanted
            )
        {
            _HaulGroundRunning = true;
            try
            {
                HaulGrid Before = Wanted.Data.Grid;
                IReadOnlyList<HaulPassDto> Driven = Wanted.Data.PassesShownAtStep(Wanted.Step);
                _HaulGround = await Task.Run(() => SliceGround.FromHaul(Before, Driven)).ConfigureAwait(true);
                _HaulGroundSource = Wanted;
            }
            finally
            {
                _HaulGroundRunning = false;
            }

            // This also starts the next one when the slider has moved on.
            RefreshProfile();
        }
    }
}
