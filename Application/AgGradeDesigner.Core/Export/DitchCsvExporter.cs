using System.Globalization;
using System.Text;

using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Core.Water;

namespace AgGradeDesigner.Core.Export
{
    /// <summary>
    /// Writes the ditches to cut before rain as a table: where each one runs, and how deep to cut at each place.
    /// </summary>
    public static class DitchCsvExporter
    {
        /// <summary>File extension including the leading dot.</summary>
        public const string FILE_EXTENSION = ".csv";

        /// <summary>
        /// Writes the ditches in the order to cut them, each from its upper end to its lower end.
        /// </summary>
        /// <param name="FilePath">File to write.</param>
        /// <param name="Plan">Ditches on the map.</param>
        /// <param name="Units">Units of the depths, elevations and distances.</param>
        public static void Export
            (
            string FilePath,
            DrainPlan Plan,
            DisplayUnitSystem Units
            )
        {
            bool IsImperial = Units == DisplayUnitSystem.Imperial;
            double UnitM = IsImperial ? FieldConstants.METERS_PER_FOOT : 1.0;
            string UnitName = IsImperial ? "ft" : "m";
            StringBuilder Table = new StringBuilder();
            Table.Append($"Ditch,Point,Latitude,Longitude,Depth ({UnitName}),Bottom elevation ({UnitName}),Distance ({UnitName})\r\n");
            for (int Ditch = 0; Ditch < Plan.Ditches.Count; Ditch++)
            {
                IReadOnlyList<DitchPoint> Profile = Plan.Ditches[Ditch].Profile;
                for (int Index = 0; Index < Profile.Count; Index++)
                {
                    DitchPoint Point = Profile[Index];
                    Table.Append(string.Create(
                        CultureInfo.InvariantCulture,
                        $"{Ditch + 1},{Index + 1},{Point.Latitude:F8},{Point.Longitude:F8},{Point.DepthM / UnitM:F2},{Point.BottomM / UnitM:F2},{Point.AtM / UnitM:F1}\r\n"));
                }
            }

            File.WriteAllText(FilePath, Table.ToString());
        }
    }
}
