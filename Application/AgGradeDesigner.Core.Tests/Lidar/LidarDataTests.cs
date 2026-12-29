using System.Text;

using SkiaSharp;

using AgGradeDesigner.Core.Lidar;
using AgGradeDesigner.Core.Survey;

namespace AgGradeDesigner.Core.Tests.Lidar
{
    /// <summary>
    /// Tests what is read from disk and the network, and what is handed to the project.
    /// </summary>
    public class LidarDataTests
    {
        /// <summary>
        /// A field saved by the Test Field Generator opens with its outline and settings
        /// </summary>
        [Fact]
        public void FieldFile_Opens
            (
            )
        {
            const string SAVED = """
                {"name":"North 40","outline":[{"latitude":34.5,"longitude":-91.55},{"latitude":34.6,"longitude":-91.55},{"latitude":34.6,"longitude":-91.5}],
                "settings":{"passSpacingFt":30,"passDirectionDegrees":null}}
                """;
            string FileName = Path.GetTempFileName();
            try
            {
                File.WriteAllText(FileName, SAVED);
                FieldFile Loaded = FieldFile.Load(FileName);
                Assert.Equal("North 40", Loaded.Name);
                Assert.Equal(3, Loaded.Outline.Count);
                Assert.Equal(new GeoPoint(34.5, -91.55), Loaded.Outline[0]);
                Assert.Equal(30, Loaded.Settings.PassSpacingFt);
                Assert.Null(Loaded.Settings.PassDirectionDegrees);

                File.WriteAllText(FileName, "{}");
                Assert.Throws<FieldException>(() => FieldFile.Load(FileName));
            }
            finally
            {
                File.Delete(FileName);
            }
        }

        /// <summary>
        /// A generated survey becomes a project survey with its benchmark, outline and passes
        /// </summary>
        [Fact]
        public void GeneratedSurvey_BecomesProjectSurvey
            (
            )
        {
            IReadOnlyList<SurveyPoint> Points = SurveyGenerator.Generate(TestFields.LShape(), TestFields.SlopingGround(0.002, 0), new SurveySettings());
            SurveyModel Survey = LidarSurveyConverter.ToSurveyModel(Points);

            Assert.Equal("0mb_4g", Assert.Single(Survey.Benchmarks).Name);
            Assert.Equal(Points[0].ElevationM, Survey.Benchmarks[0].Elevation);
            Assert.Equal(Points.Count(Point => Point.Kind == SurveyPointKind.Boundary), Survey.BoundaryPoints.Count);
            Assert.Equal(Points.Count(Point => Point.Kind == SurveyPointKind.Interior), Survey.InteriorPoints.Count);
            Assert.Equal(Points[^1].ElevationM, Survey.InteriorPoints[^1].ExistingElevation);
            Assert.Equal(Points[^1].Location.Latitude, Survey.InteriorPoints[^1].Latitude);
            Assert.Equal(Points[^1].Location.Longitude, Survey.InteriorPoints[^1].Longitude);
        }

        /// <summary>
        /// The relief picture is colored by height inside the field and clear outside it
        /// </summary>
        [Fact]
        public void Relief_IsClearOutsideTheField
            (
            )
        {
            FieldBoundary Boundary = TestFields.LShape();
            ElevationGrid Ground = TestFields.SlopingGround(0.01, 0);
            using SKBitmap Picture = SKBitmap.Decode(LidarReliefRenderer.DrawPng(Boundary, Ground, FieldAnalyzer.Analyze(Boundary, Ground)));

            // The field is centred. Its notch is north-east of the middle, and the ground rises to the east.
            int Middle = Picture.Width / 2;
            SKColor Low = Picture.GetPixel(Middle - 200, Middle + 50);
            SKColor High = Picture.GetPixel(Middle + 200, Middle + 50);
            Assert.Equal(0, Picture.GetPixel(Middle + 100, Middle - 50).Alpha);
            Assert.Equal(byte.MaxValue, Low.Alpha);
            Assert.True(Low.Blue > Low.Red);
            Assert.True(High.Red > High.Blue);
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
