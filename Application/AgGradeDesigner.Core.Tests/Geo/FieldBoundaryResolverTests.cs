using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Tests.Import;

namespace AgGradeDesigner.Core.Tests.Geo
{
    /// <summary>
    /// Verifies field boundary resolution and inference for surface clipping.
    /// </summary>
    public sealed class FieldBoundaryResolverTests
    {
        /// <summary>Minimum inferred boundary vertices expected for The Shop 2.</summary>
        private const int MIN_INFERRED_VERTEX_COUNT = 8;

        /// <summary>
        /// Verifies The Shop 2 resolves an explicit or inferred boundary ring.
        /// </summary>
        [Fact]
        public void Resolve_TheShop2_ReturnsOrderedBoundaryRing
            (
            )
        {
            ProjectDocument Project = ImportHandoffProjectFactory.CreateTheShop2Project();
            List<(double Lat, double Lon)>? Ring = FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid);

            Assert.NotNull(Ring);
            Assert.True(Ring!.Count >= MIN_INFERRED_VERTEX_COUNT);
        }

        /// <summary>
        /// Verifies a project without 2PER can still infer a boundary from observed samples.
        /// </summary>
        [Fact]
        public void Resolve_SurveyWithoutTwoPer_InfersBoundaryFromObservedPoints
            (
            )
        {
            SurveyModel Survey = new SurveyModel();
            Survey.InteriorPoints.Add(new TopologyPoint
            {
                Latitude = 36.0,
                Longitude = -90.0,
                ExistingElevation = 100.0,
                Code = "3GRD"
            });
            Survey.InteriorPoints.Add(new TopologyPoint
            {
                Latitude = 36.0,
                Longitude = -89.999,
                ExistingElevation = 100.0,
                Code = "3GRD"
            });
            Survey.InteriorPoints.Add(new TopologyPoint
            {
                Latitude = 35.999,
                Longitude = -90.0,
                ExistingElevation = 100.0,
                Code = "3GRD"
            });
            Survey.InteriorPoints.Add(new TopologyPoint
            {
                Latitude = 35.999,
                Longitude = -89.999,
                ExistingElevation = 100.0,
                Code = "3GRD"
            });

            List<(double Lat, double Lon)>? Ring = FieldBoundaryResolver.Resolve(Survey, null);

            Assert.NotNull(Ring);
            Assert.True(Ring!.Count >= GeoConstants.MIN_POLYGON_VERTICES);
        }

        /// <summary>
        /// Verifies the inferred ring goes from each edge cell to one beside it, even where the edge of the field is ragged,
        /// and that it encloses the field once, counterclockwise.
        /// </summary>
        [Fact]
        public void TryInferFromPoints_RaggedFieldWithNotch_GoesRoundInOrder
            (
            )
        {
            const double CELL_M = FieldConstants.BIN_SIZE_M;
            List<(double Lat, double Lon)> Points = new List<(double Lat, double Lon)>();
            for (int Row = 0; Row < 120; Row++)
            {
                for (int Column = (Row * 7) % 3; Column < 120 - ((Row * 5) % 4); Column++)
                {
                    if ((Row >= 80 + ((Column * 3) % 2)) && (Column < 40))
                        continue;

                    UTM.ToLatLon(15, true, 700000.0 + (Column * CELL_M), 4000000.0 + (Row * CELL_M), out double Latitude, out double Longitude);
                    Points.Add((Latitude, Longitude));
                }
            }

            List<(double Lat, double Lon)>? Ring = ObservedFieldBoundaryInferrer.TryInferFromPoints(Points);

            Assert.NotNull(Ring);
            List<(double X, double Y)> Utm = BoundaryMask.BuildUtmRing(Ring!);
            double Area = 0.0;
            for (int Index = 0; Index < Utm.Count; Index++)
            {
                (double X, double Y) A = Utm[Index];
                (double X, double Y) B = Utm[(Index + 1) % Utm.Count];
                Assert.True(Math.Sqrt(((B.X - A.X) * (B.X - A.X)) + ((B.Y - A.Y) * (B.Y - A.Y))) < CELL_M * 1.5);
                Area += ((A.X - Utm[0].X) * (B.Y - Utm[0].Y)) - ((B.X - Utm[0].X) * (A.Y - Utm[0].Y));
            }

            Assert.InRange(Area * 0.5 / (CELL_M * CELL_M), Points.Count * 0.94, Points.Count * 1.01);
        }

        /// <summary>
        /// Verifies clipped project surfaces do not fill the full padded raster rectangle on FakeField.
        /// </summary>
        [Fact]
        public void BuildFromProject_FakeFieldAgs_DoesNotFillFullRasterRectangle
            (
            )
        {
            string? Path = FindFakeFieldAgs();
            if (Path == null)
                return;

            SurveyModel Survey = new SurveyModel();
            Survey.LoadAuto(Path);

            FieldSurfaceSampler Sampler = new FieldSurfaceSampler();
            Sampler.BuildFromProject(new ProjectDocument { Survey = Survey });

            int ValidCount = Sampler.Valid.Count(V => V);
            int Total = Sampler.Valid.Length;
            Assert.True(ValidCount < Total, $"Expected boundary clipping, got valid={ValidCount} total={Total}.");
        }

        /// <summary>
        /// Walks parent directories from the test base path to locate FakeField_01.ags.
        /// </summary>
        /// <returns>Absolute path when found; otherwise null.</returns>
        private static string? FindFakeFieldAgs
            (
            )
        {
            string? Dir = AppContext.BaseDirectory;
            for (int Iter = 0; Iter < 8 && Dir != null; Iter++)
            {
                string Candidate = System.IO.Path.Combine(Dir, "Test Data", "FakeField_01.ags");
                if (File.Exists(Candidate))
                    return Candidate;

                Dir = Directory.GetParent(Dir)?.FullName;
            }

            return null;
        }
    }
}
