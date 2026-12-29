using AgGradeDesigner.Core.Lidar;

namespace AgGradeDesigner.Core.Tests.Lidar
{
    /// <summary>
    /// Tests the pretend survey and the analysis of the ground beneath it.
    /// </summary>
    public class SurveyGeneratorTests
    {
        /// <summary>
        /// Every interior point stays inside an L-shaped field, and both arms are covered
        /// </summary>
        [Fact]
        public void LShape_IsCoveredWithoutEnteringTheNotch
            (
            )
        {
            FieldBoundary Boundary = TestFields.LShape();
            foreach (double Direction in new double[] { 0, 37, 90, 215 })
            {
                IReadOnlyList<SurveyPoint> Points = SurveyGenerator.Generate(
                    Boundary,
                    TestFields.SlopingGround(0, 0),
                    new SurveySettings { PassDirectionDegrees = Direction, WanderFt = 5 });
                List<PlanePoint> Interior = Points
                    .Where(Point => Point.Kind == SurveyPointKind.Interior)
                    .Select(Point => Boundary.Projection.ToPlane(Point.Location))
                    .ToList();

                Assert.All(Interior, Position => Assert.True(Boundary.Contains(Position)));
                Assert.Contains(Interior, Position => (Position.X > 150) && (Position.Y < -50));
                Assert.Contains(Interior, Position => (Position.X < -150) && (Position.Y > 50));

                // Point density follows from the spacing, less a little lost to clearance at the edges.
                SurveySettings Defaults = new SurveySettings();
                double Expected = Boundary.AreaM2 / (Defaults.PassSpacingFt * Defaults.PointSpacingFt * LidarUnits.METERS_PER_FOOT * LidarUnits.METERS_PER_FOOT);
                Assert.InRange(Interior.Count, Expected * 0.9, Expected * 1.02);
            }
        }

        /// <summary>
        /// Without noise, points sit on the ground. With noise, the spread matches the setting
        /// </summary>
        [Fact]
        public void Elevations_FollowGroundPlusNoise
            (
            )
        {
            FieldBoundary Boundary = TestFields.LShape();
            ElevationGrid Ground = TestFields.SlopingGround(0.002, -0.001);
            Assert.All(
                SurveyGenerator.Generate(Boundary, Ground, new SurveySettings { ElevationNoiseFt = 0 }),
                Point => Assert.Equal(Ground.GetElevation(Point.Location), Point.ElevationM, 9));

            const double NOISE_FT = 0.1;
            double[] Errors = SurveyGenerator.Generate(Boundary, Ground, new SurveySettings { ElevationNoiseFt = NOISE_FT })
                .Skip(1)
                .Select(Point => (Point.ElevationM - Ground.GetElevation(Point.Location)) / LidarUnits.METERS_PER_FOOT)
                .ToArray();
            Assert.InRange(Math.Sqrt(Errors.Average(Error => Error * Error)), NOISE_FT * 0.95, NOISE_FT * 1.05);
        }

        /// <summary>
        /// The same seed repeats a survey and a different seed changes it
        /// </summary>
        [Fact]
        public void Seed_MakesSurveysRepeatable
            (
            )
        {
            FieldBoundary Boundary = TestFields.LShape();
            ElevationGrid Ground = TestFields.SlopingGround(0.002, 0);
            IReadOnlyList<SurveyPoint> First = SurveyGenerator.Generate(Boundary, Ground, new SurveySettings { Seed = 5 });
            Assert.Equal(First, SurveyGenerator.Generate(Boundary, Ground, new SurveySettings { Seed = 5 }));
            Assert.NotEqual(First, SurveyGenerator.Generate(Boundary, Ground, new SurveySettings { Seed = 6 }));
        }

        /// <summary>
        /// Automatic passes follow the long side of a field turned off north
        /// </summary>
        [Fact]
        public void AutomaticDirection_FollowsLongSide
            (
            )
        {
            // Long side runs 3 east for every 4 north.
            FieldBoundary Boundary = TestFields.Outline((0, 0), (180, 240), (100, 300), (-80, 60));
            Assert.Equal(Math.Atan2(3, 4) / LidarUnits.RADIANS_PER_DEGREE, SurveyGenerator.FindLongDirection(Boundary), 1);
        }

        /// <summary>
        /// A plane is measured correctly and recognized as leveled
        /// </summary>
        [Fact]
        public void Analysis_MeasuresAPlane
            (
            )
        {
            FieldAnalysis Analysis = FieldAnalyzer.Analyze(TestFields.LShape(), TestFields.SlopingGround(0.003, 0.004));
            Assert.Equal(0.5, Analysis.SlopePercent, 2);

            // The ground rises 3 east and 4 north, so it falls to the south-west.
            Assert.Equal(180 + (Math.Atan2(3, 4) / LidarUnits.RADIANS_PER_DEGREE), Analysis.FallDirectionDegrees, 0);
            Assert.True(Analysis.LooksLeveled);
            Assert.InRange(Analysis.CutPerAcreCy, 0, 1);
        }

        /// <summary>
        /// A field that runs past the elevation data is refused instead of being written with holes
        /// </summary>
        [Fact]
        public void MissingElevation_IsReported
            (
            )
        {
            FieldBoundary Boundary = TestFields.Outline((0, 0), (900, 0), (900, 100), (0, 100));
            Assert.Throws<FieldException>(() => SurveyGenerator.Generate(Boundary, TestFields.SlopingGround(0, 0), new SurveySettings()));
        }
    }
}
