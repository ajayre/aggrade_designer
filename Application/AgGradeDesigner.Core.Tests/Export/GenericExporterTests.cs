using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Export.Generic;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Tests.TestFixtures;

namespace AgGradeDesigner.Core.Tests.Export
{
    /// <summary>
    /// Checks the zip of open formats for other systems.
    /// </summary>
    public sealed class GenericExporterTests
    {
        /// <summary>West edge of the test field in metres.</summary>
        private const double WEST_M = 700000.0;

        /// <summary>South edge of the test field in metres.</summary>
        private const double SOUTH_M = 3900000.0;

        /// <summary>UTM zone of the test field.</summary>
        private const int ZONE = 15;

        /// <summary>Cells along the test field.</summary>
        private const int COLS = 60;

        /// <summary>Cells across the test field.</summary>
        private const int ROWS = 40;

        /// <summary>Haul load in bank cubic yards.</summary>
        private const double LOAD_BCY = 12.0;

        /// <summary>Depth of the test haul's cut and height of its fill in metres.</summary>
        private const double LIFT_M = 0.05;

        /// <summary>
        /// Verifies the triangles cover exactly the valid ground, share every inside edge, and stay within the tolerance.
        /// </summary>
        /// <param name="ToleranceM">Tolerance in metres.</param>
        [Theory]
        [InlineData(0.0)]
        [InlineData(0.02)]
        [InlineData(0.5)]
        public void Mesh_HasNoCracks_AndKeepsTolerance
            (
            double ToleranceM
            )
        {
            const int Rows = 45;
            const int Cols = 70;
            double[,] Heights = new double[Rows, Cols];
            bool[,] Valid = new bool[Rows, Cols];
            for (int Row = 0; Row < Rows; Row++)
            {
                for (int Col = 0; Col < Cols; Col++)
                {
                    bool IsHole = Row is > 15 and < 25 && Col is > 30 and < 45;
                    Valid[Row, Col] = !IsHole && Row + Col > 12;
                    // Open ground gets a height that would show up at once if it were used.
                    Heights[Row, Col] = Valid[Row, Col] ? (0.01 * Row) + (0.2 * Math.Sin(Col * 0.3)) + (Row == 30 ? 0.4 : 0.0) : -1000.0;
                }
            }

            TerrainMesh Mesh = TerrainMesh.Build(Heights, Valid, ToleranceM);

            Dictionary<(int, int), int> Edges = new Dictionary<(int, int), int>();
            double[,] Error = new double[Rows, Cols];
            bool[,] Covered = new bool[Rows, Cols];
            double Area = 0.0;
            foreach ((int A, int B, int C) in Mesh.Triangles)
            {
                foreach ((int From, int To) in new[] { (A, B), (B, C), (C, A) })
                    Edges[(From, To)] = Edges.GetValueOrDefault((From, To)) + 1;

                (int Col, int Row) P = Mesh.Vertices[A];
                (int Col, int Row) Q = Mesh.Vertices[B];
                (int Col, int Row) R = Mesh.Vertices[C];
                double Twice = ((Q.Col - P.Col) * (R.Row - P.Row)) - ((Q.Row - P.Row) * (R.Col - P.Col));
                Assert.True(Twice > 0.0);
                Area += Twice / 2.0;
                for (int Row = Math.Min(P.Row, Math.Min(Q.Row, R.Row)); Row <= Math.Max(P.Row, Math.Max(Q.Row, R.Row)); Row++)
                {
                    for (int Col = Math.Min(P.Col, Math.Min(Q.Col, R.Col)); Col <= Math.Max(P.Col, Math.Max(Q.Col, R.Col)); Col++)
                    {
                        double U = (((Q.Col - Col) * (R.Row - Row)) - ((Q.Row - Row) * (R.Col - Col))) / Twice;
                        double V = (((R.Col - Col) * (P.Row - Row)) - ((R.Row - Row) * (P.Col - Col))) / Twice;
                        double W = 1.0 - U - V;
                        if (U < -1e-9 || V < -1e-9 || W < -1e-9)
                            continue;

                        Assert.True(Valid[Row, Col]);
                        Covered[Row, Col] = true;
                        double Height = (U * Heights[P.Row, P.Col]) + (V * Heights[Q.Row, Q.Col]) + (W * Heights[R.Row, R.Col]);
                        Error[Row, Col] = Math.Max(Error[Row, Col], Math.Abs(Height - Heights[Row, Col]));
                    }
                }
            }

            Assert.All(Edges.Values, Count => Assert.Equal(1, Count));
            // An edge with ground on one side only has to be at the edge of the ground, so it is as short as a cell.
            foreach ((int From, int To) in Edges.Keys.Where(Edge => !Edges.ContainsKey((Edge.Item2, Edge.Item1))))
            {
                (int Col, int Row) P = Mesh.Vertices[From];
                (int Col, int Row) Q = Mesh.Vertices[To];
                bool IsShort = Math.Abs(P.Col - Q.Col) <= 1 && Math.Abs(P.Row - Q.Row) <= 1;
                bool IsGridEdge = (P.Row == Q.Row && P.Row is 0 or Rows - 1) || (P.Col == Q.Col && P.Col is 0 or Cols - 1);
                Assert.True(IsShort || IsGridEdge);
            }

            int FullSquares = 0;
            double Worst = 0.0;
            for (int Row = 0; Row < Rows; Row++)
            {
                for (int Col = 0; Col < Cols; Col++)
                {
                    Worst = Math.Max(Worst, Error[Row, Col]);
                    if (Row + 1 < Rows && Col + 1 < Cols && Valid[Row, Col] && Valid[Row + 1, Col] && Valid[Row, Col + 1] && Valid[Row + 1, Col + 1])
                    {
                        FullSquares++;
                        Assert.True(Covered[Row, Col]);
                    }
                }
            }

            Assert.True(Area >= FullSquares);
            Assert.True(Worst <= ToleranceM + 1e-6, $"Off by {Worst} m");
        }

