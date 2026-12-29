using System.Globalization;

using AgGradeDesigner.Core.Export.CutSheet;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Export.Generic
{
    /// <summary>
    /// Explains a generic export to an AI agent that has to read or convert it.
    /// It states exact formats, and counts that show whether everything was read.
    /// </summary>
    static internal class GenericExportAgentGuide
    {
        /// <summary>File name. Coding agents look for this one.</summary>
        internal const string FILE_NAME = "AGENTS.md";

        /// <summary>
        /// What was written, for the reader to check against.
        /// </summary>
        /// <param name="Design">Triangles of the design.</param>
        /// <param name="Existing">Triangles of the existing ground.</param>
        /// <param name="PointRows">Rows in points.csv, without the header.</param>
        /// <param name="SpacingM">Distance between those points in metres.</param>
        /// <param name="Segments">Haul segments, or null when the routes are left out.</param>
        internal sealed record Contents(
            TerrainMesh Design,
            TerrainMesh Existing,
            int PointRows,
            double SpacingM,
            IReadOnlyList<HaulRouteSegment>? Segments);

        /// <summary>
        /// Writes the guide.
        /// </summary>
        /// <param name="Project">Exported project.</param>
        /// <param name="Ground">Exported ground.</param>
        /// <param name="Options">Choices made by the user.</param>
        /// <param name="Written">What is in the other files.</param>
        /// <param name="Notes">Anything the user was told about this export.</param>
        /// <param name="Date">Date and time of the export.</param>
        /// <returns>Markdown.</returns>
        static internal string Build
            (
            ProjectDocument Project,
            CutSheetSurface Ground,
            GenericExportOptions Options,
            Contents Written,
            IReadOnlyList<string> Notes,
            DateTime Date
            )
        {
            string Zone = GenericExporter.CoordinateSystemName(Ground);
            int Epsg = GenericExporter.EpsgCode(Ground);
            double CellFt = Ground.CellM / FieldConstants.METERS_PER_FOOT;
            double SpacingFt = Written.SpacingM / FieldConstants.METERS_PER_FOOT;
            string FeatureState = Ground.IncludesFeatures ? "are built into" : "are not built into";
            string NoteLines = string.Concat(Notes.Select(Note => $"- Note from the export: {Note}\n"));
            string RouteRow = Written.Segments == null
                ? "| `haul-routes.geojson` | Not in this export |"
                : "| `haul-routes.geojson` | Scraper haul routes in driving order, GeoJSON |";

            string Guide = string.Create(CultureInfo.InvariantCulture, $$"""
                # AgGrade Designer generic export: guide for AI agents

                This folder describes one farm field that is to be land leveled: the ground as surveyed, the ground as
                designed, the features on the field and, optionally, the scraper haul routes. It is meant to be converted
                to other formats, such as those of in-cab machine control systems.

                ## This export

                - `format_version`: {{GenericExporter.FORMAT_VERSION}}
                - Exported: {{Date:yyyy-MM-dd HH:mm}} (local time)
                - Projected coordinates: {{Zone}}, `EPSG:{{Epsg}}`, metres
                - Grid behind the surfaces: {{CellFt:0.##}} ft cells
                - Surface tolerance: {{Options.SurfaceToleranceFt}} ft
                - Point spacing in `points.csv`: {{SpacingFt:0.##}} ft
                - Roads and well pads {{FeatureState}} the design
                {{NoteLines}}
                ## Files

                | File | Contents |
                |---|---|
                | `design.xml` | Design surface, LandXML 1.2 TIN |
                | `existing.xml` | Surveyed ground, LandXML 1.2 TIN |
                | `points.csv` | Both surfaces sampled on an even grid |
                | `features.geojson` | Boundary, benchmarks, exclusions, roads, wells, ridge |
                {{RouteRow}}
                | `readme.txt` | The same information for people, in brief |

                Use `design.xml` as the authority for the design. `points.csv` is a coarser sample of the same surface and
                can miss narrow roads and ridges. Use it when the target format wants points.

                ## Rules that apply to every file

                - Text is UTF-8. Numbers use a decimal point and no thousands separator.
                - Units are in the field names: `_m` metres, `_ft` international feet (exactly 0.3048 m), `_cy` bank cubic
                  yards. The LandXML files are in metres.
                - Coordinate order differs between the files:

                | File | Order |
                |---|---|
                | LandXML `<P>` | northing, easting, elevation |
                | GeoJSON `coordinates` | longitude, latitude |
                | `points.csv` | named columns: latitude, longitude, easting, northing |

                - Latitude and longitude are treated as WGS 84. They are as surveyed, so if the RTK base used another datum
                  (such as NAD 83) they are in that datum. The files do not record which.
                - The vertical reference is unknown. Elevations are as surveyed and may be ellipsoid heights, orthometric
                  heights, or relative to a local benchmark. Do not apply a geoid model or a datum shift unless the user
                  says which reference was used.

                ## design.xml and existing.xml

                Each file holds one surface. The XML namespace is `{{LandXmlSurfaceWriter.NAMESPACE}}`, so element
                lookups have to be namespace-aware.

                ```xml
                <Surface name="Design">
                  <Definition surfType="TIN">
                    <Pnts>
                      <P id="1">northing easting elevation</P>
                    </Pnts>
                    <Faces>
                      <F>1 2 3</F>
                    </Faces>
                  </Definition>
                </Surface>
                ```

                - The surfaces are named `Design` and `Existing ground`.
                - `<F>` holds three point ids, counterclockwise from above. Ids start at 1.
                - Triangle sizes vary: large where the ground is even, small where it is not. There are no cracks.
                - The TIN has holes and an irregular edge. Keep them. Do not triangulate the points again, because that
                  would bridge the holes.
                - The design is open inside every exclusion, because nothing is graded there. The existing ground is only
                  open inside exclusions with `outside_field` true.
                - The edge is up to one grid cell inside the field boundary.
                - The two surfaces have different points. To get cut or fill, sample both at the same place.

                ## points.csv

                Comma separated, one header row, CRLF line ends, no quoting. Rows run west to east, then south to north.
                Places outside the field or inside an exclusion have no row.

                | Column | Meaning |
                |---|---|
                | `latitude`, `longitude` | Decimal degrees |
                | `easting_m`, `northing_m` | `EPSG:{{Epsg}}` |
                | `existing_elev_m`, `existing_elev_ft` | Surveyed ground |
                | `design_elev_m`, `design_elev_ft` | Design |
                | `cut_fill_m`, `cut_fill_ft` | Design minus existing: positive is fill, negative is cut |

                Some systems use the opposite sign for cut and fill. Check the target format.

                ## features.geojson

                A FeatureCollection. The `kind` property tells what each feature is. Kinds that the field does not have are
                absent. `name` is given by the user and need not be unique.

                | `kind` | Geometry | Other properties |
                |---|---|---|
                | `boundary` | Polygon | `name`, `surveyed` (false: worked out from the survey points, so approximate) |
                | `benchmark` | Point | `name`, `elev_m`, `elev_ft` |
                | `exclusion` | Polygon | `name`, `outside_field` (true: not part of the field at all) |
                | `road` | LineString, centreline | `name`, `bed_width_ft`, `height_ft`, `side_slope_run` (horizontal run for a rise of 1) |
                | `well_pad` | Point, centre | `name`, `diameter_ft` |
                | `reference_point` | Point | `name` |
                | `ridge` | LineString, centreline | `width_ft`, `pipeline_no_cuts` (true: a buried pipeline, never cut here) |

                The machine must stay out of every exclusion. If the target format has avoidance zones, carry them over. If
                it does not, tell the user they were lost.

                """);

            if (Written.Segments != null)
            {
                Guide += """

                    ## haul-routes.geojson

                    A FeatureCollection of LineStrings. A trip digs one load and dumps it. A segment is a stretch of a trip in
                    which the machine does one thing.

                    | Property | Meaning |
                    |---|---|
                    | `trip` | Trip number, from 1 |
                    | `segment` | Segment number in the trip, from 1 |
                    | `activity` | See below |
                    | `volume_cy` | Dirt cut or filled on the segment. Only for `cut` and `fill` |
                    | `load_cy` | Dirt in the bowl at the end of the segment |
                    | `blade_width_ft` | Width of the cut or fill. Only for `cut` and `fill` |
                    | `blade_elev_ft` | Array: elevation of the cutting edge at each coordinate of the line, at the middle of the blade. Only for `cut` and `fill` |
                    | `start_elev_ft`, `end_elev_ft` | First and last of `blade_elev_ft` |

                    | `activity` | What the machine does |
                    |---|---|
                    | `return` | Drives empty to the next cut |
                    | `cut` | Digs, blade down |
                    | `haul` | Drives loaded |
                    | `fill` | Dumps and spreads |
                    | `grade` | Blade down, smoothing, without a volume |
                    | `move` | Blade up in the middle of the work |

                    - Sort by `trip`, then `segment`. The line's coordinates are in driving direction.
                    - Each segment starts where the one before it ended.
                    - Fill volumes are bank yards too, so cut and fill are equal in every trip.
                    - Blade elevations assume that every earlier trip is finished. They are working heights, not the final
                      grade. Never use them as a design surface, and do not reorder or drop trips and keep them.
                    - Landplane passes are not included.

                    """;
            }

            Guide += string.Create(CultureInfo.InvariantCulture, $"""

                ## Check your work

                These counts are from this export. A different count means something was not read:

                | Item | Count |
                |---|---|
                | `design.xml` points | {Written.Design.Vertices.Count} |
                | `design.xml` faces | {Written.Design.Triangles.Count} |
                | `existing.xml` points | {Written.Existing.Vertices.Count} |
                | `existing.xml` faces | {Written.Existing.Triangles.Count} |
                | `points.csv` rows without the header | {Written.PointRows} |

                """);
            if (Written.Segments != null)
            {
                Guide += string.Create(CultureInfo.InvariantCulture, $"""
                    | `haul-routes.geojson` trips | {Written.Segments.Select(Segment => Segment.Trip).Distinct().Count()} |
                    | `haul-routes.geojson` segments | {Written.Segments.Count} |

                    """);
            }

            Guide += string.Create(CultureInfo.InvariantCulture, $"""

                After converting:

                1. Sample `design.xml` at some rows of `points.csv`. It should agree with `design_elev_m` within
                   {Options.SurfaceToleranceFt} ft.
                2. Read the converted file back and compare it with `points.csv`: position, elevation, and the sign of cut
                   and fill. A mirrored field means northing and easting were swapped.
                3. Compare the converted benchmarks with `features.geojson`.
                4. Tell the user what could not be carried over, and any assumption you made about datum or units.

                Machines will move dirt from the result. These files have not been tested in any other manufacturer's
                machine, so tell the user to check the converted design against a benchmark and known points in the field
                before cutting. If the target format is not publicly documented, say so. Do not guess at it.
                """);
            return Guide.ReplaceLineEndings("\n") + "\n";
        }
    }
}
