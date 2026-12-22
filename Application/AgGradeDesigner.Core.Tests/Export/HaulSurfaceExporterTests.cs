using System.Globalization;

using AgGradeDesigner.Core.Export;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Tests.Export
{
    /// <summary>
    /// Unit tests for the OBJ and GeoTIFF exports of the surface shown by the haul display.
    /// </summary>
    public sealed class HaulSurfaceExporterTests
    {
        /// <summary>Cell size of the test grid in metres.</summary>
        private const double CELL_M = 2.0;

        /// <summary>Western edge of the test grid in metres.</summary>
        private const double MIN_EASTING_M = 500000.0;

        /// <summary>Southern edge of the test grid in metres.</summary>
        private const double MIN_NORTHING_M = 4000000.0;

        /// <summary>UTM zone of the test grid.</summary>
        private const int ZONE = 15;

        /// <summary>Allowed coordinate error in metres after text or single-precision rounding.</summary>
        private const double TOLERANCE_M = 0.0002;

        /// <summary>
        /// Verifies every model vertex returns to its cell centre and elevation when the stated origin is added back.
        /// </summary>
        [Fact]
        public void Obj_VerticesPlusOrigin_MatchGrid
            (
            )
        {
            HaulBuilder.Grid Grid = CreateGrid(3, 2);

            (List<double[]> Vertices, _) = ParseObj(HaulSurfaceObjExporter.BuildModel(Grid));

            // The grid is 6 m by 4 m with a lowest elevation of 100.25 m.
            const double OriginEasting = MIN_EASTING_M + 3.0;
            const double OriginNorthing = MIN_NORTHING_M + 2.0;
            const double OriginElevation = 100.0;
            Assert.Equal(6, Vertices.Count);
            for (int Row = 0; Row < Grid.Height; Row++)
            {
                for (int Col = 0; Col < Grid.Width; Col++)
                {
                    Assert.Contains(Vertices, Vertex =>
                        Math.Abs(Vertex[0] + OriginEasting - Grid.CenterX[Row, Col]) < TOLERANCE_M &&
                        Math.Abs(Vertex[1] + OriginElevation - Grid.Existing[Row, Col]) < TOLERANCE_M &&
                        Math.Abs(OriginNorthing - Vertex[2] - Grid.CenterY[Row, Col]) < TOLERANCE_M);
                }
            }
        }

        /// <summary>
        /// Verifies every triangle faces up, so viewers do not show the ground from below.
        /// </summary>
        [Fact]
        public void Obj_Faces_PointUp
            (
            )
        {
            (List<double[]> Vertices, List<int[]> Faces) = ParseObj(HaulSurfaceObjExporter.BuildModel(CreateGrid(4, 3)));

            Assert.Equal(12, Faces.Count);
            foreach (int[] Face in Faces)
            {
                double[] A = Vertices[Face[0] - 1];
                double[] B = Vertices[Face[1] - 1];
                double[] C = Vertices[Face[2] - 1];
                double NormalY = ((B[2] - A[2]) * (C[0] - A[0])) - ((B[0] - A[0]) * (C[2] - A[2]));
                Assert.True(NormalY > 0);
            }
        }

        /// <summary>
        /// Verifies cells outside the field leave a gap instead of a vertex at a false elevation.
        /// </summary>
        [Fact]
        public void Obj_CellOutsideField_IsLeftOut
            (
            )
        {
            HaulBuilder.Grid Grid = CreateGrid(2, 2);
            Grid.Valid[1, 1] = false;

            (List<double[]> Vertices, List<int[]> Faces) = ParseObj(HaulSurfaceObjExporter.BuildModel(Grid));

            Assert.Equal(3, Vertices.Count);
            Assert.Single(Faces);
        }

        /// <summary>
        /// Verifies numbers use a decimal point where the system uses a comma.
        /// </summary>
        [Fact]
        public void Obj_CommaDecimalLocale_WritesDecimalPoints
            (
            )
        {
            CultureInfo Previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                string Model = HaulSurfaceObjExporter.BuildModel(CreateGrid(2, 2));
                Assert.DoesNotContain(Model.Split('\n'), Line => Line.StartsWith("v ", StringComparison.Ordinal) && Line.Contains(','));
            }
            finally
            {
                CultureInfo.CurrentCulture = Previous;
            }
        }

        /// <summary>
        /// Verifies pixels run north to south, hold real elevations, and mark cells outside the field.
        /// </summary>
        [Fact]
        public void GeoTiff_Pixels_AreNorthUpElevations
            (
            )
        {
            HaulBuilder.Grid Grid = CreateGrid(3, 2);
            Grid.Valid[0, 2] = false;

            byte[] Image = HaulSurfaceGeoTiffExporter.BuildImage(Grid);

            int Start = Image.Length - (Grid.Width * Grid.Height * sizeof(float));
            float[] Pixels = new float[Grid.Width * Grid.Height];
            Buffer.BlockCopy(Image, Start, Pixels, 0, Image.Length - Start);
            Assert.Equal(Grid.Existing[1, 0], Pixels[0], TOLERANCE_M);
            Assert.Equal(Grid.Existing[1, 2], Pixels[2], TOLERANCE_M);
            Assert.Equal(Grid.Existing[0, 0], Pixels[3], TOLERANCE_M);
            Assert.Equal(HaulSurfaceGeoTiffExporter.NODATA_VALUE, Pixels[5]);
        }

        /// <summary>
        /// Verifies the file carries the grid's own UTM zone and hemisphere and its north-west corner.
        /// </summary>
        /// <param name="IsNorthern">Whether the grid is in the northern hemisphere.</param>
        /// <param name="Epsg">Expected EPSG code.</param>
        [Theory]
        [InlineData(true, 32615)]
        [InlineData(false, 32715)]
        public void GeoTiff_CarriesProjectCoordinates
            (
            bool IsNorthern,
            int Epsg
            )
        {
            byte[] Image = HaulSurfaceGeoTiffExporter.BuildImage(CreateGrid(3, 2, IsNorthern));

            int GeoKeys = ReadTagOffset(Image, 34735);
            int TiePoint = ReadTagOffset(Image, 33922);
            const int EpsgIndex = 15;
            Assert.Equal(Epsg, BitConverter.ToUInt16(Image, GeoKeys + (EpsgIndex * sizeof(ushort))));
            Assert.Equal(MIN_EASTING_M, BitConverter.ToDouble(Image, TiePoint + (3 * sizeof(double))));
            Assert.Equal(MIN_NORTHING_M + (2 * CELL_M), BitConverter.ToDouble(Image, TiePoint + (4 * sizeof(double))));
        }

        /// <summary>
        /// Verifies both exports refuse a surface with no elevations.
        /// </summary>
        [Fact]
        public void EmptySurface_Throws
            (
            )
        {
            HaulBuilder.Grid Grid = CreateGrid(2, 2);
            Array.Clear(Grid.Valid);

            Assert.Throws<InvalidOperationException>(() => HaulSurfaceObjExporter.BuildModel(Grid));
            Assert.Throws<InvalidOperationException>(() => HaulSurfaceGeoTiffExporter.BuildImage(Grid));
        }

        /// <summary>
        /// Verifies the file name carries the project and the route number the slider shows.
        /// </summary>
        [Fact]
        public void SuggestFileName_UsesSliderRouteNumber
            (
            )
        {
            ProjectDocument Named = new ProjectDocument { FilePath = @"C:\fields\NorthEdge.agproject" };

            Assert.Equal("NorthEdge route 57.obj", HaulSurfaceExport.SuggestFileName(Named, 56, ".obj"));
            Assert.Equal("field route 1.tif", HaulSurfaceExport.SuggestFileName(new ProjectDocument(), 0, ".tif"));
        }

        /// <summary>
        /// Finds where a tag's out-of-line value starts.
        /// </summary>
        /// <param name="Image">TIFF bytes.</param>
        /// <param name="Tag">Tag number.</param>
        /// <returns>Offset of the value.</returns>
        private static int ReadTagOffset
            (
            byte[] Image,
            int Tag
            )
        {
            const int DirectoryStart = 8;
            const int EntryBytes = 12;
            const int ValueInEntry = 8;
            int Count = BitConverter.ToUInt16(Image, DirectoryStart);
            for (int Index = 0; Index < Count; Index++)
            {
                int Entry = DirectoryStart + sizeof(ushort) + (Index * EntryBytes);
                if (BitConverter.ToUInt16(Image, Entry) == Tag)
                    return BitConverter.ToInt32(Image, Entry + ValueInEntry);
            }

            throw new InvalidOperationException($"Tag {Tag} is missing.");
        }

        /// <summary>
        /// Reads vertices and faces from OBJ text.
        /// </summary>
        /// <param name="Model">OBJ text.</param>
        /// <returns>Vertices and one-based faces.</returns>
        private static (List<double[]> Vertices, List<int[]> Faces) ParseObj
            (
            string Model
            )
        {
            List<double[]> Vertices = new List<double[]>();
            List<int[]> Faces = new List<int[]>();
            foreach (string Line in Model.Split('\n'))
            {
                string[] Parts = Line.Split(' ');
                if (Parts[0] == "v")
                    Vertices.Add(Parts.Skip(1).Select(Part => double.Parse(Part, CultureInfo.InvariantCulture)).ToArray());
                else if (Parts[0] == "f")
                    Faces.Add(Parts.Skip(1).Select(Part => int.Parse(Part, CultureInfo.InvariantCulture)).ToArray());
            }

            return (Vertices, Faces);
        }

        /// <summary>
        /// Builds a sloped grid where every cell has a different elevation.
        /// </summary>
        /// <param name="Width">Columns.</param>
        /// <param name="Height">Rows.</param>
        /// <param name="IsNorthern">Whether the grid is in the northern hemisphere.</param>
        /// <returns>The grid.</returns>
        private static HaulBuilder.Grid CreateGrid
            (
            int Width,
            int Height,
            bool IsNorthern = true
            )
        {
            double[,] Existing = new double[Height, Width];
            bool[,] Valid = new bool[Height, Width];
            for (int Row = 0; Row < Height; Row++)
            {
                for (int Col = 0; Col < Width; Col++)
                {
                    Existing[Row, Col] = 100.25 + (Row * 0.5) + (Col * 0.125);
                    Valid[Row, Col] = true;
                }
            }

            return new HaulBuilder.Grid(
                CELL_M,
                Width,
                Height,
                MIN_EASTING_M,
                MIN_NORTHING_M,
                ZONE,
                IsNorthern,
                36.0,
                -90.0,
                Existing,
                (double[,])Existing.Clone(),
                Valid,
                1.2,
                1.0,
                150.0,
                new List<List<(double X, double Y)>>());
        }
    }
}
