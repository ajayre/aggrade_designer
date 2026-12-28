using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Units;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// Design settings of one area in the Design panel. Without a ridge the first area is the whole field.
    /// </summary>
    public sealed partial class DesignAreaViewModel : ViewModelBase
    {
        private DisplayUnitSystem _Units = DisplayUnitSystem.Imperial;

        /// <summary>Heading above the settings.</summary>
        [ObservableProperty]
        private string _Title = string.Empty;

        /// <summary>True when the area is beside a ridge.</summary>
        [ObservableProperty]
        private bool _IsBesideRidge;

        /// <summary>Points the main slope straight away from the ridge. Set by the Design panel, which has the ridge.</summary>
        public Action? SnapToPerpendicular { get; set; }

        /// <summary>Starts or stops drawing an arrow on the map for the main slope direction. Set by the Design panel.</summary>
        public Action? ChooseDirectionOnMap { get; set; }

        /// <summary>True while the main slope direction is being drawn on the map.</summary>
        [ObservableProperty]
        private bool _IsChoosingDirection;

        /// <summary>True when the main slope direction can be drawn on the map.</summary>
        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(ChooseDirectionCommand))]
        private bool _CanChooseDirection;

        /// <summary>Main slope direction in degrees, 0 is north and 90 is east.</summary>
        [ObservableProperty]
        private double _MainSlopeDirectionDeg = DesignParameters.DEFAULT_MAIN_SLOPE_DIRECTION_DEG;

        /// <summary>Main slope grade in percent.</summary>
        [ObservableProperty]
        private double _MainSlopePercent = DesignParameters.DEFAULT_MAIN_SLOPE_PERCENT;

        /// <summary>Cross slope grade in percent.</summary>
        [ObservableProperty]
        private double _CrossSlopePercent;

        /// <summary>Target cut to fill ratio.</summary>
        [ObservableProperty]
        private double _CutFillRatio = Core.FieldConstants.CUT_FILL_RATIO;

        /// <summary>Material brought in, in the shown units.</summary>
        [ObservableProperty]
        private double _ImportVolume;

        /// <summary>Material taken away, in the shown units.</summary>
        [ObservableProperty]
        private double _ExportVolume;

        /// <summary>Label of the import field with its unit.</summary>
        public string ImportVolumeLabel => DisplayUnitFormatter.DesignVolumeFieldLabel(true, _Units);

        /// <summary>Label of the export field with its unit.</summary>
        public string ExportVolumeLabel => DisplayUnitFormatter.DesignVolumeFieldLabel(false, _Units);

        /// <summary>
        /// Points the main slope straight away from the ridge.
        /// </summary>
        [RelayCommand]
        private void Perpendicular
            (
            )
        {
            SnapToPerpendicular?.Invoke();
        }

        /// <summary>
        /// Lets the user draw an arrow on the map for the main slope direction, or cancels it.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanChooseDirection))]
        private void ChooseDirection
            (
            )
        {
            ChooseDirectionOnMap?.Invoke();
        }

        /// <summary>
        /// Shows the settings of an area.
        /// </summary>
        /// <param name="Area">Settings to show.</param>
        /// <param name="Units">Shown units.</param>
        public void Load
            (
            DesignArea Area,
            DisplayUnitSystem Units
            )
        {
            _Units = Units;
            OnPropertyChanged(nameof(ImportVolumeLabel));
            OnPropertyChanged(nameof(ExportVolumeLabel));
            MainSlopeDirectionDeg = Area.MainSlopeDirectionDeg;
            MainSlopePercent = Area.MainSlopePercent;
            CrossSlopePercent = Area.CrossSlopePercent;
            CutFillRatio = Area.CutFillRatio;
            ImportVolume = DisplayUnitFormatter.CubicYardsToDisplayVolume(Area.ImportToFieldCy, Units);
            ExportVolume = DisplayUnitFormatter.CubicYardsToDisplayVolume(Area.ExportFromFieldCy, Units);
        }

        /// <summary>
        /// Reads the settings back.
        /// </summary>
        /// <returns>Settings of the area.</returns>
        public DesignArea ToArea
            (
            )
        {
            return new DesignArea(
                MainSlopeDirectionDeg,
                MainSlopePercent,
                CrossSlopePercent,
                CutFillRatio,
                DisplayUnitFormatter.DisplayVolumeToCubicYards(ImportVolume, _Units),
                DisplayUnitFormatter.DisplayVolumeToCubicYards(ExportVolume, _Units));
        }
    }
}
