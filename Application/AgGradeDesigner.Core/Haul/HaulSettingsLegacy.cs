using System.Text.Json;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Reads haul settings that current Designer no longer stores.
    /// A removed field is ignored. A renamed field is copied onto the setting that replaced it.
    /// </summary>
    public static class HaulSettingsLegacy
    {
        /// <summary>
        /// Applies legacy haul JSON from a user-settings file onto settings that were already deserialized.
        /// </summary>
        /// <param name="Json">Whole user-settings document.</param>
        /// <param name="Settings">Haul settings the deserializer produced.</param>
        public static void Apply
            (
            string Json,
            HaulSettings Settings
            )
        {
            using JsonDocument Document = JsonDocument.Parse(Json);
            if (!Document.RootElement.TryGetProperty("haul", out JsonElement Haul))
                return;

            ApplyMinimumWork(Haul, Settings);
            ApplyLeaveField(Haul, Settings);
            ApplyLineupMode(Haul, Settings);
            ApplyPackingFloor(Haul, Settings);
        }

        /// <summary>
        /// Maps the old minimum-work switch. Off becomes zero. On with a zero length becomes unset.
        /// </summary>
        /// <param name="Haul">Haul object from the old file.</param>
        /// <param name="Settings">Settings that receive the length.</param>
        private static void ApplyMinimumWork
            (
            JsonElement Haul,
            HaulSettings Settings
            )
        {
            if (!Haul.TryGetProperty("enableMinimumWorkLength", out JsonElement Enabled))
                return;

            bool On = Enabled.ValueKind == JsonValueKind.True;
            double Stored = 0.0;
            if (Haul.TryGetProperty("minimumWorkLengthFt", out JsonElement Length) && Length.TryGetDouble(out double Parsed))
                Stored = Parsed;

            // intent: the old switch-off value is the new zero, and the old zero-length default is half the equipment
            Settings.MinimumWorkLengthFt = !On ? 0.0 : (Stored > 0.0 ? Stored : null);
        }

        /// <summary>
        /// Copies leave-field permission from the old guidance object when the top-level field is absent.
        /// </summary>
        /// <param name="Haul">Haul object from the old file.</param>
        /// <param name="Settings">Settings that receive the flag.</param>
        private static void ApplyLeaveField
            (
            JsonElement Haul,
            HaulSettings Settings
            )
        {
            if (Haul.TryGetProperty("allowLeaveField", out _))
                return;
            if (!Haul.TryGetProperty("guidance", out JsonElement Guidance))
                return;
            if (!Guidance.TryGetProperty("allowLeaveField", out JsonElement Leave))
                return;

            Settings.AllowLeaveField = Leave.ValueKind == JsonValueKind.True;
        }

        /// <summary>
        /// Maps the old lineup mode when the file has no entry or exit length.
        /// Join1m is a 1 m entry and a zero exit. Current leaves both blank.
        /// </summary>
        /// <param name="Haul">Haul object from the old file.</param>
        /// <param name="Settings">Settings that receive the lengths.</param>
        private static void ApplyLineupMode
            (
            JsonElement Haul,
            HaulSettings Settings
            )
        {
            bool EntryWritten = Haul.TryGetProperty("entryLineupFt", out _)
                || Haul.TryGetProperty("entryLineupWasSet", out _);
            if (EntryWritten)
                return;
            if (!Haul.TryGetProperty("lineupMode", out JsonElement Mode))
                return;

            if (!string.Equals(Mode.GetString(), "Join1m", StringComparison.OrdinalIgnoreCase))
                return;

            Settings.EntryLineupFt = HaulProfileDefaults.JoinEntryFt;
            Settings.EntryLineupWasSet = true;
            Settings.ExitStraightFt = 0.0;
            Settings.ExitStraightWasSet = true;
        }

        /// <summary>
        /// Copies the old optimisation floor onto the packing top-up when the new name is absent.
        /// </summary>
        /// <param name="Haul">Haul object from the old file.</param>
        /// <param name="Settings">Settings whose packing floor is set.</param>
        private static void ApplyPackingFloor
            (
            JsonElement Haul,
            HaulSettings Settings
            )
        {
            if (!Haul.TryGetProperty("optimization", out JsonElement Optimization))
                return;
            if (Optimization.TryGetProperty("packingMinLoadPct", out _))
                return;
            if (!Optimization.TryGetProperty("minTripLoadPct", out JsonElement Floor))
                return;
            if (!Floor.TryGetDouble(out double Pct))
                return;

            Settings.Optimization.PackingMinLoadPct = Pct;
        }
    }
}
