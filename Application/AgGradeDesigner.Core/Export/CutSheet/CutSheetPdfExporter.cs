using System.Globalization;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Units;

using SkiaSharp;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// Writes a cut sheet: a PDF that explains a leveling project to a contractor or the USDA.
    /// </summary>
    public sealed partial class CutSheetPdfExporter
    {
        /// <summary>Extension of the file.</summary>
        public const string FILE_EXTENSION = ".pdf";

        /// <summary>Note when the volumes leave out the roads and pads.</summary>
        public const string FEATURES_LEFT_OUT = "Dirt for the roads and well pads is not in these volumes.";

        /// <summary>Width of a landscape letter page in points.</summary>
        private const float PAGE_WIDTH = 792.0f;

        /// <summary>Height of a landscape letter page in points.</summary>
        private const float PAGE_HEIGHT = 612.0f;

        /// <summary>Margin in points. Every office printer can print inside it.</summary>
        private const float MARGIN = 30.0f;

        /// <summary>Top of the maps on the pages after the first.</summary>
        private const float BODY_TOP = 58.0f;

        /// <summary>Bottom of the maps.</summary>
        private const float BODY_BOTTOM = 576.0f;

        /// <summary>Width of the column beside a map.</summary>
        private const float SIDE_WIDTH = 172.0f;

        /// <summary>Width of the column beside the site plan, which holds tables.</summary>
        private const float TABLE_WIDTH = 288.0f;

        /// <summary>Space between a map and the column beside it.</summary>
        private const float GUTTER = 18.0f;

        /// <summary>Dots per inch for anything Skia has to turn into a picture.</summary>
        private const float RASTER_DPI = 300.0f;

        /// <summary>Largest slope that is written as level, in percent.</summary>
        private const double LEVEL_PERCENT = 0.0005;

        /// <summary>Share of white in the colours under the stake numbers.</summary>
        private const double STAKE_LIGHTEN = 0.45;

        /// <summary>Most contours on a map.</summary>
        private const int MOST_CONTOURS = 25;

        private readonly ProjectDocument _Project;
        private readonly CutSheetUnits _Units;
        private readonly CutSheetSummary _Summary;

        /// <summary>Same field without its roads and well pads, or null when the summary does not have them either.</summary>
        private readonly CutSheetSummary? _Without;

        /// <summary>Pipeline that a ridge protects, or null without one.</summary>
        private readonly CutSheetPipeline? _Pipeline;
        private readonly CutSheetInk _Ink;
        private readonly byte[]? _LogoPng;
        private readonly DateTime _Date;
        private CutSheetAerial? _Aerial;
        private int _Sheet;

        /// <summary>Height of the rows beside the map on the first page, as a share of the usual height.</summary>
        private float _RowScale = 1.0f;
        private int _SheetCount;

        private CutSheetPdfExporter
            (
            ProjectDocument Project,
            CutSheetSurface Surface,
            CutSheetUnits Units,
            CutSheetInk Ink,
            byte[]? LogoPng,
            DateTime Date
            )
        {
            _Project = Project;
            _Units = Units;
            CutSheetSurface? Without = Surface.IncludesFeatures ? CutSheetSurface.WithoutFeatures(Project) : null;
            _Summary = CutSheetSummary.Build(Project, Units, Surface, Without);
            _Without = Without == null ? null : CutSheetSummary.Build(Project, Units, Without, Surface);
            _Pipeline = CutSheetPipeline.Measure(Project, Surface, Units);
            _Ink = Ink;
            _LogoPng = LogoPng;
            _Date = Date;
        }

        /// <summary>
        /// Writes the cut sheet.
        /// </summary>
        /// <param name="FilePath">File to write.</param>
        /// <param name="Project">Project with a design.</param>
        /// <param name="System">Units.</param>
        /// <param name="Assets">Fonts and logo.</param>
        /// <param name="Tiles">Imagery service, or null to leave out the aerial photo.</param>
        /// <param name="Date">Date to print.</param>
        /// <returns>Things the user should know about the file, or none.</returns>
        /// <exception cref="InvalidOperationException">There is no proposed surface.</exception>
        static public async Task<IReadOnlyList<string>> ExportAsync
            (
            string FilePath,
            ProjectDocument Project,
            DisplayUnitSystem System,
            CutSheetAssets Assets,
            SatelliteTileService? Tiles,
            DateTime Date
            )
        {
            using CutSheetInk Ink = new CutSheetInk(Assets);
            CutSheetPdfExporter Exporter = new CutSheetPdfExporter(Project, FindGround(Project), new CutSheetUnits(System), Ink, Assets.LogoPng, Date);
            if (Tiles != null)
            {
                // The first page's map is taller for its width than the site plan, so the photo covers what both show.
                SKRect Area = SKRect.Union(Exporter.CreateMap(Exporter.FirstMapRect).Shown, Exporter.CreateMap(SiteMapRect).Shown);
                Exporter._Aerial = await CutSheetAerial.FetchAsync(Tiles, Exporter._Summary.Frame, Area).ConfigureAwait(false);
            }

            // Drawn in memory first, so a failure never leaves half a file or damages the last one.
            byte[] Bytes = Exporter.Draw();
            await File.WriteAllBytesAsync(FilePath, Bytes).ConfigureAwait(false);

            List<string> Notes = new List<string>();
            if (Exporter.LeavesOutFeatures)
                Notes.Add(FEATURES_LEFT_OUT + " They could not be built into the design. Generate a haul plan to see why.");
            if (Exporter._Pipeline is { IsClear: false } Cut)
                Notes.Add("Warning: " + Exporter.DescribePipelineCut(Cut) + " The pipeline sheets say so too.");
            if (Tiles != null && Exporter._Aerial == null)
                Notes.Add("The aerial photo could not be downloaded, so the maps have a plain background.");
            return Notes;
        }

        /// <summary>
        /// Builds a file name from the project.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <returns>Suggested file name.</returns>
        static public string SuggestFileName
            (
            ProjectDocument Project
            )
        {
            return Project.DisplayName + " cut sheet" + FILE_EXTENSION;
        }

        /// <summary>Place of the map on the first page.</summary>
        private SKRect FirstMapRect => new SKRect(MARGIN, 146.0f + PropertyRoom, 436.0f, BODY_BOTTOM);

        /// <summary>Height of the line with the landowner and USDA numbers, or zero when none are filled in.</summary>
        private float PropertyRoom => _Project.Property.IsEmpty ? 0.0f : 13.0f;

        /// <summary>Place of the map on the site plan.</summary>
        static private SKRect SiteMapRect => new SKRect(MARGIN, BODY_TOP, PAGE_WIDTH - MARGIN - TABLE_WIDTH - GUTTER, BODY_BOTTOM);

        /// <summary>Place of the map on the other pages.</summary>
        static private SKRect WideMapRect => new SKRect(MARGIN, BODY_TOP, PAGE_WIDTH - MARGIN - SIDE_WIDTH - GUTTER, BODY_BOTTOM);

        /// <summary>Whether the field has roads or pads that are not in the volumes.</summary>
        private bool LeavesOutFeatures => (_Summary.Roads.Count > 0 || _Project.Features.Wells.Count > 0) && !_Summary.Surface.IncludesFeatures;

        /// <summary>
        /// Fits the field into a part of a page.
        /// </summary>
        /// <param name="Rect">Part of the page.</param>
        /// <returns>Map.</returns>
        private CutSheetMap CreateMap
            (
            SKRect Rect
            )
        {
            return CreateMap(Rect, _Summary);
        }

        /// <summary>
        /// Fits the field into a part of a page.
        /// </summary>
        /// <param name="Rect">Part of the page.</param>
        /// <param name="Summary">Ground to show.</param>
        /// <returns>Map.</returns>
        private CutSheetMap CreateMap
            (
            SKRect Rect,
            CutSheetSummary Summary
            )
        {
            const float ROOM = 24.0f;
            return new CutSheetMap(Summary, _Units, _Ink, Rect, ROOM);
        }

        /// <summary>
        /// Draws every page.
        /// </summary>
        /// <returns>PDF file.</returns>
        private byte[] Draw
            (
            )
        {
            List<List<CutSheetTable>> Tables = CutSheetTable.Paginate(BuildTables(), BODY_BOTTOM - BODY_TOP, BODY_BOTTOM - BODY_TOP);
            List<Action<SKCanvas>> Pages = new List<Action<SKCanvas>>
            {
                DrawSummary,
                Canvas => DrawSitePlan(Canvas, Tables[0])
            };
            if (_Without != null)
                Pages.Add(DrawComparison);
            Pages.Add(Canvas => DrawGround(Canvas, _Summary, false));
            foreach (CutSheetSummary Ground in Grounds)
                Pages.Add(Canvas => DrawGround(Canvas, Ground, true));
            foreach (CutSheetSummary Ground in Grounds)
                Pages.Add(Canvas => DrawStakes(Canvas, Ground));
            AddPipelinePages(Pages);
            AddSlicePages(Pages);

            // What does not fit beside the site plan goes on pages of its own, two columns to a page.
            for (int Column = 1; Column < Tables.Count; Column += 2)
            {
                int First = Column;
                Pages.Add(Canvas => DrawMoreTables(Canvas, Tables.Skip(First).Take(2).ToList()));
            }

            _SheetCount = Pages.Count;
            using MemoryStream Stream = new MemoryStream();
            SKDocumentPdfMetadata Metadata = new SKDocumentPdfMetadata
            {
                Title = _Project.DisplayName + " cut sheet",
                Subject = "Land leveling cut sheet",
                Creator = ProjectDocument.APPLICATION_NAME,
                Producer = ProjectDocument.APPLICATION_NAME,
                RasterDpi = RASTER_DPI,
                EncodingQuality = SKDocumentPdfMetadata.DefaultEncodingQuality
            };
            using (SKDocument Document = SKDocument.CreatePdf(Stream, Metadata)
                ?? throw new InvalidOperationException("The PDF could not be created."))
            {
                for (int Index = 0; Index < Pages.Count; Index++)
                {
                    _Sheet = Index + 1;
                    SKCanvas Canvas = Document.BeginPage(PAGE_WIDTH, PAGE_HEIGHT);
                    Pages[Index](Canvas);
                    DrawFooter(Canvas);
                    Document.EndPage();
                }

                Document.Close();
            }

            return Stream.ToArray();
        }

        /// <summary>
        /// Draws the first page: the whole job at a glance.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        private void DrawSummary
            (
            SKCanvas Canvas
            )
        {
            const float TITLE_SIZE = 25.0f;
            const float TITLE_BASE = 52.0f;
            const float LINE_SIZE = 9.5f;
            const float LINE_BASE = 69.0f;
            const float TILES_TOP = 86.0f;
            const float PROPERTY_BASE = 84.5f;
            const float SECTION_GAP = 12.0f;
            const float TIGHTEST_ROWS = 0.72f;
            const float ROW_SCALE_STEP = 0.02f;
            const float LAST_LINE_SLACK = 8.0f;
            const float LOGO_HEIGHT = 46.0f;
            const float LOGO_TOP = 24.0f;
            DrawAccent(Canvas);
            float LogoWidth = 0.0f;
            if (_LogoPng != null)
            {
                using SKImage? Logo = SKImage.FromEncodedData(_LogoPng);
                if (Logo != null)
                {
                    LogoWidth = LOGO_HEIGHT * Logo.Width / Logo.Height;
                    Canvas.DrawImage(
                        Logo,
                        SKRect.Create(PAGE_WIDTH - MARGIN - LogoWidth, LOGO_TOP, LogoWidth, LOGO_HEIGHT),
                        new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                }
            }

            float Room = PAGE_WIDTH - (2.0f * MARGIN) - LogoWidth - GUTTER;
            _Ink.Draw(Canvas, _Ink.Shorten(_Project.DisplayName, CutSheetWeight.Bold, TITLE_SIZE, Room), MARGIN, TITLE_BASE, CutSheetWeight.Bold, TITLE_SIZE, CutSheetInk.Text);
            string Line = "Land leveling cut sheet  ·  " + DateText + "  ·  ";
            _Ink.Draw(Canvas, Line, MARGIN, LINE_BASE, CutSheetWeight.Regular, LINE_SIZE, CutSheetInk.Muted);
            DrawMapLink(Canvas, MARGIN + _Ink.Measure(Line, CutSheetWeight.Regular, LINE_SIZE), LINE_BASE, LINE_SIZE);
            DrawProperty(Canvas, PROPERTY_BASE);
            DrawTiles(Canvas, TILES_TOP + PropertyRoom);

            CutSheetMap Map = CreateMap(FirstMapRect);
            Map.DrawBackground(Canvas, _Aerial);
            Map.DrawBands(Canvas, _Summary.DepthBands, (ExistingM, ProposedM) => ProposedM - ExistingM);
            Map.DrawObstructions(Canvas, _Project);
            Map.DrawRoads(Canvas, _Project);
            Map.DrawBoundary(Canvas, _Aerial != null);
            Map.DrawFeatures(Canvas, _Project, false);
            Map.DrawExtremes(Canvas);
            Map.DrawFrame(Canvas, _Aerial != null);

            float Left = FirstMapRect.Right + GUTTER;
            float Width = PAGE_WIDTH - MARGIN - Left;
            float DrawColumn(SKCanvas Target)
            {
                float Top = DrawGrade(Target, Left, FirstMapRect.Top, Width) + (SECTION_GAP * _RowScale);
                Top = DrawDepthTable(Target, Left, Top, Width) + (SECTION_GAP * _RowScale);
                return DrawNotes(Target, Left, Top, Width);
            }

            // A ridge has many settings. The rows move closer together until the notes fit above the bottom of the page.
            using (SKNoDrawCanvas Trial = new SKNoDrawCanvas((int)PAGE_WIDTH, (int)PAGE_HEIGHT))
            {
                while (_RowScale > TIGHTEST_ROWS && DrawColumn(Trial) > BODY_BOTTOM + LAST_LINE_SLACK)
                    _RowScale -= ROW_SCALE_STEP;
            }

            DrawColumn(Canvas);
            _RowScale = 1.0f;
        }

        /// <summary>
        /// Writes the landowner, county, farm and tract on one line. Blank ones are left out.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Y">Baseline.</param>
        private void DrawProperty
            (
            SKCanvas Canvas,
            float Y
            )
        {
            const float TEXT_SIZE = 9.5f;
            const float NAME_GAP = 5.0f;
            const float ITEM_GAP = 20.0f;
            PropertyDetails Property = _Project.Property;
            List<(string Name, string Value)> Items = new[]
            {
                ("Landowner", Property.Landowner),
                ("County", Property.County),
                ("Farm", Property.FarmNumber),
                ("Tract", Property.TractNumber)
            }.Where(Item => Item.Item2.Length > 0).ToList();

            float NameWidth(string Name) => _Ink.Measure(Name, CutSheetWeight.Regular, TEXT_SIZE) + NAME_GAP;
            float ValueWidth(string Value) => _Ink.Measure(Value, CutSheetWeight.SemiBold, TEXT_SIZE);

            // The longest one gives way first, so the short numbers are never cut.
            for (int Pass = 0; Pass < Items.Count; Pass++)
            {
                float Over = Items.Sum(Item => NameWidth(Item.Name) + ValueWidth(Item.Value) + ITEM_GAP) - ITEM_GAP - (PAGE_WIDTH - (2.0f * MARGIN));
                if (Over <= 0.0f)
                    break;

                int Longest = Enumerable.Range(0, Items.Count).MaxBy(Index => ValueWidth(Items[Index].Value));
                (string Name, string Value) = Items[Longest];
                float Fair = ((PAGE_WIDTH - (2.0f * MARGIN)) / Items.Count) - NameWidth(Name) - ITEM_GAP;
                Items[Longest] = (Name, _Ink.Shorten(Value, CutSheetWeight.SemiBold, TEXT_SIZE, Math.Max(Fair, ValueWidth(Value) - Over)));
            }

            float X = MARGIN;
            foreach ((string Name, string Value) in Items)
            {
                _Ink.Draw(Canvas, Name, X, Y, CutSheetWeight.Regular, TEXT_SIZE, CutSheetInk.Muted);
                X += NameWidth(Name);
                _Ink.Draw(Canvas, Value, X, Y, CutSheetWeight.SemiBold, TEXT_SIZE, CutSheetInk.Text);
                X += ValueWidth(Value) + ITEM_GAP;
            }
        }

        /// <summary>Date as text.</summary>
        private string DateText => _Date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);

        /// <summary>
        /// Writes the field's place as a link to a map.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="X">Left edge.</param>
        /// <param name="Y">Baseline.</param>
        /// <param name="Size">Text size.</param>
        private void DrawMapLink
            (
            SKCanvas Canvas,
            float X,
            float Y,
            float Size
            )
        {
            double Latitude = _Summary.Frame.OriginLatitude;
            double Longitude = _Summary.Frame.OriginLongitude;
            string Place = string.Format(
                CultureInfo.InvariantCulture,
                "{0:F6}° {1}, {2:F6}° {3}",
                Math.Abs(Latitude),
                Latitude >= 0.0 ? "N" : "S",
                Math.Abs(Longitude),
                Longitude >= 0.0 ? "E" : "W");
            string Link = string.Format(
                CultureInfo.InvariantCulture,
                "https://www.google.com/maps/search/?api=1&query={0:F7}%2C{1:F7}",
                Latitude,
                Longitude);
            _Ink.Draw(Canvas, Place, X, Y, CutSheetWeight.SemiBold, Size, CutSheetInk.Green);
            Canvas.DrawUrlAnnotation(new SKRect(X, Y - Size, X + _Ink.Measure(Place, CutSheetWeight.SemiBold, Size), Y + (Size * 0.3f)), Link);
        }

        /// <summary>
        /// Draws the headline numbers.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Top">Top edge.</param>
        private void DrawTiles
            (
            SKCanvas Canvas,
            float Top
            )
        {
            const float HEIGHT = 46.0f;
            const float GAP = 8.0f;
            const float PAD = 9.0f;
            const float FIGURE_SIZE = 17.0f;
            const float UNIT_SIZE = 8.5f;
            const float LABEL_SIZE = 7.5f;
            string PerArea = $"{_Units.Volume}/{_Units.Area}";
            double Acres = _Units.ToArea(_Summary.AreaM2);
            (string Label, string Figure, string Unit, SKColor Mark)[] Tiles =
            {
                ("Field area", _Units.FormatArea(_Summary.AreaM2), _Units.Area, CutSheetInk.Green),
                ("Cut", _Units.FormatVolume(_Summary.CutM3), _Units.Volume, CutSheetInk.Cut),
                ("Cut per " + (_Units.Area == "ac" ? "acre" : "hectare"), CutSheetUnits.Format(_Units.ToVolume(_Summary.CutM3) / Acres, "N0"), PerArea, CutSheetInk.Cut),
                ("Fill", _Units.FormatVolume(_Summary.FillM3), _Units.Volume, CutSheetInk.Fill),
                ("Cut to fill", _Summary.CutFillRatio is double Ratio ? CutSheetUnits.Format(Ratio, "F2") : "–", ": 1", CutSheetInk.Tan),
                ("Deepest cut", _Units.FormatHeight(_Summary.MaxCutM), _Units.Length, CutSheetInk.Cut),
                ("Highest fill", _Units.FormatHeight(_Summary.MaxFillM), _Units.Length, CutSheetInk.Fill)
            };
            float Width = (PAGE_WIDTH - (2.0f * MARGIN) - (GAP * (Tiles.Length - 1))) / Tiles.Length;
            using SKPaint Panel = CutSheetInk.Solid(CutSheetInk.Panel);
            for (int Index = 0; Index < Tiles.Length; Index++)
            {
                float Left = MARGIN + (Index * (Width + GAP));
                Canvas.DrawRect(SKRect.Create(Left, Top, Width, HEIGHT), Panel);
                using SKPaint Mark = CutSheetInk.Solid(Tiles[Index].Mark);
                Canvas.DrawRect(SKRect.Create(Left, Top, 2.5f, HEIGHT), Mark);
                _Ink.Draw(Canvas, Tiles[Index].Label, Left + PAD, Top + 15.0f, CutSheetWeight.Regular, LABEL_SIZE, CutSheetInk.Muted);
                float FigureWidth = _Ink.Measure(Tiles[Index].Figure, CutSheetWeight.Bold, FIGURE_SIZE);
                float Fit = Math.Min(1.0f, (Width - (PAD * 1.5f) - _Ink.Measure(Tiles[Index].Unit, CutSheetWeight.Regular, UNIT_SIZE) - 3.0f) / FigureWidth);
                _Ink.Draw(Canvas, Tiles[Index].Figure, Left + PAD, Top + 36.0f, CutSheetWeight.Bold, FIGURE_SIZE * Fit, CutSheetInk.Text);
                _Ink.Draw(Canvas, Tiles[Index].Unit, Left + PAD + (FigureWidth * Fit) + 3.0f, Top + 36.0f, CutSheetWeight.Regular, UNIT_SIZE, CutSheetInk.Muted);
            }
        }

        /// <summary>
        /// Draws the design's slopes and settings.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Left">Left edge.</param>
        /// <param name="Top">Top edge.</param>
        /// <param name="Width">Width.</param>
        /// <returns>Bottom edge.</returns>
        private float DrawGrade
            (
            SKCanvas Canvas,
            float Left,
            float Top,
            float Width
            )
        {
            DesignParameters Design = _Project.DesignParameters ?? new DesignParameters();
            if (Design.HasRidge && !Design.UseExistingTopology)
                return DrawRidgeGrade(Canvas, Design, Left, Top, Width);

            List<(string Name, string Value)> Lines = new List<(string Name, string Value)>
            {
                (_Summary.IsPlane ? "Main slope" : "Average slope", SlopeText(Design.MainSlopePercent, Design.MainSlopeDirectionDeg))
            };
            if (_Summary.IsPlane)
                Lines.Add(("Cross slope", SlopeText(Design.CrossSlopePercent, Design.MainSlopeDirectionDeg + DesignParameters.CROSS_TURN_DEG)));
            Lines.Add(("Design cut to fill", CutSheetUnits.Format(Design.CutFillRatio, "F2") + " : 1"));
            if (Design.ImportToFieldCy > 0.0)
                Lines.Add(("Import to field", _Units.FormatVolume(Design.ImportToFieldCy / FieldConstants.CUBIC_YARDS_PER_CUBIC_METER) + " " + _Units.Volume));
            if (Design.ExportFromFieldCy > 0.0)
                Lines.Add(("Export from field", _Units.FormatVolume(Design.ExportFromFieldCy / FieldConstants.CUBIC_YARDS_PER_CUBIC_METER) + " " + _Units.Volume));
            return DrawFacts(Canvas, "Design", Lines, Left, Top, Width);
        }

        /// <summary>
        /// Draws the ridge and the settings of the area on each side of it.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Design">Design settings with a ridge.</param>
        /// <param name="Left">Left edge.</param>
        /// <param name="Top">Top edge.</param>
        /// <param name="Width">Width.</param>
        /// <returns>Bottom edge.</returns>
        private float DrawRidgeGrade
            (
            SKCanvas Canvas,
            DesignParameters Design,
            float Left,
            float Top,
            float Width
            )
        {
            List<(string Name, string Value)> Lines = new List<(string Name, string Value)>
            {
                ("Ridge angle", CutSheetUnits.Format(new RidgeGeometry(Design.Ridge!.Ends).AngleDeg, "0.0") + "°"),
                ("Ridge width", _Units.FormatHeight(Design.Ridge.WidthM) + " " + _Units.Length)
            };
            if (Design.Ridge.IsPipeline)
            {
                Lines.Add(("Pipeline", "No cuts under ridge"));
                Lines.Add(("Bank slope", CutSheetUnits.Format(Design.Ridge.BankRun, "0.#") + " : 1"));
            }

            foreach ((string Name, DesignArea Area) in new[] { ("Area A", Design.ToAreaA()), ("Area B", Design.AreaB!) })
            {
                Lines.Add((Name + " main slope", SlopeText(Area.MainSlopePercent, Area.MainSlopeDirectionDeg)));
                Lines.Add((Name + " cross slope", SlopeText(Area.CrossSlopePercent, Area.MainSlopeDirectionDeg + DesignParameters.CROSS_TURN_DEG)));
                Lines.Add((Name + " cut to fill", CutSheetUnits.Format(Area.CutFillRatio, "F2") + " : 1"));
                if (Area.ImportToFieldCy > 0.0)
                    Lines.Add((Name + " import", _Units.FormatVolume(Area.ImportToFieldCy / FieldConstants.CUBIC_YARDS_PER_CUBIC_METER) + " " + _Units.Volume));
                if (Area.ExportFromFieldCy > 0.0)
                    Lines.Add((Name + " export", _Units.FormatVolume(Area.ExportFromFieldCy / FieldConstants.CUBIC_YARDS_PER_CUBIC_METER) + " " + _Units.Volume));
            }

            return DrawFacts(Canvas, "Design", Lines, Left, Top, Width);
        }

        /// <summary>
        /// Writes a slope with its downhill direction.
        /// </summary>
        /// <param name="Percent">Slope in percent. A negative slope falls the other way.</param>
        /// <param name="HeadingDeg">Downhill direction in degrees clockwise from north.</param>
        /// <returns>Text.</returns>
        static private string SlopeText
            (
            double Percent,
            double HeadingDeg
            )
        {
            if (Math.Abs(Percent) < LEVEL_PERCENT)
                return "0.00% (level)";

            double Downhill = Percent < 0.0 ? HeadingDeg + (FieldConstants.DEGREES_FULL_CIRCLE * 0.5) : HeadingDeg;
            return CutSheetUnits.Format(Math.Abs(Percent), "0.00#") + "% down toward " + HaulPlanStatistics.FormatBearing(Downhill);
        }

        /// <summary>
        /// Draws a title and lines with a name on the left and a value on the right.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Title">Title.</param>
        /// <param name="Lines">Names and values.</param>
        /// <param name="Left">Left edge.</param>
        /// <param name="Top">Top edge.</param>
        /// <param name="Width">Width.</param>
        /// <returns>Bottom edge.</returns>
        private float DrawFacts
            (
            SKCanvas Canvas,
            string Title,
            IReadOnlyList<(string Name, string Value)> Lines,
            float Left,
            float Top,
            float Width
            )
        {
            const float FULL_ROW = 14.5f;
            const float FULL_BASE = 10.0f;
            const float TEXT_SIZE = 8.2f;
            float Row = FULL_ROW * _RowScale;
            float Base = FULL_BASE - ((FULL_ROW - Row) * 0.6f);
            float Y = DrawHeading(Canvas, Title, Left, Top, Width);
            using SKPaint Rule = CutSheetInk.Stroke(CutSheetInk.Rule, 0.6f);
            foreach ((string Name, string Value) in Lines)
            {
                _Ink.Draw(Canvas, Name, Left, Y + Base, CutSheetWeight.Regular, TEXT_SIZE, CutSheetInk.Muted);
                _Ink.Draw(Canvas, Value, Left + Width, Y + Base, CutSheetWeight.SemiBold, TEXT_SIZE, CutSheetInk.Text, SKTextAlign.Right);
                Y += Row;
                Canvas.DrawLine(Left, Y, Left + Width, Y, Rule);
            }

            return Y;
        }

        /// <summary>
        /// Draws a section title.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Title">Title.</param>
        /// <param name="Left">Left edge.</param>
        /// <param name="Top">Top edge.</param>
        /// <param name="Width">Width.</param>
        /// <returns>Bottom edge.</returns>
        private float DrawHeading
            (
            SKCanvas Canvas,
            string Title,
            float Left,
            float Top,
            float Width
            )
        {
            const float TEXT_SIZE = 9.5f;
            const float HEIGHT = 14.0f;
            _Ink.Draw(Canvas, Title, Left, Top + 9.0f, CutSheetWeight.Bold, TEXT_SIZE, CutSheetInk.Text);
            using SKPaint Line = CutSheetInk.Stroke(CutSheetInk.Green, 1.0f);
            Canvas.DrawLine(Left, Top + HEIGHT, Left + Width, Top + HEIGHT, Line);
            return Top + HEIGHT;
        }

        /// <summary>
        /// Draws the area and volume at each depth. It is also the key to the map's colours.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Left">Left edge.</param>
        /// <param name="Top">Top edge.</param>
        /// <param name="Width">Width.</param>
        /// <returns>Bottom edge.</returns>
        private float DrawDepthTable
            (
            SKCanvas Canvas,
            float Left,
            float Top,
            float Width
            )
        {
            const float FULL_ROW = 14.0f;
            const float FULL_BASE = 10.0f;
            const float TEXT_SIZE = 8.0f;
            const float HEAD_SIZE = 7.0f;
            const float SWATCH = 16.0f;
            const float BAR_LEFT = 112.0f;
            const float BAR_WIDTH = 78.0f;
            const float AREA_RIGHT = 222.0f;
            float RowHeight = FULL_ROW * _RowScale;
            float Base = FULL_BASE - ((FULL_ROW - RowHeight) * 0.6f);
            float VolumeRight = Left + Width;
            float Y = DrawHeading(Canvas, "Cut and fill by depth", Left, Top, Width);
            _Ink.Draw(Canvas, $"Depth ({_Units.Length})", Left + SWATCH + 6.0f, Y + Base, CutSheetWeight.Regular, HEAD_SIZE, CutSheetInk.Muted);
            _Ink.Draw(Canvas, $"Area ({_Units.Area})", Left + AREA_RIGHT, Y + Base, CutSheetWeight.Regular, HEAD_SIZE, CutSheetInk.Muted, SKTextAlign.Right);
            _Ink.Draw(Canvas, $"Volume ({_Units.Volume})", VolumeRight, Y + Base, CutSheetWeight.Regular, HEAD_SIZE, CutSheetInk.Muted, SKTextAlign.Right);
            Y += RowHeight;
            double Largest = _Summary.DepthBands.Max(Band => Band.AreaM2);
            using SKPaint Rule = CutSheetInk.Stroke(CutSheetInk.Rule, 0.6f);
            foreach (CutSheetBand Band in _Summary.DepthBands)
            {
                bool IsCut = Band.HighM <= 0.0;
                bool IsFill = Band.LowM >= 0.0;
                using SKPaint Color = CutSheetInk.Solid(Band.Color);
                Canvas.DrawRect(SKRect.Create(Left, Y + 1.5f, SWATCH, RowHeight - 3.0f), Color);
                Canvas.DrawRect(SKRect.Create(Left + BAR_LEFT, Y + 4.0f, (float)(BAR_WIDTH * Band.AreaM2 / Largest), RowHeight - 8.0f), Color);
                string Side = IsCut ? "Cut " : IsFill ? "Fill " : "On grade ";
                _Ink.Draw(Canvas, Side + Band.Label, Left + SWATCH + 6.0f, Y + Base, CutSheetWeight.SemiBold, TEXT_SIZE, CutSheetInk.Text);
                _Ink.Draw(Canvas, CutSheetUnits.Format(_Units.ToArea(Band.AreaM2), _Units.ToArea(_Summary.AreaM2) < 10.0 ? "N2" : "N1"), Left + AREA_RIGHT, Y + Base, CutSheetWeight.Regular, TEXT_SIZE, CutSheetInk.Text, SKTextAlign.Right);
                string Volume = IsCut
                    ? _Units.FormatVolume(Band.CutM3)
                    : IsFill
                        ? _Units.FormatVolume(Band.FillM3)
                        : $"{_Units.FormatVolume(Band.CutM3)} C / {_Units.FormatVolume(Band.FillM3)} F";
                _Ink.Draw(Canvas, Volume, VolumeRight, Y + Base, CutSheetWeight.Regular, TEXT_SIZE, IsCut ? CutSheetInk.Cut : IsFill ? CutSheetInk.Fill : CutSheetInk.Text, SKTextAlign.Right);
                Y += RowHeight;
                Canvas.DrawLine(Left, Y, Left + Width, Y, Rule);
            }

            return Y;
        }

        /// <summary>
        /// Draws what a reader needs to know to use the numbers.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Left">Left edge.</param>
        /// <param name="Top">Top edge.</param>
        /// <param name="Width">Width.</param>
        /// <returns>Baseline that the next line would have.</returns>
        private float DrawNotes
            (
            SKCanvas Canvas,
            float Left,
            float Top,
            float Width
            )
        {
            const float TEXT_SIZE = 7.6f;
            const float LINE = 10.0f;
            const float GAP = 3.5f;
            float Y = DrawHeading(Canvas, "Notes", Left, Top, Width) + 11.0f;
            foreach ((string Note, bool IsImportant) in BuildNotes())
            {
                CutSheetWeight Weight = IsImportant ? CutSheetWeight.SemiBold : CutSheetWeight.Regular;
                foreach (string Text in _Ink.Wrap(Note, Weight, TEXT_SIZE, Width))
                {
                    _Ink.Draw(Canvas, Text, Left, Y, Weight, TEXT_SIZE, IsImportant ? CutSheetInk.Cut : CutSheetInk.Muted);
                    Y += LINE;
                }

                Y += GAP;
            }

            return Y - GAP;
        }

        /// <summary>
        /// Writes the notes for this field.
        /// </summary>
        /// <returns>Notes, and whether each must not be missed.</returns>
        private List<(string Note, bool IsImportant)> BuildNotes
            (
            )
        {
            List<(string Note, bool IsImportant)> Notes = new List<(string Note, bool IsImportant)>();
            if (_Project.Features.Obstructions.Count > 0)
                Notes.Add(("Stay out of the hatched areas. The ground there is left as it is and is not in the volumes.", true));
            if (LeavesOutFeatures)
                Notes.Add((FEATURES_LEFT_OUT, true));
            else if (_Summary.Surface.IncludesFeatures)
                Notes.Add(($"The numbers on this sheet include building the {FeatureNames}. Later sheets show the job with and without them.", false));
            if (_Pipeline != null)
                Notes.Add((_Pipeline.IsClear ? DescribePipelineClear(_Pipeline) + " See the pipeline sheets." : DescribePipelineCut(_Pipeline), true));
            if (!_Summary.IsPlane)
                Notes.Add(("This design has more than one grade. Build to the proposed elevations, not the average slope.", true));
            if (_Summary.Benchmarks.Count > 0)
            {
                CutSheetBenchmark Master = _Summary.Benchmarks[0];
                Notes.Add(($"Elevations are from the survey, where {Master.Name} is {_Units.FormatHeight(Master.ElevationM)} {_Units.Length}. Stake distances are true east and north of {Master.Name}.", false));
            }
            else
            {
                Notes.Add(("The survey has no benchmark. Stake distances start at the south-west corner of the field.", true));
            }

            Notes.Add(($"Volumes compare existing and proposed ground every {_Units.FormatDistance(_Summary.Surface.CellM, 1)} {_Units.Length}, with no allowance for swell. Cutting more than is filled allows for compaction.", false));
            return Notes;
        }

        /// <summary>
        /// Draws the field from above with its benchmarks, roads and wells.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Tables">Tables that fit beside the map.</param>
        private void DrawSitePlan
            (
            SKCanvas Canvas,
            IReadOnlyList<CutSheetTable> Tables
            )
        {
            DrawPageTitle(Canvas, "Site plan");
            CutSheetMap Map = CreateMap(SiteMapRect);
            Map.DrawBackground(Canvas, _Aerial);
            Map.DrawObstructions(Canvas, _Project);
            Map.DrawRoads(Canvas, _Project);
            Map.DrawBoundary(Canvas, _Aerial != null);
            Map.DrawFeatures(Canvas, _Project, true);
            Map.DrawFrame(Canvas, _Aerial != null);
            DrawTables(Canvas, Tables, SiteMapRect.Right + GUTTER, TABLE_WIDTH);
        }

        /// <summary>
        /// Draws the tables that did not fit beside the site plan.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Columns">Tables in each of the page's columns.</param>
        private void DrawMoreTables
            (
            SKCanvas Canvas,
            IReadOnlyList<List<CutSheetTable>> Columns
            )
        {
            DrawPageTitle(Canvas, "Site plan tables");
            float Width = (PAGE_WIDTH - (2.0f * MARGIN) - GUTTER) * 0.5f;
            for (int Column = 0; Column < Columns.Count; Column++)
                DrawTables(Canvas, Columns[Column], MARGIN + (Column * (Width + GUTTER)), Width);
        }

        /// <summary>
        /// Draws a column of tables.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Tables">Tables.</param>
        /// <param name="Left">Left edge.</param>
        /// <param name="Width">Width.</param>
        private void DrawTables
            (
            SKCanvas Canvas,
            IReadOnlyList<CutSheetTable> Tables,
            float Left,
            float Width
            )
        {
            float Top = BODY_TOP;
            foreach (CutSheetTable Table in Tables)
            {
                Table.Draw(Canvas, _Ink, Left, Top, Width);
                Top += Table.Height;
            }
        }

        /// <summary>
        /// Lists the benchmarks, obstructions, roads and wells.
        /// </summary>
        /// <returns>Tables that have rows.</returns>
        private List<CutSheetTable> BuildTables
            (
            )
        {
            string Length = _Units.Length;
            CutSheetTable Benchmarks = new CutSheetTable
            {
                Title = $"Benchmarks ({Length})",
                Columns = new[] { ("Name", 1.0f), ("East", 1.0f), ("North", 1.0f), ("Elevation", 1.1f), ("Proposed", 1.1f), ("Cut / fill", 1.1f) },
                Rows = _Summary.Benchmarks
                    .Select(Mark => new[]
                    {
                        Mark.Name,
                        _Units.FormatDistance(Mark.EastM, 1),
                        _Units.FormatDistance(Mark.NorthM, 1),
                        _Units.FormatHeight(Mark.ElevationM),
                        Mark.ProposedM is double ProposedM ? _Units.FormatHeight(ProposedM) : "off field",
                        Mark.ProposedM is double GroundM ? DepthText(GroundM - Mark.ElevationM) : "–"
                    })
                    .ToList()
            };
            CutSheetTable Roads = new CutSheetTable
            {
                Title = $"Roads ({Length})",
                Columns = new[] { ("Name", 1.6f), ("Length", 1.0f), ("Top width", 1.0f), ("Height", 1.0f), ("Side slope", 1.0f) },
                Rows = _Summary.Roads
                    .Select(Clipped => new[]
                    {
                        Clipped.Road.Name,
                        _Units.FormatDistance(Clipped.LengthM),
                        _Units.FormatDistance(Clipped.Road.BedWidthM, 1),
                        _Units.FormatDistance(Clipped.Road.HeightM, 1),
                        RoadCrossSection.FormatSideSlope(Clipped.Road.SideSlope) + " : 1"
                    })
                    .ToList()
            };
            CutSheetTable Wells = new CutSheetTable
            {
                Title = $"Wells ({Length})",
                Columns = new[] { ("Name", 1.6f), ("East", 1.0f), ("North", 1.0f), ("Pad diameter", 1.2f) },
                Rows = _Project.Features.Wells
                    .Select((Well, Index) =>
                    {
                        (double East, double North) = _Summary.Frame.ToLocal(Well.Latitude, Well.Longitude);
                        return new[]
                        {
                            CutSheetMap.WellName(_Project, Index),
                            _Units.FormatDistance(East, 1),
                            _Units.FormatDistance(North, 1),
                            _Units.FormatDistance(Well.PadDiameterM, 1)
                        };
                    })
                    .ToList()
            };
            CutSheetTable Obstructions = new CutSheetTable
            {
                Title = $"Obstructions ({Length}), keep out",
                Columns = new[] { ("Name", 1.6f), ("East", 1.0f), ("North", 1.0f), ("Size E-W", 1.0f), ("Size N-S", 1.0f) },
                Rows = _Project.Features.Obstructions
                    .Select(Obstruction =>
                    {
                        List<(double East, double North)> Corners = Obstruction.Vertices
                            .Select(Vertex => _Summary.Frame.ToLocal(Vertex.Latitude, Vertex.Longitude))
                            .ToList();
                        (double West, double East) = (Corners.Min(Corner => Corner.East), Corners.Max(Corner => Corner.East));
                        (double South, double North) = (Corners.Min(Corner => Corner.North), Corners.Max(Corner => Corner.North));
                        return new[]
                        {
                            Obstruction.Name,
                            _Units.FormatDistance((West + East) * 0.5, 1),
                            _Units.FormatDistance((South + North) * 0.5, 1),
                            _Units.FormatDistance(East - West, 1),
                            _Units.FormatDistance(North - South, 1)
                        };
                    })
                    .ToList()
            };
            return new[] { Benchmarks, Obstructions, Roads, Wells }.Where(Table => Table.Rows.Count > 0).ToList();
        }

        /// <summary>
        /// Writes a cut or fill.
        /// </summary>
        /// <param name="DepthM">Proposed minus existing in metres.</param>
        /// <returns>Text such as C 1.04.</returns>
        private string DepthText
            (
            double DepthM
            )
        {
            return (DepthM < 0.0 ? "C " : "F ") + _Units.FormatHeight(Math.Abs(DepthM));
        }

        /// <summary>
        /// Draws the existing or the proposed ground.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Summary">Ground to draw.</param>
        /// <param name="IsProposed">Whether to draw the proposed ground.</param>
        private void DrawGround
            (
            SKCanvas Canvas,
            CutSheetSummary Summary,
            bool IsProposed
            )
        {
            // The existing ground has no new roads on it, but they show where they will be.
            bool HasFeatures = !IsProposed || !ReferenceEquals(Summary, _Without);
            DrawPageTitle(Canvas, IsProposed ? "Proposed ground" + FeatureSuffix(Summary) : "Existing ground");
            (double Low, double High) RangeM = IsProposed ? Summary.ProposedRangeM : Summary.ExistingRangeM;
            double ContourM = _Units.RoundStepM(RangeM.High - RangeM.Low, MOST_CONTOURS);
            // One arrow would be wrong for a design with more than one grade.
            bool HasArrow = IsProposed && Summary.IsPlane && _Project.DesignGrid!.CompositeSlopePercent >= LEVEL_PERCENT;
            CutSheetMap Map = CreateMap(WideMapRect, Summary);
            Map.DrawBackground(Canvas, null);
            Map.DrawBands(Canvas, Summary.ElevationBands, (ExistingM, ProposedM) => IsProposed ? ProposedM : ExistingM);
            Map.DrawGrid(Canvas, Map.StakeStepM());
            Map.DrawContours(Canvas, IsProposed ? Summary.Surface.Proposed : Summary.Surface.Existing, Summary.Surface.ContourCells(_Project.Features, IsProposed), ContourM, Map.CoveredPlaces(_Project, HasArrow));
            Map.DrawObstructions(Canvas, _Project);
            if (HasFeatures)
                Map.DrawRoads(Canvas, _Project);
            Map.DrawBoundary(Canvas, false);
            Map.DrawFeatures(Canvas, _Project, false, HasFeatures);
            if (HasArrow)
            {
                Map.DrawSlopeArrow(
                    Canvas,
                    _Project.DesignGrid!.CompositeSlopeHeadingDeg,
                    CutSheetUnits.Format(_Project.DesignGrid.CompositeSlopePercent, "0.00#") + "%");
            }

            Map.DrawFrame(Canvas, false);
            float Left = WideMapRect.Right + GUTTER;
            float Top = DrawLegend(Canvas, $"Elevation ({_Units.Length})", Summary.ElevationBands.Reverse().Select(Band => (Band.Color, Band.Label)), Left);
            DrawFacts(
                Canvas,
                IsProposed ? "Proposed" : "Existing",
                new[]
                {
                    ("Highest", $"{_Units.FormatHeight(RangeM.High)} {_Units.Length}"),
                    ("Lowest", $"{_Units.FormatHeight(RangeM.Low)} {_Units.Length}"),
                    ("Contours every", $"{_Units.FormatHeight(ContourM)} {_Units.Length}"),
                    ("Grid", $"{_Units.FormatDistance(Map.StakeStepM())} {_Units.Length}"),
                    ("Scale", ScaleText(Map))
                },
                Left,
                Top,
                SIDE_WIDTH);
        }

        /// <summary>
        /// Draws the cut or fill at each stake.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Summary">Ground to draw.</param>
        private void DrawStakes
            (
            SKCanvas Canvas,
            CutSheetSummary Summary
            )
        {
            DrawPageTitle(Canvas, "Cut and fill" + FeatureSuffix(Summary));
            CutSheetMap Map = CreateMap(WideMapRect, Summary);
            double StepM = Map.StakeStepM();
            Map.DrawBackground(Canvas, null);
            Map.DrawBands(Canvas, Summary.DepthBands, (ExistingM, ProposedM) => ProposedM - ExistingM, STAKE_LIGHTEN);
            Map.DrawGrid(Canvas, StepM);
            Map.DrawObstructions(Canvas, _Project);
            Map.DrawBoundary(Canvas, false);
            Map.DrawStakes(Canvas, StepM);
            Map.NameObstructions(Canvas, _Project);
            Map.DrawFrame(Canvas, false);
            float Left = WideMapRect.Right + GUTTER;
            float Top = DrawLegend(
                Canvas,
                $"Cut and fill ({_Units.Length})",
                Summary.DepthBands.Select(Band => (
                    CutSheetSummary.Mix(Band.Color, SKColors.White, STAKE_LIGHTEN),
                    (Band.HighM <= 0.0 ? "Cut " : Band.LowM >= 0.0 ? "Fill " : "On grade ") + Band.Label)),
                Left);
            Top = DrawFacts(
                Canvas,
                "Stakes",
                new[]
                {
                    ("Spacing", $"{_Units.FormatDistance(StepM)} {_Units.Length}"),
                    ("Cut", $"{_Units.FormatVolume(Summary.CutM3)} {_Units.Volume}"),
                    ("Fill", $"{_Units.FormatVolume(Summary.FillM3)} {_Units.Volume}"),
                    ("Deepest cut", $"{_Units.FormatHeight(Summary.MaxCutM)} {_Units.Length}"),
                    ("Highest fill", $"{_Units.FormatHeight(Summary.MaxFillM)} {_Units.Length}"),
                    ("Scale", ScaleText(Map))
                },
                Left,
                Top,
                SIDE_WIDTH);
            DrawParagraph(
                Canvas,
                $"C is cut and F is fill, in {(_Units.Length == "ft" ? "feet" : "metres")}, at the dot below each number. Distances along the edges are from {(_Summary.Benchmarks.Count > 0 ? _Summary.Benchmarks[0].Name : "the south-west corner")}." +
                    (_Project.Features.Obstructions.Count > 0 ? " Stay out of the hatched areas." : ""),
                Left,
                Top + 14.0f,
                SIDE_WIDTH);
        }

        /// <summary>
        /// Writes a map's scale.
        /// </summary>
        /// <param name="Map">Map.</param>
        /// <returns>Text such as 1 in = 230 ft.</returns>
        private string ScaleText
            (
            CutSheetMap Map
            )
        {
            return $"1 in = {CutSheetUnits.Format(Map.LengthPerInch, "N0")} {_Units.Length}";
        }

        /// <summary>
        /// Draws small wrapped text.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Text">Text.</param>
        /// <param name="Left">Left edge.</param>
        /// <param name="Top">First baseline.</param>
        /// <param name="Width">Width.</param>
        private void DrawParagraph
            (
            SKCanvas Canvas,
            string Text,
            float Left,
            float Top,
            float Width
            )
        {
            const float TEXT_SIZE = 7.6f;
            const float LINE = 10.0f;
            foreach (string Line in _Ink.Wrap(Text, CutSheetWeight.Regular, TEXT_SIZE, Width))
            {
                _Ink.Draw(Canvas, Line, Left, Top, CutSheetWeight.Regular, TEXT_SIZE, CutSheetInk.Muted);
                Top += LINE;
            }
        }

        /// <summary>
        /// Draws the key to a map's colours at the top of the side column.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Title">Title.</param>
        /// <param name="Entries">Colours and what they mean.</param>
        /// <param name="Left">Left edge.</param>
        /// <returns>Top of what comes next.</returns>
        private float DrawLegend
            (
            SKCanvas Canvas,
            string Title,
            IEnumerable<(SKColor Color, string Label)> Entries,
            float Left
            )
        {
            const float ROW = 15.0f;
            const float SWATCH_WIDTH = 24.0f;
            const float TEXT_SIZE = 8.2f;
            const float AFTER = 16.0f;
            float Y = DrawHeading(Canvas, Title, Left, BODY_TOP, SIDE_WIDTH) + 5.0f;
            foreach ((SKColor Color, string Label) in Entries)
            {
                using SKPaint Paint = CutSheetInk.Solid(Color);
                Canvas.DrawRect(SKRect.Create(Left, Y, SWATCH_WIDTH, ROW), Paint);
                _Ink.Draw(Canvas, Label, Left + SWATCH_WIDTH + 7.0f, Y + 10.5f, CutSheetWeight.Regular, TEXT_SIZE, CutSheetInk.Text);
                Y += ROW;
            }

            return Y + AFTER;
        }

        /// <summary>
        /// Draws the green and tan band at the top of a page.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        static private void DrawAccent
            (
            SKCanvas Canvas
            )
        {
            const float HEIGHT = 7.0f;
            const float TAN_SHARE = 0.22f;
            using SKPaint Green = CutSheetInk.Solid(CutSheetInk.Green);
            using SKPaint Tan = CutSheetInk.Solid(CutSheetInk.Tan);
            Canvas.DrawRect(SKRect.Create(0.0f, 0.0f, PAGE_WIDTH, HEIGHT), Green);
            Canvas.DrawRect(SKRect.Create(PAGE_WIDTH * (1.0f - TAN_SHARE), 0.0f, PAGE_WIDTH * TAN_SHARE, HEIGHT), Tan);
        }

        /// <summary>
        /// Draws the top of a page after the first.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Title">What the page shows.</param>
        private void DrawPageTitle
            (
            SKCanvas Canvas,
            string Title
            )
        {
            const float TITLE_SIZE = 17.0f;
            const float NAME_SIZE = 9.5f;
            const float BASE = 41.0f;
            DrawAccent(Canvas);
            _Ink.Draw(Canvas, Title, MARGIN, BASE, CutSheetWeight.Bold, TITLE_SIZE, CutSheetInk.Text);
            float Room = PAGE_WIDTH - (2.0f * MARGIN) - _Ink.Measure(Title, CutSheetWeight.Bold, TITLE_SIZE) - GUTTER;
            _Ink.Draw(Canvas, _Ink.Shorten(_Project.DisplayName, CutSheetWeight.SemiBold, NAME_SIZE, Room), PAGE_WIDTH - MARGIN, BASE, CutSheetWeight.SemiBold, NAME_SIZE, CutSheetInk.Muted, SKTextAlign.Right);
        }

        /// <summary>
        /// Draws the bottom of a page.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        private void DrawFooter
            (
            SKCanvas Canvas
            )
        {
            const float TEXT_SIZE = 7.2f;
            const float BASE = 593.0f;
            _Ink.Draw(Canvas, $"Made with {ProjectDocument.APPLICATION_NAME}  ·  {DateText}", MARGIN, BASE, CutSheetWeight.Regular, TEXT_SIZE, CutSheetInk.Muted);
            _Ink.Draw(Canvas, $"Sheet {_Sheet} of {_SheetCount}", PAGE_WIDTH - MARGIN, BASE, CutSheetWeight.Regular, TEXT_SIZE, CutSheetInk.Muted, SKTextAlign.Right);
        }
    }
}
