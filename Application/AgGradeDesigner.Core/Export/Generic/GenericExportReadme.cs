using System.Globalization;

using AgGradeDesigner.Core.Export.CutSheet;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Export.Generic
{
    /// <summary>
    /// Explains the files of a generic export to whoever converts them.
    /// </summary>
    static internal class GenericExportReadme
    {
        /// <summary>
        /// Writes the text.
        /// </summary>
        /// <param name="Project">Exported project.</param>
        /// <param name="Ground">Exported ground.</param>
        /// <param name="Options">Choices made by the user.</param>
        /// <param name="SpacingM">Distance between the points in metres, after rounding to whole cells.</param>
        /// <param name="HasHaulRoutes">Whether the haul routes are in the export.</param>
        /// <param name="Notes">Anything the user was told about this export.</param>
        /// <param name="Date">Date and time of the export.</param>
        /// <returns>Lines of text.</returns>
        static internal IEnumerable<string> Build
            (
            ProjectDocument Project,
            CutSheetSurface Ground,
            GenericExportOptions Options,
            double SpacingM,
            bool HasHaulRoutes,
            IReadOnlyList<string> Notes,
            DateTime Date
            )
        {
            List<string> Lines = new List<string>
            {
                Project.DisplayName,
                Text($"Exported by {ProjectDocument.APPLICATION_NAME} on {Date:yyyy-MM-dd HH:mm}"),
                Text($"format_version {GenericExporter.FORMAT_VERSION}"),
                "",
                "These files are meant to be converted for other systems. They have not been",
                "tested in any other manufacturer's machine. Check a converted design against",
                "a benchmark and known points before moving dirt with it.",
                $"If an AI agent does the conversion, have it read {GenericExportAgentGuide.FILE_NAME} first.",
                ""
            };
            foreach (string Note in Notes)
                Lines.AddRange(new[] { "NOTE: " + Note, "" });

            Lines.AddRange(new[]
            {
                "COORDINATES",
                Text($"  Eastings and northings: {GenericExporter.CoordinateSystemName(Ground)}, EPSG:{GenericExporter.EpsgCode(Ground)}, in metres."),
                "  Latitudes and longitudes: decimal degrees, as surveyed. Designer treats them",
                "  as WGS 84. If the RTK base used another datum, such as NAD 83, they are in that.",
                "  Elevations: the same reference as the survey, not converted. Designer does not",
                "  know whether that is ellipsoid height, sea level, or a local benchmark.",
                "  Feet are international feet (0.3048 m exactly). Cubic yards are bank yards.",
                "",
                "design.xml, existing.xml    LandXML 1.2 surfaces, in metres",
                "  Points are in LandXML order: northing, easting, elevation.",
                Text($"  Each surface is within {Options.SurfaceToleranceFt} ft of Designer's {Ground.CellM / FieldConstants.METERS_PER_FOOT:0.##} ft grid."),
                "  The edge is up to one grid cell inside the field boundary.",
                "  The design is open inside exclusions, because nothing is graded there.",
                Ground.IncludesFeatures ? "  The design includes the roads and well pads." : "  The design has no roads or well pads in it.",
                "",
                "points.csv    heights on an even grid",
                Text($"  One row every {SpacingM / FieldConstants.METERS_PER_FOOT:0.##} ft. Exclusions are left out."),
                "  cut_fill is design minus existing: positive is fill, negative is cut.",
                "",
                "features.geojson    longitude, latitude; \"kind\" tells what each one is",
                "  boundary          surveyed: false when worked out from the survey points",
                "  benchmark         elev_m, elev_ft",
                "  exclusion         keep the machine out; outside_field: true when it is not part of the field",
                "  road              centreline; bed_width_ft, height_ft, side_slope_run (run for a rise of 1)",
                "  well_pad          centre; diameter_ft",
                "  reference_point   name only",
                "  ridge             centreline; width_ft, pipeline_no_cuts"
            });
            if (HasHaulRoutes)
            {
                Lines.AddRange(new[]
                {
                    "",
                    "haul-routes.geojson    longitude, latitude; one line for each segment",
                    "  Drive in order of trip, then segment. Each line runs in the driving direction.",
                    "  trip, segment     both count from 1",
                    "  activity          return, cut, haul, fill, grade (blade down, smoothing), or move (blade up)",
                    "  volume_cy         dirt cut or filled on the segment, in bank yards",
                    "  load_cy           dirt in the bowl at the end of the segment, in bank yards",
                    "  blade_width_ft    width of the cut or fill",
                    "  blade_elev_ft     cutting edge elevation at each point of the line, at the middle of the blade",
                    "  start_elev_ft, end_elev_ft    the first and last of those",
                    "  Volume, blade width and elevations are only given for cut and fill.",
                    "  WARNING: blade elevations assume every earlier trip is finished. They are not",
                    "  the final grade. Do not skip or reorder trips and still use them.",
                    "  Landplane passes are not included."
                });
            }

            return Lines;
        }

        /// <summary>
        /// Formats numbers and dates the same on every computer.
        /// </summary>
        /// <param name="Line">Line with values in it.</param>
        /// <returns>Text.</returns>
        static private string Text
            (
            FormattableString Line
            )
        {
            return Line.ToString(CultureInfo.InvariantCulture);
        }
    }
}
