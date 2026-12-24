using System.Globalization;
using System.Text;

using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Export
{
    /// <summary>
    /// Writes the ground surface shown by the haul display to a Wavefront OBJ 3D model.
    /// The surface is the ground after every route before the slider position, including
    /// finished roads and pads, so the model matches the haul map at that position.
    /// </summary>
    static public class HaulSurfaceObjExporter
    {
        /// <summary>File extension including the leading dot.</summary>
        public const string FILE_EXTENSION = ".obj";

        /// <summary>Object name written into the model.</summary>
        private const string OBJECT_NAME = "HaulSurface";

        /// <summary>Coordinate format, to a tenth of a millimetre.</summary>
        private const string COORDINATE_FORMAT = "F4";

        /// <summary>Fewest cells along one edge that can form a triangle.</summary>
        private const int MIN_GRID_CELLS = 2;

        /// <summary>Corners of one square between four neighbouring cell centres.</summary>
        private const int CORNERS_PER_SQUARE = 4;

        /// <summary>Divisor that finds the middle of the grid.</summary>
        private const double HALF_DIVISOR = 2.0;

        /// <summary>
        /// Exports the surface the haul display shows at a route slider position.
        /// </summary>
        /// <param name="FilePath">Destination path.</param>
        /// <param name="Project">Project that holds the haul plan.</param>
        /// <param name="RouteScrubIndex">Zero-based route slider position.</param>
        /// <exception cref="InvalidOperationException">The project has no haul plan or the surface is empty.</exception>
        static public void Export
            (
            string FilePath,
            ProjectDocument Project,
            int RouteScrubIndex
            )
        {
            HaulGrid Grid = HaulSurfaceExport.ResolveDisplayedGrid(Project, RouteScrubIndex);

            // Build the whole model first so a failure leaves any existing file untouched.
            string Model = BuildModel(Grid);
            File.WriteAllText(FilePath, Model, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        /// <summary>
        /// Builds OBJ text for a haul grid, with one vertex per cell centre and Y pointing up.
        /// </summary>
        /// <param name="Grid">Haul grid holding the surface in its existing elevations.</param>
        /// <returns>OBJ file text.</returns>
        /// <exception cref="InvalidOperationException">The grid has no neighbouring cells with elevations.</exception>
        static internal string BuildModel
            (
            HaulGrid Grid
            )
        {
            if (Grid.Width < MIN_GRID_CELLS || Grid.Height < MIN_GRID_CELLS)
                throw new InvalidOperationException("The haul surface is too small to export.");

            // UTM coordinates run to millions of metres, which single-precision viewers cannot hold accurately.
            // Whole-metre offsets keep the model near zero and are easy to add back.
            double OriginEasting = Math.Floor(Grid.MinX + (Grid.Width * Grid.GridSizeM / HALF_DIVISOR));
            double OriginNorthing = Math.Floor(Grid.MinY + (Grid.Height * Grid.GridSizeM / HALF_DIVISOR));
            double OriginElevation = Math.Floor(LowestElevation(Grid));

            StringBuilder Vertices = new StringBuilder();
            StringBuilder Faces = new StringBuilder();
            int[,] VertexNumbers = new int[Grid.Height, Grid.Width];
            int VertexCount = 0;

            // Returns the vertex number for a cell and writes the vertex the first time it is used.
            int VertexFor
                (
                (int Row, int Col) Cell
                )
            {
                if (VertexNumbers[Cell.Row, Cell.Col] == 0)
                {
                    // OBJ has no up axis. Most viewers assume Y is up, which puts north on negative Z.
                    double X = Grid.CellCenterXy(Cell.Col, Cell.Row).X - OriginEasting;
                    double Y = Grid.Existing[Cell.Row, Cell.Col] - OriginElevation;
                    double Z = OriginNorthing - Grid.CellCenterXy(Cell.Col, Cell.Row).Y;
                    Vertices.Append("v ").Append(Format(X)).Append(' ').Append(Format(Y)).Append(' ').Append(Format(Z)).Append('\n');
                    VertexNumbers[Cell.Row, Cell.Col] = ++VertexCount;
                }

                return VertexNumbers[Cell.Row, Cell.Col];
            }

            List<(int Row, int Col)> Corners = new List<(int Row, int Col)>(CORNERS_PER_SQUARE);
            for (int Row = 0; Row < Grid.Height - 1; Row++)
            {
                for (int Col = 0; Col < Grid.Width - 1; Col++)
                {
                    // Counter-clockwise seen from above, so faces point up.
                    Corners.Clear();
                    AddIfOnSurface(Grid, Row, Col, Corners);
                    AddIfOnSurface(Grid, Row, Col + 1, Corners);
                    AddIfOnSurface(Grid, Row + 1, Col + 1, Corners);
                    AddIfOnSurface(Grid, Row + 1, Col, Corners);

                    // Three corners along the field edge still make one triangle.
                    for (int Corner = 2; Corner < Corners.Count; Corner++)
                    {
                        Faces.Append("f ")
                            .Append(VertexFor(Corners[0])).Append(' ')
                            .Append(VertexFor(Corners[Corner - 1])).Append(' ')
                            .Append(VertexFor(Corners[Corner])).Append('\n');
                    }
                }
            }

            if (Faces.Length == 0)
                throw new InvalidOperationException("The haul surface has no elevations to export.");

            string Hemisphere = Grid.IsNorthern ? "N" : "S";
            StringBuilder Model = new StringBuilder(Vertices.Length + Faces.Length);
            Model.Append("# AgGrade Designer haul surface\n");
            Model.Append("# Units: metres, no vertical exaggeration\n");
            Model.Append("# Axes: X = east, Y = up, Z = south\n");
            Model.Append(CultureInfo.InvariantCulture, $"# Origin: UTM zone {Grid.Zone}{Hemisphere}, easting {OriginEasting:F0}, northing {OriginNorthing:F0}, elevation {OriginElevation:F0}\n");
            Model.Append("o ").Append(OBJECT_NAME).Append('\n');
            Model.Append(Vertices);
            Model.Append(Faces);
            return Model.ToString();
        }

        /// <summary>
        /// Adds a cell to the corner list when it has an elevation.
        /// </summary>
        /// <param name="Grid">Haul grid.</param>
        /// <param name="Row">Row.</param>
        /// <param name="Col">Column.</param>
        /// <param name="Corners">Corners found so far for this square.</param>
        static private void AddIfOnSurface
            (
            HaulGrid Grid,
            int Row,
            int Col,
            List<(int Row, int Col)> Corners
            )
        {
            if (HaulSurfaceExport.IsOnSurface(Grid, Row, Col))
                Corners.Add((Row, Col));
        }

        /// <summary>
        /// Finds the lowest elevation on the surface.
        /// </summary>
        /// <param name="Grid">Haul grid.</param>
        /// <returns>Lowest elevation in metres, or zero when the grid is empty.</returns>
        static private double LowestElevation
            (
            HaulGrid Grid
            )
        {
            double Lowest = double.PositiveInfinity;
            for (int Row = 0; Row < Grid.Height; Row++)
            {
                for (int Col = 0; Col < Grid.Width; Col++)
                {
                    if (HaulSurfaceExport.IsOnSurface(Grid, Row, Col))
                        Lowest = Math.Min(Lowest, Grid.Existing[Row, Col]);
                }
            }

            return double.IsFinite(Lowest) ? Lowest : 0.0;
        }

        /// <summary>
        /// Formats a coordinate with a decimal point in every locale.
        /// </summary>
        /// <param name="Value">Coordinate in metres.</param>
        /// <returns>Formatted coordinate.</returns>
        static private string Format
            (
            double Value
            )
        {
            return Value.ToString(COORDINATE_FORMAT, CultureInfo.InvariantCulture);
        }
    }
}