        /// <summary>
        /// Verifies LandXML has northing first, the right heights and zone, and a hole where the exclusion is.
        /// </summary>
        [Fact]
        public void Surfaces_AreInPlace_AndDesignIsOpenInsideExclusion
            (
            )
        {
            ProjectDocument Project = BuildProject();
            Project.Features.AddExclusion(new[] { Vertex(20, 10), Vertex(30, 10), Vertex(30, 20), Vertex(20, 20) }, "Tower");
            Dictionary<string, string> Files = Export(Project, false);

            Assert.Equal(new[] { "AGENTS.md", "design.xml", "existing.xml", "features.geojson", "points.csv", "readme.txt" }, Files.Keys.Order(StringComparer.Ordinal));
            XNamespace Ns = LandXmlSurfaceWriter.NAMESPACE;
            XElement Design = XDocument.Parse(Files["design.xml"]).Root!;
            Assert.Equal("32615", Design.Element(Ns + "CoordinateSystem")!.Attribute("epsgCode")!.Value);
            Assert.Equal("meter", Design.Element(Ns + "Units")!.Element(Ns + "Metric")!.Attribute("linearUnit")!.Value);
            foreach (double[] Point in ReadPoints(Design))
            {
                double Col = ((Point[1] - WEST_M) / FieldConstants.BIN_SIZE_M) - 0.5;
                double Row = ((Point[0] - SOUTH_M) / FieldConstants.BIN_SIZE_M) - 0.5;
                Assert.InRange(Col, -0.01, COLS - 0.99);
                Assert.InRange(Row, -0.01, ROWS - 0.99);
                Assert.Equal(DesignM((int)Math.Round(Col)), Point[2], 3);
                Assert.False(Col is > 20.5 and < 28.5 && Row is > 10.5 and < 18.5);
            }

            XElement Existing = XDocument.Parse(Files["existing.xml"]).Root!;
            Assert.All(ReadPoints(Existing), Point => Assert.Equal(ExistingM((int)Math.Round(((Point[0] - SOUTH_M) / FieldConstants.BIN_SIZE_M) - 0.5)), Point[2], 3));
            // The existing ground is even, so with no hole it takes far fewer triangles than one that goes round a hole.
            Assert.True(Existing.Descendants(Ns + "F").Count() < Design.Descendants(Ns + "F").Count());
            Assert.Contains("\"kind\":\"exclusion\",\"name\":\"Tower\",\"outside_field\":false", Files["features.geojson"]);
        }

        /// <summary>
        /// Verifies the points agree in metres, feet and degrees where the system uses a decimal comma.
        /// </summary>
        [Fact]
        public void Points_AgreeInAllUnits_WithCommaDecimals
            (
            )
        {
            CultureInfo Previous = CultureInfo.CurrentCulture;
            Dictionary<string, string> Files;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                Files = Export(BuildProject(), false);
            }
            finally
            {
                CultureInfo.CurrentCulture = Previous;
            }

