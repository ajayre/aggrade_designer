using Microsoft.Data.Sqlite;

using AgGradeDesigner.Core.Export;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Water;

namespace AgGradeDesigner.Core.Tests.Export
{
    /// <summary>
    /// The <c>.agditch</c> file.
    /// </summary>
    public sealed class AgDitchExporterTests
    {
        /// <summary>
        /// Two ditches come back with their points in order, in metres and millimetres, and an old file is replaced.
        /// </summary>
        [Fact]
        public void Export_WritesDitchesAndPoints
            (
            )
        {
            FeatureVertex Place(double X, double Y)
            {
                UTM.ToLatLon(15, true, 703810.0 + X, 4035817.0 + Y, out double Latitude, out double Longitude);
                return new FeatureVertex(Latitude, Longitude);
            }

            DitchPoint Point(FeatureVertex At, double AtM, double DepthM, double BottomM) => new DitchPoint(At.Latitude, At.Longitude, AtM, DepthM, BottomM);
            FeatureVertex[] East = [Place(0.0, 0.0), Place(3.0, 0.0), Place(3.0, -4.0)];
            FeatureVertex[] West = [Place(20.0, 5.0), Place(10.0, 5.0)];
            ProjectDocument Project = new ProjectDocument();
            Project.Water.DrainPlan = new DrainPlan(
                1690,
                1000.0,
                [
                    new DrainDitch(East, [Point(East[0], 0.0, 0.0, 30.0), Point(East[1], 3.0, 0.25, 29.9), Point(East[2], 7.0, 0.7, 29.8)], 7.0, 0.3, 2.0, 10.0, 400.0, false),
                    new DrainDitch(West, [Point(West[0], 0.0, 0.0, 31.0), Point(West[1], 10.0, 0.1, 30.9)], 10.0, 0.2, 0.0, 5.0, 100.0, true),
                ],
                0.0,
                []);
            string File = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + AgDitchSchema.FILE_EXTENSION);
            try
            {
                AgDitchExporter.Export(File, Project);
                AgDitchExporter.Export(File, Project);
                using (SqliteConnection Connection = new SqliteConnection($"Data Source={File};Mode=ReadOnly;Pooling=False"))
                {
                    Connection.Open();
                    List<double[]> Read(string Sql)
                    {
                        using SqliteCommand Command = Connection.CreateCommand();
                        Command.CommandText = Sql;
                        using SqliteDataReader Reader = Command.ExecuteReader();
                        List<double[]> Rows = new List<double[]>();
                        while (Reader.Read())
                            Rows.Add(Enumerable.Range(0, Reader.FieldCount).Select(Reader.GetDouble).ToArray());
                        return Rows;
                    }

                    Assert.Equal(1.0, Read("PRAGMA user_version;")[0][0]);
                    Assert.Equal(1690.0, Read("SELECT Value FROM Data WHERE Name = 'HaulsDone';")[0][0]);
                    Assert.Equal(500.0, Read("SELECT Value FROM Data WHERE Name = 'WaterAfterM3';")[0][0], 1e-9);

                    // The depth is that of the deepest place, the cut through the road included.
                    List<double[]> Ditches = Read("SELECT Ditch, LengthM, MaxDepthMm, UnfinishedRoadM, EndsInDitch FROM Ditches ORDER BY Ditch;");
                    Assert.Equal([1.0, 7.0, 700.0, 2.0, 0.0], Ditches[0]);
                    Assert.Equal([2.0, 10.0, 200.0, 0.0, 1.0], Ditches[1]);

                    List<double[]> Points = Read("SELECT Ditch, PointNumber, Latitude, Longitude, EastingM, DepthMm, BottomElevationM, HeadingDeg FROM DitchPoints ORDER BY Ditch, PointNumber;");
                    Assert.Equal(5, Points.Count);
                    Assert.Equal([1.0, 2.0, East[1].Latitude, East[1].Longitude], Points[1][..4]);
                    Assert.Equal(703813.0, Points[1][4], 0.001);
                    Assert.Equal(250.0, Points[1][5], 1e-9);
                    Assert.Equal(29.9, Points[1][6], 1e-9);
                    double[] Headings = [90.0, 180.0, 180.0, 270.0, 270.0];
                    Assert.All(Points.Zip(Headings), Pair => Assert.Equal(Pair.Second, Pair.First[7], 0.05));
                }

                Project.Water.DrainPlan = null;
                Assert.Throws<InvalidOperationException>(() => AgDitchExporter.Export(File, Project));
                Assert.True(System.IO.File.Exists(File));
            }
            finally
            {
                System.IO.File.Delete(File);
            }
        }
    }
}
