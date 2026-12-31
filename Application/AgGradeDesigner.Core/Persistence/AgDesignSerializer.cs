using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

using SkiaSharp;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Haul.Animation;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Water;

namespace AgGradeDesigner.Core.Persistence
{
    /// <summary>
    /// Reads and writes AgGrade Designer project documents as zip archives containing XML.
    /// </summary>

    static public class AgDesignSerializer
    {
        /// <summary>Legacy default 3D orbit pitch when older project files omit the attribute.</summary>
        private const double LEGACY_DEFAULT_ORBIT_PITCH_DEG = 30.0;

        /// <summary>Save progress once the survey is built in memory.</summary>
        private const int SAVE_SURVEY_PERCENT = 1;

        /// <summary>Save progress once the design is built in memory.</summary>
        private const int SAVE_DESIGN_PERCENT = 39;

        /// <summary>Save progress once the whole document is built in memory.</summary>
        private const int SAVE_BUILT_PERCENT = 46;

        /// <summary>Save progress once the document is turned into text. The rest is compressing and writing.</summary>
        private const int SAVE_TEXT_PERCENT = 57;

        /// <summary>XML namespace for AgDesign project schema elements.</summary>
        static private readonly XNamespace Ns = ProjectDocument.SCHEMA_NAMESPACE;

        /// <summary>
        /// Serializes a project document to the given file path and marks it clean.
        /// </summary>
        /// <param name="Project">Project to persist.</param>
        /// <param name="FilePath">Destination file path.</param>
        /// <param name="Progress">Receives 0 to 100 while the file is written, or null.</param>
        static public void Save
            (
            ProjectDocument Project,
            string FilePath,
            IProgress<int>? Progress = null
            )
        {
            // Stamp modification time before writing so metadata reflects this save.
            Project.ModifiedUtc = DateTime.UtcNow;
            XDocument Doc = new XDocument(
                new XDeclaration("1.0", "UTF-8", null),
                BuildRoot(Project, Progress));
            Progress?.Report(SAVE_BUILT_PERCENT);
            string Xml = SerializeXml(Doc);
            Progress?.Report(SAVE_TEXT_PERCENT);
            AgProjectArchive.Write(FilePath, Xml, Progress, SAVE_TEXT_PERCENT);
            Project.FilePath = FilePath;
            Project.MarkClean();
        }

        /// <summary>
        /// Loads a project document from a project archive file.
        /// </summary>
        /// <param name="FilePath">Source file path.</param>
        /// <returns>Deserialized project with survey, design, and viewer state when present.</returns>
        /// <exception cref="InvalidDataException">Root element, schema version, or structure is invalid.</exception>
        static public ProjectDocument Load
            (
            string FilePath
            )
        {
            string Xml = AgProjectArchive.Read(FilePath);
            return ParseProjectXml(Xml, FilePath);
        }

        /// <summary>
        /// Parses project XML into a <see cref="ProjectDocument"/>.
        /// </summary>
        /// <param name="Xml">Project document XML.</param>
        /// <param name="FilePath">Source file path recorded on the loaded project.</param>
        static private ProjectDocument ParseProjectXml
            (
            string Xml,
            string FilePath
            )
        {
            XDocument Doc = XDocument.Parse(Xml, LoadOptions.None);
            XElement Root = Doc.Root ?? throw new InvalidDataException("Missing root element.");
            if (Root.Name.LocalName != "AgDesignProject")
                throw new InvalidDataException("Root element must be AgDesignProject.");

            // Reject files from unsupported schema versions before parsing body content.
            string Version = Root.Attribute("schemaVersion")?.Value ?? "";
            if (Version != ProjectDocument.SCHEMA_VERSION)
                throw new InvalidDataException($"Unsupported schema version '{Version}'.");

            ProjectDocument Project = new ProjectDocument { FilePath = FilePath, IsModified = false };

            XElement? Metadata = Root.Element(Ns + "Metadata");
            if (Metadata != null)
            {
                Project.CreatedUtc = ParseUtc(Metadata.Element(Ns + "CreatedUtc")?.Value) ?? DateTime.UtcNow;
                Project.ModifiedUtc = ParseUtc(Metadata.Element(Ns + "ModifiedUtc")?.Value) ?? DateTime.UtcNow;
            }

            XElement? SurveyEl = Root.Element(Ns + "Survey");
            if (SurveyEl != null)
            {
                Project.Survey = ReadSurvey(SurveyEl);
                string? Fmt = SurveyEl.Attribute("sourceFormat")?.Value;
                Project.SurveySourceFormat = Fmt switch
                {
                    "Ags" => SurveySourceFormat.Ags,
                    "Multiplane" => SurveySourceFormat.Multiplane,
                    "Agd" => SurveySourceFormat.Agd,
                    _ => SurveySourceFormat.None
                };
            }

            XElement? DesignEl = Root.Element(Ns + "Design");
            if (DesignEl != null)
                ReadDesign(DesignEl, Project);

            XElement? InputsEl = Root.Element(Ns + "DesignInputs");
            if (InputsEl != null)
                Project.DesignInputs = ReadDesignParameters(InputsEl);

            // Before the ratio, because ignored exclusions change the ground it is measured on.
            XElement? FeaturesEl = Root.Element(Ns + "Features");
            if (FeaturesEl != null)
                ReadFeatures(FeaturesEl, Project);

            Project.CopyCutFillRatioToHaul();
            XElement? HaulEl = Root.Element(Ns + "Haul");
            if (HaulEl != null)
                ReadHaul(HaulEl, Project);

            XElement? AnimationEl = Root.Element(Ns + "HaulAnimation");
            if (AnimationEl != null)
                Project.HaulAnimation = ReadHaulAnimation(AnimationEl);

            XElement? WaterEl = Root.Element(Ns + "Water");
            if (WaterEl != null)
                ReadWater(WaterEl, Project);
            else
                Project.Water.ApplyDefaultSettingsIfNeeded();

            XElement? SlicesEl = Root.Element(Ns + "Slices");
            if (SlicesEl != null)
                ReadSlices(SlicesEl, Project);

            XElement? PropertyEl = Root.Element(Ns + "Property");
            if (PropertyEl != null)
            {
                Project.Property = new PropertyDetails
                {
                    Landowner = PropertyEl.Attribute("landowner")?.Value ?? string.Empty,
                    County = PropertyEl.Attribute("county")?.Value ?? string.Empty,
                    FarmNumber = PropertyEl.Attribute("farmNumber")?.Value ?? string.Empty,
                    TractNumber = PropertyEl.Attribute("tractNumber")?.Value ?? string.Empty
                };
            }

            XElement? ViewerEl = Root.Element(Ns + "ViewerState");
            if (ViewerEl != null)
                Project.ViewerState = ReadViewerState(ViewerEl);

            return Project;
        }

        /// <summary>
        /// Serializes an XML document to a UTF-8 string without a byte-order mark.
        /// </summary>
        static private string SerializeXml
            (
            XDocument Doc
            )
        {
            using MemoryStream Stream = new MemoryStream();
            using (XmlWriter Writer = XmlWriter.Create(Stream, new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false),
                Indent = false,
                OmitXmlDeclaration = false
            }))
            {
                Doc.Save(Writer);
            }

