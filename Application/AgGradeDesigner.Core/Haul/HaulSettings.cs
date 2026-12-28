namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Haul settings saved with a project, and with the user's defaults.
    /// </summary>
    public sealed class HaulSettings
    {
        private static readonly HaulBuilder.HaulBuilderOptions EngineDefaults = new HaulBuilder.HaulBuilderOptions();

        /// <summary>Ground this close to the design counts as finished, in millimetres.</summary>
        public double ToleranceMm { get; set; } = EngineDefaults.ToleranceMm;

        /// <summary>Hauling stops when no more than this is left to cut, in bank cubic yards per acre.</summary>
        public double StopBcyPerAcre { get; set; } = EngineDefaults.StopBcyPerAcre;

        /// <summary>Smallest load worth hauling, as a percentage of a full bowl.</summary>
        public double SmallestLoadPct { get; set; } = EngineDefaults.SmallestLoadPct;

        /// <summary>Most a lane may be cut below the ground beside it, or filled above it, in millimetres. Zero is no limit.</summary>
        public double MaxStepMm { get; set; } = EngineDefaults.MaxStepMm;

        /// <summary>How far the middle of the machine may go past the field edge, in feet.</summary>
        public double LeaveFieldFt { get; set; } = EngineDefaults.LeaveFieldFt;

        /// <summary>Loose yards that one bank yard of cut turns into.</summary>
        public double SwellFactor { get; set; } = EngineDefaults.SwellFactor;

        /// <summary>Bank yards of cut needed for one yard of finished fill. A new design or an imported one sets it.</summary>
        public double CutFillRatio { get; set; } = FieldConstants.CUT_FILL_RATIO;

        /// <summary>Bowl capacity in loose cubic yards.</summary>
        public double ScraperCapacityLcy { get; set; } = EngineDefaults.ScraperCapacityLcy;

        /// <summary>Blade width in millimetres.</summary>
        public double BladeWidthMm { get; set; } = EngineDefaults.BladeWidthMm;

        /// <summary>Deepest cut or fill in one pass, in millimetres.</summary>
        public double MaxDepthMm { get; set; } = EngineDefaults.MaxDepthMm;

        /// <summary>Width of the machine in feet.</summary>
        public double EquipmentWidthFt { get; set; } = EngineDefaults.EquipmentWidthFt;

        /// <summary>Length of the machine in feet.</summary>
        public double EquipmentLengthFt { get; set; } = EngineDefaults.EquipmentLengthFt;

        /// <summary>Tightest circle the machine can drive, as a diameter in feet.</summary>
        public double TurningCircleFt { get; set; } = EngineDefaults.MinimumTurningDiameterFt;

        /// <summary>Length of the landplane in feet. Zero leaves the landplane out.</summary>
        public double LandplaneLengthFt { get; set; } = 60.0;

        /// <summary>Width of the landplane in feet. Zero leaves the landplane out.</summary>
        public double LandplaneWidthFt { get; set; } = 10.0;

        /// <summary>Whether to work around a center pivot.</summary>
        public bool Pivot { get; set; }

        /// <summary>Latitude of the pivot point in degrees. Zero with a zero longitude means it has not been placed.</summary>
        public double PivotLatitudeDeg { get; set; }

        /// <summary>Longitude of the pivot point in degrees.</summary>
        public double PivotLongitudeDeg { get; set; }

        /// <summary>Length of the pivot arm in feet. Zero makes it as long as fits in the field.</summary>
        public double PivotArmLengthFt { get; set; }

        /// <summary>Width of the pivot arm over its wheels, in feet.</summary>
        public double PivotWheelbaseFt { get; set; } = 14.0;

        /// <summary>Space to leave between the machine and the pivot arm, in feet.</summary>
        public double PivotClearanceFt { get; set; } = 25.0;

        /// <summary>Whether the pivot point has been placed.</summary>
        internal bool IsPivotPlaced => PivotLatitudeDeg != 0.0 || PivotLongitudeDeg != 0.0;

        /// <summary>Share of the working day spent driving, 0 to 1.</summary>
        public double FieldEfficiency { get; set; } = EngineDefaults.FieldEfficiency;

        /// <summary>Speed while cutting, in miles per hour.</summary>
        public double LoadingSpeedMph { get; set; } = EngineDefaults.CutSpeedMph;

        /// <summary>Speed with a load, in miles per hour.</summary>
        public double HaulSpeedMph { get; set; } = EngineDefaults.LoadedTravelSpeedMph;

        /// <summary>Speed while filling, in miles per hour.</summary>
        public double DumpingSpeedMph { get; set; } = EngineDefaults.FillSpeedMph;

        /// <summary>Speed without a load, in miles per hour.</summary>
        public double ReturnSpeedMph { get; set; } = EngineDefaults.UnloadedTravelSpeedMph;

        /// <summary>Speed in turns, in miles per hour.</summary>
        public double TurnSpeedMph { get; set; } = EngineDefaults.TurnSpeedMph;

        /// <summary>Speed while grading back over the fill, in miles per hour.</summary>
        public double GradeSpeedMph { get; set; } = EngineDefaults.GradeSpeedMph;

        /// <summary>Diesel burned at full load in gallons per hour, or null to use the engine's own figure.</summary>
        public double? MaxFuelGalPerHour { get; set; } = EngineDefaults.MaxFuelGalPerHour;

        /// <summary>Diesel price in dollars per gallon, or null to use the engine's own figure.</summary>
        public double? PricePerGallon { get; set; } = EngineDefaults.DieselPricePerGallon;

        /// <summary>
        /// Copies the settings.
        /// </summary>
        /// <returns>Independent copy.</returns>
        public HaulSettings Clone
            (
            )
        {
            return (HaulSettings)MemberwiseClone();
        }

        /// <summary>
        /// Takes every setting from another set.
        /// </summary>
        /// <param name="Source">Settings to copy.</param>
        public void CopyFrom
            (
            HaulSettings Source
            )
        {
            ToleranceMm = Source.ToleranceMm;
            StopBcyPerAcre = Source.StopBcyPerAcre;
            SmallestLoadPct = Source.SmallestLoadPct;
            MaxStepMm = Source.MaxStepMm;
            LeaveFieldFt = Source.LeaveFieldFt;
            SwellFactor = Source.SwellFactor;
            CutFillRatio = Source.CutFillRatio;
            FieldEfficiency = Source.FieldEfficiency;
            LoadingSpeedMph = Source.LoadingSpeedMph;
            HaulSpeedMph = Source.HaulSpeedMph;
            DumpingSpeedMph = Source.DumpingSpeedMph;
            ReturnSpeedMph = Source.ReturnSpeedMph;
            TurnSpeedMph = Source.TurnSpeedMph;
            GradeSpeedMph = Source.GradeSpeedMph;
            PricePerGallon = Source.PricePerGallon;
            Pivot = Source.Pivot;
            PivotLatitudeDeg = Source.PivotLatitudeDeg;
            PivotLongitudeDeg = Source.PivotLongitudeDeg;
            PivotArmLengthFt = Source.PivotArmLengthFt;
            PivotWheelbaseFt = Source.PivotWheelbaseFt;
            PivotClearanceFt = Source.PivotClearanceFt;
            CopyEquipmentFrom(Source);
        }

        /// <summary>
        /// Takes only the machine from another set.
        /// </summary>
        /// <param name="Source">Settings to copy.</param>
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
            LandplaneLengthFt = Source.LandplaneLengthFt;
            LandplaneWidthFt = Source.LandplaneWidthFt;
            MaxFuelGalPerHour = Source.MaxFuelGalPerHour;
        }

        /// <summary>
        /// Tells whether two sets describe the same machine.
        /// </summary>
        /// <param name="Other">Settings to compare.</param>
        /// <returns>True when every machine setting matches.</returns>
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
                (LandplaneLengthFt == Other.LandplaneLengthFt) &&
                (LandplaneWidthFt == Other.LandplaneWidthFt) &&
                (MaxFuelGalPerHour == Other.MaxFuelGalPerHour);
        }

        /// <summary>
        /// Looks for a value the haul engine would refuse.
        /// </summary>
        /// <returns>What is wrong, or null when everything is usable.</returns>
        public string? FindProblem
            (
            )
        {
            (string Label, double Value)[] AboveZero =
            {
                ("Grade tolerance", ToleranceMm),
                ("Swell factor", SwellFactor),
                ("Cut to fill ratio", CutFillRatio),
                ("Field efficiency", FieldEfficiency),
                ("Cutting speed", LoadingSpeedMph),
                ("Hauling speed", HaulSpeedMph),
                ("Filling speed", DumpingSpeedMph),
                ("Grading speed", GradeSpeedMph),
                ("Returning speed", ReturnSpeedMph),
                ("Turning speed", TurnSpeedMph)
            };
            foreach ((string Label, double Value) in AboveZero)
            {
                if (!(Value > 0.0) || !double.IsFinite(Value))
                    return Label + " must be more than zero.";
            }

            if (FieldEfficiency > 1.0)
                return "Field efficiency must be between 0 and 1.";
            if (!(StopBcyPerAcre >= 0.0))
                return "The amount left per acre must be zero or more.";
            if (!(SmallestLoadPct >= 0.0) || SmallestLoadPct > 100.0)
                return "Smallest load must be between 0 and 100% of a full bowl.";
            if (!(MaxStepMm >= 0.0) || !double.IsFinite(MaxStepMm))
                return "The biggest step between lanes must be zero or more.";
            if (!(LeaveFieldFt >= 0.0))
                return "The distance outside the field must be zero or more.";
            if (Pivot && !IsPivotPlaced)
                return "Place the pivot first. Right-click it on the map and choose Set pivot here, or type its latitude and longitude.";
            if (Pivot && !(Math.Abs(PivotLatitudeDeg) <= 90.0 && Math.Abs(PivotLongitudeDeg) <= 180.0))
                return "The pivot needs a latitude from -90 to 90 and a longitude from -180 to 180.";
            if (Pivot && !(PivotArmLengthFt >= 0.0 && PivotWheelbaseFt >= 0.0 && PivotClearanceFt >= 0.0))
                return "The pivot arm sizes must be zero or more.";

            return null;
        }
    }
}
