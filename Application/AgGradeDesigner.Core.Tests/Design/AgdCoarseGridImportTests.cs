using System.Globalization;
using System.Text;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Tests.TestFixtures;

namespace AgGradeDesigner.Core.Tests.Design
{
    /// <summary>
    /// Verifies import of AGD files from other programs, whose design points are further apart than our bins.
    /// </summary>
    public sealed class AgdCoarseGridImportTests
    {
        private const int ZONE = 18;
        private const double CENTRE_EASTING_M = 700000.0;
        private const double CENTRE_NORTHING_M = 5150000.0;

        /// <summary>Half the side of the square test field, measured along the turned grid.</summary>
        private const double HALF_SIDE_M = 47.0;

        /// <summary>Points on each side of the centre. The outer ones lie outside the field.</summary>
        private const int POINTS_EACH_WAY = 16;

        private const double SPACING_M = 3.0;

        /// <summary>Elevation of the outlines. It is far off the ground to show that they do not shape the surface.</summary>
        private const double OUTLINE_ELEVATION_M = 12.0;

        /// <summary>File values have three decimals and positions eight.</summary>
        private const double ELEVATION_TOLERANCE_M = 0.002;

        /// <summary>Share of the field that may differ, for the bins that the boundary cuts through.</summary>
        private const double AREA_TOLERANCE = 0.02;

        /// <summary>
        /// Every bin inside the boundary gets the elevation of the surfaces between the points, at any grid angle.
        /// </summary>
        /// <param name="AngleDeg">Angle of the point grid.</param>
        [Theory]
        [InlineData(0.0)]
        [InlineData(20.0)]
        [InlineData(45.0)]
        public void Import_CoarseGrid_FillsFieldToBoundary
            (
            double AngleDeg
            )
        {
            AgdImportResult Result = ImportText(BuildFile(AngleDeg, WithBoundary: true));

            AssertAreaM2(4.0 * HALF_SIDE_M * HALF_SIDE_M, Result.Grid);
            foreach (GridBinData Bin in Result.Grid.Bins)
            {
                UTM.UTMCoordinate Utm = UTM.FromLatLon(Bin.CentroidLat, Bin.CentroidLon);
                Assert.Equal(ExistingAt(Utm.Easting, Utm.Northing), Bin.ExistingM, ELEVATION_TOLERANCE_M);
                Assert.Equal(ProposedAt(Utm.Easting, Utm.Northing), Bin.ProposedM, ELEVATION_TOLERANCE_M);
            }
        }

        /// <summary>
        /// The boundary is kept although the file gives it no proposed elevation.
        /// </summary>
        [Fact]
        public void Import_BoundaryWithoutProposed_IsKept
            (
            )
        {
            AgdImportResult Result = ImportText(BuildFile(AngleDeg: 45.0, WithBoundary: true));

            Assert.Equal(4, Result.Survey.BoundaryPoints.Count);
            Assert.All(Result.Survey.BoundaryPoints, Point => Assert.Equal(OUTLINE_ELEVATION_M, Point.ExistingElevation));
        }

        /// <summary>
        /// Without a boundary the field is the ground around the measured points.
        /// </summary>
        [Fact]
        public void Import_CoarseGridWithoutBoundary_FillsBetweenMeasuredPoints
            (
            )
        {
            AgdImportResult Result = ImportText(BuildFile(AngleDeg: 45.0, WithBoundary: false));

            double AreaM2 = Result.Grid.Bins.Count * FieldConstants.BIN_SIZE_M * FieldConstants.BIN_SIZE_M;
            Assert.InRange(AreaM2, 80.0 * 80.0, 100.0 * 100.0);
        }