            string[] Lines = Files["points.csv"].Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            int Columns = Lines[0].Split(',').Length;
            // Ten feet is five cells.
            Assert.Equal((COLS / 5 * (ROWS / 5)) + 1, Lines.Length);
            foreach (string Line in Lines.Skip(1))
            {
                double[] Row = Line.Split(',').Select(Text => double.Parse(Text, CultureInfo.InvariantCulture)).ToArray();
                Assert.Equal(Columns, Row.Length);
                UTM.UTMCoordinate Place = UTM.FromLatLon(Row[0], Row[1]);
                Assert.Equal(Row[2], Place.Easting, 0.01);
                Assert.Equal(Row[3], Place.Northing, 0.01);
                Assert.Equal(Row[5] - Row[4], Row[6], 0.0002);
                Assert.Equal(Row[4] / 0.3048, Row[7], 0.002);
                Assert.Equal(Row[5] / 0.3048, Row[8], 0.002);
                Assert.Equal(Row[6] / 0.3048, Row[9], 0.002);
            }
        }

        /// <summary>
        /// Verifies haul segments join up, balance, and give the blade the ground each haul leaves.
        /// </summary>
        [Fact]
        public void HaulRoutes_JoinUp_Balance_AndHoldBladeHeight
            (
            )
        {
            ProjectDocument Project = BuildProject();
            Project.HaulData = BuildHaul(Project);
            Dictionary<string, string> Files = Export(Project, true);

            using JsonDocument Json = JsonDocument.Parse(Files["haul-routes.geojson"]);
            Assert.Equal(GenericExporter.FORMAT_VERSION, Json.RootElement.GetProperty("format_version").GetInt32());
            List<JsonElement> Segments = Json.RootElement.GetProperty("features").EnumerateArray().ToList();
            Assert.Equal(
                new[] { "1.1 cut", "1.2 haul", "1.3 fill", "2.1 return", "2.2 cut", "2.3 haul", "2.4 fill" },
                Segments.Select(Segment => Segment.GetProperty("properties")).Select(P => $"{P.GetProperty("trip")}.{P.GetProperty("segment")} {P.GetProperty("activity")}"));

            for (int Index = 1; Index < Segments.Count; Index++)
            {
                Assert.Equal(
                    Segments[Index - 1].GetProperty("geometry").GetProperty("coordinates").EnumerateArray().Last().GetRawText(),
                    Segments[Index].GetProperty("geometry").GetProperty("coordinates").EnumerateArray().First().GetRawText());
            }

            JsonElement[] Properties = Segments.Select(Segment => Segment.GetProperty("properties")).ToArray();
            Assert.Equal(LOAD_BCY, Properties[0].GetProperty("volume_cy").GetDouble());
            Assert.Equal(new[] { LOAD_BCY, LOAD_BCY, 0.0, 0.0, LOAD_BCY, LOAD_BCY, 0.0 }, Properties.Select(P => P.GetProperty("load_cy").GetDouble()));
            Assert.False(Properties[1].TryGetProperty("blade_elev_ft", out _));

            // Both hauls cut and fill the same places, so the second works one lift lower and higher.
            double GroundFt = ExistingM(10) / 0.3048;
            double LiftFt = LIFT_M / 0.3048;
            Assert.Equal(GroundFt - LiftFt, Properties[0].GetProperty("start_elev_ft").GetDouble(), 0.002);
            Assert.Equal(GroundFt + LiftFt, Properties[2].GetProperty("end_elev_ft").GetDouble(), 0.002);
            Assert.Equal(GroundFt - (2 * LiftFt), Properties[4].GetProperty("start_elev_ft").GetDouble(), 0.002);
            Assert.Equal(GroundFt + (2 * LiftFt), Properties[6].GetProperty("end_elev_ft").GetDouble(), 0.002);
            Assert.Equal(
                Segments[0].GetProperty("geometry").GetProperty("coordinates").GetArrayLength(),
                Properties[0].GetProperty("blade_elev_ft").GetArrayLength());
        }

