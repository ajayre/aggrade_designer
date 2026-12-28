using System.Globalization;
using System.Text;

using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Units;

namespace AgGradeDesigner.Core.Export
{
    /// <summary>
    /// Writes a cross section as a table: the distance along it and the height of each surface.
    /// </summary>
    public static class SliceCsvExporter
    {
        /// <summary>File extension including the leading dot.</summary>
        public const string FILE_EXTENSION = ".csv";

        private const string DISTANCE_FORMAT = "F3";
        private const string HEIGHT_FORMAT = "F4";

        /// <summary>
        /// Writes the cross section with the same surfaces, direction, distances and units as the chart.
        /// </summary>
        /// <param name="FilePath">File to write.</param>
        /// <param name="Profile">Cross section on screen.</param>
        /// <param name="Units">Units of the distances and heights.</param>
        /// <param name="LockAxes">True when distances count from the start of the line, false when they count from the first ground on it.</param>
        public static void Export
            (
            string FilePath,
            SliceProfile Profile,
            DisplayUnitSystem Units,
            bool LockAxes
            )
        {
            double UnitM = Units == DisplayUnitSystem.Imperial ? FieldConstants.METERS_PER_FOOT : 1.0;
            string UnitName = Units == DisplayUnitSystem.Imperial ? "ft" : "m";
            double ShiftM = LockAxes ? Profile.StartM : 0.0;
            List<(string Name, double[] HeightM)> Surfaces = new List<(string Name, double[] HeightM)> { ("Existing", Profile.OriginalM) };
            if (Profile.CurrentM != null)
                Surfaces.Add(("Current", Profile.CurrentM));
            if (Profile.ProposedM != null)
                Surfaces.Add(("Proposed", Profile.ProposedM));

            StringBuilder Table = new StringBuilder();
            Table.Append($"Distance from {Profile.StartLabel} ({UnitName})");
            foreach ((string Name, _) in Surfaces)
                Table.Append($",{Name} ({UnitName})");
            Table.Append("\r\n");

            for (int Index = 0; Index < Profile.DistanceM.Length; Index++)
            {
                Table.Append(((Profile.DistanceM[Index] + ShiftM) / UnitM).ToString(DISTANCE_FORMAT, CultureInfo.InvariantCulture));
                foreach ((_, double[] HeightM) in Surfaces)
                {
                    // Outside the field there is no height, so the cell stays empty.
                    Table.Append(',');
                    if (!double.IsNaN(HeightM[Index]))
                        Table.Append((HeightM[Index] / UnitM).ToString(HEIGHT_FORMAT, CultureInfo.InvariantCulture));
                }

                Table.Append("\r\n");
            }

            File.WriteAllText(FilePath, Table.ToString());
        }
    }
}