        /// <summary>
        /// A field that is exported and read back has every bin that it had, with the same elevations.
        /// </summary>
        [Fact]
        public void Import_ExportedField_KeepsEveryBin
            (
            )
        {
            AgdImportResult First = ImportText(BuildFile(AngleDeg: 45.0, WithBoundary: true));
            string ExportPath = TempFile.Write(".agd", string.Empty);
            try
            {
                AgdService.Export(ExportPath, First.Survey, First.Grid, First.Parameters);
                AgdImportResult Second = AgdService.Import(ExportPath);

                Assert.Equal(First.Grid.Bins.Count, Second.Grid.Bins.Count);
                List<GridBinData> Before = First.Grid.Bins.OrderBy(Bin => Bin.Y).ThenBy(Bin => Bin.X).ToList();
                List<GridBinData> After = Second.Grid.Bins.OrderBy(Bin => Bin.Y).ThenBy(Bin => Bin.X).ToList();
                for (int Index = 0; Index < Before.Count; Index++)
                    Assert.Equal(Before[Index].ProposedM, After[Index].ProposedM, ELEVATION_TOLERANCE_M);
            }
            finally
            {
                TempFile.DeleteIfExists(ExportPath);
            }
        }

        /// <summary>
        /// The viewer draws the whole field, not a speck at each point of the file.
        /// </summary>
        [Fact]
        public void Import_CoarseGrid_ViewerDrawsWholeField
            (
            )
        {
            AgdImportResult Result = ImportText(BuildFile(AngleDeg: 45.0, WithBoundary: true));
            FieldSurfaceSampler Surface = new FieldSurfaceSampler();
            Surface.BuildFromProject(
                new ProjectDocument
                {
                    Survey = Result.Survey,
                    DesignParameters = Result.Parameters,
                    DesignGrid = Result.Grid,
                    SurveySourceFormat = SurveySourceFormat.Agd
                },
                Resolution: 256);

            int Drawn = 0;
            int InField = 0;
            for (int Row = 0; Row < Surface.SampleHeight; Row++)
            {
                double Lat = Surface.MaxLat - ((Surface.MaxLat - Surface.MinLat) * Row / (Surface.SampleHeight - 1));
                for (int Col = 0; Col < Surface.SampleWidth; Col++)
                {
                    double Lon = Surface.MinLon + ((Surface.MaxLon - Surface.MinLon) * Col / (Surface.SampleWidth - 1));
                    if (!BoundaryMask.IsInsideBoundaryLatLon(Lat, Lon, Surface.BoundaryLatLon!))
                        continue;

                    InField++;
                    if (Surface.Valid[(Row * Surface.SampleWidth) + Col])
                        Drawn++;
                }
            }

            Assert.InRange(Drawn, InField * 0.98, InField);
        }

        /// <summary>
        /// The OptiSurface files from the field import as whole fields.
        /// </summary>
        /// <param name="FileName">File in Test Data/From Pat.</param>
        [Theory]
        [InlineData("ch282930_plan1.agd")]
        [InlineData("ch38.agd")]
        [InlineData("ch38_version2.agd")]
        [InlineData("ch48_design_1.agd")]
        [InlineData("ch65_2021_04_11.agd")]
        [InlineData("ch65_2021_10_31.agd")]
        public void Import_OptiSurfaceFile_FillsBoundary
            (
            string FileName
            )
        {
            string FilePath = Path.Combine(TestDataPaths.TestDataDirectory, "From Pat", FileName);
            if (!File.Exists(FilePath))
                return;

            AgdImportResult Result = AgdService.Import(FilePath);
            List<(double X, double Y)> Ring = BoundaryMask.BuildUtmRing(
                Result.Survey.BoundaryPoints.Select(Point => (Point.Latitude, Point.Longitude)).ToList());
            AssertAreaM2(PolygonArea.ComputeAreaSquareMetres(Ring), Result.Grid);
        }

