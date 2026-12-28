using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;

using SkiaSharp;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// The job with its roads and well pads beside the same job without them.
    /// </summary>
    public sealed partial class CutSheetPdfExporter
    {
        /// <summary>Everything the sheets show the proposed ground of: with roads and pads, then without them.</summary>
        private IEnumerable<CutSheetSummary> Grounds => _Without == null ? new[] { _Summary } : new[] { _Summary, _Without };

        /// <summary>What is built on this field, such as "roads and well pads".</summary>
        private string FeatureNames
        {
            get
            {
                List<string> Names = new List<string>();
                if (_Summary.Roads.Count > 0)
                    Names.Add(_Summary.Roads.Count == 1 ? "road" : "roads");
                if (_Project.Features.Wells.Count > 0)
                    Names.Add(_Project.Features.Wells.Count == 1 ? "well pad" : "well pads");
                return string.Join(" and ", Names);
            }
        }

        /// <summary>
        /// Finds the ground to report. The roads and pads are built into the design when there is no haul plan to take them from.
        /// </summary>
        /// <param name="Project">Project with a design.</param>
        /// <returns>Ground, with the roads and pads when they can be built.</returns>
        static private CutSheetSurface FindGround
            (
            ProjectDocument Project
            )
        {
            CutSheetSurface Surface = CutSheetSurface.FromProject(Project);
            if (Surface.IncludesFeatures || !CutSheetSurface.HasFeatures(Project) || !HasFeaturesInField(Project))
                return Surface;

            try
            {
                return CutSheetSurface.WithFeatures(HaulEngineService.BuildGround(Project), ObstructionRings.FromFeatures(Project.Features));
            }
            catch (Exception Problem) when (Problem is InvalidOperationException or ArgumentException or InvalidDataException)
            {
                // A road the engine refuses must not stop the rest of the cut sheet. The sheet and the user are told it is missing.
                return Surface;
            }
        }

        /// <summary>
        /// Checks for a road or a well that is at least partly in the field.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <returns>True when there is something to build.</returns>
        static private bool HasFeaturesInField
            (
            ProjectDocument Project
            )
        {
            IReadOnlyList<(double Lat, double Lon)>? Boundary = Geo.FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid);
            return Project.Features.Wells.Count > 0 || Project.Features.Roads.Any(Road =>
                RoadFieldClip.Clip(Road.Vertices, Boundary).Any(Piece => Piece.Count >= FieldFeatureSet.MIN_ROAD_VERTICES));
        }

        /// <summary>
        /// Says whether a page has the roads and pads, when there is one of each.
        /// </summary>
        /// <param name="Summary">Ground on the page.</param>
        /// <returns>End of the title, or empty when there is only one.</returns>
        private string FeatureSuffix
            (
            CutSheetSummary Summary
            )
        {
            if (_Without == null)
                return string.Empty;

            return (ReferenceEquals(Summary, _Without) ? " without the " : " with the ") + FeatureNames;
        }

        /// <summary>
        /// Draws both maps side by side, over a table with both sets of numbers.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        private void DrawComparison
            (
            SKCanvas Canvas
            )
        {
            const float ROW = 12.6f;
            const float HEAD = 28.0f;
            const float TITLE_ROOM = 16.0f;
            CutSheetSummary With = _Summary;
            CutSheetSummary Without = _Without!;
            DrawPageTitle(Canvas, "Cut and fill with and without the " + FeatureNames);

            float TableHeight = HEAD + (Math.Max(With.DepthBands.Count, 6) * ROW);
            float MapBottom = BODY_BOTTOM - TableHeight - GUTTER;
            float Width = (PAGE_WIDTH - (2.0f * MARGIN) - GUTTER) * 0.5f;
            foreach ((CutSheetSummary Ground, float Left, string Title) in new[]
            {
                (With, MARGIN, "With the " + FeatureNames),
                (Without, MARGIN + Width + GUTTER, "Without the " + FeatureNames)
            })
            {
                bool HasFeatures = ReferenceEquals(Ground, With);
                DrawHeading(Canvas, Title, Left, BODY_TOP - 4.0f, Width);
                CutSheetMap Map = CreateMap(new SKRect(Left, BODY_TOP + TITLE_ROOM - 2.0f, Left + Width, MapBottom), Ground);
                Map.DrawBackground(Canvas, null);
                Map.DrawBands(Canvas, Ground.DepthBands, (ExistingM, ProposedM) => ProposedM - ExistingM);
                Map.DrawObstructions(Canvas, _Project);
                if (HasFeatures)
                    Map.DrawRoads(Canvas, _Project);
                Map.DrawBoundary(Canvas, false);
                Map.DrawFeatures(Canvas, _Project, false, HasFeatures);
                Map.DrawExtremes(Canvas);
                Map.DrawFrame(Canvas, false);
            }

            string Volume = _Units.Volume;
            string Change(double WithValue, double WithoutValue, string Pattern)
            {
                string Text = CutSheetUnits.Format(WithValue - WithoutValue, Pattern);
                return Text.StartsWith('-') || !Text.Any(Letter => Letter >= '1' && Letter <= '9') ? Text : "+" + Text;
            }

            string[] VolumeRow(string Name, double WithM3, double WithoutM3) => new[]
            {
                Name, _Units.FormatVolume(WithM3), _Units.FormatVolume(WithoutM3), Change(_Units.ToVolume(WithM3), _Units.ToVolume(WithoutM3), "N0")
            };
            string[] HeightRow(string Name, double WithM, double WithoutM) => new[]
            {
                Name, _Units.FormatHeight(WithM), _Units.FormatHeight(WithoutM), Change(WithM / _Units.MetresPerLength, WithoutM / _Units.MetresPerLength, "F2")
            };
            double PerArea(CutSheetSummary Ground) => _Units.ToVolume(Ground.CutM3) / _Units.ToArea(Ground.AreaM2);
            string Ratio(CutSheetSummary Ground) => Ground.CutFillRatio is double Value ? CutSheetUnits.Format(Value, "F2") : "–";
            List<string[]> Totals = new List<string[]>
            {
                VolumeRow($"Cut ({Volume})", With.CutM3, Without.CutM3),
                new[] { $"Cut per area ({Volume}/{_Units.Area})", CutSheetUnits.Format(PerArea(With), "N0"), CutSheetUnits.Format(PerArea(Without), "N0"), Change(PerArea(With), PerArea(Without), "N0") },
                VolumeRow($"Fill ({Volume})", With.FillM3, Without.FillM3),
                new[] { "Cut to fill", Ratio(With), Ratio(Without), With.CutFillRatio is double A && Without.CutFillRatio is double B ? Change(A, B, "F2") : "–" },
                HeightRow($"Deepest cut ({_Units.Length})", With.MaxCutM, Without.MaxCutM),
                HeightRow($"Highest fill ({_Units.Length})", With.MaxFillM, Without.MaxFillM)
            };
            float Top = BODY_BOTTOM - TableHeight;
            DrawRows(Canvas, new[] { ("Totals", 1.7f), ("With", 1.0f), ("Without", 1.0f), ("Change", 1.0f) }, Totals, null, MARGIN, Top, Width);

            string BandVolume(CutSheetBand Band) => Band.HighM <= 0.0
                ? _Units.FormatVolume(Band.CutM3)
                : Band.LowM >= 0.0
                    ? _Units.FormatVolume(Band.FillM3)
                    : $"{_Units.FormatVolume(Band.CutM3)} C / {_Units.FormatVolume(Band.FillM3)} F";
            string BandArea(CutSheetBand Band) => CutSheetUnits.Format(_Units.ToArea(Band.AreaM2), "N1");
            DrawRows(
                Canvas,
                new[]
                {
                    ($"Depth ({_Units.Length})", 1.5f), ($"With ({_Units.Area})", 0.8f), ($"Without ({_Units.Area})", 0.9f), ($"With ({Volume})", 1.15f), ($"Without ({Volume})", 1.15f)
                },
                With.DepthBands.Zip(Without.DepthBands)
                    .Select(Pair => new[]
                    {
                        (Pair.First.HighM <= 0.0 ? "Cut " : Pair.First.LowM >= 0.0 ? "Fill " : "On grade ") + Pair.First.Label,
                        BandArea(Pair.First),
                        BandArea(Pair.Second),
                        BandVolume(Pair.First),
                        BandVolume(Pair.Second)
                    })
                    .ToList(),
                With.DepthBands.Select(Band => Band.Color).ToList(),
                MARGIN + Width + GUTTER,
                Top,
                Width);
        }

        /// <summary>
        /// Draws a compact table.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Columns">Column names, with each column's share of the width.</param>
        /// <param name="Rows">Rows of text.</param>
        /// <param name="Colors">Colour in front of each row, or null for none.</param>
        /// <param name="Left">Left edge.</param>
        /// <param name="Top">Top edge.</param>
        /// <param name="Width">Width.</param>
        private void DrawRows
            (
            SKCanvas Canvas,
            IReadOnlyList<(string Name, float Share)> Columns,
            IReadOnlyList<string[]> Rows,
            IReadOnlyList<SKColor>? Colors,
            float Left,
            float Top,
            float Width
            )
        {
            const float ROW = 12.6f;
            const float SIZE = 7.8f;
            const float SWATCH = 14.0f;
            const float HEAD_LINE = 16.0f;
            float Total = Columns.Sum(Column => Column.Share);
            using SKPaint Heavy = CutSheetInk.Stroke(CutSheetInk.Green, 1.0f);
            using SKPaint Light = CutSheetInk.Stroke(CutSheetInk.Rule, 0.6f);
            Canvas.DrawLine(Left, Top + HEAD_LINE, Left + Width, Top + HEAD_LINE, Heavy);
            for (int Row = -1; Row < Rows.Count; Row++)
            {
                float Y = Row < 0 ? Top + 10.0f : Top + HEAD_LINE + (Row * ROW) + 9.2f;
                float X = Left;
                for (int Column = 0; Column < Columns.Count; Column++)
                {
                    float Room = Width * Columns[Column].Share / Total;
                    float Indent = Column == 0 && Colors != null ? SWATCH + 5.0f : 0.0f;
                    CutSheetWeight Weight = Row < 0 || Column == 0 ? CutSheetWeight.SemiBold : CutSheetWeight.Regular;
                    _Ink.Draw(
                        Canvas,
                        Row < 0 ? Columns[Column].Name : Rows[Row][Column],
                        Column == 0 ? X + Indent : X + Room,
                        Y,
                        Weight,
                        SIZE,
                        Row < 0 ? CutSheetInk.Muted : CutSheetInk.Text,
                        Column == 0 ? SKTextAlign.Left : SKTextAlign.Right);
                    X += Room;
                }

                if (Row < 0)
                    continue;

                if (Colors != null)
                {
                    using SKPaint Color = CutSheetInk.Solid(Colors[Row]);
                    Canvas.DrawRect(SKRect.Create(Left, Y - 7.4f, SWATCH, ROW - 3.0f), Color);
                }

                Canvas.DrawLine(Left, Y + 3.4f, Left + Width, Y + 3.4f, Light);
            }
        }
    }
}