            return Encoding.UTF8.GetString(Stream.ToArray());
        }

        /// <summary>
        /// Builds the root AgDesignProject element for serialization.
        /// </summary>
        /// <param name="Project">Project whose survey, design, and viewer state are written.</param>
        /// <param name="Progress">Receives the save progress as each part is built, or null.</param>
        /// <returns>Root XML element ready to embed in an XDocument.</returns>
        static private XElement BuildRoot
            (
            ProjectDocument Project,
            IProgress<int>? Progress
            )
        {
            XElement Root = new XElement(Ns + "AgDesignProject",
                new XAttribute("schemaVersion", ProjectDocument.SCHEMA_VERSION),
                new XAttribute(XNamespace.Xmlns + "ag", Ns),
                new XAttribute("xmlns", Ns),
                new XElement(Ns + "Metadata",
                    new XElement(Ns + "CreatedUtc", Project.CreatedUtc.ToString("o", CultureInfo.InvariantCulture)),
                    new XElement(Ns + "ModifiedUtc", Project.ModifiedUtc.ToString("o", CultureInfo.InvariantCulture)),
                    new XElement(Ns + "Application", ProjectDocument.APPLICATION_NAME),
                    new XElement(Ns + "ApplicationVersion", ProjectDocument.APPLICATION_VERSION)));

            if (Project.HasSurvey && Project.Survey != null)
                Root.Add(WriteSurvey(Project.Survey, Project.SurveySourceFormat));
            Progress?.Report(SAVE_SURVEY_PERCENT);

            if (Project.HasDesign && Project.DesignParameters != null && Project.DesignGrid != null)
                Root.Add(WriteDesign(Project.DesignParameters, Project.DesignGrid, Progress));
            if (Project.DesignInputs != null)
                Root.Add(WriteDesignParameters("DesignInputs", Project.DesignInputs));
            Progress?.Report(SAVE_DESIGN_PERCENT);

            Root.Add(WriteHaul(Project));
            if (Project.HaulAnimation != null)
                Root.Add(WriteHaulAnimation(Project.HaulAnimation));
            Root.Add(WriteWater(Project));
            if ((Project.Features.Wells.Count > 0) ||
                (Project.Features.Roads.Count > 0) ||
                (Project.Features.ReferencePoints.Count > 0) ||
                (Project.Features.Exclusions.Count > 0) ||
                (Project.Features.Exits.Count > 0) ||
                (Project.Features.Pivot != null))
                Root.Add(WriteFeatures(Project.Features));
            if ((Project.Slices.Lines.Count > 0) || !Project.Slices.LockAxes)
                Root.Add(WriteSlices(Project.Slices));
            if (!Project.Property.IsEmpty)
            {
                Root.Add(new XElement(Ns + "Property",
                    new XAttribute("landowner", Project.Property.Landowner),
                    new XAttribute("county", Project.Property.County),
                    new XAttribute("farmNumber", Project.Property.FarmNumber),
                    new XAttribute("tractNumber", Project.Property.TractNumber)));
            }

            Root.Add(WriteViewerState(Project.ViewerState));
            return Root;
        }

        /// <summary>
        /// Serializes the haul animation settings.
        /// </summary>
        /// <param name="Settings">Haul animation settings.</param>
        /// <returns>HaulAnimation XML element.</returns>
        static private XElement WriteHaulAnimation
            (
            HaulAnimationSettings Settings
            )
        {
            return new XElement(Ns + "HaulAnimation",
                new XAttribute("threeD", Settings.IsThreeD ? "true" : "false"),
                new XAttribute("atlasColors", Settings.UseAtlasColors ? "true" : "false"),
                Attr("cameraDirectionDeg", Settings.CameraDirectionDeg),
                Attr("cameraHeightDeg", Settings.CameraHeightDeg),
                new XAttribute("rotating", Settings.IsRotating ? "true" : "false"),
                Attr("rotationDegPerSecond", Settings.RotationDegPerSecond),
                Attr("lightDirectionDeg", Settings.LightDirectionDeg),
                Attr("lightHeightDeg", Settings.LightHeightDeg),
                Attr("lightIntensity", Settings.LightIntensity),
                new XAttribute("lightColor", Settings.LightColor.ToString()),
                Attr("heightExaggeration", Settings.HeightExaggeration),
                Attr("blockDepth", Settings.BlockDepth),
                new XAttribute("transparent", Settings.IsTransparent ? "true" : "false"),
                new XAttribute("backgroundColor", Settings.BackgroundColor.ToString()),
                new XAttribute("showSatellite", Settings.ShowSatellite ? "true" : "false"),
                new XAttribute("showHaulNumber", Settings.ShowHaulNumber ? "true" : "false"),
                new XAttribute("showTime", Settings.ShowTime ? "true" : "false"),
                new XAttribute("showCut", Settings.ShowCut ? "true" : "false"),
                new XAttribute("showNorthArrow", Settings.ShowNorthArrow ? "true" : "false"),
                new XAttribute("showLogo", Settings.ShowLogo ? "true" : "false"),
                new XAttribute("omitLandplane", Settings.OmitLandplane ? "true" : "false"),
                Attr("lengthSeconds", Settings.LengthSeconds),
                new XAttribute("holdFinalFrame", Settings.HoldFinalFrame ? "true" : "false"));
        }

        /// <summary>
        /// Reads the haul animation settings. Anything missing or unreadable gets its default.
        /// </summary>
        /// <param name="El">HaulAnimation XML element.</param>
        /// <returns>Haul animation settings.</returns>
        static private HaulAnimationSettings ReadHaulAnimation
            (
            XElement El
            )
        {
            HaulAnimationSettings Defaults = new HaulAnimationSettings();
            double Length = ParseAttrDouble(El, "lengthSeconds", Defaults.LengthSeconds);
            return new HaulAnimationSettings
            {
                IsThreeD = ParseBoolAttr(El, "threeD", Defaults.IsThreeD),
                UseAtlasColors = ParseBoolAttr(El, "atlasColors", Defaults.UseAtlasColors),
                CameraDirectionDeg = ParseAttrDouble(El, "cameraDirectionDeg", Defaults.CameraDirectionDeg),
                CameraHeightDeg = ParseAttrDouble(El, "cameraHeightDeg", Defaults.CameraHeightDeg),
                IsRotating = ParseBoolAttr(El, "rotating", Defaults.IsRotating),
                RotationDegPerSecond = ParseAttrDouble(El, "rotationDegPerSecond", Defaults.RotationDegPerSecond),
                LightDirectionDeg = ParseAttrDouble(El, "lightDirectionDeg", Defaults.LightDirectionDeg),
                LightHeightDeg = ParseAttrDouble(El, "lightHeightDeg", Defaults.LightHeightDeg),
                LightIntensity = ParseAttrDouble(El, "lightIntensity", Defaults.LightIntensity),
                LightColor = SKColor.TryParse(El.Attribute("lightColor")?.Value, out SKColor Light) ? Light : Defaults.LightColor,
                HeightExaggeration = ParseAttrDouble(El, "heightExaggeration", Defaults.HeightExaggeration),
                BlockDepth = ParseAttrDouble(El, "blockDepth", Defaults.BlockDepth),
                IsTransparent = ParseBoolAttr(El, "transparent", Defaults.IsTransparent),
                BackgroundColor = SKColor.TryParse(El.Attribute("backgroundColor")?.Value, out SKColor Background) ? Background : Defaults.BackgroundColor,
                ShowSatellite = ParseBoolAttr(El, "showSatellite", Defaults.ShowSatellite),
                ShowHaulNumber = ParseBoolAttr(El, "showHaulNumber", Defaults.ShowHaulNumber),
                ShowTime = ParseBoolAttr(El, "showTime", Defaults.ShowTime),
                ShowCut = ParseBoolAttr(El, "showCut", Defaults.ShowCut),
                ShowNorthArrow = ParseBoolAttr(El, "showNorthArrow", Defaults.ShowNorthArrow),
                ShowLogo = ParseBoolAttr(El, "showLogo", Defaults.ShowLogo),
                OmitLandplane = ParseBoolAttr(El, "omitLandplane", Defaults.OmitLandplane),
                LengthSeconds = double.IsFinite(Length)
                    ? Math.Clamp(Length, HaulAnimationSettings.MIN_LENGTH_SECONDS, HaulAnimationSettings.MAX_LENGTH_SECONDS)
                    : Defaults.LengthSeconds,
                HoldFinalFrame = ParseBoolAttr(El, "holdFinalFrame", Defaults.HoldFinalFrame)
            };
        }

        /// <summary>
        /// Serializes survey benchmarks and topology points to XML.
        /// </summary>
        /// <param name="Survey">Survey model to write.</param>
        /// <param name="Format">Original survey source format for the sourceFormat attribute.</param>
        /// <returns>Survey XML element.</returns>
        static private XElement WriteSurvey
            (
            SurveyModel Survey,
            SurveySourceFormat Format
            )
        {
            XElement El = new XElement(Ns + "Survey",
                new XAttribute("sourceFormat", Format.ToString()));
            if (Survey.MasterAbsoluteElevationM.HasValue)
                El.Add(new XAttribute("masterAbsoluteElevationM",
                    Survey.MasterAbsoluteElevationM.Value.ToString("G17", CultureInfo.InvariantCulture)));

            foreach (Benchmark Bm in Survey.Benchmarks)
            {
                El.Add(new XElement(Ns + "Benchmark",
                    new XAttribute("name", Bm.Name),
                    new XAttribute("latitude", Bm.Location.Latitude.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("longitude", Bm.Location.Longitude.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("elevationM", Bm.Elevation.ToString("G17", CultureInfo.InvariantCulture))));
            }

            foreach (TopologyPoint Pt in Survey.BoundaryPoints)
            {
                El.Add(new XElement(Ns + "Point",
                    new XAttribute("role", "Boundary"),
                    new XAttribute("latitude", Pt.Latitude.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("longitude", Pt.Longitude.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("elevationM", Pt.ExistingElevation.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("code", Pt.Code ?? "2PER")));
            }

            foreach (TopologyPoint Pt in Survey.InteriorPoints)
            {
                El.Add(new XElement(Ns + "Point",
                    new XAttribute("role", "Interior"),
                    new XAttribute("latitude", Pt.Latitude.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("longitude", Pt.Longitude.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("elevationM", Pt.ExistingElevation.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("code", Pt.Code ?? "3GRD")));
            }

            return El;
        }

        /// <summary>
        /// Deserializes survey benchmarks and topology points from XML.
        /// </summary>
        /// <param name="El">Survey XML element.</param>
        /// <returns>Populated survey model.</returns>
        static private SurveyModel ReadSurvey
            (
            XElement El
            )
        {
            SurveyModel Survey = new SurveyModel();
            string? Anchor = El.Attribute("masterAbsoluteElevationM")?.Value;
            if (double.TryParse(Anchor, NumberStyles.Float, CultureInfo.InvariantCulture, out double AnchorM))
                Survey.SetMasterAbsoluteElevationM(AnchorM);

            foreach (XElement Child in El.Elements())
            {
                if (Child.Name.LocalName == "Benchmark")
                {
                    Survey.Benchmarks.Add(new Benchmark(
                        ParseDouble(Child, "latitude"),
                        ParseDouble(Child, "longitude"),
                        Child.Attribute("name")?.Value ?? "BM",
                        ParseDouble(Child, "elevationM")));
                }
                else if (Child.Name.LocalName == "Point")
                {
                    TopologyPoint Pt = new TopologyPoint
                    {
                        Latitude = ParseDouble(Child, "latitude"),
                        Longitude = ParseDouble(Child, "longitude"),
                        ExistingElevation = ParseDouble(Child, "elevationM"),
                        Code = Child.Attribute("code")?.Value ?? ""
                    };
                    // Route topology points to boundary or interior lists by persisted role attribute.
                    string Role = Child.Attribute("role")?.Value ?? "Interior";
                    if (Role == "Boundary")
                        Survey.BoundaryPoints.Add(Pt);
                    else
                        Survey.InteriorPoints.Add(Pt);
                }
            }

            return Survey;
        }

        /// <summary>
        /// Serializes design settings, with the ridge and the settings of area B when the field has one.
        /// </summary>
        /// <param name="Name">Element name.</param>
        /// <param name="Params">Design settings.</param>
        /// <returns>Element with the settings.</returns>
        static private XElement WriteDesignParameters
            (
            string Name,
            DesignParameters Params
            )
        {
            XElement El = new XElement(Ns + Name, WriteDesignArea(Params.ToAreaA()));
            El.Add(new XAttribute("useExistingTopology", Params.UseExistingTopology ? "true" : "false"));
            if (Params.Ridge != null && Params.AreaB != null)
            {
                El.Add(new XElement(Ns + "Ridge",
                    Attr("startLat", Params.Ridge.Ends.StartLatitude),
                    Attr("startLon", Params.Ridge.Ends.StartLongitude),
                    Attr("endLat", Params.Ridge.Ends.EndLatitude),
                    Attr("endLon", Params.Ridge.Ends.EndLongitude),
                    Attr("widthM", Params.Ridge.WidthM),
                    new XAttribute("pipeline", Params.Ridge.IsPipeline ? "true" : "false"),
                    Attr("bankRun", Params.Ridge.BankRun)));
                El.Add(new XElement(Ns + "AreaB", WriteDesignArea(Params.AreaB)));
            }

            return El;
        }

        /// <summary>
        /// Serializes the slopes and volumes of one area. Volumes are stored in cubic metres.
        /// </summary>
        /// <param name="Area">Settings of the area.</param>
        /// <returns>Attributes of the area.</returns>
        static private XAttribute[] WriteDesignArea
            (
            DesignArea Area
            )
        {
            return new[]
            {
                Attr("mainSlopeDirectionDeg", Area.MainSlopeDirectionDeg),
                Attr("mainSlopePercent", Area.MainSlopePercent),
                Attr("crossSlopePercent", Area.CrossSlopePercent),
                Attr("cutFillRatio", Area.CutFillRatio),
                Attr("importToFieldM3", Area.ImportToFieldCy / FieldConstants.CUBIC_YARDS_PER_CUBIC_METER),
                Attr("exportFromFieldM3", Area.ExportFromFieldCy / FieldConstants.CUBIC_YARDS_PER_CUBIC_METER)
            };
        }

        /// <summary>
        /// Reads design settings. Files from before ridges have none.
        /// </summary>
        /// <param name="El">Element with the settings.</param>
        /// <returns>Design settings.</returns>
        static private DesignParameters ReadDesignParameters
            (
            XElement El
            )
        {
            DesignArea AreaA = ReadDesignArea(El);
            DesignParameters Params = new DesignParameters
            {
                MainSlopeDirectionDeg = AreaA.MainSlopeDirectionDeg,
                MainSlopePercent = AreaA.MainSlopePercent,
                CrossSlopePercent = AreaA.CrossSlopePercent,
                CutFillRatio = AreaA.CutFillRatio,
                ImportToFieldCy = AreaA.ImportToFieldCy,
                ExportFromFieldCy = AreaA.ExportFromFieldCy,
                UseExistingTopology = ParseBoolAttr(El, "useExistingTopology", false)
            };
            XElement? RidgeEl = El.Element(Ns + "Ridge");
            XElement? AreaEl = El.Element(Ns + "AreaB");
            if (RidgeEl != null && AreaEl != null)
            {
                Params.Ridge = new DesignRidge(
                    new SliceEnds(
                        ParseAttrDouble(RidgeEl, "startLat"),
                        ParseAttrDouble(RidgeEl, "startLon"),
                        ParseAttrDouble(RidgeEl, "endLat"),
                        ParseAttrDouble(RidgeEl, "endLon")),
                    ParseAttrDouble(RidgeEl, "widthM", DesignRidge.DEFAULT_WIDTH_M),
                    ParseBoolAttr(RidgeEl, "pipeline", false),
                    ParseAttrDouble(RidgeEl, "bankRun", DesignRidge.DEFAULT_BANK_RUN));
                Params.AreaB = ReadDesignArea(AreaEl);
            }

            return Params;
        }

        /// <summary>
        /// Reads the slopes and volumes of one area.
        /// </summary>
        /// <param name="El">Element with the attributes of the area.</param>
        /// <returns>Settings of the area.</returns>
        static private DesignArea ReadDesignArea
            (
            XElement El
            )
        {
            return new DesignArea(
                ParseAttrDouble(El, "mainSlopeDirectionDeg", DesignParameters.DEFAULT_MAIN_SLOPE_DIRECTION_DEG),
                ParseAttrDouble(El, "mainSlopePercent", DesignParameters.DEFAULT_MAIN_SLOPE_PERCENT),
                ParseAttrDouble(El, "crossSlopePercent"),
                ParseAttrDouble(El, "cutFillRatio", FieldConstants.CUT_FILL_RATIO),
                ParseAttrDouble(El, "importToFieldM3") * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER,
                ParseAttrDouble(El, "exportFromFieldM3") * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER);
        }

        /// <summary>
        /// Serializes design parameters and grid bins to XML.
        /// </summary>
        /// <param name="Params">Design slope and volume parameters.</param>
        /// <param name="Grid">Bin grid with elevations and plane coefficients.</param>
        /// <param name="Progress">Receives the save progress as the bins are written, or null.</param>
        /// <returns>Design XML element.</returns>
        static private XElement WriteDesign
            (
            DesignParameters Params,
            DesignGrid Grid,
            IProgress<int>? Progress
            )
        {
            XElement DesignEl = new XElement(Ns + "Design", WriteDesignParameters("Parameters", Params));

            // intent: persist derived aggregates so reload does not require FieldCreator / plane re-fit
            XElement GridEl = new XElement(Ns + "Grid",
                new XAttribute("binSizeM", Grid.BinSizeM.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("width", Grid.Width),
                new XAttribute("height", Grid.Height),
                new XAttribute("utmZone", Grid.UtmZone),
                new XAttribute("utmNorth", Grid.UtmNorth ? "true" : "false"),
                new XAttribute("originEastingM", Grid.OriginEastingM.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("originNorthingM", Grid.OriginNorthingM.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("minX", Grid.MinX.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("minY", Grid.MinY.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("maxX", Grid.MaxX.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("maxY", Grid.MaxY.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("planeA", Grid.PlaneA.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("planeB", Grid.PlaneB.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("planeC", Grid.PlaneC.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("meanLat", Grid.MeanLat.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("meanLon", Grid.MeanLon.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("totalCutCy", Grid.TotalCutCy.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("totalFillCy", Grid.TotalFillCy.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("compositeSlopeHeadingDeg", Grid.CompositeSlopeHeadingDeg.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("compositeSlopePercent", Grid.CompositeSlopePercent.ToString("G17", CultureInfo.InvariantCulture)));

            int BinsWritten = 0;
            int LastPercent = SAVE_SURVEY_PERCENT;
            foreach (GridBinData Bin in Grid.Bins)
            {
                BinsWritten++;
                int Percent = SAVE_SURVEY_PERCENT +
                    (int)((long)BinsWritten * (SAVE_DESIGN_PERCENT - SAVE_SURVEY_PERCENT) / Grid.Bins.Count);
                if (Percent != LastPercent)
                {
                    LastPercent = Percent;
                    Progress?.Report(Percent);
                }

                XElement BinEl = new XElement(Ns + "Bin",
                    new XAttribute("x", Bin.X),
                    new XAttribute("y", Bin.Y),
                    new XAttribute("existingM", Bin.ExistingM.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("proposedM", Bin.ProposedM.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("centroidLat", Bin.CentroidLat.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("centroidLon", Bin.CentroidLon.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("valid", Bin.IsInField ? "true" : "false"));
                // Only a few bins are left out, so the others do not say so.
                if (Bin.IsUnworked)
                    BinEl.Add(new XAttribute("unworked", "true"));
                GridEl.Add(BinEl);
            }

            DesignEl.Add(GridEl);
            return DesignEl;
        }

        /// <summary>
        /// Serializes embedded haul data to XML.
        /// </summary>
        /// <param name="HaulData">Haul data to write.</param>
        /// <returns>Haul XML element.</returns>
        /// <summary>
        /// Serializes haul settings and optional haul results payload to XML.
        /// </summary>
        /// <param name="Project">Project whose haul state is written.</param>
        /// <returns>Haul XML element.</returns>
        static private XElement WriteHaul
            (
            ProjectDocument Project
            )
        {
            XElement HaulEl = new XElement(Ns + "Haul");
            WriteHaulSettingsAttributes(HaulEl, Project.HaulSettings);

            if (Project.HasHaulData && Project.HaulData != null)
            {
                HaulEl.Add(new XElement(Ns + "Payload",
                    HaulDataSerializer.SerializePayload(Project.HaulData.Payload)));
            }

            return HaulEl;
        }

        /// <summary>
        /// Writes haul settings as XML attributes on the Haul element.
        /// </summary>
        /// <param name="HaulEl">Haul element receiving settings attributes.</param>
        /// <param name="Settings">Haul settings to serialize.</param>
        static private void WriteHaulSettingsAttributes
            (
            XElement HaulEl,
            HaulSettings Settings
            )
        {
            HaulEl.Add(
                new XAttribute("stopBcyPerAcre", Settings.StopBcyPerAcre.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("smallestLoadPct", Settings.SmallestLoadPct.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("maxStepMm", Settings.MaxStepMm.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("leaveFieldFt", Settings.LeaveFieldFt.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("scraperCapacityLcy", Settings.ScraperCapacityLcy.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("swellFactor", Settings.SwellFactor.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("cutFillRatio", Settings.CutFillRatio.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("bladeWidthMm", Settings.BladeWidthMm.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("maxDepthMm", Settings.MaxDepthMm.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("toleranceMm", Settings.ToleranceMm.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("equipmentWidthFt", Settings.EquipmentWidthFt.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("equipmentLengthFt", Settings.EquipmentLengthFt.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("fieldEfficiency", Settings.FieldEfficiency.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("loadingSpeedMph", Settings.LoadingSpeedMph.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("haulSpeedMph", Settings.HaulSpeedMph.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("dumpingSpeedMph", Settings.DumpingSpeedMph.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("returnSpeedMph", Settings.ReturnSpeedMph.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("turnSpeedMph", Settings.TurnSpeedMph.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("gradeSpeedMph", Settings.GradeSpeedMph.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("turningCircleFt", Settings.TurningCircleFt.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("landplaneLengthFt", Settings.LandplaneLengthFt.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("landplaneWidthFt", Settings.LandplaneWidthFt.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("pivot", Settings.Pivot ? "true" : "false"),
                new XAttribute("pivotClearanceFt", Settings.PivotClearanceFt.ToString("G17", CultureInfo.InvariantCulture)),
                NullableAttr("maxFuelGalPerHour", Settings.MaxFuelGalPerHour),
                NullableAttr("pricePerGallon", Settings.PricePerGallon));
        }

        /// <summary>
        /// Builds an invariant floating-point XML attribute that can be empty.
        /// An empty attribute is an explicit unset. A missing attribute still uses the caller default.
        /// </summary>
        /// <param name="Name">Attribute name.</param>
        /// <param name="Value">Attribute value. Null is stored as an empty attribute.</param>
        /// <returns>Attribute using round-trip formatting, or empty when unset.</returns>
        static private XAttribute NullableAttr
            (
            string Name,
            double? Value
            )
        {
            if (Value is double Number)
                return Attr(Name, Number);

            return new XAttribute(Name, string.Empty);
        }

        /// <summary>
        /// Builds an invariant floating-point XML attribute.
        /// </summary>
        /// <param name="Name">Attribute name.</param>
        /// <param name="Value">Attribute value.</param>
        /// <returns>Attribute using round-trip formatting.</returns>
        static private XAttribute Attr
            (
            string Name,
            double Value
            )
        {
            return new XAttribute(Name, Value.ToString("G17", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Builds a boolean XML attribute stored as true or false text.
        /// </summary>
        /// <param name="Name">Attribute name.</param>
        /// <param name="Value">Attribute value.</param>
        /// <returns>Boolean attribute.</returns>
        static private XAttribute BoolAttr
            (
            string Name,
            bool Value
            )
        {
            return new XAttribute(Name, Value ? "true" : "false");
        }

        /// <summary>
        /// Builds an invariant integer XML attribute.
        /// </summary>
        /// <param name="Name">Attribute name.</param>
        /// <param name="Value">Attribute value.</param>
        /// <returns>Integer attribute.</returns>
        static private XAttribute IntAttr
            (
            string Name,
            int Value
            )
        {
            return new XAttribute(Name, Value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Deserializes haul settings and optional haul results payload from XML.
        /// </summary>
        /// <param name="HaulEl">Haul XML element.</param>
        /// <param name="Project">Project receiving haul state.</param>
        static private void ReadHaul
            (
            XElement HaulEl,
            ProjectDocument Project
            )
        {
            // intent: in a project saved before the haul settings had this ratio, the haul used the one of the design
            double DesignCutFillRatio = Project.HaulSettings.CutFillRatio;
            ReadHaulSettings(HaulEl, Project.HaulSettings);
            Project.HaulSettings.CutFillRatio = ParseAttrDouble(HaulEl, "cutFillRatio", DesignCutFillRatio);

            string? PayloadJson = HaulEl.Element(Ns + "Payload")?.Value;
            if (PayloadJson != null)
            {
                Project.HaulData = HaulDataSerializer.FromPayload(
                    HaulDataSerializer.DeserializePayload(PayloadJson));
            }

            MovePivotToFeatures(HaulEl, Project);
        }

        /// <summary>
        /// Makes a feature of the pivot in a project saved when its place and size were haul settings.
        /// One that was switched off was not shown anywhere, so it is left out.
        /// </summary>
        /// <param name="HaulEl">Haul element carrying the old attributes.</param>
        /// <param name="Project">Project that receives the pivot.</param>
        static private void MovePivotToFeatures
            (
            XElement HaulEl,
            ProjectDocument Project
            )
        {
            if (!Project.HaulSettings.Pivot || (Project.Features.Pivot != null) || (HaulEl.Attribute("pivotLatitudeDeg") == null))
                return;

            double Latitude = ParseAttrDouble(HaulEl, "pivotLatitudeDeg");
            double Longitude = ParseAttrDouble(HaulEl, "pivotLongitudeDeg");
            if ((Latitude == 0.0) && (Longitude == 0.0))
            {
                // It could be switched on without a place for it.
                Project.HaulSettings.Pivot = false;
                return;
            }

            double ArmLengthM = ParseAttrDouble(HaulEl, "pivotArmLengthFt") * FieldConstants.METERS_PER_FOOT;
            double ArmWidthM = ParseAttrDouble(HaulEl, "pivotWheelbaseFt") * FieldConstants.METERS_PER_FOOT;
            Project.Features.Pivot = new PivotFeature
            {
                Latitude = Latitude,
                Longitude = Longitude,
                ArmLengthM = ArmLengthM,
                IsFitted = !(ArmLengthM > 0.0),
                ArmWidthM = ArmWidthM > 0.0 ? ArmWidthM : PivotFeature.DEFAULT_ARM_WIDTH_M,
                // There was no angle, so the arm goes where the plan parks it first.
                AngleDeg = Project.HaulData?.Payload.Pivot?.Stops.FirstOrDefault()?.BearingDeg ?? 0.0
            };
            Project.FitPivot();
        }

        /// <summary>
        /// Deserializes haul settings from XML attributes, applying defaults for missing values.
        /// </summary>
        /// <param name="El">Haul element carrying settings attributes.</param>
        /// <param name="Settings">Settings instance to populate.</param>
        static private void ReadHaulSettings
            (
            XElement El,
            HaulSettings Settings
            )
        {
            HaulSettings Defaults = new HaulSettings();
            // intent: a project saved before these names existed starts from the defaults
            Settings.StopBcyPerAcre = ParseAttrDouble(El, "stopBcyPerAcre", Defaults.StopBcyPerAcre);
            Settings.SmallestLoadPct = ParseAttrDouble(El, "smallestLoadPct", Defaults.SmallestLoadPct);
            Settings.MaxStepMm = ParseAttrDouble(El, "maxStepMm", Defaults.MaxStepMm);
            Settings.LeaveFieldFt = ParseAttrDouble(El, "leaveFieldFt", Defaults.LeaveFieldFt);
            Settings.ScraperCapacityLcy = ParseAttrDouble(El, "scraperCapacityLcy", Defaults.ScraperCapacityLcy);
            Settings.SwellFactor = ParseAttrDouble(El, "swellFactor", Defaults.SwellFactor);
            Settings.BladeWidthMm = ParseAttrDouble(El, "bladeWidthMm", Defaults.BladeWidthMm);
            Settings.MaxDepthMm = ParseAttrDouble(El, "maxDepthMm", Defaults.MaxDepthMm);
            Settings.ToleranceMm = ParseAttrDouble(El, "toleranceMm", Defaults.ToleranceMm);
            Settings.EquipmentWidthFt = ParseAttrDouble(El, "equipmentWidthFt", Defaults.EquipmentWidthFt);
            Settings.EquipmentLengthFt = ParseAttrDouble(El, "equipmentLengthFt", Defaults.EquipmentLengthFt);
            Settings.FieldEfficiency = ParseAttrDouble(El, "fieldEfficiency", Defaults.FieldEfficiency);
            Settings.LoadingSpeedMph = ParseAttrDouble(El, "loadingSpeedMph", Defaults.LoadingSpeedMph);
            Settings.HaulSpeedMph = ParseAttrDouble(El, "haulSpeedMph", Defaults.HaulSpeedMph);
            Settings.DumpingSpeedMph = ParseAttrDouble(El, "dumpingSpeedMph", Defaults.DumpingSpeedMph);
            Settings.ReturnSpeedMph = ParseAttrDouble(El, "returnSpeedMph", Defaults.ReturnSpeedMph);
            Settings.TurnSpeedMph = ParseAttrDouble(El, "turnSpeedMph", Defaults.TurnSpeedMph);
            Settings.GradeSpeedMph = ParseAttrDouble(El, "gradeSpeedMph", Defaults.GradeSpeedMph);
            Settings.TurningCircleFt = ParseAttrDouble(El, "turningCircleFt", Defaults.TurningCircleFt);
            Settings.LandplaneLengthFt = ParseAttrDouble(El, "landplaneLengthFt", Defaults.LandplaneLengthFt);
            Settings.LandplaneWidthFt = ParseAttrDouble(El, "landplaneWidthFt", Defaults.LandplaneWidthFt);
            Settings.Pivot = ParseBoolAttr(El, "pivot", Defaults.Pivot);
            Settings.PivotClearanceFt = ParseAttrDouble(El, "pivotClearanceFt", Defaults.PivotClearanceFt);
            Settings.MaxFuelGalPerHour = ParseAttrNullableDouble(El, "maxFuelGalPerHour", Defaults.MaxFuelGalPerHour);
            Settings.PricePerGallon = ParseAttrNullableDouble(El, "pricePerGallon", Defaults.PricePerGallon);
        }

        /// <summary>
        /// Deserializes design parameters and grid bins into a project document.
        /// </summary>
        /// <param name="DesignEl">Design XML element.</param>
        /// <param name="Project">Project receiving design parameters and grid.</param>
        static private void ReadDesign
            (
            XElement DesignEl,
            ProjectDocument Project
            )
        {
            XElement? ParamsEl = DesignEl.Element(Ns + "Parameters");
            if (ParamsEl == null)
                return;

            Project.DesignParameters = ReadDesignParameters(ParamsEl);

            XElement? GridEl = DesignEl.Element(Ns + "Grid");
            if (GridEl == null)
                return;

            // intent: compositeSlopePercent presence marks the derived-metadata schema revision
            bool HasDerivedMetadata = GridEl.Attribute("compositeSlopePercent") != null;

            DesignGrid Grid = new DesignGrid
            {
                BinSizeM = ParseAttrDouble(GridEl, "binSizeM", FieldConstants.BIN_SIZE_M),
                Width = ParseAttrInt(GridEl, "width"),
                Height = ParseAttrInt(GridEl, "height"),
                UtmZone = ParseAttrInt(GridEl, "utmZone"),
                UtmNorth = string.Equals(GridEl.Attribute("utmNorth")?.Value, "true", StringComparison.OrdinalIgnoreCase),
                OriginEastingM = ParseAttrDouble(GridEl, "originEastingM"),
                OriginNorthingM = ParseAttrDouble(GridEl, "originNorthingM"),
                MinX = ParseAttrDouble(GridEl, "minX"),
                MinY = ParseAttrDouble(GridEl, "minY"),
                MaxX = ParseAttrDouble(GridEl, "maxX"),
                MaxY = ParseAttrDouble(GridEl, "maxY"),
                PlaneA = ParseAttrDouble(GridEl, "planeA"),
                PlaneB = ParseAttrDouble(GridEl, "planeB"),
                PlaneC = ParseAttrDouble(GridEl, "planeC"),
                MeanLat = ParseAttrDouble(GridEl, "meanLat"),
                MeanLon = ParseAttrDouble(GridEl, "meanLon"),
                TotalCutCy = ParseAttrDouble(GridEl, "totalCutCy"),
                TotalFillCy = ParseAttrDouble(GridEl, "totalFillCy"),
                CompositeSlopeHeadingDeg = ParseAttrDouble(GridEl, "compositeSlopeHeadingDeg"),
                CompositeSlopePercent = ParseAttrDouble(GridEl, "compositeSlopePercent")
            };

            foreach (XElement BinEl in GridEl.Elements(Ns + "Bin"))
            {
                Grid.Bins.Add(new GridBinData
                {
                    X = ParseAttrInt(BinEl, "x"),
                    Y = ParseAttrInt(BinEl, "y"),
                    ExistingM = ParseAttrDouble(BinEl, "existingM"),
                    ProposedM = ParseAttrDouble(BinEl, "proposedM"),
                    CentroidLat = ParseOptionalAttrDouble(BinEl, "centroidLat"),
                    CentroidLon = ParseOptionalAttrDouble(BinEl, "centroidLon"),
                    Valid = string.Equals(BinEl.Attribute("valid")?.Value, "true", StringComparison.OrdinalIgnoreCase),
                    IsUnworked = string.Equals(BinEl.Attribute("unworked")?.Value, "true", StringComparison.OrdinalIgnoreCase)
                });
            }

            Grid.EnsureCentroidsFromUtm();

            // Legacy projects omitted derived aggregates; restore from plane + bins without re-fitting.
            if (!HasDerivedMetadata)
                DesignPlaneFitter.EnsureDerivedMetadata(Grid);

            Project.DesignGrid = Grid;
        }

        /// <summary>
        /// Serializes viewer camera, display toggles, and view mode to XML.
        /// </summary>
        /// <param name="State">Viewer state to write.</param>
        /// <returns>ViewerState XML element.</returns>
        static private XElement WriteViewerState
            (
            ViewerState State
            )
        {
            return new XElement(Ns + "ViewerState",
                new XElement(Ns + "ViewMode", new XAttribute("mode", State.ViewMode == ViewMode.ThreeD ? "3D" : "2D")),
                new XElement(Ns + "FieldContentView", new XAttribute("view", State.FieldContentView.ToString())),
                new XElement(Ns + "DisplayToggles",
                    new XAttribute("surveyPoints", State.Display.SurveyPoints ? "true" : "false"),
                    new XAttribute("contours", State.Display.Contours ? "true" : "false"),
                    new XAttribute("hillshade", State.Display.Hillshade ? "true" : "false"),
                    new XAttribute("benchmarks", State.Display.Benchmarks ? "true" : "false"),
                    new XAttribute("features", State.Display.Features ? "true" : "false"),
                    new XAttribute("designMarks", State.Display.DesignMarks ? "true" : "false"),
                    new XAttribute("haulFlow", State.Display.HaulFlow ? "true" : "false"),
                    new XAttribute("water", State.Display.Water ? "true" : "false"),
                    new XAttribute("designOverlay", State.Display.DesignOverlay ? "true" : "false"),
                    new XAttribute("pivot", State.Display.Pivot ? "true" : "false"),
                    new XAttribute("ditches", State.Display.Ditches ? "true" : "false"),
                    new XAttribute("satellite", State.Display.Satellite ? "true" : "false")),
                new XElement(Ns + "VerticalExaggeration",
                    new XAttribute("value", State.Display.VerticalExaggeration.ToString("G17", CultureInfo.InvariantCulture))),
                new XElement(Ns + "TopoCutFillOpacity",
                    new XAttribute("percent", State.Display.TopoCutFillOpacityPercent.ToString("G17", CultureInfo.InvariantCulture))),
                new XElement(Ns + "Camera2D",
                    new XAttribute("centreLat", State.Camera2D.CentreLat.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("centreLon", State.Camera2D.CentreLon.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("zoom", State.Camera2D.Zoom.ToString("G17", CultureInfo.InvariantCulture))),
                new XElement(Ns + "Camera3D",
                    new XAttribute("orbitHeadingDeg", State.Camera3D.OrbitHeadingDeg.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("orbitPitchDeg", State.Camera3D.OrbitPitchDeg.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("distanceM", State.Camera3D.DistanceM.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("orbitCentreLat", State.Camera3D.OrbitCentreLat.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("orbitCentreLon", State.Camera3D.OrbitCentreLon.ToString("G17", CultureInfo.InvariantCulture))));
        }

        /// <summary>
        /// Deserializes viewer camera, display toggles, and view mode from XML.
        /// </summary>
        /// <param name="El">ViewerState XML element.</param>
        /// <returns>Populated viewer state with defaults for missing sections.</returns>
        static private ViewerState ReadViewerState
            (
            XElement El
            )
        {
            ViewerState State = new ViewerState();
            string? Mode = El.Element(Ns + "ViewMode")?.Attribute("mode")?.Value;
            State.ViewMode = Mode == "3D" ? ViewMode.ThreeD : ViewMode.TwoD;

            string? View = El.Element(Ns + "FieldContentView")?.Attribute("view")?.Value;
            if (Enum.TryParse<FieldContentView>(View, out FieldContentView Parsed))
                State.FieldContentView = Parsed;

            XElement? Toggles = El.Element(Ns + "DisplayToggles");
            if (Toggles != null)
            {
                State.Display.SurveyPoints = ParseBoolAttr(Toggles, "surveyPoints", true);
                State.Display.Contours = ParseBoolAttr(Toggles, "contours", true);
                State.Display.Hillshade = ParseBoolAttr(Toggles, "hillshade", true);
                State.Display.Benchmarks = ParseBoolAttr(Toggles, "benchmarks", true);
                State.Display.Features = ParseBoolAttr(Toggles, "features", true);
                State.Display.DesignMarks = ParseBoolAttr(Toggles, "designMarks", true);
                State.Display.HaulFlow = ParseBoolAttr(Toggles, "haulFlow", false);
                State.Display.Water = ParseBoolAttr(Toggles, "water", false);
                State.Display.DesignOverlay = ParseBoolAttr(Toggles, "designOverlay", false);
                State.Display.Pivot = ParseBoolAttr(Toggles, "pivot", true);
                State.Display.Ditches = ParseBoolAttr(Toggles, "ditches", true);
                State.Display.Satellite = ParseBoolAttr(Toggles, "satellite", false);
            }

            string? Vex = El.Element(Ns + "VerticalExaggeration")?.Attribute("value")?.Value;
            if (double.TryParse(Vex, NumberStyles.Float, CultureInfo.InvariantCulture, out double VexVal))
                State.Display.VerticalExaggeration = VexVal;

            string? TopoOpacity = El.Element(Ns + "TopoCutFillOpacity")?.Attribute("percent")?.Value;
            if (double.TryParse(TopoOpacity, NumberStyles.Float, CultureInfo.InvariantCulture, out double TopoOpacityVal))
                State.Display.TopoCutFillOpacityPercent = Math.Clamp(TopoOpacityVal, DisplaySettings.OPACITY_PERCENT_MIN, DisplaySettings.OPACITY_PERCENT_MAX);

            XElement? Cam2 = El.Element(Ns + "Camera2D");
            if (Cam2 != null)
            {
                // Default centre matches typical US mid-latitude when legacy files omit camera data.
                State.Camera2D.CentreLat = ParseAttrDouble(Cam2, "centreLat", Camera2DState.DEFAULT_CENTRE_LAT);
                State.Camera2D.CentreLon = ParseAttrDouble(Cam2, "centreLon", Camera2DState.DEFAULT_CENTRE_LON);
                State.Camera2D.Zoom = ParseAttrDouble(Cam2, "zoom", Camera2DState.DEFAULT_ZOOM);
            }

            XElement? Cam3 = El.Element(Ns + "Camera3D");
            if (Cam3 != null)
            {
                State.Camera3D.OrbitHeadingDeg = ParseAttrDouble(Cam3, "orbitHeadingDeg", Camera3DState.DEFAULT_ORBIT_HEADING_DEG);
                State.Camera3D.OrbitPitchDeg = ParseAttrDouble(Cam3, "orbitPitchDeg", LEGACY_DEFAULT_ORBIT_PITCH_DEG);
                State.Camera3D.DistanceM = ParseAttrDouble(Cam3, "distanceM", Camera3DState.DEFAULT_DISTANCE_M);
                State.Camera3D.OrbitCentreLat = ParseAttrDouble(Cam3, "orbitCentreLat", double.NaN);
                State.Camera3D.OrbitCentreLon = ParseAttrDouble(Cam3, "orbitCentreLon", double.NaN);
            }

            return State;
        }

        /// <summary>
        /// Parses an ISO-style UTC timestamp string.
        /// </summary>
        /// <param name="Value">Timestamp text from XML metadata.</param>
        /// <returns>Parsed UTC time, or null when the value is missing or invalid.</returns>
        static private DateTime? ParseUtc
            (
            string? Value
            )
        {
            if (DateTime.TryParse(Value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out DateTime Parsed))
                return Parsed.ToUniversalTime();
            return null;
        }

        /// <summary>
        /// Parses a required floating-point attribute on an XML element.
        /// </summary>
        /// <param name="El">Element carrying the attribute.</param>
        /// <param name="Name">Attribute local name.</param>
        /// <returns>Parsed double value.</returns>
        static private double ParseDouble
            (
            XElement El,
            string Name
            )
        {
            return double.Parse(El.Attribute(Name)!.Value, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Parses an optional floating-point attribute, returning NaN when absent or invalid.
        /// </summary>
        /// <param name="El">Element carrying the attribute.</param>
        /// <param name="Name">Attribute local name.</param>
        /// <returns>Parsed double, or NaN when the attribute is missing or not parseable.</returns>
        static private double ParseOptionalAttrDouble
            (
            XElement El,
            string Name
            )
        {
            string? V = El.Attribute(Name)?.Value;
            return double.TryParse(V, NumberStyles.Float, CultureInfo.InvariantCulture, out double Parsed)
                ? Parsed
                : double.NaN;
        }

        /// <summary>
        /// Parses an optional floating-point attribute, returning a default when absent or invalid.
        /// </summary>
        /// <param name="El">Element carrying the attribute.</param>
        /// <param name="Name">Attribute local name.</param>
        /// <param name="Default">Value used when the attribute is missing or not parseable.</param>
        /// <returns>Parsed double or the default.</returns>
        static private double ParseAttrDouble
            (
            XElement El,
            string Name,
            double Default = 0
            )
        {
            string? V = El.Attribute(Name)?.Value;
            return double.TryParse(V, NumberStyles.Float, CultureInfo.InvariantCulture, out double Parsed) ? Parsed : Default;
        }

        /// <summary>
        /// Parses an optional floating-point attribute.
        /// A missing or unreadable attribute uses the default. An empty attribute is an explicit unset.
        /// </summary>
        /// <param name="El">Element carrying the attribute.</param>
        /// <param name="Name">Attribute local name.</param>
        /// <param name="Default">Value used when the attribute is missing or not a number.</param>
        /// <returns>Parsed number, null when the attribute is present and empty, or the default.</returns>
        static private double? ParseAttrNullableDouble
            (
            XElement El,
            string Name,
            double? Default
            )
        {
            XAttribute? Attribute = El.Attribute(Name);
            if (Attribute == null)
                return Default;

            // intent: a saved empty value must stay unset, rather than coming back as the default
            if (string.IsNullOrWhiteSpace(Attribute.Value))
                return null;

            return double.TryParse(Attribute.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double Parsed)
                ? Parsed
                : Default;
        }

        /// <summary>
        /// Parses an optional integer attribute, returning a default when absent or invalid.
        /// </summary>
        /// <param name="El">Element carrying the attribute.</param>
        /// <param name="Name">Attribute local name.</param>
        /// <param name="Default">Value used when the attribute is missing or not parseable.</param>
        /// <returns>Parsed integer or the default.</returns>
        static private int ParseAttrInt
            (
            XElement El,
            string Name,
            int Default = 0
            )
        {
            string? V = El.Attribute(Name)?.Value;
            return int.TryParse(V, NumberStyles.Integer, CultureInfo.InvariantCulture, out int Parsed) ? Parsed : Default;
        }

        /// <summary>
        /// Parses a boolean attribute stored as "true" or "false" text.
        /// </summary>
        /// <param name="El">Element carrying the attribute.</param>
        /// <param name="Name">Attribute local name.</param>
        /// <param name="Default">Value used when the attribute is absent.</param>
        /// <returns>Parsed boolean or the default.</returns>
        static private bool ParseBoolAttr
            (
            XElement El,
            string Name,
            bool Default
            )
        {
            string? V = El.Attribute(Name)?.Value;
            return V == null ? Default : string.Equals(V, "true", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Serializes committed wells, roads, reference points, exclusions, field exits, and the pivot.
        /// </summary>
        /// <param name="Features">Feature set to write.</param>
        /// <returns>Features XML element.</returns>
        static private XElement WriteFeatures
            (
            FieldFeatureSet Features
            )
        {
            XElement El = new XElement(Ns + "Features",
                new XAttribute("nextWell", Features.NextWellNumber.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("nextRoad", Features.NextRoadNumber.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("nextReference", Features.NextReferenceNumber.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("nextObstruction", Features.NextExclusionNumber.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("nextExit", Features.NextExitNumber.ToString(CultureInfo.InvariantCulture)));

            for (int Index = 0; Index < Features.Wells.Count; Index++)
            {
                WellFeature Well = Features.Wells[Index];
                El.Add(new XElement(Ns + "Well",
                    new XAttribute("id", Well.Id),
                    new XAttribute("lat", Well.Latitude.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("lon", Well.Longitude.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("padDiameterM", Well.PadDiameterM.ToString("G17", CultureInfo.InvariantCulture))));
            }

            for (int Index = 0; Index < Features.Roads.Count; Index++)
            {
                RoadFeature Road = Features.Roads[Index];
                XElement RoadEl = new XElement(Ns + "Road",
                    new XAttribute("id", Road.Id),
                    new XAttribute("name", Road.Name),
                    new XAttribute("bedWidthM", Road.BedWidthM.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("heightM", Road.HeightM.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("sideSlope", Road.SideSlope.ToString("G17", CultureInfo.InvariantCulture)));
                for (int VertexIndex = 0; VertexIndex < Road.Vertices.Count; VertexIndex++)
                {
                    FeatureVertex Vertex = Road.Vertices[VertexIndex];
                    RoadEl.Add(new XElement(Ns + "Vertex",
                        new XAttribute("lat", Vertex.Latitude.ToString("G17", CultureInfo.InvariantCulture)),
                        new XAttribute("lon", Vertex.Longitude.ToString("G17", CultureInfo.InvariantCulture))));
                }

                El.Add(RoadEl);
            }

            for (int Index = 0; Index < Features.ReferencePoints.Count; Index++)
            {
                ReferencePointFeature Point = Features.ReferencePoints[Index];
                El.Add(new XElement(Ns + "ReferencePoint",
                    new XAttribute("id", Point.Id),
                    new XAttribute("name", Point.Name),
                    new XAttribute("lat", Point.Latitude.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("lon", Point.Longitude.ToString("G17", CultureInfo.InvariantCulture))));
            }

            // The file keeps the first name of the feature, so older projects and older versions of Designer still open.
            foreach (ExclusionFeature Exclusion in Features.Exclusions)
            {
                XElement ExclusionEl = new XElement(Ns + "Obstruction",
                    new XAttribute("id", Exclusion.Id),
                    new XAttribute("name", Exclusion.Name));
                if (Exclusion.IsIgnored)
                    ExclusionEl.Add(new XAttribute("ignore", "true"));
                foreach (FeatureVertex Vertex in Exclusion.Vertices)
                {
                    ExclusionEl.Add(new XElement(Ns + "Vertex",
                        new XAttribute("lat", Vertex.Latitude.ToString("G17", CultureInfo.InvariantCulture)),
                        new XAttribute("lon", Vertex.Longitude.ToString("G17", CultureInfo.InvariantCulture))));
                }

                El.Add(ExclusionEl);
            }

            foreach (FieldExitFeature Exit in Features.Exits)
            {
                XElement ExitEl = new XElement(Ns + "FieldExit",
                    new XAttribute("id", Exit.Id),
                    new XAttribute("name", Exit.Name),
                    new XAttribute("depthM", Exit.DepthM.ToString("G17", CultureInfo.InvariantCulture)));
                if (Exit.IsFinal)
                    ExitEl.Add(new XAttribute("final", "true"));
                ExitEl.Add(Exit.Clicks.Select(Place => WritePlace("Click", Place)));
                ExitEl.Add(Exit.Path.Select(Place => WritePlace("Vertex", Place)));
                El.Add(ExitEl);
            }

            if (Features.Pivot is PivotFeature Pivot)
            {
                El.Add(new XElement(Ns + "Pivot",
                    Attr("lat", Pivot.Latitude),
                    Attr("lon", Pivot.Longitude),
                    Attr("armLengthM", Pivot.ArmLengthM),
                    BoolAttr("fitArm", Pivot.IsFitted),
                    Attr("armWidthM", Pivot.ArmWidthM),
                    Attr("angleDeg", Pivot.AngleDeg)));
            }

            return El;
        }

        /// <summary>
        /// Serializes one place.
        /// </summary>
        /// <param name="Name">Element name.</param>
        /// <param name="Place">Place in decimal degrees.</param>
        /// <returns>The element.</returns>
        static private XElement WritePlace
            (
            string Name,
            FeatureVertex Place
            )
        {
            return new XElement(Ns + Name,
                new XAttribute("lat", Place.Latitude.ToString("G17", CultureInfo.InvariantCulture)),
                new XAttribute("lon", Place.Longitude.ToString("G17", CultureInfo.InvariantCulture)));
        }

        /// <summary>
        /// Reads the places in an element.
        /// </summary>
        /// <param name="El">Element that holds them.</param>
        /// <param name="Name">Name of the element of one place.</param>
        /// <returns>The places, in order.</returns>
        static private List<FeatureVertex> ReadPlaces
            (
            XElement El,
            string Name
            )
        {
            return El.Elements(Ns + Name)
                .Select(PlaceEl => new FeatureVertex(ParseAttrDouble(PlaceEl, "lat"), ParseAttrDouble(PlaceEl, "lon")))
                .ToList();
        }

        /// <summary>
        /// Reads committed wells, roads, reference points, exclusions, field exits, and the pivot into the project.
        /// </summary>
        /// <param name="El">Features element.</param>
        /// <param name="Project">Project that receives the features.</param>
        static private void ReadFeatures
            (
            XElement El,
            ProjectDocument Project
            )
        {
            List<WellFeature> Wells = new List<WellFeature>();
            foreach (XElement WellEl in El.Elements(Ns + "Well"))
            {
                string Id = ParseAttrString(WellEl, "id", "");
                if (string.IsNullOrWhiteSpace(Id))
                    continue;

                Wells.Add(new WellFeature(
                    Id,
                    ParseAttrDouble(WellEl, "lat"),
                    ParseAttrDouble(WellEl, "lon"),
                    ParseAttrDouble(WellEl, "padDiameterM", FieldFeatureSet.DefaultPadDiameterM)));
            }

            List<RoadFeature> Roads = new List<RoadFeature>();
            foreach (XElement RoadEl in El.Elements(Ns + "Road"))
            {
                string Id = ParseAttrString(RoadEl, "id", "");
                if (string.IsNullOrWhiteSpace(Id))
                    continue;

                List<FeatureVertex> Vertices = new List<FeatureVertex>();
                foreach (XElement VertexEl in RoadEl.Elements(Ns + "Vertex"))
                    Vertices.Add(new FeatureVertex(ParseAttrDouble(VertexEl, "lat"), ParseAttrDouble(VertexEl, "lon")));

                // A road without both ends is not stored.
                if (Vertices.Count < FieldFeatureSet.MIN_ROAD_VERTICES)
                    continue;

                // Older files stored the bed as crownWidthM and had no height or side slope.
                double BedWidthM = RoadEl.Attribute("bedWidthM") != null
                    ? ParseAttrDouble(RoadEl, "bedWidthM", RoadCrossSection.DefaultBedWidthM(0.0, RoadCrossSection.DEFAULT_SIDE_SLOPE))
                    : ParseAttrDouble(RoadEl, "crownWidthM", RoadCrossSection.DefaultBedWidthM(0.0, RoadCrossSection.DEFAULT_SIDE_SLOPE));
                Roads.Add(new RoadFeature(
                    Id,
                    Vertices,
                    BedWidthM,
                    ParseAttrDouble(RoadEl, "heightM", RoadCrossSection.DefaultHeightM),
                    ParseAttrDouble(RoadEl, "sideSlope", RoadCrossSection.DEFAULT_SIDE_SLOPE),
                    ParseAttrString(RoadEl, "name", "")));
            }

            List<ReferencePointFeature> ReferencePoints = new List<ReferencePointFeature>();
            foreach (XElement PointEl in El.Elements(Ns + "ReferencePoint"))
            {
                string Id = ParseAttrString(PointEl, "id", "");
                if (string.IsNullOrWhiteSpace(Id))
                    continue;

                ReferencePoints.Add(new ReferencePointFeature(
                    Id,
                    ParseAttrString(PointEl, "name", ReferencePointFeature.DefaultName(1)),
                    ParseAttrDouble(PointEl, "lat"),
                    ParseAttrDouble(PointEl, "lon")));
            }

            List<ExclusionFeature> Exclusions = new List<ExclusionFeature>();
            foreach (XElement ExclusionEl in El.Elements(Ns + "Obstruction"))
            {
                string Id = ParseAttrString(ExclusionEl, "id", "");
                List<FeatureVertex> Vertices = ExclusionEl.Elements(Ns + "Vertex")
                    .Select(VertexEl => new FeatureVertex(ParseAttrDouble(VertexEl, "lat"), ParseAttrDouble(VertexEl, "lon")))
                    .ToList();
                // An outline without an inside is not stored.
                if (string.IsNullOrWhiteSpace(Id) || (Vertices.Count < FieldFeatureSet.MIN_EXCLUSION_VERTICES))
                    continue;

                Exclusions.Add(new ExclusionFeature(Id, Vertices, ExclusionFeature.WithoutOldDefault(Id, ParseAttrString(ExclusionEl, "name", "")))
                {
                    IsIgnored = string.Equals(ExclusionEl.Attribute("ignore")?.Value, "true", StringComparison.OrdinalIgnoreCase)
                });
            }

            List<FieldExitFeature> Exits = new List<FieldExitFeature>();
            foreach (XElement ExitEl in El.Elements(Ns + "FieldExit"))
            {
                string Id = ParseAttrString(ExitEl, "id", "");
                List<FeatureVertex> Clicks = ReadPlaces(ExitEl, "Click");
                List<FeatureVertex> Path = ReadPlaces(ExitEl, "Vertex");
                if (string.IsNullOrWhiteSpace(Id) || (Clicks.Count == 0) || (Path.Count == 0))
                    continue;

                Exits.Add(new FieldExitFeature(
                    Id,
                    Clicks,
                    Path,
                    ParseAttrDouble(ExitEl, "depthM", FieldExitFeature.DEFAULT_DEPTH_M),
                    ParseAttrString(ExitEl, "name", ""))
                {
                    IsFinal = string.Equals(ExitEl.Attribute("final")?.Value, "true", StringComparison.OrdinalIgnoreCase)
                });
            }

            PivotFeature? Pivot = null;
            if (El.Element(Ns + "Pivot") is XElement PivotEl)
            {
                Pivot = new PivotFeature
                {
                    Latitude = ParseAttrDouble(PivotEl, "lat"),
                    Longitude = ParseAttrDouble(PivotEl, "lon"),
                    ArmLengthM = ParseAttrDouble(PivotEl, "armLengthM"),
                    IsFitted = ParseBoolAttr(PivotEl, "fitArm", false),
                    ArmWidthM = ParseAttrDouble(PivotEl, "armWidthM", PivotFeature.DEFAULT_ARM_WIDTH_M),
                    AngleDeg = ParseAttrDouble(PivotEl, "angleDeg")
                };
            }

            Project.Features.Restore(
                Wells,
                Roads,
                ReferencePoints,
                ParseAttrInt(El, "nextWell", 1),
                ParseAttrInt(El, "nextRoad", 1),
                ParseAttrInt(El, "nextReference", 1),
                Exclusions,
                ParseAttrInt(El, "nextObstruction", 1),
                Exits,
                ParseAttrInt(El, "nextExit", 1),
                Pivot);
            Project.ApplyIgnoredAreas();
        }

        /// <summary>
        /// Serializes the slice lines.
        /// </summary>
        /// <param name="Slices">Slice lines to write.</param>
        /// <returns>Slices XML element.</returns>
        static private XElement WriteSlices
            (
            SliceSet Slices
            )
        {
            XElement El = new XElement(Ns + "Slices",
                new XAttribute("next", Slices.NextNumber.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("lockAxes", Slices.LockAxes ? "true" : "false"));
            foreach (SliceLine Line in Slices.Lines)
            {
                XElement SliceEl = new XElement(Ns + "Slice",
                    new XAttribute("id", Line.Id),
                    new XAttribute("name", Line.Name),
                    new XAttribute("kind", Line.Kind.ToString()),
                    new XAttribute("startLat", Line.Ends.StartLatitude.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("startLon", Line.Ends.StartLongitude.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("endLat", Line.Ends.EndLatitude.ToString("G17", CultureInfo.InvariantCulture)),
                    new XAttribute("endLon", Line.Ends.EndLongitude.ToString("G17", CultureInfo.InvariantCulture)));
                if (Line.IsFlipped)
                    SliceEl.Add(new XAttribute("flipped", "true"));
                El.Add(SliceEl);
            }

            return El;
        }

        /// <summary>
        /// Reads the slice lines into the project.
        /// </summary>
        /// <param name="El">Slices element.</param>
        /// <param name="Project">Project that receives the lines.</param>
        static private void ReadSlices
            (
            XElement El,
            ProjectDocument Project
            )
        {
            List<SliceLine> Lines = new List<SliceLine>();
            foreach (XElement SliceEl in El.Elements(Ns + "Slice"))
            {
                string Id = ParseAttrString(SliceEl, "id", "");
                if (string.IsNullOrWhiteSpace(Id) || !Enum.TryParse(ParseAttrString(SliceEl, "kind", ""), out SliceKind Kind))
                    continue;

                Lines.Add(new SliceLine(
                    Id,
                    ParseAttrString(SliceEl, "name", Id),
                    Kind,
                    new SliceEnds(
                        ParseAttrDouble(SliceEl, "startLat"),
                        ParseAttrDouble(SliceEl, "startLon"),
                        ParseAttrDouble(SliceEl, "endLat"),
                        ParseAttrDouble(SliceEl, "endLon")))
                {
                    IsFlipped = ParseBoolAttr(SliceEl, "flipped", false)
                });
            }

            Project.Slices.Restore(Lines, ParseAttrInt(El, "next", 1));
            Project.Slices.LockAxes = ParseBoolAttr(El, "lockAxes", true);
        }

        /// <summary>
        /// Serializes water settings and persisted cache payloads to XML (WATER-SPEC Appendix A).
        /// </summary>
        /// <param name="Project">Project whose water state is written.</param>
        /// <returns>Water XML element.</returns>
        static private XElement WriteWater
            (
            ProjectDocument Project
            )
        {
            WaterSettings Settings = Project.Water.Settings;
            XElement WaterEl = new XElement(Ns + "Water",
                new XAttribute("pondingRainfallMm", Settings.PondingRainfallMm.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("pondingCurveNumber", Settings.PondingCurveNumber.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("minimumPondDepthMm", Settings.MinimumPondDepthMm.ToString(CultureInfo.InvariantCulture)));
            if ((Settings.Soil is SoilType Soil) && (Settings.Wetness is SoilWetness Wetness))
                WaterEl.Add(new XAttribute("soil", Soil), new XAttribute("wetness", Wetness));

            if (Project.Water.ExistingSurfaceCache is WaterLayerCacheEntry Existing &&
                Existing.IsValidForDisplay())
                WaterEl.Add(WriteWaterCacheElement("Existing", Existing));

            if (Project.Water.ProposedSurfaceCache is WaterLayerCacheEntry Proposed &&
                Proposed.IsValidForDisplay())
                WaterEl.Add(WriteWaterCacheElement("Proposed", Proposed));

            return WaterEl;
        }

        /// <summary>
        /// Serializes one persisted water cache child element with BASE64 payload text.
        /// </summary>
        /// <param name="LocalName">Existing or Proposed element name.</param>
        /// <param name="Entry">Cache entry to write.</param>
        /// <returns>Cache XML element.</returns>
        static private XElement WriteWaterCacheElement
            (
            string LocalName,
            WaterLayerCacheEntry Entry
            )
        {
            byte[] Blob = Entry.PayloadBlob.Length > 0 ? Entry.PayloadBlob : WaterLayerBlobCodec.Encode(Entry);
            return new XElement(Ns + LocalName,
                new XAttribute("pondingRainfallMm", Entry.PondingRainfallMm.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("pondingCurveNumber", Entry.PondingCurveNumber.ToString(CultureInfo.InvariantCulture)),
                new XElement(Ns + "Payload", WaterLayerBlobCodec.EncodeBase64(Blob)));
        }

        /// <summary>
        /// Deserializes water settings and cache payloads from XML.
        /// </summary>
        /// <param name="El">Water XML element.</param>
        /// <param name="Project">Project receiving water state.</param>
        static private void ReadWater
            (
            XElement El,
            ProjectDocument Project
            )
        {
            Project.Water.Settings.PondingRainfallMm = ParseRainfallAttr(El, "pondingRainfallMm", WaterConstants.DEFAULT_PONDING_RAINFALL_MM);
            Project.Water.Settings.PondingCurveNumber = ParseUIntAttr(El, "pondingCurveNumber", WaterConstants.DEFAULT_PONDING_CURVE_NUMBER);
            Project.Water.Settings.MinimumPondDepthMm = ParseUIntAttr(El, "minimumPondDepthMm", WaterConstants.DEFAULT_MINIMUM_POND_DEPTH_MM);
            if (Enum.TryParse(El.Attribute("soil")?.Value, out SoilType Soil) && Enum.IsDefined(Soil) &&
                Enum.TryParse(El.Attribute("wetness")?.Value, out SoilWetness Wetness) && Enum.IsDefined(Wetness))
            {
                Project.Water.Settings.Soil = Soil;
                Project.Water.Settings.Wetness = Wetness;
            }

            XElement? ExistingEl = El.Element(Ns + "Existing");
            if (ExistingEl != null)
                Project.Water.ExistingSurfaceCache = ReadWaterCacheElement(Project, ExistingEl, WaterBasisSurfaceKind.Existing);

            XElement? ProposedEl = El.Element(Ns + "Proposed");
            if (ProposedEl != null)
                Project.Water.ProposedSurfaceCache = ReadWaterCacheElement(Project, ProposedEl, WaterBasisSurfaceKind.Proposed);
        }

        /// <summary>
        /// Deserializes one Existing or Proposed cache element.
        /// </summary>
        /// <param name="El">Cache XML element.</param>
        /// <param name="BasisSurface">Basis surface kind for the cache entry.</param>
        /// <returns>Valid cache entry, or null when payload decoding fails.</returns>
        static private WaterLayerCacheEntry? ReadWaterCacheElement
            (
            ProjectDocument Project,
            XElement El,
            WaterBasisSurfaceKind BasisSurface
            )
        {
            string? PayloadText = El.Element(Ns + "Payload")?.Value;
            if (!WaterLayerBlobCodec.TryDecodeBase64(PayloadText ?? string.Empty, out byte[] Blob))
                return null;

            WaterLayerCacheEntry Entry = new WaterLayerCacheEntry
            {
                BasisSurface = BasisSurface,
                PondingRainfallMm = ParseRainfallAttr(El, "pondingRainfallMm", WaterConstants.DEFAULT_PONDING_RAINFALL_MM),
                PondingCurveNumber = ParseUIntAttr(El, "pondingCurveNumber", WaterConstants.DEFAULT_PONDING_CURVE_NUMBER),
                PayloadBlob = Blob,
            };

            if (!WaterLayerBlobCodec.TryDecode(Blob, Entry, Project.Water.Settings))
                return null;

            WaterLayerCacheGeography.TryRestoreFromProject(Project, Entry, BasisSurface);
            return Entry.IsValidForDisplay() ? Entry : null;
        }

        /// <summary>
        /// Parses an optional string attribute, returning a default when absent.
        /// </summary>
        /// <param name="El">Element carrying the attribute.</param>
        /// <param name="Name">Attribute local name.</param>
        /// <param name="Default">Value used when the attribute is missing.</param>
        /// <returns>Attribute text or the default.</returns>
        static private string ParseAttrString
            (
            XElement El,
            string Name,
            string Default
            )
        {
            return El.Attribute(Name)?.Value ?? Default;
        }

        /// <summary>
        /// Reads rainfall in millimetres.
        /// </summary>
        /// <param name="El">Element carrying the attribute.</param>
        /// <param name="Name">Attribute local name.</param>
        /// <param name="Default">Value used when the attribute is missing or invalid.</param>
        /// <returns>The rainfall or the default.</returns>
        static private double ParseRainfallAttr
            (
            XElement El,
            string Name,
            double Default
            )
        {
            string? Value = El.Attribute(Name)?.Value;
            return double.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double Parsed) && double.IsFinite(Parsed) && (Parsed >= 0.0)
                ? Parsed
                : Default;
        }

        /// <summary>
        /// Parses an optional unsigned integer attribute.
        /// </summary>
        /// <param name="El">Element carrying the attribute.</param>
        /// <param name="Name">Attribute local name.</param>
        /// <param name="Default">Value used when the attribute is missing or invalid.</param>
        /// <returns>Parsed unsigned integer or the default.</returns>
        static private uint ParseUIntAttr
            (
            XElement El,
            string Name,
            uint Default
            )
        {
            string? Value = El.Attribute(Name)?.Value;
            return uint.TryParse(Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint Parsed) ? Parsed : Default;
        }
    }
}