        static private void AssertAreaM2
            (
            double ExpectedM2,
            DesignGrid Grid
            )
        {
            double AreaM2 = Grid.Bins.Count(Bin => Bin.Valid) * FieldConstants.BIN_SIZE_M * FieldConstants.BIN_SIZE_M;
            Assert.InRange(AreaM2, ExpectedM2 * (1.0 - AREA_TOLERANCE), ExpectedM2 * (1.0 + AREA_TOLERANCE));
        }

        static private double ExistingAt
            (
            double EastingM,
            double NorthingM
            )
        {
            return 30.0 + (0.01 * (EastingM - CENTRE_EASTING_M)) - (0.005 * (NorthingM - CENTRE_NORTHING_M));
        }

        static private double ProposedAt
            (
            double EastingM,
            double NorthingM
            )
        {
            return 30.1 + (0.002 * (EastingM - CENTRE_EASTING_M)) + (0.001 * (NorthingM - CENTRE_NORTHING_M));
        }

        /// <summary>
        /// Writes a file the way OptiSurface does: points outside the field have no existing elevation,
        /// and the boundary and the zone outlines have no proposed elevation.
        /// </summary>
        static private string BuildFile
            (
            double AngleDeg,
            bool WithBoundary
            )
        {
            StringBuilder Text = new StringBuilder();
            Text.AppendLine("Latitude (deg), Longitude (deg), Elevation Existing(m), Elevation Proposed(m), CutFill(m), Code, Comments ");
            if (WithBoundary)
            {
                foreach ((double U, double V) in new[] { (-1.0, -1.0), (1.0, -1.0), (1.0, 1.0), (-1.0, 1.0) })
                    AppendRow(Text, AngleDeg, U * HALF_SIDE_M, V * HALF_SIDE_M, OUTLINE_ELEVATION_M, null, "2PER");
            }

            AppendRow(Text, AngleDeg, 3.0, 4.0, OUTLINE_ELEVATION_M, null, "2NOFILL");
            for (int Row = -POINTS_EACH_WAY; Row <= POINTS_EACH_WAY; Row++)
            {
                for (int Col = -POINTS_EACH_WAY; Col <= POINTS_EACH_WAY; Col++)
                {
                    double U = Col * SPACING_M;
                    double V = Row * SPACING_M;
                    bool Inside = Math.Abs(U) < HALF_SIDE_M && Math.Abs(V) < HALF_SIDE_M;
                    (double EastingM, double NorthingM) = Turn(AngleDeg, U, V);
                    AppendRow(Text, AngleDeg, U, V,
                        Inside ? ExistingAt(EastingM, NorthingM) : null,
                        ProposedAt(EastingM, NorthingM),
                        "3GRD");
                }
            }

            return Text.ToString();
        }

        static private void AppendRow
            (
            StringBuilder Text,
            double AngleDeg,
            double U,
            double V,
            double? ExistingM,
            double? ProposedM,
            string Code
            )
        {
            (double EastingM, double NorthingM) = Turn(AngleDeg, U, V);
            UTM.ToLatLon(ZONE, true, EastingM, NorthingM, out double Lat, out double Lon);
            double? CutFillM = ProposedM - ExistingAt(EastingM, NorthingM);
            Text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"{Lat:F8}, {Lon:F8}, {ExistingM:F3}, {ProposedM:F3}, {CutFillM:F3}, {Code}, "));
        }

        static private (double EastingM, double NorthingM) Turn
            (
            double AngleDeg,
            double U,
            double V
            )
        {
            (double Sin, double Cos) = Math.SinCos(AngleDeg * Math.PI / 180.0);
            return (CENTRE_EASTING_M + (U * Cos) - (V * Sin), CENTRE_NORTHING_M + (U * Sin) + (V * Cos));
        }

        static private AgdImportResult ImportText
            (
            string Text
            )
        {
            string FilePath = TempFile.Write(".agd", Text);
            try
            {
                return AgdService.Import(FilePath);
            }
            finally
            {
                TempFile.DeleteIfExists(FilePath);
            }
        }
    }
}