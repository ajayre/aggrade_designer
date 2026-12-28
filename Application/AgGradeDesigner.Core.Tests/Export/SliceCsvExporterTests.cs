using AgGradeDesigner.Core.Export;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Units;

namespace AgGradeDesigner.Core.Tests.Export
{
    /// <summary>
    /// Tests for the cross section table.
    /// </summary>
    public sealed class SliceCsvExporterTests
    {
        /// <summary>
        /// The table has the surfaces, units and distances of the chart, with empty cells outside the field.
        /// </summary>
        [Fact]
        public void Export_WritesWhatTheChartShows
            (
            )
        {
            SliceProfile Profile = new SliceProfile
            {
                DistanceM = new[] { 0.0, 3.048, 6.096 },
                OriginalM = new[] { 30.48, double.NaN, 30.78480 },
                ProposedM = new[] { 30.17520, double.NaN, 30.48 },
                StartM = 1.524,
                LineM = 12.192,
                FieldRangeM = (30.0, 31.0),
                StartLabel = "S",
                EndLabel = "N"
            };

            Assert.Equal(
                new[] { "Distance from S (ft),Existing (ft),Proposed (ft)", "0.000,100.0000,99.0000", "10.000,,", "20.000,101.0000,100.0000" },
                Write(Profile, DisplayUnitSystem.Imperial, false));
            Assert.Equal(
                new[] { "Distance from S (m),Existing (m),Proposed (m)", "1.524,30.4800,30.1752", "4.572,,", "7.620,30.7848,30.4800" },
                Write(Profile, DisplayUnitSystem.Metric, true));

            // Flipped, the line starts at its other end.
            Assert.Equal(
                new[] { "Distance from N (ft),Existing (ft),Proposed (ft)", "15.000,101.0000,100.0000", "25.000,,", "35.000,100.0000,99.0000" },
                Write(Profile.Flip(), DisplayUnitSystem.Imperial, true));
        }

        private static string[] Write
            (
            SliceProfile Profile,
            DisplayUnitSystem Units,
            bool LockAxes
            )
        {
            string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + SliceCsvExporter.FILE_EXTENSION);
            try
            {
                SliceCsvExporter.Export(Path, Profile, Units, LockAxes);
                return File.ReadAllLines(Path);
            }
            finally
            {
                TempFile.DeleteIfExists(Path);
            }
        }
    }
}
