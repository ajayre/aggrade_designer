using System.Globalization;
using System.Text;

using TestFieldGenerator.Core;

namespace TestFieldGenerator.Tests
{
    /// <summary>
    /// Tests what is written to disk and read from the network.
    /// </summary>
    public class FileFormatTests
    {
        /// <summary>
        /// AGS rows match the layout of real files, even on a system that uses decimal commas
        /// </summary>
        [Fact]
        public void Ags_MatchesRealFiles
            (
            )
        {
            CultureInfo Original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                StringWriter Output = new StringWriter();
                AgsWriter.Write(Output, new SurveyPoint[]
                {
                    new SurveyPoint(SurveyPointKind.MasterBenchmark, new GeoPoint(46.497098772, -72.330448745), 21.365),
                    new SurveyPoint(SurveyPointKind.Boundary, new GeoPoint(46.50563465, -72.343996588), 30.3091),
                    new SurveyPoint(SurveyPointKind.Interior, new GeoPoint(46.505371908, -72.343442885), 30.288)
                });
                Assert.Equal(
                    "46.497098772, -72.330448745, 21.365, 0mb_4g\r\n46.50563465, -72.343996588, 30.309, 2PER\r\n46.505371908, -72.343442885, 30.288, 3GRD\r\n",
                    Output.ToString());
            }
            finally
            {
                CultureInfo.CurrentCulture = Original;
            }
        }

        /// <summary>
        /// A saved field reopens with the same outline and settings
        /// </summary>
        [Fact]
        public void FieldFile_RoundTrips
            (
            )
        {
            string FileName = Path.GetTempFileName();
            try
            {
                FieldFile Saved = new FieldFile { Name = "North 40", Outline = TestFields.LShape().Vertices.ToList() };
                Saved.Settings.PassSpacingFt = 30;
                Saved.Save(FileName);

                FieldFile Loaded = FieldFile.Load(FileName);
                Assert.Equal(Saved.Name, Loaded.Name);
                Assert.Equal(Saved.Outline, Loaded.Outline);
                Assert.Equal(30, Loaded.Settings.PassSpacingFt);
                Assert.Null(Loaded.Settings.PassDirectionDegrees);
            }
            finally
            {
                File.Delete(FileName);
            }
        }

        /// <summary>
        /// Dataset resolutions are read in metres whether the service gives metres or degrees
        /// </summary>
        [Fact]
        public void Sources_AreReadFromServiceAnswer
            (
            )
        {
            const string ANSWER = """
                {"samples":[
                {"resolution":1,"attributes":{"Name":"AR_Eastern_D23","StartDate":20231205}},
                {"resolution":0.0002777777796234786,"attributes":{"Name":"n47w073","StartDate":"19990201"}},
                {"resolution":1,"attributes":{"Name":"AR_Eastern_D23","StartDate":20231205}}]}
                """;
            IReadOnlyList<ElevationSource> Sources = UsgsElevationClient.ParseSources(Encoding.UTF8.GetBytes(ANSWER));
            Assert.Equal(2, Sources.Count);
            Assert.InRange(Sources[0].ResolutionM, 30, 32);
            Assert.Equal(new ElevationSource("AR_Eastern_D23", 1, 2023), Sources[1]);
        }

        /// <summary>
        /// Pixels marked invalid by the service become missing, while real zero elevations are kept
        /// </summary>
        [Fact]
        public void MissingGround_IsNotMistakenForSeaLevel
            (
            )
        {
            // Ten pixels: the third and the last are invalid.
            const int PIXELS = 10;
            byte[] Raw = new byte[(PIXELS * sizeof(float)) + 2];
            BitConverter.GetBytes(62.5f).CopyTo(Raw, 0);
            Raw[PIXELS * sizeof(float)] = 0b1101_1111;
            Raw[(PIXELS * sizeof(float)) + 1] = 0b1000_0000;

            float[] Elevations = UsgsElevationClient.ParseElevations(Raw, PIXELS);
            Assert.Equal(new float[] { 62.5f, 0, float.NaN, 0, 0, 0, 0, 0, 0, float.NaN }, Elevations);
            Assert.Throws<FieldException>(() => UsgsElevationClient.ParseElevations(Encoding.UTF8.GetBytes("{\"error\":{}}"), PIXELS));
        }

        /// <summary>
        /// Typed coordinates are recognized and other text is left for the place search
        /// </summary>
        /// <param name="Text">Typed text</param>
        /// <param name="IsCoordinate">Whether it should be read as a coordinate</param>
        [Theory]
        [InlineData("34.5, -91.55", true)]
        [InlineData("34.5 -91.55", true)]
        [InlineData("34, -91", true)]
        [InlineData("134.5, -91.55", false)]
        [InlineData("Stuttgart, Arkansas", false)]
        [InlineData("72160", false)]
        public void Coordinates_AreRecognized
            (
            string Text,
            bool IsCoordinate
            )
        {
            Assert.Equal(IsCoordinate, PlaceSearch.TryParseCoordinates(Text, out GeoPoint _));
        }
    }
}