        /// <summary>
        /// Verifies the guide for AI agents names every column, property and kind in the files, and its counts are right.
        /// </summary>
        /// <param name="HasHaul">Whether to export haul routes.</param>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AgentGuide_CoversEveryField_AndCountsAreRight
            (
            bool HasHaul
            )
        {
            ProjectDocument Project = BuildProject();
            Project.HaulData = HasHaul ? BuildHaul(Project) : null;
            Project.Survey = new SurveyModel();
            Project.Survey.Benchmarks.Add(new Benchmark(Vertex(1, 1).Latitude, Vertex(1, 1).Longitude, "MB", ExistingM(1)));
            Project.Features.AddExclusion(new[] { Vertex(45, 20), Vertex(55, 20), Vertex(55, 30), Vertex(45, 30) });
            Project.Features.AddReferencePoint(Vertex(3, 3).Latitude, Vertex(3, 3).Longitude, "Gate");
            Project.DesignParameters!.Ridge = new DesignRidge(
                new SliceEnds(Vertex(0, 5).Latitude, Vertex(0, 5).Longitude, Vertex(60, 5).Latitude, Vertex(60, 5).Longitude),
                DesignRidge.DEFAULT_WIDTH_M);
            Dictionary<string, string> Files = Export(Project, HasHaul);
            string Guide = Files["AGENTS.md"];

            List<string> Names = Files["points.csv"].Split("\r\n")[0].Split(',').ToList();
            foreach (string Name in Files.Keys.Where(Name => Name.EndsWith(".geojson", StringComparison.Ordinal)))
            {
                using JsonDocument Json = JsonDocument.Parse(Files[Name]);
                foreach (JsonElement Properties in Json.RootElement.GetProperty("features").EnumerateArray().Select(Each => Each.GetProperty("properties")))
                {
                    Names.AddRange(Properties.EnumerateObject().Select(Property => Property.Name));
                    foreach (string Key in new[] { "kind", "activity" })
                    {
                        if (Properties.TryGetProperty(Key, out JsonElement Value))
                            Names.Add(Value.GetString()!);
                    }
                }
            }

            Assert.Contains("ridge", Names);
            Assert.All(Names.Concat(Files.Keys.Where(Name => Name != "AGENTS.md")).Distinct(), Name => Assert.Contains($"`{Name}`", Guide));
            foreach (string Name in new[] { "design.xml", "existing.xml" })
            {
                XElement Root = XDocument.Parse(Files[Name]).Root!;
                Assert.Contains($"| `{Name}` points | {ReadPoints(Root).Count()} |", Guide);
                Assert.Contains($"| `{Name}` faces | {Root.Descendants(Root.Name.Namespace + "F").Count()} |", Guide);
            }

            Assert.Contains($"header | {Files["points.csv"].Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length - 1} |", Guide);
            Assert.Equal(HasHaul, Guide.Contains("| `haul-routes.geojson` trips | 2 |\n| `haul-routes.geojson` segments | 7 |\n", StringComparison.Ordinal));
            Assert.Equal(HasHaul, Guide.Contains("## haul-routes.geojson", StringComparison.Ordinal));
        }

        /// <summary>
        /// Verifies a plan for another design is refused, keeps the old file, and can be left out.
        /// </summary>
        [Fact]
        public void OldHaulPlan_IsRefused_AndKeepsOldFile
            (
            )
        {
            ProjectDocument Project = BuildProject();
            Project.HaulData = BuildHaul(Project);
            foreach (GridBinData Bin in Project.DesignGrid!.Bins)
                Bin.ProposedM += 0.1;

            string Path = TempFile.Write(GenericExporter.FILE_EXTENSION, "old");
            try
            {
                InvalidOperationException Problem = Assert.Throws<InvalidOperationException>(() =>
                    GenericExporter.Export(Path, Project, new GenericExportOptions(0.02, 10.0, true), DateTime.Now));
                Assert.Equal(GenericExporter.ERROR_HAUL_NOT_CURRENT, Problem.Message);
                Assert.Equal("old", File.ReadAllText(Path));
                Assert.DoesNotContain("haul-routes.geojson", Export(Project, false).Keys);
            }
            finally
            {
                TempFile.DeleteIfExists(Path);
            }
        }

        /// <summary>
        /// Exports a project and reads every file back.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <param name="IncludeHaulRoutes">Whether to ask for the haul routes.</param>
        /// <returns>Text of each file by name.</returns>
        private static Dictionary<string, string> Export
            (
            ProjectDocument Project,
            bool IncludeHaulRoutes
            )
        {
            string Path = TempFile.Write(GenericExporter.FILE_EXTENSION, "old");
            try
            {
                GenericExporter.Export(Path, Project, new GenericExportOptions(0.02, 10.0, IncludeHaulRoutes), DateTime.Now);
                using ZipArchive Zip = ZipFile.OpenRead(Path);
                return Zip.Entries.ToDictionary(Entry => Entry.FullName, Entry =>
                {
                    using StreamReader Reader = new StreamReader(Entry.Open());
                    return Reader.ReadToEnd();
                });
            }
            finally
            {
                TempFile.DeleteIfExists(Path);
            }
        }

        /// <summary>
        /// Reads the points of a LandXML surface.
        /// </summary>
        /// <param name="Root">LandXML element.</param>
        /// <returns>Northing, easting and elevation of each point.</returns>
        private static IEnumerable<double[]> ReadPoints
            (
            XElement Root
            )
        {
            return Root.Descendants(Root.Name.Namespace + "P")
                .Select(Point => Point.Value.Split(' ').Select(Text => double.Parse(Text, CultureInfo.InvariantCulture)).ToArray());
        }

