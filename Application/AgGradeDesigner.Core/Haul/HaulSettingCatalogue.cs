namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// One haul setting as the dialogs show it.
    /// </summary>
    /// <param name="Name">Name used in code.</param>
    /// <param name="Group">Section of the Haul dialog, empty for a setting shown elsewhere.</param>
    /// <param name="Label">Text beside the box.</param>
    /// <param name="Units">Stored unit.</param>
    /// <param name="Description">Tooltip.</param>
    public sealed record HaulSettingEntry
        (
        string Name,
        string Group,
        string Label,
        string Units,
        string Description
        );

    /// <summary>
    /// The settings the haul engine takes, with the words the dialogs show for them.
    /// </summary>
    public static class HaulSettingCatalogue
    {
        private const string PLAN = "Plan";
        private const string SPEEDS = "Speeds";
        private const string PIVOT = "Pivot";
        private const string ELSEWHERE = "";

        /// <summary>All settings, in dialog order.</summary>
        public static IReadOnlyList<HaulSettingEntry> Entries { get; } = new[]
        {
            new HaulSettingEntry("ToleranceMm", PLAN, "Grade tolerance", "mm",
                "Ground this close to the design counts as finished. Set it to what the RTK can hold."),
            new HaulSettingEntry("StopBcyPerAcre", PLAN, "Stop when this much is left", "BCY per acre",
                "Hauling stops when no more than this is left to cut on each acre. Zero keeps going while a haul is worth its diesel."),
            new HaulSettingEntry("SmallestLoadPct", PLAN, "Smallest load", "% of a full bowl",
                "Loads smaller than this are not hauled. Roads and well pads are finished with loads down to 40% of this."),
            new HaulSettingEntry("MaxStepMm", PLAN, "Biggest step between lanes", "mm",
                "How far a lane may be cut below the ground beside it, or filled above it, before that ground has to catch up. "
                + "It stops the plan from digging one lane into a trench. A smaller step is easier to drive and costs more diesel. "
                + "Two passes are always allowed. Zero sets no limit."),
            new HaulSettingEntry("LeaveFieldFt", PLAN, "May leave the field by", "ft",
                "How far the middle of the machine may go past the field edge to turn. "
                + "Zero keeps the middle inside, but part of the machine can still hang over the edge. Leave it at zero where there are trees or ditches."),
            new HaulSettingEntry("SwellFactor", PLAN, "Swell factor", string.Empty,
                "Loose yards that one bank yard of cut turns into."),
            new HaulSettingEntry("CutFillRatio", PLAN, "Cut to fill ratio", string.Empty,
                "Yards of cut needed for one yard of finished fill, because dirt packs down. "
                + "It is set from the design when you create one or import one. Change it here if your soil packs differently. It does not change the design."),
            new HaulSettingEntry("CutSpeedMph", SPEEDS, "Cutting", "mph", "Speed while cutting."),
            new HaulSettingEntry("LoadedTravelSpeedMph", SPEEDS, "Hauling loaded", "mph", "Speed on a straight with a load."),
            new HaulSettingEntry("FillSpeedMph", SPEEDS, "Filling", "mph", "Speed while spreading the load."),
            new HaulSettingEntry("GradeSpeedMph", SPEEDS, "Grading back", "mph", "Speed while grading back over the fill."),
            new HaulSettingEntry("UnloadedTravelSpeedMph", SPEEDS, "Returning empty", "mph", "Speed on a straight without a load."),
            new HaulSettingEntry("TurnSpeedMph", SPEEDS, "Turning", "mph", "Speed in turns."),
            new HaulSettingEntry("FieldEfficiency", SPEEDS, "Field efficiency", "0 to 1",
                "Share of the working day spent driving. It stretches the times shown. It does not change the diesel."),
            new HaulSettingEntry("Pivot", PIVOT, "Work around a pivot", string.Empty,
                "Plans the hauls around a center pivot, and says when to move its arm. The arm stays put until all the work clear of it is done, so it moves as few times as possible."),
            new HaulSettingEntry("PivotLatitudeDeg", PIVOT, "Pivot latitude", "°",
                "Where the pivot point is. It is easier to right-click it on the map and choose Set pivot here."),
            new HaulSettingEntry("PivotLongitudeDeg", PIVOT, "Pivot longitude", "°",
                "Where the pivot point is. It is easier to right-click it on the map and choose Set pivot here."),
            new HaulSettingEntry("PivotArmLengthFt", PIVOT, "Arm length", "ft",
                "Length of the pivot arm. Zero makes it as long as fits in the field."),
            new HaulSettingEntry("PivotWheelbaseFt", PIVOT, "Arm width", "ft", "Width of the pivot arm over its wheels."),
            new HaulSettingEntry("PivotClearanceFt", PIVOT, "Keep clear of the arm by", "ft",
                "Space to leave between the machine and the arm. A smaller number wastes less driving."),
            new HaulSettingEntry("ScraperCapacityLcy", ELSEWHERE, "Scraper capacity", "LCY", "Loose yards in a full bowl."),
            new HaulSettingEntry("BladeWidthMm", ELSEWHERE, "Blade width", "mm", "Width of one cut."),
            new HaulSettingEntry("MaxDepthMm", ELSEWHERE, "Max depth per pass", "mm", "Deepest cut or fill in one pass."),
            new HaulSettingEntry("EquipmentWidthFt", ELSEWHERE, "Equipment width", "ft", "Widest part of the tractor and scraper."),
            new HaulSettingEntry("EquipmentLengthFt", ELSEWHERE, "Equipment length", "ft",
                "Length of the tractor and scraper. The machine drives straight for this far before and after each cut and fill."),
            new HaulSettingEntry("MinimumTurningDiameterFt", ELSEWHERE, "Turning diameter", "ft", "Tightest circle the machine can drive."),
            new HaulSettingEntry("LandplaneLengthFt", ELSEWHERE, "Landplane length", "ft",
                "Length from the front wheels to the back wheels, with the blade halfway. A longer plane levels wider humps and hollows. "
                + "The landplane is shown after the last haul. It does not change the haul. Zero leaves it out."),
            new HaulSettingEntry("LandplaneWidthFt", ELSEWHERE, "Landplane width", "ft",
                "Width of the landplane blade. Zero leaves the landplane out."),
            new HaulSettingEntry("MaxFuelGalPerHour", ELSEWHERE, "Full-load fuel rate", "gal/hr",
                "Diesel burned at full load. The planner uses it to choose the cheapest hauls. Left unset, 12.5 is used."),
            new HaulSettingEntry("PricePerGallon", ELSEWHERE, "Price per gallon", "$",
                "Diesel price used for the cost of the plan. Left unset, $4.82 is used.")
        };

        /// <summary>
        /// Returns a setting's tooltip.
        /// </summary>
        /// <param name="Name">Name used in code.</param>
        /// <returns>Tooltip text.</returns>
        public static string Description
            (
            string Name
            )
        {
            foreach (HaulSettingEntry Entry in Entries)
            {
                if (string.Equals(Entry.Name, Name, StringComparison.Ordinal))
                    return Entry.Description;
            }

            throw new InvalidOperationException("Unknown haul setting: " + Name);
        }
    }
}
