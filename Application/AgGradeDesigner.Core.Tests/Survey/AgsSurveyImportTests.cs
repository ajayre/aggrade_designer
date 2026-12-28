using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Tests.TestFixtures;

namespace AgGradeDesigner.Core.Tests.Survey
{
    /// <summary>
    /// Verifies that AGS surveys from other programs load and are drawn as whole fields.
    /// </summary>
    public sealed class AgsSurveyImportTests
    {
        private const int RESOLUTION = 256;

        /// <summary>Share of the field that must be drawn.</summary>
        private const double MIN_DRAWN_SHARE = 0.97;

        /// <summary>
        /// A comments column after the code does not become part of the code.
        /// </summary>
        [Fact]
        public void Load_CommentsColumn_KeepsBoundaryAndBenchmark
            (
            )
        {
            SurveyModel Survey = LoadText(
                "Latitude (deg), Longitude (deg), Elevation Existing(m), Code, Comments \n" +
                "40.0010,-93.4990,100.000,0MB,\n" +
                "40.0011,-93.4990,100.100,2PER,\n" +
                "40.0012,-93.4990,100.200,2PER,corner post\n" +
                "40.0013,-93.4990,100.300,,\n");

            Assert.Equal("0MB", Assert.Single(Survey.Benchmarks).Name);
            Assert.Equal(2, Survey.BoundaryPoints.Count);
            Assert.Null(Assert.Single(Survey.InteriorPoints).Code);
        }

        /// <summary>
        /// The first line can be the benchmark, without a header above it.
        /// </summary>
        [Fact]
        public void Load_NoHeader_KeepsFirstLine
            (
            )
        {
            SurveyModel Survey = LoadText("46.4970, -72.3304, 21.365, 0mb_4g\n46.5056, -72.3439, 30.309, 2PER\n46.5057, -72.3440, 30.2, 3GRD\n");

            Assert.Equal(21.365, Assert.Single(Survey.Benchmarks).Elevation, 0.0001);
            Assert.Single(Survey.BoundaryPoints);
            Assert.Single(Survey.InteriorPoints);
        }

        /// <summary>
        /// A field driven in tracks 9 m apart, with no boundary in the file, is one field and is drawn whole.
        /// </summary>
        /// <param name="WithEdgeTrack">Whether a track goes around the field.</param>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void SpacedTracks_AreOneField
            (
            bool WithEdgeTrack
            )
        {
            SurveyModel Survey = new SurveyModel();
            for (double Y = 0.0; Y <= 180.0; Y += 9.0)
            {
                for (double X = 0.0; X <= 200.0; X += 1.25)
                    AddPoint(Survey, X, Y);
            }

            if (WithEdgeTrack)
            {
                for (double Y = 0.0; Y <= 180.0; Y += 1.25)
                {
                    AddPoint(Survey, 0.0, Y + 0.1);
                    AddPoint(Survey, 200.0, Y + 0.1);
                }
            }

            FieldSurfaceSampler Surface = Draw(Survey);

            Assert.InRange(PolygonArea.ComputeAreaSquareMetres(BoundaryMask.BuildUtmRing(Surface.BoundaryLatLon!)), 0.97 * 200 * 180, 1.02 * 200 * 180);
            AssertDrawnWhole(Surface);
        }

        /// <summary>
        /// The surveys from the field are drawn whole.
        /// </summary>
        /// <param name="FileName">File in Test Data/From Pat.</param>
        /// <param name="Acres">Size of the field. For the file without a boundary, the ground inside its outer track.</param>
        [Theory]
        [InlineData("Survey65.ags", 4.12)]
        [InlineData("Survey_2021_Oct_08 13_52_20.ags", 10.24)]
        [InlineData("Surveych38.ags", 20.29)]
        [InlineData("ch282930_ConvertionAOG_27_mars_2025.ags", 14.55)]
        public void FieldSurvey_IsDrawnWhole
            (
            string FileName,
            double Acres
            )
        {
            string FilePath = Path.Combine(TestDataPaths.TestDataDirectory, "From Pat", FileName);
            if (!File.Exists(FilePath))
                return;

            SurveyModel Survey = new SurveyModel();
            Survey.LoadFromAgs(FilePath);
            FieldSurfaceSampler Surface = Draw(Survey);

            Assert.Equal(Acres, PolygonArea.ComputeAreaAcresFromLatLonRing(Surface.BoundaryLatLon!), 0.1);
            AssertDrawnWhole(Surface);
        }

        static private void AddPoint
            (
            SurveyModel Survey,
            double X,
            double Y
            )
        {
            UTM.ToLatLon(18, true, 700000.0 + X, 5150000.0 + Y, out double Lat, out double Lon);
            Survey.InteriorPoints.Add(new TopologyPoint { Latitude = Lat, Longitude = Lon, ExistingElevation = 30.0 + (X * 0.01) });
        }

        static private FieldSurfaceSampler Draw
            (
            SurveyModel Survey
            )
        {
            FieldSurfaceSampler Surface = new FieldSurfaceSampler();
            Surface.BuildFromProject(new ProjectDocument { Survey = Survey, SurveySourceFormat = SurveySourceFormat.Ags }, RESOLUTION);
            return Surface;
        }

        static private void AssertDrawnWhole
            (
            FieldSurfaceSampler Surface
            )
        {
            int InField = 0;
            int Drawn = 0;
            for (int Row = 0; Row < Surface.SampleHeight; Row++)
            {
                double Lat = Surface.MaxLat - ((Surface.MaxLat - Surface.MinLat) * Row / (Surface.SampleHeight - 1));
                for (int Col = 0; Col < Surface.SampleWidth; Col++)
                {
                    double Lon = Surface.MinLon + ((Surface.MaxLon - Surface.MinLon) * Col / (Surface.SampleWidth - 1));
                    if (!BoundaryMask.IsInsideBoundaryLatLon(Lat, Lon, Surface.BoundaryLatLon!))
                        continue;

                    InField++;
                    Drawn += Surface.Valid[(Row * Surface.SampleWidth) + Col] ? 1 : 0;
                }
            }

            Assert.InRange(Drawn, InField * MIN_DRAWN_SHARE, InField);
        }

        static private SurveyModel LoadText
            (
            string Text
            )
        {
            string FilePath = TempFile.Write(".ags", Text);
            try
            {
                SurveyModel Survey = new SurveyModel();
                Survey.LoadFromAgs(FilePath);
                return Survey;
            }
            finally
            {
                TempFile.DeleteIfExists(FilePath);
            }
        }
    }
}