        /// <summary>Existing height of a row in metres.</summary>
        /// <param name="Row">Row.</param>
        /// <returns>Height in metres.</returns>
        private static double ExistingM(int Row) => 60.0 + (Row * 0.002);

        /// <summary>Design height of a column in metres.</summary>
        /// <param name="Col">Column.</param>
        /// <returns>Height in metres.</returns>
        private static double DesignM(int Col) => 60.0 + (Col * 0.001);

        /// <summary>
        /// Finds the corner of a grid cell.
        /// </summary>
        /// <param name="Col">Column.</param>
        /// <param name="Row">Row.</param>
        /// <returns>Position in degrees.</returns>
        private static FeatureVertex Vertex
            (
            double Col,
            double Row
            )
        {
            UTM.ToLatLon(ZONE, true, WEST_M + (Col * FieldConstants.BIN_SIZE_M), SOUTH_M + (Row * FieldConstants.BIN_SIZE_M), out double Lat, out double Lon);
            return new FeatureVertex(Lat, Lon);
        }

        /// <summary>
        /// Builds a rectangular field with a design.
        /// </summary>
        /// <returns>Project.</returns>
        private static ProjectDocument BuildProject
            (
            )
        {
            DesignGrid Grid = new DesignGrid
            {
                Width = COLS,
                Height = ROWS,
                UtmZone = ZONE,
                UtmNorth = true,
                OriginEastingM = WEST_M,
                OriginNorthingM = SOUTH_M
            };
            for (int Row = 0; Row < ROWS; Row++)
            {
                for (int Col = 0; Col < COLS; Col++)
                    Grid.Bins.Add(new GridBinData { X = Col, Y = Row, ExistingM = ExistingM(Row), ProposedM = DesignM(Col), Valid = true });
            }

            Grid.EnsureCentroidsFromUtm();
            return new ProjectDocument { DesignGrid = Grid, DesignParameters = new DesignParameters() };
        }

        /// <summary>
        /// Builds two equal hauls along row 10, digging columns 5 to 14 and dumping on columns 30 to 39.
        /// </summary>
        /// <param name="Project">Project with a design.</param>
        /// <returns>Haul plan.</returns>
        private static HaulData BuildHaul
            (
            ProjectDocument Project
            )
        {
            const int WorkRow = 10;
            double[,] Existing = new double[ROWS, COLS];
            double[,] Target = new double[ROWS, COLS];
            bool[,] Valid = new bool[ROWS, COLS];
            foreach (GridBinData Bin in Project.DesignGrid!.Bins)
            {
                Existing[Bin.Y, Bin.X] = Bin.ExistingM;
                Target[Bin.Y, Bin.X] = Bin.ProposedM;
                Valid[Bin.Y, Bin.X] = true;
            }

            HaulData Data = new HaulData();
            Data.Payload.BladeWidthM = FieldConstants.BIN_SIZE_M;
            Data.Payload.Grid = new HaulGrid(FieldConstants.BIN_SIZE_M, COLS, ROWS, WEST_M, SOUTH_M, ZONE, true, Existing, Target, Valid);
            for (int Haul = 1; Haul <= 2; Haul++)
            {
                Data.Payload.OrderedPasses.Add(new HaulPassDto
                {
                    LoadBcy = LOAD_BCY,
                    Cells = Enumerable.Range(5, 10).Concat(Enumerable.Range(30, 10)).Select(Col => (WorkRow * COLS) + Col).ToArray(),
                    ChangeM = Enumerable.Repeat(-(float)LIFT_M, 10).Concat(Enumerable.Repeat((float)LIFT_M, 10)).ToArray()
                });
                foreach ((string Action, int Col) in new[] { (Haul == 1 ? "START" : "RETURN", 5), ("CUT", 9), ("CUT", 14), ("HAUL", 30), ("FILL", 39) })
                {
                    double X = WEST_M + ((Col + 0.5) * FieldConstants.BIN_SIZE_M);
                    double Y = SOUTH_M + ((WorkRow + 0.5) * FieldConstants.BIN_SIZE_M);
                    UTM.ToLatLon(ZONE, true, X, Y, out double Lat, out double Lon);
                    Data.Payload.GuidancePoints.Add(new HaulGuidancePointDto
                    {
                        Seq = Data.Payload.GuidancePoints.Count + 1,
                        PassNo = Haul,
                        Action = Action,
                        X = X,
                        Y = Y,
                        Lat = Lat,
                        Lon = Lon
                    });
                }
            }

            return Data;
        }
    }
}
