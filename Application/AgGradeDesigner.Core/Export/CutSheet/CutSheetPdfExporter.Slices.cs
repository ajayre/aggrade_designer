using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Slices;

using SkiaSharp;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// A page for each slice the user made: where it is on the field, and its cross section.
    /// </summary>
    public sealed partial class CutSheetPdfExporter
    {
        /// <summary>Bottom of the map on a slice page.</summary>
        private const float SLICE_MAP_BOTTOM = 336.0f;

        /// <summary>
        /// Adds a page for each slice that crosses ground.
        /// </summary>
        /// <param name="Pages">Pages so far.</param>
        private void AddSlicePages
            (
            List<Action<SKCanvas>> Pages
            )
        {
            IReadOnlyList<SliceLine> Lines = _Project.Slices.Lines;
            if (Lines.Count == 0)
                return;

            SliceGround Ground = SliceGround.FromCutSheet(_Summary.Surface);
            List<SlicePlace> Places = SlicePlace.ShownOnMap(_Project)
                .Select(Place => Place.IsBenchmark ? Place with { Name = CutSheetSummary.BenchmarkName(Place.Name) } : Place)
                .ToList();
            foreach (SliceLine Line in Lines)
            {
                if (Ground.Cut(Line.Ends, Places) is SliceProfile Profile)
                    Pages.Add(Canvas => DrawSlice(Canvas, Line, Profile));
            }
        }

        /// <summary>
        /// Draws one slice.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Line">Slice line.</param>
        /// <param name="Profile">Its cross section.</param>
        private void DrawSlice
            (
            SKCanvas Canvas,
            SliceLine Line,
            SliceProfile Profile
            )
        {
            DrawPageTitle(Canvas, "Cross section: " + _Ink.Shorten(Line.Name, CutSheetWeight.Bold, 17.0f, 330.0f));
            SKRect MapRect = new SKRect(MARGIN, BODY_TOP, PAGE_WIDTH - MARGIN - SIDE_WIDTH - GUTTER, SLICE_MAP_BOTTOM);
            CutSheetMap Map = CreateMap(MapRect);
            Map.DrawBackground(Canvas, null);
            Map.DrawBands(Canvas, _Summary.DepthBands, (ExistingM, ProposedM) => ProposedM - ExistingM, STAKE_LIGHTEN);
            Map.DrawObstructions(Canvas, _Project);
            if (_Summary.Surface.IncludesFeatures)
                Map.DrawRoads(Canvas, _Project);
            Map.DrawBoundary(Canvas, false);
            Map.DrawSlices(Canvas, _Project.Slices.Lines, Line, Profile);
            Map.DrawFeatures(Canvas, _Project, false);
            Map.DrawFrame(Canvas, false);

            double[] ProposedM = Profile.ProposedM!;
            double LowestM = 0.0;
            double HighestM = 0.0;
            for (int Index = 0; Index < ProposedM.Length; Index++)
            {
                double DepthM = ProposedM[Index] - Profile.OriginalM[Index];
                if (double.IsNaN(DepthM))
                    continue;

                LowestM = Math.Min(LowestM, DepthM);
                HighestM = Math.Max(HighestM, DepthM);
            }

            float Left = MapRect.Right + GUTTER;
            float Bottom = DrawFacts(
                Canvas,
                "Cross section",
                new[]
                {
                    ("From", Profile.StartLabel + " end"),
                    ("Toward", HaulPlanStatistics.FormatBearing(SliceGeometry.BearingDeg(Line.Ends))),
                    ("Length", $"{_Units.FormatDistance(Profile.LengthM)} {_Units.Length}"),
                    ("Deepest cut on it", $"{_Units.FormatHeight(-LowestM)} {_Units.Length}"),
                    ("Highest fill on it", $"{_Units.FormatHeight(HighestM)} {_Units.Length}"),
                    ("Map scale", ScaleText(Map))
                },
                Left,
                BODY_TOP,
                SIDE_WIDTH);
            string Built = _Summary.Surface.IncludesFeatures
                ? $" The proposed ground includes the {FeatureNames}."
                : LeavesOutFeatures ? " " + FEATURES_LEFT_OUT.Replace("these volumes", "the proposed ground") : string.Empty;
            DrawParagraph(
                Canvas,
                $"The heavy line on the map is where the ground is cut through. Red is cut and blue is fill. Distances below the cross section are from its {Profile.StartLabel} end, in {(_Units.Length == "ft" ? "feet" : "metres")}.{Built}",
                Left,
                Bottom + 14.0f,
                SIDE_WIDTH);

            // The same choice as in the Slice panel: one range of heights for every slice, or the range of this one.
            (double Low, double High) = _Project.Slices.LockAxes ? Profile.LockedHeightRange() : Profile.HeightRange();
            CutSheetSection.DrawKey(Canvas, _Ink, null, MARGIN + 34.0f, SLICE_MAP_BOTTOM + 17.0f);
            new CutSheetSection
            {
                AtM = Profile.DistanceM,
                ExistingM = Profile.OriginalM,
                ProposedM = ProposedM,
                RangeM = (0.0, Profile.LengthM),
                HeightM = CutSheetSection.Pad(Low, High),
                StartLabel = Profile.StartLabel,
                EndLabel = Profile.EndLabel,
                Marks = Profile.Marks
            }.Draw(Canvas, _Ink, _Units, new SKRect(MARGIN, SLICE_MAP_BOTTOM + 24.0f, PAGE_WIDTH - MARGIN, BODY_BOTTOM));
        }
    }
}
