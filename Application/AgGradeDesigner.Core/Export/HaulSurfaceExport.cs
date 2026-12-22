using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Export
{
    /// <summary>
    /// Finds the surface the haul display shows and names its export files.
    /// Shared by the OBJ and GeoTIFF exporters so both write the same surface.
    /// </summary>
    static public class HaulSurfaceExport
    {
        /// <summary>Suggested base file name when the project has not been saved.</summary>
        private const string DEFAULT_BASE_NAME = "field";

        /// <summary>Largest exported cell size in metres, which is two feet like the design grid.</summary>
        private const double MAX_SPACING_M = 0.6096;

        /// <summary>Most cells in an export, which keeps an OBJ file under about 100 MB.</summary>
        private const int MAX_CELLS = 1_000_000;

        /// <summary>Display name of a project that has not been saved.</summary>
        private const string UNTITLED_PROJECT_NAME = "Untitled";

        /// <summary>
        /// Builds a file name from the project name and the route position on the slider.
        /// </summary>
        /// <param name="Project">Active project document.</param>
        /// <param name="RouteScrubIndex">Zero-based route slider position.</param>
        /// <param name="Extension">File extension including the leading dot.</param>
        /// <returns>Suggested file name.</returns>
        static public string SuggestFileName
            (
            ProjectDocument Project,
            int RouteScrubIndex,
            string Extension
            )
        {
            string BaseName = Project.DisplayName;
            if (string.IsNullOrWhiteSpace(BaseName) ||
                string.Equals(BaseName, UNTITLED_PROJECT_NAME, StringComparison.OrdinalIgnoreCase))
            {
                BaseName = DEFAULT_BASE_NAME;
            }

            // The slider label counts from one, so the file name does too.
            return $"{BaseName} route {RouteScrubIndex + 1}{Extension}";
        }

        /// <summary>
        /// Ensures a path ends with the export's extension.
        /// </summary>
        /// <param name="FilePath">User-selected path.</param>
        /// <param name="Extension">File extension including the leading dot.</param>
        /// <returns>Path with the correct extension.</returns>
        static public string EnsureExtension
            (
            string FilePath,
            string Extension
            )
        {
            return FilePath.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)
                ? FilePath
                : FilePath + Extension;
        }

        /// <summary>
        /// Returns the ground after every route before the slider position, including finished roads and pads.
        /// It comes from the grid behind the haul 2D and 3D views, sampled finely enough to keep road shapes.
        /// </summary>
        /// <param name="Project">Project that holds the haul plan.</param>
        /// <param name="RouteScrubIndex">Zero-based route slider position.</param>
        /// <returns>Grid holding the surface in its existing elevations.</returns>
        /// <exception cref="InvalidOperationException">The project has no haul plan.</exception>
        static internal HaulBuilder.Grid ResolveDisplayedGrid
            (
            ProjectDocument Project,
            int RouteScrubIndex
            )
        {
            HaulData? Data = Project.HaulData;
            if (Data == null || !Data.IsValid)
                throw new InvalidOperationException("Generate a haul plan before exporting the haul surface.");

            return HaulSurfaceBuilder.BuildFineSurface(Data, Project, RouteScrubIndex, MAX_SPACING_M, MAX_CELLS);
        }

        /// <summary>
        /// Returns whether a cell is in the field and has an elevation.
        /// </summary>
        /// <param name="Grid">Haul grid.</param>
        /// <param name="Row">Row.</param>
        /// <param name="Col">Column.</param>
        /// <returns>True when the cell belongs to the surface.</returns>
        static internal bool IsOnSurface
            (
            HaulBuilder.Grid Grid,
            int Row,
            int Col
            )
        {
            return Grid.Valid[Row, Col] && double.IsFinite(Grid.Existing[Row, Col]);
        }
    }
}
