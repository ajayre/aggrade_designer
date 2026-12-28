using System.ComponentModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using AgGradeDesigner.Core;
using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Units;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// The Design panel: the design settings, the ridge that splits the field in two, and the button that calculates the design.
    /// </summary>
    public sealed partial class DesignPaletteViewModel : ViewModelBase
    {
        private const string FIELD_TITLE = "Whole Field";
        private const string AREA_A_TITLE = "Area A";
        private const string AREA_B_TITLE = "Area B";
        private const string RIDGE_NAME = "Ridge";
        private const int DIRECTION_DECIMALS = 2;
        private const int CROSS_DECIMALS = 3;
        private const double HALF_TURN_DEG = 180.0;

        /// <summary>Largest move of an end that is only rounding, in degrees of latitude or longitude. It is about a decimetre.</summary>
        private const double SAME_PLACE_DEG = 1e-6;

        /// <summary>Largest difference from straight away that is only rounding, in degrees.</summary>
        private const double SQUARE_TOLERANCE_DEG = 0.0051;

        private readonly Func<ProjectDocument> _Project;
        private readonly SliceEditSession _Session;
        private readonly Func<DisplayUnitSystem> _Units;
        private readonly Func<bool> _IsBusy;
        private readonly Action _Edited;
        private readonly Func<DesignParameters, Task> _Calculate;

        private DisplayUnitSystem _ShownUnits;
        private SliceEnds? _Ends;

        // The line as the map has it. It always runs from west to east, while the ridge keeps area A on its own side.
        private SliceEnds? _MapEnds;
        private bool _Loading;

        // How far each main slope is turned from straight away from the ridge. The slopes keep it when the ridge is turned.
        private double _TurnA;
        private double _TurnB;

        /// <summary>
        /// Creates the panel.
        /// </summary>
        /// <param name="Project">Returns the open project.</param>
        /// <param name="Session">Ridge line shared with the map. It is open only while the ridge is drawn or edited.</param>
        /// <param name="Units">Returns the display units.</param>
        /// <param name="IsBusy">Returns true while project actions are blocked.</param>
        /// <param name="Edited">Called when a setting or the ridge has changed.</param>
        /// <param name="Calculate">Calculates the design from the settings.</param>
        public DesignPaletteViewModel
            (
            Func<ProjectDocument> Project,
            SliceEditSession Session,
            Func<DisplayUnitSystem> Units,
            Func<bool> IsBusy,
            Action Edited,
            Func<DesignParameters, Task> Calculate
            )
        {
            _Project = Project;
            _Session = Session;
            _Units = Units;
            _IsBusy = IsBusy;
            _Edited = Edited;
            _Calculate = Calculate;
            _Session.Changed += _ => OnSessionChanged();
            AreaA.PropertyChanged += OnAreaChanged;
            AreaB.PropertyChanged += OnAreaChanged;
            AreaA.SnapToPerpendicular = () => SnapPerpendicular(AreaA);
            AreaB.SnapToPerpendicular = () => SnapPerpendicular(AreaB);
            AreaA.ChooseDirectionOnMap = () => ChooseDirection(AreaA);
            AreaB.ChooseDirectionOnMap = () => ChooseDirection(AreaB);
            DirectionArrow.Changed += OnDirectionArrowChanged;
        }

        /// <summary>Arrow drawn on the map to choose a main slope direction. It is gone as soon as it is drawn.</summary>
        public SlopeDirectionSession DirectionArrow { get; } = new SlopeDirectionSession();

        /// <summary>Settings of area A, or of the whole field without a ridge.</summary>
        public DesignAreaViewModel AreaA { get; } = new DesignAreaViewModel { Title = FIELD_TITLE };

        /// <summary>Settings of area B. They only count with a ridge.</summary>
        public DesignAreaViewModel AreaB { get; } = new DesignAreaViewModel { Title = AREA_B_TITLE };

        /// <summary>True to copy the ground instead of calculating slopes.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(AreSlopesEnabled))]
        private bool _UseExistingTopology;

        /// <summary>True when the slopes and volumes can be changed.</summary>
        public bool AreSlopesEnabled => !UseExistingTopology;

        /// <summary>True when a ridge splits the field.</summary>
        [ObservableProperty]
        private bool _HasRidge;

        /// <summary>Width of the flat top of the ridge in the shown units.</summary>
        [ObservableProperty]
        private double _RidgeWidth;

        /// <summary>True when the ridge covers a pipeline, so nothing is cut under its top.</summary>
        [ObservableProperty]
        private bool _IsPipeline;

        /// <summary>Slope of the banks beside a pipeline ridge, as distance for a fall of one.</summary>
        [ObservableProperty]
        private double _BankRun = DesignRidge.DEFAULT_BANK_RUN;

        /// <summary>Label of the ridge width with its unit.</summary>
        public string RidgeWidthLabel => _ShownUnits == DisplayUnitSystem.Metric ? "Ridge width (m)" : "Ridge width (ft)";

        /// <summary>Angle of the ridge.</summary>
        [ObservableProperty]
        private string _RidgeAngleText = string.Empty;

        /// <summary>True while the ridge is being drawn.</summary>
        [ObservableProperty]
        private bool _IsDrawing;

        /// <summary>True while the ridge can be dragged on the map.</summary>
        [ObservableProperty]
        private bool _IsEditing;

        /// <summary>What to do next.</summary>
        [ObservableProperty]
        private string _Hint = string.Empty;

        /// <summary>Why the areas do not meet at the ridge, or empty when they do.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasMismatch))]
        private string _MismatchText = string.Empty;

        /// <summary>True when the areas do not meet at the ridge. The design cannot be calculated then.</summary>
        public bool HasMismatch => MismatchText.Length > 0;

        /// <summary>What the calculated design is short of because of the pipeline and how to fix it, or empty when it balances.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasShortage))]
        private string _ShortageText = string.Empty;

        /// <summary>True when the calculated design is short of dirt because of the pipeline.</summary>
        public bool HasShortage => ShortageText.Length > 0;

        /// <summary>
        /// Shows the settings of the project after it was opened, imported or designed again.
        /// </summary>
        public void Reload
            (
            )
        {
            DirectionArrow.Cancel();
            ProjectDocument Project = _Project();
            DesignParameters Shown = Project.DesignInputs ?? Project.DesignParameters ?? new DesignParameters();
            _Loading = true;
            try
            {
                _ShownUnits = _Units();
                OnPropertyChanged(nameof(RidgeWidthLabel));
                AreaA.Load(Shown.ToAreaA(), _ShownUnits);
                AreaB.Load(Shown.AreaB ?? Shown.ToAreaA(), _ShownUnits);
                UseExistingTopology = Shown.UseExistingTopology;
                RidgeWidth = ToShownLength(Shown.Ridge?.WidthM ?? DesignRidge.DEFAULT_WIDTH_M);
                IsPipeline = Shown.Ridge?.IsPipeline ?? false;
                BankRun = Shown.Ridge?.BankRun ?? DesignRidge.DEFAULT_BANK_RUN;
                _Ends = Shown.HasRidge ? Shown.Ridge!.Ends : null;

                SliceSet Line = new SliceSet();
                if (_Ends is SliceEnds Ends)
                    Line.Add(SliceKind.Custom, Ends).Name = RIDGE_NAME;
                IReadOnlyList<(double Lat, double Lon)>? Boundary = SliceGeometry.BoundaryOf(Project);
                _Session.Attach(Line, Boundary == null ? null : new SliceGeometry(Boundary));
                _Session.SetOpen(false);
                MeasureTurns();
                _MapEnds = _Session.Selected?.Ends;
            }
            finally
            {
                _Loading = false;
            }

            // Another survey can have another shape. The ridge is fitted to it, because it has to cross the whole field.
            if (_Ends is SliceEnds Saved && _MapEnds is SliceEnds Fitted)
            {
                SliceEnds Now = RidgeGeometry.KeepDirection(Fitted, Saved);
                if (!IsSamePlace(Now, Saved))
                {
                    _Ends = Now;
                    Project.DesignInputs = ToParameters();
                }
            }

            Refresh();
        }

        /// <summary>
        /// Ends drawing and editing when the panel closes. The ridge stays on the map, and an unfinished arrow is dropped.
        /// </summary>
        /// <param name="Open">True when the panel opens.</param>
        public void SetOpen
            (
            bool Open
            )
        {
            if (Open)
                return;

            StopRidgeTool();
            DirectionArrow.Cancel();
        }

        /// <summary>
        /// Stops drawing without making a ridge, or stops editing and keeps the ridge where it is.
        /// </summary>
        public void StopRidgeTool
            (
            )
        {
            _Session.SetOpen(false);
        }

        /// <summary>
        /// Refreshes the buttons after a busy overlay changed.
        /// </summary>
        public void NotifyAvailability
            (
            )
        {
            CreateRidgeCommand.NotifyCanExecuteChanged();
            EditRidgeCommand.NotifyCanExecuteChanged();
            DeleteRidgeCommand.NotifyCanExecuteChanged();
            CalculateCommand.NotifyCanExecuteChanged();
            bool CanChoose = _Session.Geometry != null && !_IsBusy();
            AreaA.CanChooseDirection = CanChoose;
            AreaB.CanChooseDirection = CanChoose;
        }

        /// <summary>
        /// Collects the settings for the calculation.
        /// </summary>
        /// <returns>Design settings.</returns>
        public DesignParameters ToParameters
            (
            )
        {
            DesignArea First = AreaA.ToArea();
            return new DesignParameters
            {
                MainSlopeDirectionDeg = First.MainSlopeDirectionDeg,
                MainSlopePercent = First.MainSlopePercent,
                CrossSlopePercent = First.CrossSlopePercent,
                CutFillRatio = First.CutFillRatio,
                ImportToFieldCy = First.ImportToFieldCy,
                ExportFromFieldCy = First.ExportFromFieldCy,
                UseExistingTopology = UseExistingTopology,
                Ridge = _Ends is SliceEnds Ends ? new DesignRidge(Ends, ToMetres(RidgeWidth), IsPipeline, BankRun) : null,
                AreaB = _Ends == null ? null : AreaB.ToArea()
            };
        }

        /// <summary>
        /// Starts drawing the ridge, or stops when it is being drawn.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanCreateRidge))]
        private void CreateRidge
            (
            )
        {
            if (_Session.IsDrawing)
            {
                StopRidgeTool();
                return;
            }

            DirectionArrow.Cancel();
            _Session.SetOpen(true);
            _Session.BeginDrawing();
        }

        /// <summary>
        /// Lets the ridge be dragged on the map, or stops that.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanChangeRidge))]
        private void EditRidge
            (
            )
        {
            DirectionArrow.Cancel();
            _Session.SetOpen(!_Session.IsOpen);
        }

        /// <summary>
        /// Removes the ridge. The settings of area A become those of the whole field.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanChangeRidge))]
        private void DeleteRidge
            (
            )
        {
            DirectionArrow.Cancel();
            if (_Session.Selected is SliceLine Line)
                _Session.Remove(Line.Id);
            StopRidgeTool();
        }

        /// <summary>
        /// Gives area B the cross slope that makes it meet area A along the ridge.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanMatchAreaB))]
        private void MatchAreaB
            (
            )
        {
            if (FindMatchingCross() is double Percent)
                AreaB.CrossSlopePercent = Percent;
        }

        /// <summary>
        /// Calculates the design.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanCalculate))]
        private async Task CalculateAsync
            (
            )
        {
            StopRidgeTool();
            DirectionArrow.Cancel();
            await _Calculate(ToParameters()).ConfigureAwait(true);
        }

        /// <summary>
        /// Tells whether a ridge can be drawn.
        /// </summary>
        /// <returns>True when there is a field without a ridge and nothing is running.</returns>
        private bool CanCreateRidge
            (
            )
        {
            return _Session.Geometry != null && !HasRidge && !_IsBusy();
        }

        /// <summary>
        /// Tells whether there is a ridge to edit or delete.
        /// </summary>
        /// <returns>True when there is one and nothing is running.</returns>
        private bool CanChangeRidge
            (
            )
        {
            return _Session.Geometry != null && HasRidge && !_IsBusy();
        }

        /// <summary>
        /// Tells whether a cross slope can make the areas meet.
        /// </summary>
        /// <returns>True when they do not meet yet and there is one.</returns>
        private bool CanMatchAreaB
            (
            )
        {
            return HasMismatch && FindMatchingCross() != null;
        }

        /// <summary>
        /// Tells whether the design can be calculated.
        /// </summary>
        /// <returns>True when there is a field, the areas meet, no ridge is being drawn and nothing is running.</returns>
        private bool CanCalculate
            (
            )
        {
            return _Project().HasSurvey && !HasMismatch && !IsDrawing && !_IsBusy();
        }

        /// <summary>
        /// Saves a changed setting with the project.
        /// </summary>
        /// <param name="value">New choice.</param>
        partial void OnUseExistingTopologyChanged
            (
            bool value
            )
        {
            // The slope directions cannot be changed while the ground is copied.
            if (value)
                DirectionArrow.Cancel();
            OnInputChanged();
        }

        /// <summary>
        /// Saves a changed ridge width with the project.
        /// </summary>
        /// <param name="value">New width.</param>
        partial void OnRidgeWidthChanged
            (
            double value
            )
        {
            OnInputChanged();
        }

        /// <summary>
        /// Saves a changed pipeline choice with the project.
        /// </summary>
        /// <param name="value">New choice.</param>
        partial void OnIsPipelineChanged
            (
            bool value
            )
        {
            OnInputChanged();
        }

        /// <summary>
        /// Saves a changed bank slope with the project.
        /// </summary>
        /// <param name="value">New slope.</param>
        partial void OnBankRunChanged
            (
            double value
            )
        {
            OnInputChanged();
        }

        /// <summary>
        /// Saves a changed area setting with the project.
        /// </summary>
        /// <param name="Sender">Area.</param>
        /// <param name="Args">What changed.</param>
        private void OnAreaChanged
            (
            object? Sender,
            PropertyChangedEventArgs Args
            )
        {
            if (Args.PropertyName is nameof(DesignAreaViewModel.Title) or nameof(DesignAreaViewModel.IsBesideRidge) or
                nameof(DesignAreaViewModel.IsChoosingDirection) or nameof(DesignAreaViewModel.CanChooseDirection) or
                nameof(DesignAreaViewModel.ImportVolumeLabel) or nameof(DesignAreaViewModel.ExportVolumeLabel))
                return;

            if (Args.PropertyName == nameof(DesignAreaViewModel.MainSlopeDirectionDeg) && !_Loading)
                MeasureTurns();
            OnInputChanged();
        }

        /// <summary>
        /// Keeps the settings with the project and checks them.
        /// </summary>
        private void OnInputChanged
            (
            )
        {
            if (_Loading)
                return;

            _Project().DesignInputs = ToParameters();
            Refresh();
            _Edited();
        }

        /// <summary>
        /// Follows the ridge line after it was drawn, moved or removed on the map.
        /// </summary>
        private void OnSessionChanged
            (
            )
        {
            if (_Loading)
                return;

            SliceEnds? Line = _Session.Selected?.Ends;
            bool HasMoved = Line != _MapEnds;
            _MapEnds = Line;
            if (Line == null && _Ends != null)
            {
                _Ends = null;
                OnInputChanged();
                return;
            }

            if (HasMoved && Line is SliceEnds Moved)
            {
                SliceEnds Ends = _Ends is SliceEnds Before ? RidgeGeometry.KeepDirection(Moved, Before) : Moved;
                if (_Ends == null)
                {
                    _Ends = Ends;
                    SetUpAreas();
                    StopRidgeTool();
                    return;
                }

                _Ends = Ends;
                TurnAreas();
                return;
            }

            Refresh();
        }

        /// <summary>
        /// Copies the settings of the field to both sides of a new ridge, and slopes both straight away from it.
        /// </summary>
        private void SetUpAreas
            (
            )
        {
            _Loading = true;
            try
            {
                // Area B faces the other way, so its cross slope changes sign to run the same way along the ridge.
                // The import and export stay with area A, so the totals for the field do not double.
                AreaB.Load(
                    AreaA.ToArea() with { CrossSlopePercent = -AreaA.CrossSlopePercent, ImportToFieldCy = 0.0, ExportFromFieldCy = 0.0 },
                    _ShownUnits);
            }
            finally
            {
                _Loading = false;
            }

            _TurnA = 0.0;
            _TurnB = 0.0;
            TurnAreas();
        }

        /// <summary>
        /// Turns the main slopes with the ridge.
        /// </summary>
        private void TurnAreas
            (
            )
        {
            RidgeGeometry Line = new RidgeGeometry(_Ends!.Value);
            _Loading = true;
            try
            {
                AreaA.MainSlopeDirectionDeg = RoundDirection(Line.AwayDegA + _TurnA);
                AreaB.MainSlopeDirectionDeg = RoundDirection(Line.AwayDegB + _TurnB);
            }
            finally
            {
                _Loading = false;
            }

            OnInputChanged();
        }

        /// <summary>
        /// Points the main slope of an area straight away from the ridge.
        /// </summary>
        /// <param name="Area">Area to change.</param>
        private void SnapPerpendicular
            (
            DesignAreaViewModel Area
            )
        {
            if (_Ends is not SliceEnds Ends)
                return;

            RidgeGeometry Line = new RidgeGeometry(Ends);
            Area.MainSlopeDirectionDeg = RoundDirection(ReferenceEquals(Area, AreaA) ? Line.AwayDegA : Line.AwayDegB);
        }

        /// <summary>
        /// Starts drawing the main slope direction of an area on the map, or cancels it when it is being drawn.
        /// </summary>
        /// <param name="Area">Area to change.</param>
        private void ChooseDirection
            (
            DesignAreaViewModel Area
            )
        {
            bool WasChoosing = Area.IsChoosingDirection;
            DirectionArrow.Cancel();
            if (WasChoosing || _Session.Geometry == null)
                return;

            StopRidgeTool();
            Area.IsChoosingDirection = true;
            DirectionArrow.Begin(_Session.Geometry, Degrees => Area.MainSlopeDirectionDeg = RoundDirection(Degrees));
        }

        /// <summary>
        /// Updates the Choose buttons and the hint while an arrow is drawn, and after it is finished or cancelled.
        /// </summary>
        private void OnDirectionArrowChanged
            (
            )
        {
            if (!DirectionArrow.IsDrawing)
            {
                AreaA.IsChoosingDirection = false;
                AreaB.IsChoosingDirection = false;
            }

            Hint = DescribeNextStep();
        }

        /// <summary>
        /// Measures how far each main slope is turned from straight away from the ridge.
        /// </summary>
        private void MeasureTurns
            (
            )
        {
            if (_Ends is not SliceEnds Ends)
                return;

            RidgeGeometry Line = new RidgeGeometry(Ends);
            _TurnA = TurnFrom(Line.AwayDegA, AreaA.MainSlopeDirectionDeg);
            _TurnB = TurnFrom(Line.AwayDegB, AreaB.MainSlopeDirectionDeg);
        }

        /// <summary>
        /// Updates what depends on the settings and the ridge.
        /// </summary>
        private void Refresh
            (
            )
        {
            HasRidge = _Ends != null;
            AreaA.IsBesideRidge = HasRidge;
            AreaB.IsBesideRidge = HasRidge;
            AreaA.Title = HasRidge ? AREA_A_TITLE : FIELD_TITLE;
            IsDrawing = _Session.IsDrawing;
            IsEditing = HasRidge && _Session.IsOpen;
            RidgeAngleText = _Ends is SliceEnds Ends ? DescribeAngle(new RidgeGeometry(Ends).AngleDeg) : string.Empty;
            MismatchText = DescribeMismatch();
            Hint = DescribeNextStep();
            NotifyAvailability();
            MatchAreaBCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// Says why the areas do not meet at the ridge.
        /// </summary>
        /// <returns>Explanation, or empty when they meet.</returns>
        private string DescribeMismatch
            (
            )
        {
            // The banks beside a pipeline make up for any difference in height.
            if (_Ends is not SliceEnds Ends || UseExistingTopology || IsPipeline)
                return string.Empty;

            double Percent = new RidgeGeometry(Ends).MismatchPercent(AreaA.ToArea(), AreaB.ToArea());
            if (Math.Abs(Percent) <= RidgeGeometry.MATCH_TOLERANCE_PERCENT)
                return string.Empty;

            string Difference = Math.Abs(Percent).ToString("0.000", CultureInfo.CurrentCulture);
            string Problem = $"The areas do not meet: their grades along the ridge differ by {Difference}%. The ridge must have the same elevation on both sides.";
            return FindMatchingCross() is double Cross
                ? Problem + $" Area B needs a cross slope of {Cross.ToString("0.000", CultureInfo.CurrentCulture)}%."
                : Problem + " Change the main slope direction of Area B.";
        }

        /// <summary>
        /// Finds the cross slope of area B that makes the areas meet.
        /// </summary>
        /// <returns>Percent, or null when there is none.</returns>
        private double? FindMatchingCross
            (
            )
        {
            if (_Ends is not SliceEnds Ends)
                return null;

            double? Percent = new RidgeGeometry(Ends).MatchingCrossPercentB(AreaA.ToArea(), AreaB.ToArea());
            return Percent == null ? null : Math.Round(Percent.Value, CROSS_DECIMALS);
        }

        /// <summary>
        /// Says what to do next.
        /// </summary>
        /// <returns>Hint beside the ridge buttons.</returns>
        private string DescribeNextStep
            (
            )
        {
            if (DirectionArrow.IsDrawing)
            {
                return DirectionArrow.Tail == null
                    ? "Draw an arrow on the map that points down the main slope: press and drag, or click its tail and then its tip. Esc cancels."
                    : "Click the tip of the arrow, or let go there. The arrow points downhill. Esc cancels.";
            }

            if (_Session.IsDrawing)
            {
                return _Session.FirstPoint == null
                    ? "Click the first point of the ridge on the map. Esc cancels."
                    : "Click the second point. The ridge is extended across the whole field. Esc cancels.";
            }

            if (IsEditing)
                return "Drag the ridge on the map to move it, or drag a round handle at its end to turn it.";

            if (HasRidge && IsPipeline)
                return "The ridge follows the ground over the pipeline. Each area has its own elevation and balances its own cut and fill, with a bank up to the ridge.";

            return HasRidge
                ? "The cut and fill are balanced over both areas together, because they share the elevation of the ridge."
                : "The whole field slopes one way. Create a ridge to slope it both ways.";
        }

        /// <summary>
        /// Writes the angle of the ridge with the way it runs.
        /// </summary>
        /// <param name="AngleDeg">Degrees clockwise from north, 0 to 180.</param>
        /// <returns>Text such as "32.5° (NE-SW)".</returns>
        static private string DescribeAngle
            (
            double AngleDeg
            )
        {
            string From = HaulPlanStatistics.FormatBearing(AngleDeg).Split(' ')[1];
            string To = HaulPlanStatistics.FormatBearing(AngleDeg + HALF_TURN_DEG).Split(' ')[1];
            return $"{AngleDeg.ToString("0.0", CultureInfo.CurrentCulture)}° ({From}-{To})";
        }

        /// <summary>
        /// Measures the turn from one direction to another.
        /// </summary>
        /// <param name="FromDeg">First direction.</param>
        /// <param name="ToDeg">Second direction.</param>
        /// <returns>Degrees, -180 to 180. Differences that are only rounding are zero.</returns>
        static private double TurnFrom
            (
            double FromDeg,
            double ToDeg
            )
        {
            double Turn = RidgeGeometry.Normalize(ToDeg - FromDeg + HALF_TURN_DEG) - HALF_TURN_DEG;
            return Math.Abs(Turn) <= SQUARE_TOLERANCE_DEG ? 0.0 : Turn;
        }

        /// <summary>
        /// Tells whether two lines are the same but for rounding.
        /// </summary>
        /// <param name="First">First line.</param>
        /// <param name="Second">Second line, running the same way.</param>
        /// <returns>True when both ends are in the same place.</returns>
        static private bool IsSamePlace
            (
            SliceEnds First,
            SliceEnds Second
            )
        {
            return Math.Abs(First.StartLatitude - Second.StartLatitude) <= SAME_PLACE_DEG &&
                Math.Abs(First.StartLongitude - Second.StartLongitude) <= SAME_PLACE_DEG &&
                Math.Abs(First.EndLatitude - Second.EndLatitude) <= SAME_PLACE_DEG &&
                Math.Abs(First.EndLongitude - Second.EndLongitude) <= SAME_PLACE_DEG;
        }

        /// <summary>
        /// Rounds a direction to what the panel shows.
        /// </summary>
        /// <param name="Degrees">Direction in degrees.</param>
        /// <returns>Direction from 0 to 360.</returns>
        static private double RoundDirection
            (
            double Degrees
            )
        {
            return Math.Round(RidgeGeometry.Normalize(Degrees), DIRECTION_DECIMALS) % FieldConstants.DEGREES_FULL_CIRCLE;
        }

        /// <summary>
        /// Converts metres to the shown units.
        /// </summary>
        /// <param name="Metres">Length in metres.</param>
        /// <returns>Length in feet or metres.</returns>
        private double ToShownLength
            (
            double Metres
            )
        {
            return _ShownUnits == DisplayUnitSystem.Metric ? Metres : Metres / FieldConstants.METERS_PER_FOOT;
        }

        /// <summary>
        /// Converts a shown length to metres.
        /// </summary>
        /// <param name="Shown">Length in feet or metres.</param>
        /// <returns>Length in metres.</returns>
        private double ToMetres
            (
            double Shown
            )
        {
            return _ShownUnits == DisplayUnitSystem.Metric ? Shown : Shown * FieldConstants.METERS_PER_FOOT;
        }
    }
}
