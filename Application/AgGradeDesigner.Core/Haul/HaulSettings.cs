using System.Text.Json.Serialization;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Haul-planning parameters stored per project and seeded from user defaults for new projects.
    /// A profile field left unset is filled from <see cref="PlanProfile"/> when the haul runs.
    /// A value the user set, including zero, is explicit and the profile does not replace it.
    /// </summary>
    public sealed class HaulSettings
    {
        /// <summary>Default option values from <see cref="HaulBuilder.HaulBuilderOptions"/>.</summary>
        private static readonly HaulBuilder.HaulBuilderOptions EngineDefaults = new HaulBuilder.HaulBuilderOptions();

        /// <summary>Default blade width in feet (independent of haul grid spacing).</summary>
        private const double DEFAULT_BLADE_WIDTH_FT = 8.5;

        /// <summary>Default haul processing grid cell edge length in feet.</summary>
        private const double DEFAULT_GRID_SIZE_FT = 8.5;

        /// <summary>Default full-load fuel rate in gallons per hour.</summary>
        public const double DEFAULT_MAX_FUEL_GAL_PER_HOUR = 12.5;

        /// <summary>Default maximum drawbar horsepower.</summary>
        public const double DEFAULT_MAX_DRAWBAR_HP = 176.35;

        /// <summary>Default diesel price in dollars per gallon.</summary>
        public const double DEFAULT_DIESEL_PRICE_PER_GALLON = 4.82;

        /// <summary>Millimetres per inch for blade-width default conversion.</summary>
        private const double MM_PER_INCH = 25.4;

        /// <summary>
        /// Preset that fills profile fields the user did not set.
        /// Finish is the default and leaves those fields off.
        /// </summary>
        public HaulBuilder.PlanProfile PlanProfile { get; set; } = HaulBuilder.PlanProfile.Finish;

        /// <summary>
        /// Grade band in millimetres. Null means <see cref="PlanProfile"/> supplies it.
        /// Zero, when set, uses the finish tolerance on field cells.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? GradeToleranceMm { get; set; }

        /// <summary>
        /// Publish floor as a fraction of the bowl. Null means the profile supplies it.
        /// Zero, when set, publishes every haul.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? MinTripLoadPct { get; set; }

        /// <summary>
        /// Whether leftover scraper-depth cells are packed into hauls after the publish floor.
        /// Null means the profile supplies it.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? ResidueSweep { get; set; }

        /// <summary>
        /// Most blade-up driving, in metres, between detached cut pieces on one haul.
        /// Null means the profile supplies it. Zero, when set, is unlimited.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? MaxBladeUpTransitM { get; set; }

        /// <summary>
        /// Whether a shorter path may leave the field.
        /// Null means the profile supplies it. Finish leaves this false unless the user sets it.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? AllowLeaveField { get; set; }

        /// <summary>
        /// Straight before the blade drops, in feet.
        /// Null with <see cref="EntryLineupWasSet"/> false means the profile, or the equipment length on Finish.
        /// Null with the flag true is an explicit blank, which is the equipment length and blocks the profile.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? EntryLineupFt { get; set; }

        /// <summary>
        /// True when the user set <see cref="EntryLineupFt"/>, including clearing it.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool EntryLineupWasSet { get; set; }

        /// <summary>
        /// Straight after the blade lifts, in feet.
        /// Null with <see cref="ExitStraightWasSet"/> false means the profile, or the equipment length on Finish.
        /// Zero draws no exit straight.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? ExitStraightFt { get; set; }

        /// <summary>
        /// True when the user set <see cref="ExitStraightFt"/>, including clearing it.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool ExitStraightWasSet { get; set; }

        /// <summary>Scraper capacity in loose cubic yards (<see cref="HaulBuilder.HaulBuilderOptions.ScraperCapacityLcy"/>).</summary>
        public double ScraperCapacityLcy { get; set; } = EngineDefaults.ScraperCapacityLcy;

        /// <summary>Swell factor for LCY/BCY conversion.</summary>
        public double SwellFactor { get; set; } = EngineDefaults.SwellFactor;

        /// <summary>Blade width in millimetres (default 8.5 ft).</summary>
        public double BladeWidthMm { get; set; } = DEFAULT_BLADE_WIDTH_FT * 12.0 * MM_PER_INCH;

        /// <summary>Haul processing grid cell edge length in feet (default 8.5; separate from blade width).</summary>
        public double GridSizeFt { get; set; } = DEFAULT_GRID_SIZE_FT;

        /// <summary>Maximum cut/fill depth per pass in millimetres.</summary>
        public double MaxDepthMm { get; set; } = EngineDefaults.MaxDepthMm;

        /// <summary>Finishing tolerance in millimetres. Road cells always use this.</summary>
        public double ToleranceMm { get; set; } = EngineDefaults.ToleranceMm;

        /// <summary>Equipment width in feet for obstacle buffering.</summary>
        public double EquipmentWidthFt { get; set; } = EngineDefaults.EquipmentWidthFt;

        /// <summary>Tractor and scraper overall length in feet. An unset lineup uses this.</summary>
        public double EquipmentLengthFt { get; set; } = EngineDefaults.EquipmentLengthFt;

        /// <summary>
        /// Shortest blade-down run, in feet.
        /// Null is half of <see cref="EquipmentLengthFt"/>. Zero keeps every run.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? MinimumWorkLengthFt { get; set; }

        /// <summary>Field efficiency fraction in [0, 1].</summary>
        public double FieldEfficiency { get; set; } = EngineDefaults.FieldEfficiency;

        /// <summary>Loading/cut speed in miles per hour.</summary>
        public double LoadingSpeedMph { get; set; } = EngineDefaults.CutSpeedMph;

        /// <summary>Loaded travel speed in miles per hour.</summary>
        public double HaulSpeedMph { get; set; } = EngineDefaults.LoadedTravelSpeedMph;

        /// <summary>Fill/dump speed in miles per hour. Also the grade-lane speed.</summary>
        public double DumpingSpeedMph { get; set; } = EngineDefaults.FillSpeedMph;

        /// <summary>Unloaded return speed in miles per hour.</summary>
        public double ReturnSpeedMph { get; set; } = EngineDefaults.UnloadedTravelSpeedMph;

        /// <summary>Turn speed in miles per hour. Also the Dubins arc speed.</summary>
        public double TurnSpeedMph { get; set; } = EngineDefaults.TurnSpeedMph;

        /// <summary>Grade-return speed in miles per hour.</summary>
        public double GradeSpeedMph { get; set; } = EngineDefaults.GradeSpeedMph;

        /// <summary>Acceleration phase duration in seconds.</summary>
        public double AccelTimeS { get; set; } = EngineDefaults.AccelerationTimeS;

        /// <summary>Deceleration phase duration in seconds.</summary>
        public double DecelTimeS { get; set; } = EngineDefaults.DecelerationTimeS;

        /// <summary>Minimum tractor turning diameter in feet.</summary>
        public double TurningCircleFt { get; set; } = EngineDefaults.MinimumTurningDiameterFt;

        /// <summary>
        /// Full-load fuel rate in gallons per hour.
        /// Null leaves the diesel estimate unset.
        /// </summary>
        public double? MaxFuelGalPerHour { get; set; } = DEFAULT_MAX_FUEL_GAL_PER_HOUR;

        /// <summary>
        /// Maximum drawbar horsepower.
        /// Null leaves the diesel estimate unset.
        /// </summary>
        public double? MaxDrawbarHp { get; set; } = DEFAULT_MAX_DRAWBAR_HP;

        /// <summary>
        /// Diesel price in dollars per gallon.
        /// Null leaves the diesel estimate unset.
        /// </summary>
        public double? PricePerGallon { get; set; } = DEFAULT_DIESEL_PRICE_PER_GALLON;

        /// <summary>Expert optimizer tuning that is still a public option.</summary>
        public HaulOptimizationSettings Optimization { get; set; } = new HaulOptimizationSettings();

        /// <summary>Optional ponding audit and reorder settings.</summary>
        public HaulPondingSettings Ponding { get; set; } = new HaulPondingSettings();

        /// <summary>Whether center-pivot analysis is enabled.</summary>
        public bool Pivot { get; set; } = EngineDefaults.EnablePivot;

        /// <summary>Pivot centre latitude in decimal degrees (WGS-84).</summary>
        public double PivotLatitudeDeg { get; set; }

        /// <summary>Pivot centre longitude in decimal degrees (WGS-84).</summary>
        public double PivotLongitudeDeg { get; set; }

        /// <summary>Pivot arm wheelbase in feet.</summary>
        public double PivotWheelbaseFt { get; set; } = EngineDefaults.PivotWheelbaseFt;

        /// <summary>Extra pivot arm clearance per side in feet.</summary>
        public double PivotClearanceFt { get; set; } = EngineDefaults.PivotClearanceFt;

        /// <summary>Pivot move cost after guidance conflicts have been minimized.</summary>
        public double PivotMoveCost { get; set; } = EngineDefaults.PivotMoveCost;

        /// <summary>
        /// Grade band the dialog shows. A set value wins. Otherwise the profile default is shown.
        /// </summary>
        /// <returns>Millimetres.</returns>
        public double ShownGradeToleranceMm
            (
            )
        {
            return GradeToleranceMm ?? HaulProfileDefaults.GradeMm(PlanProfile);
        }

        /// <summary>
        /// Publish floor the dialog shows.
        /// </summary>
        /// <returns>Fraction of the bowl.</returns>
        public double ShownMinTripLoadPct
            (
            )
        {
            return MinTripLoadPct ?? HaulProfileDefaults.PublishFloor(PlanProfile);
        }

        /// <summary>
        /// Residue sweep the dialog shows.
        /// </summary>
        /// <returns>True when leftover cells are packed.</returns>
        public bool ShownResidueSweep
            (
            )
        {
            return ResidueSweep ?? HaulProfileDefaults.ResidueSweep(PlanProfile);
        }

        /// <summary>
        /// Blade-up cap the dialog shows.
        /// </summary>
        /// <returns>Metres. Zero is unlimited.</returns>
        public double ShownMaxBladeUpTransitM
            (
            )
        {
            return MaxBladeUpTransitM ?? HaulProfileDefaults.BLADE_UP_M;
        }

        /// <summary>
        /// Leave-field choice the dialog shows.
        /// </summary>
        /// <returns>True when a shorter path may leave the field.</returns>
        public bool ShownAllowLeaveField
            (
            )
        {
            return AllowLeaveField ?? HaulProfileDefaults.AllowLeaveField(PlanProfile);
        }

        /// <summary>
        /// Entry straight the dialog shows. Null is a blank box, which means the equipment length.
        /// </summary>
        /// <returns>Feet, or null when the box is blank.</returns>
        public double? ShownEntryLineupFt
            (
            )
        {
            if (EntryLineupWasSet)
                return EntryLineupFt;

            return HaulProfileDefaults.EntryFt(PlanProfile);
        }

        /// <summary>
        /// Exit straight the dialog shows. Null is a blank box, which means the equipment length.
        /// </summary>
        /// <returns>Feet, or null when the box is blank.</returns>
        public double? ShownExitStraightFt
            (
            )
        {
            if (ExitStraightWasSet)
                return ExitStraightFt;

            return HaulProfileDefaults.ExitFt(PlanProfile);
        }

        /// <summary>
        /// Creates a deep copy suitable for dialog session editing.
        /// </summary>
        /// <returns>Independent settings snapshot.</returns>
        public HaulSettings Clone
            (
            )
        {
            HaulSettings Copy = new HaulSettings();
            Copy.CopyFrom(this);
            return Copy;
        }

        /// <summary>
        /// Copies values from another settings instance into this one.
        /// </summary>
        /// <param name="Source">Settings to copy.</param>
        public void CopyFrom
            (
            HaulSettings Source
            )
        {
            PlanProfile = Source.PlanProfile;
            GradeToleranceMm = Source.GradeToleranceMm;
            MinTripLoadPct = Source.MinTripLoadPct;
            ResidueSweep = Source.ResidueSweep;
            MaxBladeUpTransitM = Source.MaxBladeUpTransitM;
            AllowLeaveField = Source.AllowLeaveField;
            EntryLineupFt = Source.EntryLineupFt;
            EntryLineupWasSet = Source.EntryLineupWasSet;
            ExitStraightFt = Source.ExitStraightFt;
            ExitStraightWasSet = Source.ExitStraightWasSet;
            ScraperCapacityLcy = Source.ScraperCapacityLcy;
            SwellFactor = Source.SwellFactor;
            BladeWidthMm = Source.BladeWidthMm;
            GridSizeFt = Source.GridSizeFt;
            MaxDepthMm = Source.MaxDepthMm;
            ToleranceMm = Source.ToleranceMm;
            EquipmentWidthFt = Source.EquipmentWidthFt;
            EquipmentLengthFt = Source.EquipmentLengthFt;
            MinimumWorkLengthFt = Source.MinimumWorkLengthFt;
            FieldEfficiency = Source.FieldEfficiency;
            LoadingSpeedMph = Source.LoadingSpeedMph;
            HaulSpeedMph = Source.HaulSpeedMph;
            DumpingSpeedMph = Source.DumpingSpeedMph;
            ReturnSpeedMph = Source.ReturnSpeedMph;
            TurnSpeedMph = Source.TurnSpeedMph;
            GradeSpeedMph = Source.GradeSpeedMph;
            AccelTimeS = Source.AccelTimeS;
            DecelTimeS = Source.DecelTimeS;
            TurningCircleFt = Source.TurningCircleFt;
            MaxFuelGalPerHour = Source.MaxFuelGalPerHour;
            MaxDrawbarHp = Source.MaxDrawbarHp;
            PricePerGallon = Source.PricePerGallon;
            Optimization.CopyFrom(Source.Optimization);
            Ponding.CopyFrom(Source.Ponding);
            Pivot = Source.Pivot;
            PivotLatitudeDeg = Source.PivotLatitudeDeg;
            PivotLongitudeDeg = Source.PivotLongitudeDeg;
            PivotWheelbaseFt = Source.PivotWheelbaseFt;
            PivotClearanceFt = Source.PivotClearanceFt;
            PivotMoveCost = Source.PivotMoveCost;
        }

        /// <summary>
        /// Copies the machine fields that live in the equipment settings editor.
        /// Travel, profile, diesel price, and minimum work length are left unchanged.
        /// Fuel rate and drawbar horsepower stay here because a change still marks the project modified.
        /// </summary>
        /// <param name="Source">Settings whose machine values are copied.</param>
        public void CopyEquipmentFrom
            (
            HaulSettings Source
            )
        {
            ScraperCapacityLcy = Source.ScraperCapacityLcy;
            BladeWidthMm = Source.BladeWidthMm;
            MaxDepthMm = Source.MaxDepthMm;
            EquipmentWidthFt = Source.EquipmentWidthFt;
            EquipmentLengthFt = Source.EquipmentLengthFt;
            TurningCircleFt = Source.TurningCircleFt;
            MaxFuelGalPerHour = Source.MaxFuelGalPerHour;
            MaxDrawbarHp = Source.MaxDrawbarHp;
        }

        /// <summary>
        /// True when the machine fields and the tractor fuel inputs match another settings instance.
        /// </summary>
        /// <param name="Other">Settings to compare.</param>
        /// <returns>True when scraper, blade, depth, size, turning diameter, and tractor fuel match.</returns>
        public bool HasSameEquipment
            (
            HaulSettings Other
            )
        {
            return (ScraperCapacityLcy == Other.ScraperCapacityLcy) &&
                (BladeWidthMm == Other.BladeWidthMm) &&
                (MaxDepthMm == Other.MaxDepthMm) &&
                (EquipmentWidthFt == Other.EquipmentWidthFt) &&
                (EquipmentLengthFt == Other.EquipmentLengthFt) &&
                (TurningCircleFt == Other.TurningCircleFt) &&
                (MaxFuelGalPerHour == Other.MaxFuelGalPerHour) &&
                (MaxDrawbarHp == Other.MaxDrawbarHp);
        }
    }
}
