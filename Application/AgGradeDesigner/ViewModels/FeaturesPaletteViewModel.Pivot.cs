using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Helpers;
using AgGradeDesigner.Services;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// Pivot tab of the Features palette. A field has at most one center pivot.
    /// </summary>
    public sealed partial class FeaturesPaletteViewModel
    {
        /// <summary>Tab index for the center pivot.</summary>
        internal const int PIVOT_TAB = 5;

        /// <summary>Format of the angle box.</summary>
        private const string ANGLE_FORMAT = "0.##";

        /// <summary>True while code is filling the boxes, so the write-back is skipped.</summary>
        private bool _SuppressPivotWrite;

        /// <summary>True while a typed value is being stored, so the box being typed in is not filled again.</summary>
        private bool _IsTypingPivot;

        /// <summary>True when Save, the boxes and the hint are shown.</summary>
        [ObservableProperty]
        private bool _ShowPivotSave;

        /// <summary>True when the project has a pivot, or one has just been placed.</summary>
        [ObservableProperty]
        private bool _HasPivot;

        /// <summary>True when the pivot can be edited or deleted.</summary>
        [ObservableProperty]
        private bool _ShowPivotEditButton;

        /// <summary>What to do while the pivot is being placed or edited.</summary>
        [ObservableProperty]
        private string _PivotHint = "";

        /// <summary>Where the pivot point is.</summary>
        [ObservableProperty]
        private string _PivotPlaceText = "";

        /// <summary>Length, width and angle of the arm.</summary>
        [ObservableProperty]
        private string _PivotSizeText = "";

        /// <summary>True when the haul plan was made around another pivot than the project has now.</summary>
        [ObservableProperty]
        private bool _IsHaulPlanBehindPivot;

        /// <summary>Latitude being typed.</summary>
        [ObservableProperty]
        private string _PivotLatitudeText = "";

        /// <summary>Longitude being typed.</summary>
        [ObservableProperty]
        private string _PivotLongitudeText = "";

        /// <summary>Arm length being typed, in display units.</summary>
        [ObservableProperty]
        private string _PivotArmLengthText = "";

        /// <summary>True to keep the arm as long as fits in the field.</summary>
        [ObservableProperty]
        private bool _IsPivotFitted = true;

        /// <summary>Arm width being typed, in display units.</summary>
        [ObservableProperty]
        private string _PivotArmWidthText = "";

        /// <summary>Compass direction of the arm being typed, in degrees.</summary>
        [ObservableProperty]
        private string _PivotAngleText = "";

        /// <summary>
        /// Starts placing the pivot. A map click places it, and another click moves it, until Save.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanAddPivot))]
        private void AddPivot
            (
            )
        {
            if (!CanAddPivot() || (FieldEdgeLine.ForProject(_Project()) is not FieldEdgeLine Edge))
                return;

            SelectTab(PIVOT_TAB);
            _Session.BeginAddPivot(Edge);
        }

        /// <summary>
        /// True when a pivot can be added. A field has only one.
        /// </summary>
        /// <returns>True when Add may start.</returns>
        private bool CanAddPivot
            (
            )
        {
            return CanAddFeature() && (_Project().Features.Pivot == null);
        }

        /// <summary>
        /// Copies the pivot into the editor.
        /// </summary>
        [RelayCommand]
        private void EditPivot
            (
            )
        {
            if (_Session.IsActive ||
                (_Project().Features.Pivot is not PivotFeature Pivot) ||
                (FieldEdgeLine.ForProject(_Project()) is not FieldEdgeLine Edge))
            {
                return;
            }

            SelectTab(PIVOT_TAB);
            _Session.BeginEditPivot(Edge, Pivot);
        }

        /// <summary>
        /// Asks, then drops the pivot from the project.
        /// </summary>
        [RelayCommand]
        private async Task DeletePivotAsync
            (
            )
        {
            if (_Session.IsActive || _IsBusy() || (_Project().Features.Pivot == null))
                return;

            if (await DialogService.ShowConfirmAsync("Delete pivot", "Delete the pivot?"))
                RemovePivot();
        }

        /// <summary>
        /// Drops the pivot from the project.
        /// </summary>
        internal void RemovePivot
            (
            )
        {
            if (_Session.IsActive || _IsBusy() || (_Project().Features.Pivot == null))
                return;

            _Project().Features.Pivot = null;
            _MarkModified();
            Reload();
        }

        /// <summary>
        /// Updates what the Pivot tab shows for the current mode, pivot and haul plan.
        /// </summary>
        private void UpdatePivotFlags
            (
            )
        {
            ProjectDocument Project = _Project();
            PivotFeature? Shown = _Session.IsPivotPlaced ? _Session.Pivot : Project.Features.Pivot;
            ShowPivotSave = _Session.IsPlacingPivot;
            ShowPivotEditButton = !_Session.IsActive;
            PivotHint = _Session.Mode == FeatureEditMode.EditPivot
                ? "Drag the pivot point to move it, or change the numbers."
                : "Click the map where the pivot point is, or type its latitude and longitude. Click again to move it, then Save.";
            HasPivot = Shown != null;
            PivotPlaceText = Shown == null ? "" : FormatCoordinate(Shown.Latitude, Shown.Longitude);
            PivotSizeText = Shown == null ? "" : DescribeArm(Shown);

            HaulPivotDto? Planned = Project.HaulData?.Payload.Pivot;
            PivotFeature? Wanted = Project.HaulSettings.Pivot ? Project.Features.Pivot : null;
            IsHaulPlanBehindPivot = (Project.HaulData != null) &&
                (Wanted == null ? Planned != null : Planned?.IsPlannedAround(Wanted) != true);
            AddPivotCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// Describes the arm in display units.
        /// </summary>
        /// <param name="Pivot">Pivot to describe.</param>
        /// <returns>Text such as "Arm 1,043 ft long (the longest that fits), 14 ft wide, pointing 120° SE".</returns>
        private string DescribeArm
            (
            PivotFeature Pivot
            )
        {
            DisplayUnitSystem Units = _Units();
            string Unit = FeatureLengthFormat.UnitLabel(Units);
            return string.Create(
                CultureInfo.InvariantCulture,
                $"Arm {FeatureLengthFormat.ToDisplay(Pivot.ArmLengthM, Units):N0} {Unit} long{(Pivot.IsFitted ? " (the longest that fits)" : "")}, {FeatureLengthFormat.ToDisplay(Pivot.ArmWidthM, Units):0.#} {Unit} wide, pointing {HaulPlanStatistics.FormatBearing(Pivot.AngleDeg)}");
        }

        /// <summary>
        /// Refreshes the tab while the pivot is dragged or its numbers are typed.
        /// </summary>
        private void UpdateLivePivot
            (
            )
        {
            SeedPivotText();
            UpdatePivotFlags();
        }

        /// <summary>
        /// Fills the boxes from the session without writing the values back.
        /// </summary>
        private void SeedPivotText
            (
            )
        {
            PivotFeature Pivot = _Session.Pivot;
            DisplayUnitSystem Units = _Units();
            bool IsPlaced = _Session.IsPivotPlaced;
            _SuppressPivotWrite = true;
            // Filling a box again while it is typed in would change what has been typed so far.
            if (!_IsTypingPivot)
            {
                PivotLatitudeText = IsPlaced ? CoordinateFormat.FormatLatitude(Pivot.Latitude) : "";
                PivotLongitudeText = IsPlaced ? CoordinateFormat.FormatLongitude(Pivot.Longitude) : "";
                PivotArmWidthText = FeatureLengthFormat.FormatDisplay(Pivot.ArmWidthM, Units);
                PivotAngleText = Pivot.AngleDeg.ToString(ANGLE_FORMAT, CultureInfo.InvariantCulture);
                IsPivotFitted = Pivot.IsFitted;
            }

            // A fitted length is never typed, and it follows the other boxes.
            if (Pivot.IsFitted || !_IsTypingPivot)
                PivotArmLengthText = Pivot.ArmLengthM > 0.0 ? FeatureLengthFormat.ToDisplay(Pivot.ArmLengthM, Units).ToString("0.#", CultureInfo.InvariantCulture) : "";
            _SuppressPivotWrite = false;
        }

        partial void OnPivotLatitudeTextChanged(string Value) => WritePivotPlace();

        partial void OnPivotLongitudeTextChanged(string Value) => WritePivotPlace();

        partial void OnPivotArmLengthTextChanged(string Value) => WritePivotArm(IsLength: true);

        partial void OnIsPivotFittedChanged(bool Value) => WritePivotArm();

        partial void OnPivotArmWidthTextChanged(string Value) => WritePivotArm();

        partial void OnPivotAngleTextChanged(string Value) => WritePivotArm();

        /// <summary>
        /// Moves the pivot when both typed coordinates are usable and in the field.
        /// </summary>
        private void WritePivotPlace
            (
            )
        {
            if (_SuppressPivotWrite ||
                !CoordinateFormat.TryParseLatitude(PivotLatitudeText, out double Latitude) ||
                !CoordinateFormat.TryParseLongitude(PivotLongitudeText, out double Longitude) ||
                !IsWellCoordinateInsideSurvey(Latitude, Longitude))
            {
                return;
            }

            _IsTypingPivot = true;
            _Session.PlacePivotAt(Latitude, Longitude);
            _IsTypingPivot = false;
        }

        /// <summary>
        /// Stores the arm as typed. A box that is not a usable number leaves its old value.
        /// </summary>
        /// <param name="IsLength">True when the length box was typed in. Its text is rounded, so otherwise the exact length is kept.</param>
        private void WritePivotArm
            (
            bool IsLength = false
            )
        {
            if (_SuppressPivotWrite || !_Session.IsPlacingPivot)
                return;

            PivotFeature Before = _Session.Pivot;
            double LengthM = Before.ArmLengthM;
            if (IsLength && FeatureLengthFormat.TryParseDisplay(PivotArmLengthText, _Units(), out double TypedLengthM))
                LengthM = TypedLengthM;
            double WidthM = FeatureLengthFormat.TryParseDisplay(PivotArmWidthText, _Units(), out double TypedWidthM) ? TypedWidthM : Before.ArmWidthM;
            double AngleDeg = double.TryParse(PivotAngleText, NumberStyles.Float, CultureInfo.InvariantCulture, out double TypedDeg) && double.IsFinite(TypedDeg)
                ? TypedDeg
                : Before.AngleDeg;
            _IsTypingPivot = true;
            _Session.SetPivotArm(LengthM, IsPivotFitted, WidthM, AngleDeg);
            _IsTypingPivot = false;
        }
    }
}
