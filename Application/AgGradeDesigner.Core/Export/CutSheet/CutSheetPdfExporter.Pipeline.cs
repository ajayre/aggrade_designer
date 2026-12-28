using System.Globalization;

using AgGradeDesigner.Core.Models;

using SkiaSharp;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// Sheets for the owner of a pipeline: what is done over it, and cross sections that show it.
    /// </summary>
    public sealed partial class CutSheetPdfExporter
    {
        /// <summary>Cross sections on a page.</summary>
        private const int SECTIONS_PER_PAGE = 6;

        /// <summary>Cross sections next to each other.</summary>
        private const int SECTIONS_ACROSS = 2;

        /// <summary>
        /// Adds the pipeline sheets when a ridge protects a pipeline.
        /// </summary>
        /// <param name="Pages">Pages so far.</param>
        private void AddPipelinePages
            (
            List<Action<SKCanvas>> Pages
            )
        {
            if (_Pipeline == null)
                return;

            Pages.Add(Canvas => DrawPipelineSummary(Canvas, _Pipeline));
            Pages.Add(Canvas => DrawPipelineProfile(Canvas, _Pipeline));
            double SpanM = _Pipeline.SectionSpanM();
            for (int First = 0; First < _Pipeline.Sections.Count; First += SECTIONS_PER_PAGE)
            {
                int From = First;
                Pages.Add(Canvas => DrawPipelineSections(Canvas, _Pipeline, From, SpanM));
            }
        }

        /// <summary>
        /// Writes a distance from the pipeline.
        /// </summary>
        /// <param name="Metres">Distance in metres.</param>
        /// <returns>Text such as 20.0 ft.</returns>
        private string AwayText
            (
            double Metres
            )
        {
            return $"{_Units.FormatDistance(Metres, 1)} {_Units.Length}";
        }

        /// <summary>
        /// Says that nothing is cut near the pipeline.
        /// </summary>
        /// <param name="Pipeline">Pipeline.</param>
        /// <returns>Sentence.</returns>
        private string DescribePipelineClear
            (
            CutSheetPipeline Pipeline
            )
        {
            return Pipeline.HalfM > 0.0 ? $"No cuts within {AwayText(Pipeline.HalfM)} of the pipeline." : "No cuts over the pipeline.";
        }

        /// <summary>
        /// Says that something is cut near the pipeline, and why when that is known.
        /// </summary>
        /// <param name="Pipeline">Pipeline with a cut in its strip.</param>
        /// <returns>One or two sentences.</returns>
        private string DescribePipelineCut
            (
            CutSheetPipeline Pipeline
            )
        {
            string Text = $"Up to {_Units.FormatHeight(Pipeline.DeepestCutM)} {_Units.Length} is cut within {AwayText(Pipeline.HalfM)} of the pipeline.";
            if (_Without != null && CutSheetPipeline.Measure(_Project, _Without.Surface, _Units) is { IsClear: true })
                Text += $" It comes from lowering the field to supply dirt for the {FeatureNames}. The design on its own has no cut there.";
            return Text;
        }

        /// <summary>
        /// Draws where the pipeline is, and what was found around it.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Pipeline">Pipeline.</param>
        private void DrawPipelineSummary
            (
            SKCanvas Canvas,
            CutSheetPipeline Pipeline
            )
        {
            DrawPageTitle(Canvas, "Pipeline protection");
            CutSheetMap Map = CreateMap(SiteMapRect);
            Map.DrawBackground(Canvas, null);
            Map.DrawBands(Canvas, _Summary.DepthBands, (ExistingM, ProposedM) => ProposedM - ExistingM, STAKE_LIGHTEN);
            Map.DrawObstructions(Canvas, _Project);
            if (_Summary.Surface.IncludesFeatures)
                Map.DrawRoads(Canvas, _Project);
            Map.DrawBoundary(Canvas, false);
            Map.DrawPipeline(Canvas, Pipeline);
            Map.DrawFeatures(Canvas, _Project, false);
            Map.DrawFrame(Canvas, false);

            float Left = SiteMapRect.Right + GUTTER;
            float Top = DrawPipelineFinding(Canvas, Pipeline, Left, BODY_TOP, TABLE_WIDTH) + 14.0f;
            string Places((double Latitude, double Longitude) Place) => string.Format(CultureInfo.InvariantCulture, "{0:F6}, {1:F6}", Place.Latitude, Place.Longitude);
            string Cut(double? AtM) => AtM is double Metres ? AwayText(Metres) + " away" : "None";
            List<(string Name, string Value)> Facts = new List<(string Name, string Value)>
            {
                ("Protected on each side", AwayText(Pipeline.HalfM)),
                ("Protected strip", $"{AwayText(Pipeline.HalfM * 2.0)} wide, {_Units.FormatDistance(Pipeline.LengthM)} {_Units.Length} long"),
                ("Deepest cut in the strip", $"{_Units.FormatHeight(Pipeline.IsClear ? 0.0 : Pipeline.DeepestCutM)} {_Units.Length}"),
                ("Fill in the strip", $"{_Units.FormatHeight(Pipeline.LeastFillM)} to {_Units.FormatHeight(Pipeline.MostFillM)} {_Units.Length}"),
                ($"Nearest cut on the {Pipeline.LeftLabel} side", Cut(Pipeline.NearestCutLeftM)),
                ($"Nearest cut on the {Pipeline.RightLabel} side", Cut(Pipeline.NearestCutRightM)),
                ($"Strip starts at the {Pipeline.StartLabel} end", Places(Pipeline.PlaceAt(Pipeline.StartAlongM, 0.0))),
                ($"Strip ends at the {Pipeline.EndLabel} end", Places(Pipeline.PlaceAt(Pipeline.StartAlongM + Pipeline.LengthM, 0.0)))
            };
            if (_Project.DesignParameters is { UseExistingTopology: false, Ridge: DesignRidge Ridge })
                Facts.Insert(4, ("Bank beside the strip", CutSheetUnits.Format(Ridge.BankRun, "0.#") + " : 1"));
            Top = DrawFacts(Canvas, "Measured on the proposed ground", Facts, Left, Top, TABLE_WIDTH) + 14.0f;

            Top = DrawHeading(Canvas, "How it was checked", Left, Top, TABLE_WIDTH) + 11.0f;
            foreach (string Note in BuildPipelineNotes(Pipeline))
                Top = DrawParagraphs(Canvas, Note, Left, Top, TABLE_WIDTH) + 4.0f;
        }

        /// <summary>
        /// Writes how the strip was checked, and what the sheets do not cover.
        /// </summary>
        /// <param name="Pipeline">Pipeline.</param>
        /// <returns>Paragraphs.</returns>
        private List<string> BuildPipelineNotes
            (
            CutSheetPipeline Pipeline
            )
        {
            List<string> Notes = new List<string>
            {
                $"The existing and proposed elevations were compared at all {Pipeline.CellCount.ToString("N0", CultureInfo.InvariantCulture)} places in the strip, {AwayText(Pipeline.CellM)} apart. A place that is only partly in the strip counts as in it. A difference under {CutSheetUnits.Format(CutSheetPipeline.SMALLEST_CUT_M / _Units.MetresPerLength, "F3")} {_Units.Length} counts as none.",
                "The pipeline is where the line was drawn in the design. It has not been located on the ground, and its depth is not known here. Have it located and marked before any work starts.",
                "These sheets cover the finished ground. They do not cover machines crossing the pipeline."
            };
            if (_Summary.Surface.IncludesFeatures)
                Notes.Insert(1, $"The proposed ground includes building the {FeatureNames}.");
            else if (LeavesOutFeatures)
                Notes.Insert(1, "The roads and well pads are not in the proposed ground that was checked. Building them can change it.");
            return Notes;
        }

        /// <summary>
        /// Draws the finding in a panel.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Pipeline">Pipeline.</param>
        /// <param name="Left">Left edge.</param>
        /// <param name="Top">Top edge.</param>
        /// <param name="Width">Width.</param>
        /// <returns>Bottom edge.</returns>
        private float DrawPipelineFinding
            (
            SKCanvas Canvas,
            CutSheetPipeline Pipeline,
            float Left,
            float Top,
            float Width
            )
        {
            const float PAD = 11.0f;
            const float BIG = 13.0f;
            const float BIG_LINE = 16.0f;
            const float SMALL = 8.4f;
            const float SMALL_LINE = 11.0f;
            string Finding = Pipeline.IsClear ? DescribePipelineClear(Pipeline) : "The proposed ground cuts into the protected strip.";
            string Detail = Pipeline.IsClear
                ? $"The proposed ground is at or above the existing ground everywhere in the strip, for the whole {_Units.FormatDistance(Pipeline.LengthM)} {_Units.Length} that the pipeline crosses the field."
                : DescribePipelineCut(Pipeline);
            List<string> BigLines = _Ink.Wrap(Finding, CutSheetWeight.Bold, BIG, Width - (2.0f * PAD));
            List<string> SmallLines = _Ink.Wrap(Detail, CutSheetWeight.Regular, SMALL, Width - (2.0f * PAD));
            float Height = (PAD * 2.0f) + (BigLines.Count * BIG_LINE) + (SmallLines.Count * SMALL_LINE);
            SKColor Color = Pipeline.IsClear ? CutSheetInk.Green : CutSheetInk.Cut;
            using SKPaint Panel = CutSheetInk.Solid(CutSheetInk.Panel);
            using SKPaint Mark = CutSheetInk.Solid(Color);
            Canvas.DrawRect(SKRect.Create(Left, Top, Width, Height), Panel);
            Canvas.DrawRect(SKRect.Create(Left, Top, 3.0f, Height), Mark);
            float Y = Top + PAD + BIG - 2.0f;
            foreach (string Line in BigLines)
            {
                _Ink.Draw(Canvas, Line, Left + PAD, Y, CutSheetWeight.Bold, BIG, Color);
                Y += BIG_LINE;
            }

            Y -= 1.0f;
            foreach (string Line in SmallLines)
            {
                _Ink.Draw(Canvas, Line, Left + PAD, Y, CutSheetWeight.Regular, SMALL, CutSheetInk.Text);
                Y += SMALL_LINE;
            }

            return Top + Height;
        }

        /// <summary>
        /// Draws the ground right over the pipeline, and lists the cross sections.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Pipeline">Pipeline.</param>
        private void DrawPipelineProfile
            (
            SKCanvas Canvas,
            CutSheetPipeline Pipeline
            )
        {
            const float CHART_HEIGHT = 226.0f;
            DrawPageTitle(Canvas, "Ground over the pipeline");
            CutSheetSection.DrawKey(Canvas, _Ink, null, MARGIN + 34.0f, BODY_TOP + 5.0f);
            Pipeline.Profile().Draw(Canvas, _Ink, _Units, new SKRect(MARGIN, BODY_TOP + 12.0f, PAGE_WIDTH - MARGIN, BODY_TOP + 12.0f + CHART_HEIGHT));

            string Height(double? Metres) => Metres is double Value ? _Units.FormatHeight(Value) : "–";
            string Depth(double? Metres) => Metres is double Value ? Math.Abs(Value) <= CutSheetPipeline.SMALLEST_CUT_M ? "0.00" : DepthText(Value) : "–";
            string Away(double? Metres) => Metres is double Value ? _Units.FormatDistance(Value, 1) : "none";
            CutSheetTable Table = new CutSheetTable
            {
                Title = $"Cross sections ({_Units.Length})",
                Columns = new[]
                {
                    ("Section", 1.3f), ($"From {Pipeline.StartLabel} end", 1.0f), ("Latitude", 1.1f), ("Longitude", 1.2f), ("Existing", 0.9f), ("Proposed", 0.9f),
                    ("Over pipeline", 1.0f), ("Least in strip", 1.0f), ($"Cut {Pipeline.LeftLabel}, away", 1.1f), ($"Cut {Pipeline.RightLabel}, away", 1.1f)
                },
                Rows = Pipeline.Sections
                    .Select(Section => new[]
                    {
                        Section.Number.ToString(CultureInfo.InvariantCulture) + (Section.IsClosest ? " (nearest cut)" : string.Empty),
                        _Units.FormatDistance(Section.StationM),
                        Section.Latitude.ToString("F6", CultureInfo.InvariantCulture),
                        Section.Longitude.ToString("F6", CultureInfo.InvariantCulture),
                        Height(Section.ExistingM),
                        Height(Section.ProposedM),
                        Depth(Section.ProposedM - Section.ExistingM),
                        Depth(Section.LeastFillM),
                        Away(Section.NearestCutLeftM),
                        Away(Section.NearestCutRightM)
                    })
                    .ToList()
            };
            float Top = BODY_TOP + 12.0f + CHART_HEIGHT + 14.0f;
            Table.Draw(Canvas, _Ink, MARGIN, Top, PAGE_WIDTH - (2.0f * MARGIN));
            DrawParagraph(
                Canvas,
                $"Latitude, longitude and elevations are on the pipeline. C is cut and F is fill. “Least in strip” is the smallest fill anywhere within {AwayText(Pipeline.HalfM)} of the pipeline on that section. The last two columns are the distances from the pipeline to the first cut on each side.",
                MARGIN,
                Top + Table.Height + 2.0f,
                PAGE_WIDTH - (2.0f * MARGIN));
        }

        /// <summary>
        /// Draws a page of cross sections square to the pipeline.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Pipeline">Pipeline.</param>
        /// <param name="First">Position of the first cross section on the page.</param>
        /// <param name="SpanM">Height from the bottom to the top edge of each in metres.</param>
        private void DrawPipelineSections
            (
            SKCanvas Canvas,
            CutSheetPipeline Pipeline,
            int First,
            double SpanM
            )
        {
            const float KEY_ROOM = 14.0f;
            const float TITLE_ROOM = 12.0f;
            const float GAP = 8.0f;
            const float TITLE_SIZE = 8.2f;
            DrawPageTitle(Canvas, "Cross sections of the pipeline");
            CutSheetSection.DrawKey(Canvas, _Ink, $"No cuts, {AwayText(Pipeline.HalfM)} each side of the pipeline", MARGIN + 34.0f, BODY_TOP + 5.0f);
            float Width = (PAGE_WIDTH - (2.0f * MARGIN) - GUTTER) / SECTIONS_ACROSS;
            float Height = (BODY_BOTTOM - BODY_TOP - KEY_ROOM) / (SECTIONS_PER_PAGE / SECTIONS_ACROSS);
            for (int Index = First; Index < Math.Min(First + SECTIONS_PER_PAGE, Pipeline.Sections.Count); Index++)
            {
                CutSheetPipelineSection Section = Pipeline.Sections[Index];
                float Left = MARGIN + ((Index - First) % SECTIONS_ACROSS * (Width + GUTTER));
                float Top = BODY_TOP + KEY_ROOM + ((Index - First) / SECTIONS_ACROSS * Height);
                _Ink.Draw(
                    Canvas,
                    $"Section {Section.Number}  ·  {_Units.FormatDistance(Section.StationM)} {_Units.Length} from the {Pipeline.StartLabel} end" + (Section.IsClosest ? "  ·  nearest cut in the field" : string.Empty),
                    Left + 34.0f,
                    Top + 9.0f,
                    CutSheetWeight.Bold,
                    TITLE_SIZE,
                    CutSheetInk.Text);
                Pipeline.Cut(Section, SpanM).Draw(Canvas, _Ink, _Units, new SKRect(Left, Top + TITLE_ROOM, Left + Width, Top + Height - GAP));
            }
        }

        /// <summary>
        /// Draws small wrapped text and measures it.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Text">Text.</param>
        /// <param name="Left">Left edge.</param>
        /// <param name="Top">First baseline.</param>
        /// <param name="Width">Width.</param>
        /// <returns>Baseline of the next line.</returns>
        private float DrawParagraphs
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
            DrawParagraph(Canvas, Text, Left, Top, Width);
            return Top + (_Ink.Wrap(Text, CutSheetWeight.Regular, TEXT_SIZE, Width).Count * LINE);
        }
    }
}
