using System.Globalization;
using System.IO.Compression;
using System.Text;

using AgGradeDesigner.Core.Export.CutSheet;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Export.Generic
{
    /// <summary>
    /// Writes a zip of open formats that others can load, or convert for a machine Designer does not support:
    /// LandXML surfaces, a CSV of points, GeoJSON features and haul routes, and explanations for people and for AI agents.
    /// </summary>
    static public class GenericExporter
    {
        /// <summary>File extension including the leading dot.</summary>
        public const string FILE_EXTENSION = ".zip";

        /// <summary>Version of the file layout. Raise it when a column or property changes meaning or goes away.</summary>
        public const int FORMAT_VERSION = 1;

        /// <summary>Error when the haul plan belongs to another version of the design.</summary>
        public const string ERROR_HAUL_NOT_CURRENT =
            "The haul plan was made for a different design. Generate the haul again, or export without the haul routes.";

        /// <summary>Error when the haul plan crosses an exclusion.</summary>
        public const string ERROR_HAUL_ENTERS_EXCLUSION =
            "The haul plan drives through an exclusion. Generate the haul again, or export without the haul routes.";

        /// <summary>Note when the roads and pads could not be built into the design.</summary>
        public const string NOTE_NO_FEATURES =
            "The roads and well pads could not be built into the design surface, so it does not include them.";

        /// <summary>End of the suggested file name.</summary>
        private const string NAME_SUFFIX = " export";

        /// <summary>EPSG code of WGS-84 / UTM zone 0 north. The zone number is added.</summary>
        private const int EPSG_UTM_NORTH = 32600;

        /// <summary>EPSG code of WGS-84 / UTM zone 0 south. The zone number is added.</summary>
        private const int EPSG_UTM_SOUTH = 32700;

        /// <summary>Middle of a cell as a share of its size.</summary>
        private const double CELL_MIDDLE = 0.5;

        /// <summary>Largest height difference that still counts as the same design, in metres.</summary>
        private const double SAME_HEIGHT_M = 0.03;

        /// <summary>Share of the field where the haul plan has to match the design.</summary>
        private const double MATCHING_SHARE = 0.98;

        /// <summary>
        /// Suggests a file name.
        /// </summary>
        /// <param name="Project">Project to export.</param>
        /// <returns>File name with its extension.</returns>
        static public string SuggestFileName
            (
            ProjectDocument Project
            )
        {
            return Project.DisplayName + NAME_SUFFIX + FILE_EXTENSION;
        }

        /// <summary>
        /// Writes the export.
        /// </summary>
        /// <param name="FilePath">Zip file to write. An existing one is only replaced when the export succeeds.</param>
        /// <param name="Project">Project with a design.</param>
        /// <param name="Options">Choices made by the user.</param>
        /// <param name="Date">Date and time to put in the files.</param>
        /// <returns>Notes for the user, empty when there is nothing to say.</returns>
        /// <exception cref="InvalidOperationException">There is no design, or the haul routes do not suit it.</exception>
        static public IReadOnlyList<string> Export
            (
            string FilePath,
            ProjectDocument Project,
            GenericExportOptions Options,
            DateTime Date
            )
        {
            if (!Project.HasDesign)
                throw new InvalidOperationException("Create a design before exporting it.");

            CutSheetSurface Ground = CutSheetPdfExporter.FindGround(Project);
            HaulData? Haul = Options.IncludeHaulRoutes && Project.HasHaulData ? Project.HaulData : null;
            if (Haul != null)
                CheckHaul(Haul, Ground);

            List<string> Notes = new List<string>();
            if (!Ground.IncludesFeatures && CutSheetPdfExporter.HasFeaturesInField(Project))
                Notes.Add(NOTE_NO_FEATURES);

            // Nothing is designed inside an exclusion, so the design is open there. The existing ground is not.
            bool[,] Designed = (bool[,])Ground.Drawn.Clone();
            for (int Row = 0; Ground.Exclusions.Rings.Count > 0 && Row < Ground.Rows; Row++)
            {
                for (int Col = 0; Col < Ground.Cols; Col++)
                    Designed[Row, Col] &= !Ground.IsObstructed(Col, Row);
            }

            double ToleranceM = Options.SurfaceToleranceFt * FieldConstants.METERS_PER_FOOT;
            int Stride = Math.Max(1, (int)Math.Round(Options.PointSpacingFt * FieldConstants.METERS_PER_FOOT / Ground.CellM));
            string TempPath = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (FileStream Output = new FileStream(TempPath, FileMode.CreateNew))
                using (ZipArchive Zip = new ZipArchive(Output, ZipArchiveMode.Create))
                {
                    TerrainMesh Design = AddSurface(Zip, "design.xml", "Design", Project, Ground, Ground.Proposed, Designed, ToleranceM, Date);
                    TerrainMesh Existing = AddSurface(Zip, "existing.xml", "Existing ground", Project, Ground, Ground.Existing, Ground.Drawn, ToleranceM, Date);
                    int PointRows = 0;
                    AddEntry(Zip, "points.csv", Stream => PointRows = WritePoints(Stream, Ground, Designed, Stride));
                    AddEntry(Zip, "features.geojson", Stream => WriteFeatures(Stream, Project));
                    IReadOnlyList<HaulRouteSegment>? Segments = Haul == null ? null : HaulRouteSegment.FromPlan(Haul);
                    if (Haul != null && Segments != null)
                        AddEntry(Zip, "haul-routes.geojson", Stream => WriteHaulRoutes(Stream, Segments, Haul.Payload.BladeWidthM));

                    AddEntry(Zip, "readme.txt", Stream =>
                    {
                        using StreamWriter Writer = new StreamWriter(Stream, new UTF8Encoding(false)) { NewLine = "\r\n" };
                        foreach (string Line in GenericExportReadme.Build(Project, Ground, Options, Stride * Ground.CellM, Haul != null, Notes, Date))
                            Writer.WriteLine(Line);
                    });
                    AddEntry(Zip, GenericExportAgentGuide.FILE_NAME, Stream =>
                    {
                        GenericExportAgentGuide.Contents Written = new GenericExportAgentGuide.Contents(Design, Existing, PointRows, Stride * Ground.CellM, Segments);
                        Stream.Write(Encoding.UTF8.GetBytes(GenericExportAgentGuide.Build(Project, Ground, Options, Written, Notes, Date)));
                    });
                }

                File.Move(TempPath, FilePath, true);
            }
            finally
            {
                if (File.Exists(TempPath))
                    File.Delete(TempPath);
            }

            return Notes;
        }

        /// <summary>
        /// Gives the EPSG code of the UTM zone the surfaces are in.
        /// </summary>
        /// <param name="Ground">Grid.</param>
        /// <returns>EPSG code.</returns>
        static internal int EpsgCode
            (
            CutSheetSurface Ground
            )
        {
            return (Ground.IsNorthern ? EPSG_UTM_NORTH : EPSG_UTM_SOUTH) + Ground.Zone;
        }

        /// <summary>
        /// Names the UTM zone the surfaces are in.
        /// </summary>
        /// <param name="Ground">Grid.</param>
        /// <returns>A name such as "WGS 84 / UTM zone 15N".</returns>
        static internal string CoordinateSystemName
            (
            CutSheetSurface Ground
            )
        {
            return string.Create(CultureInfo.InvariantCulture, $"WGS 84 / UTM zone {Ground.Zone}{(Ground.IsNorthern ? "N" : "S")}");
        }

        /// <summary>
        /// Finds the middle of a cell.
        /// </summary>
        /// <param name="Ground">Grid.</param>
        /// <param name="Col">Column.</param>
        /// <param name="Row">Row.</param>
        /// <returns>UTM easting and northing in metres.</returns>
        static internal (double EastingM, double NorthingM) CellMiddle
            (
            CutSheetSurface Ground,
            int Col,
            int Row
            )
        {
            return (Ground.MinX + ((Col + CELL_MIDDLE) * Ground.CellM), Ground.MinY + ((Row + CELL_MIDDLE) * Ground.CellM));
        }

        /// <summary>
        /// Refuses haul routes that do not lead to the exported design. Editing the design keeps the old plan.
        /// </summary>
        /// <param name="Haul">Haul plan.</param>
        /// <param name="Ground">Ground to export.</param>
        static private void CheckHaul
            (
            HaulData Haul,
            CutSheetSurface Ground
            )
        {
            if (Haul.Payload.GuidancePoints.Any(Point => Ground.Exclusions.Contains(Point.X, Point.Y)))
                throw new InvalidOperationException(ERROR_HAUL_ENTERS_EXCLUSION);

            HaulGrid Grid = Haul.Grid;
            int Checked = 0;
            int Matching = 0;
            for (int Row = 0; Row < Grid.Height; Row++)
            {
                for (int Col = 0; Col < Grid.Width; Col++)
                {
                    (double X, double Y) = Grid.CellCenterXy(Col, Row);
                    if (!Grid.Valid[Row, Col] || Ground.Exclusions.Contains(X, Y))
                        continue;

                    Checked++;
                    if (Ground.TrySampleUtm(X, Y, out _, out double ProposedM) && Math.Abs(Grid.Target[Row, Col] - ProposedM) <= SAME_HEIGHT_M)
                        Matching++;
                }
            }

            if (Matching < Checked * MATCHING_SHARE)
                throw new InvalidOperationException(ERROR_HAUL_NOT_CURRENT);
        }

        /// <summary>
        /// Adds a file to the zip.
        /// </summary>
        /// <param name="Zip">Zip.</param>
        /// <param name="Name">File name.</param>
        /// <param name="Write">Writes the contents.</param>
        static private void AddEntry
            (
            ZipArchive Zip,
            string Name,
            Action<Stream> Write
            )
        {
            using Stream Output = Zip.CreateEntry(Name).Open();
            Write(Output);
        }

        /// <summary>
        /// Adds a LandXML surface to the zip.
        /// </summary>
        /// <param name="Zip">Zip.</param>
        /// <param name="FileName">File name.</param>
        /// <param name="SurfaceName">Name of the surface.</param>
        /// <param name="Project">Project.</param>
        /// <param name="Ground">Grid.</param>
        /// <param name="Heights">Heights in metres, by row and column.</param>
        /// <param name="Cells">Cells to cover.</param>
        /// <param name="ToleranceM">Largest height error allowed in metres.</param>
        /// <param name="Date">Date and time to put in the file.</param>
        /// <returns>Triangles that were written.</returns>
        static private TerrainMesh AddSurface
            (
            ZipArchive Zip,
            string FileName,
            string SurfaceName,
            ProjectDocument Project,
            CutSheetSurface Ground,
            double[,] Heights,
            bool[,] Cells,
            double ToleranceM,
            DateTime Date
            )
        {
            TerrainMesh Mesh = TerrainMesh.Build(Heights, Cells, ToleranceM);
            if (Mesh.Triangles.Count == 0)
                throw new InvalidOperationException("The design has no ground to export.");

            AddEntry(Zip, FileName, Stream => LandXmlSurfaceWriter.Write(Stream, SurfaceName, Project.DisplayName, Ground, Heights, Mesh, Date));
            return Mesh;
        }

        /// <summary>
        /// Writes the heights at evenly spaced points.
        /// </summary>
        /// <param name="Output">Stream.</param>
        /// <param name="Ground">Grid.</param>
        /// <param name="Cells">Cells with a design.</param>
        /// <param name="Stride">Cells from one point to the next.</param>
        /// <returns>Rows written, without the header.</returns>
        static private int WritePoints
            (
            Stream Output,
            CutSheetSurface Ground,
            bool[,] Cells,
            int Stride
            )
        {
            int Rows = 0;
            using StreamWriter Writer = new StreamWriter(Output, new UTF8Encoding(false)) { NewLine = "\r\n" };
            Writer.WriteLine("latitude,longitude,easting_m,northing_m,existing_elev_m,design_elev_m,cut_fill_m,existing_elev_ft,design_elev_ft,cut_fill_ft");
            for (int Row = Stride / 2; Row < Ground.Rows; Row += Stride)
            {
                for (int Col = Stride / 2; Col < Ground.Cols; Col += Stride)
                {
                    if (!Cells[Row, Col])
                        continue;

                    (double EastingM, double NorthingM) = CellMiddle(Ground, Col, Row);
                    UTM.ToLatLon(Ground.Zone, Ground.IsNorthern, EastingM, NorthingM, out double Lat, out double Lon);
                    double ExistingM = Ground.Existing[Row, Col];
                    double DesignM = Ground.Proposed[Row, Col];
                    Writer.WriteLine(string.Create(
                        CultureInfo.InvariantCulture,
                        $"{Lat:0.000000000},{Lon:0.000000000},{EastingM:0.000},{NorthingM:0.000},{ExistingM:0.0000},{DesignM:0.0000},{DesignM - ExistingM:0.0000},{ToFeet(ExistingM):0.000},{ToFeet(DesignM):0.000},{ToFeet(DesignM - ExistingM):0.000}"));
                    Rows++;
                }
            }

            return Rows;
        }

        /// <summary>
        /// Writes the field edge and everything drawn on the map.
        /// </summary>
        /// <param name="Output">Stream.</param>
        /// <param name="Project">Project.</param>
        static private void WriteFeatures
            (
            Stream Output,
            ProjectDocument Project
            )
        {
            using GeoJsonWriter Json = new GeoJsonWriter(Output, "features");
            List<(double Lat, double Lon)>? Boundary = FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid);
            if (Boundary != null && Boundary.Count >= GeoConstants.MIN_POLYGON_VERTICES)
            {
                bool IsSurveyed = Project.Survey != null && Project.Survey.BoundaryPoints.Count >= GeoConstants.MIN_POLYGON_VERTICES;
                Json.WritePolygon(Boundary, ("kind", "boundary"), ("name", Project.DisplayName), ("surveyed", IsSurveyed));
            }

            foreach (Benchmark Mark in Project.Survey?.Benchmarks ?? Enumerable.Empty<Benchmark>())
            {
                Json.WritePoint(
                    (Mark.Location.Latitude, Mark.Location.Longitude),
                    ("kind", "benchmark"),
                    ("name", Mark.Name),
                    ("elev_m", Mark.Elevation),
                    ("elev_ft", ToFeet(Mark.Elevation)));
            }

            foreach (ExclusionFeature Exclusion in Project.Features.Exclusions.Where(Area => Area.Vertices.Count >= FieldFeatureSet.MIN_EXCLUSION_VERTICES))
                Json.WritePolygon(Places(Exclusion.Vertices), ("kind", "exclusion"), ("name", Exclusion.Name), ("outside_field", Exclusion.IsIgnored));

            foreach (RoadFeature Road in Project.Features.Roads.Where(Road => Road.Vertices.Count >= FieldFeatureSet.MIN_ROAD_VERTICES))
            {
                Json.WriteLine(
                    Places(Road.Vertices),
                    ("kind", "road"),
                    ("name", Road.Name),
                    ("bed_width_ft", ToFeet(Road.BedWidthM)),
                    ("height_ft", ToFeet(Road.HeightM)),
                    ("side_slope_run", Road.SideSlope));
            }

            foreach (WellFeature Well in Project.Features.Wells)
                Json.WritePoint((Well.Latitude, Well.Longitude), ("kind", "well_pad"), ("name", Well.Id), ("diameter_ft", ToFeet(Well.PadDiameterM)));

            foreach (ReferencePointFeature Point in Project.Features.ReferencePoints)
                Json.WritePoint((Point.Latitude, Point.Longitude), ("kind", "reference_point"), ("name", Point.Name));

            if (Project.DesignParameters?.Ridge is DesignRidge Ridge)
            {
                Json.WriteLine(
                    new[] { (Ridge.Ends.StartLatitude, Ridge.Ends.StartLongitude), (Ridge.Ends.EndLatitude, Ridge.Ends.EndLongitude) },
                    ("kind", "ridge"),
                    ("width_ft", ToFeet(Ridge.WidthM)),
                    ("pipeline_no_cuts", Ridge.IsPipeline));
            }
        }

        /// <summary>
        /// Writes the haul routes.
        /// </summary>
        /// <param name="Output">Stream.</param>
        /// <param name="Segments">Segments in driving order.</param>
        /// <param name="BladeWidthM">Blade width in metres.</param>
        static private void WriteHaulRoutes
            (
            Stream Output,
            IReadOnlyList<HaulRouteSegment> Segments,
            double BladeWidthM
            )
        {
            using GeoJsonWriter Json = new GeoJsonWriter(Output, "haul-routes");
            foreach (HaulRouteSegment Segment in Segments)
            {
                List<double> BladeFt = Segment.BladeM.Select(ToFeet).ToList();
                Json.WriteLine(
                    Segment.Points.Select(Point => (Point.Lat, Point.Lon)),
                    ("trip", Segment.Trip),
                    ("segment", Segment.Number),
                    ("activity", Segment.Activity),
                    ("volume_cy", Segment.MovesDirt ? Segment.VolumeBcy : null),
                    ("load_cy", Segment.LoadBcy),
                    ("blade_width_ft", Segment.MovesDirt ? ToFeet(BladeWidthM) : null),
                    ("start_elev_ft", Segment.MovesDirt ? BladeFt[0] : null),
                    ("end_elev_ft", Segment.MovesDirt ? BladeFt[BladeFt.Count - 1] : null),
                    ("blade_elev_ft", Segment.MovesDirt ? BladeFt : null));
            }
        }

        /// <summary>
        /// Reads the positions of a feature's corners.
        /// </summary>
        /// <param name="Vertices">Corners.</param>
        /// <returns>Positions in degrees.</returns>
        static private IEnumerable<(double Lat, double Lon)> Places
            (
            IReadOnlyList<FeatureVertex> Vertices
            )
        {
            return Vertices.Select(Vertex => (Vertex.Latitude, Vertex.Longitude));
        }

        /// <summary>
        /// Converts to international feet.
        /// </summary>
        /// <param name="Metres">Length in metres.</param>
        /// <returns>Length in feet.</returns>
        static private double ToFeet
            (
            double Metres
            )
        {
            return Metres / FieldConstants.METERS_PER_FOOT;
        }
    }
}
