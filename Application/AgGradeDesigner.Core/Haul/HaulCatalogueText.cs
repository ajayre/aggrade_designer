using System.Text.RegularExpressions;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Group titles and row text taken from <see cref="HaulBuilder.SettingCatalogue"/>.
    /// The tooltip and the unit word are the catalogue strings, so a library change shows up here
    /// without a second copy of the sentence.
    /// </summary>
    public static class HaulCatalogueText
    {
        /// <summary>
        /// Finds one catalogue row.
        /// </summary>
        /// <param name="Name">Property path, such as <c>GradeToleranceMm</c> or <c>Diesel.PricePerGallon</c>.</param>
        /// <returns>The catalogue row.</returns>
        /// <exception cref="InvalidOperationException">The name is not in the catalogue.</exception>
        public static HaulBuilder.SettingCatalogueEntry Require
            (
            string Name
            )
        {
            foreach (HaulBuilder.SettingCatalogueEntry Entry in HaulBuilder.SettingCatalogue.Entries)
            {
                if (string.Equals(Entry.Name, Name, StringComparison.Ordinal))
                    return Entry;
            }

            throw new InvalidOperationException("Haul setting is not in the catalogue: " + Name);
        }

        /// <summary>
        /// One-line description used as the tooltip.
        /// </summary>
        /// <param name="Name">Catalogue property path.</param>
        /// <returns>The catalogue description.</returns>
        public static string Description
            (
            string Name
            )
        {
            return Require(Name).Description;
        }

        /// <summary>
        /// Catalogue unit word. Empty when the value is a switch or a name.
        /// </summary>
        /// <param name="Name">Catalogue property path.</param>
        /// <returns>The catalogue unit word.</returns>
        public static string Units
            (
            string Name
            )
        {
            return Require(Name).Units;
        }

        /// <summary>
        /// Heading for a catalogue group. The words are the ones the library trace prints.
        /// </summary>
        /// <param name="Group">Catalogue group.</param>
        /// <returns>The heading.</returns>
        public static string GroupTitle
            (
            HaulBuilder.SettingGroup Group
            )
        {
            return Group switch
            {
                HaulBuilder.SettingGroup.Plan => "Plan",
                HaulBuilder.SettingGroup.Field => "Field",
                HaulBuilder.SettingGroup.Machine => "Machine",
                HaulBuilder.SettingGroup.Diesel => "Diesel",
                HaulBuilder.SettingGroup.AdvancedOptimisation => "Advanced optimisation",
                HaulBuilder.SettingGroup.RoadsAndPads => "Roads and pads",
                HaulBuilder.SettingGroup.OutputAndImages => "Output and images",
                HaulBuilder.SettingGroup.Debug => "Debug",
                HaulBuilder.SettingGroup.Pivot => "Pivot",
                HaulBuilder.SettingGroup.Ponding => "Ponding",
                _ => Group.ToString()
            };
        }

        /// <summary>
        /// Readable label made from the catalogue property name.
        /// A trailing unit token is dropped when the catalogue unit is that unit, because the unit is shown beside the box.
        /// </summary>
        /// <param name="Entry">Catalogue row.</param>
        /// <returns>Words from the property name.</returns>
        public static string Label
            (
            HaulBuilder.SettingCatalogueEntry Entry
            )
        {
            string Leaf = Entry.Name;
            int Dot = Leaf.LastIndexOf('.');
            if (Dot >= 0)
                Leaf = Leaf.Substring(Dot + 1);

            string Spaced = Regex.Replace(Leaf, "([a-z0-9])([A-Z])", "$1 $2");
            Spaced = Regex.Replace(Spaced, "([A-Z]+)([A-Z][a-z])", "$1 $2");
            return DropUnitSuffix(Spaced, Entry.Units);
        }

        /// <summary>
        /// Drops a trailing unit token when the catalogue unit is that unit.
        /// </summary>
        /// <param name="Spaced">Property name with spaces.</param>
        /// <param name="Units">Catalogue unit word.</param>
        /// <returns>The label without a repeated unit.</returns>
        private static string DropUnitSuffix
            (
            string Spaced,
            string Units
            )
        {
            // intent: "Grade Tolerance Mm" with unit "mm" reads "Grade Tolerance", and the box shows the unit
            (string Token, string UnitStart)[] Suffixes =
            [
                (" Mm", "mm"),
                (" Ft", "ft"),
                (" Mph", "mph"),
                (" Pct", "fraction"),
                (" S", "s"),
                (" M", "m")
            ];
            foreach ((string Token, string UnitStart) in Suffixes)
            {
                if (!Spaced.EndsWith(Token, StringComparison.Ordinal))
                    continue;
                if (!Units.StartsWith(UnitStart, StringComparison.OrdinalIgnoreCase))
                    continue;
                return Spaced.Substring(0, Spaced.Length - Token.Length);
            }

            return Spaced;
        }
    }
}
