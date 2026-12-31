using System.Globalization;

using Avalonia;
using Avalonia.Media;

using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Core.Water;
using AgGradeDesigner.Rendering;
using AgGradeDesigner.Services;

using SkiaSharp;

namespace AgGradeDesigner.Controls
{
    /// <summary>
    /// Draws where water can leave the field, where it is held, and the ditches to cut before rain.
    /// </summary>
    public partial class FieldViewerControl
    {
        /// <summary>Sizes of the arrows out of the field, in screen pixels.</summary>
        private const double EXIT_ARROW_PX = 26.0;
        private const double EXIT_ARROW_GAP_PX = 60.0;
        private const double WATER_ARROW_HEAD_PX = 10.0;

        /// <summary>Most arrows on one exit.</summary>
        private const int EXIT_MOST_ARROWS = 12;

        /// <summary>How far from the edge the inside of the field is looked for, in metres.</summary>
        private const double EXIT_INSIDE_M = 8.0;

        /// <summary>Directions looked in to find which side the field is on.</summary>
        private const int EXIT_DIRECTIONS = 16;

        /// <summary>Radius of the numbered dots at ditches and at held water, in screen pixels.</summary>
        private const double WATER_NUMBER_RADIUS_PX = 10.0;

        private static readonly IBrush ExitBrush = new SolidColorBrush(Color.FromRgb(0, 90, 220));
        private static readonly IBrush FinalExitBrush = new SolidColorBrush(Color.FromRgb(0, 130, 60));
        private static readonly IPen FinalExitPen = new Pen(FinalExitBrush, 4.0, lineCap: PenLineCap.Round);
        private static readonly IPen ExitPen = new Pen(ExitBrush, 4.0, lineCap: PenLineCap.Round);
        private static readonly IPen ExitCasingPen = new Pen(Brushes.White, 7.0, lineCap: PenLineCap.Round);
        private static readonly IBrush ExitEditBrush = new SolidColorBrush(Color.FromRgb(242, 148, 36));
        private static readonly IPen ExitEditPen = new Pen(ExitEditBrush, 4.0, lineCap: PenLineCap.Round);
        private static readonly IBrush HeldWaterBrush = new SolidColorBrush(Color.FromRgb(200, 80, 0));
        private static readonly IBrush DitchBrush = new SolidColorBrush(Color.FromRgb(255, 222, 0));
        private static readonly IPen DitchPen = new Pen(DitchBrush, 4.0, lineCap: PenLineCap.Round);

        /// <summary>Every tenth place of a ditch gets a post in 3D. That is about every fifty feet.</summary>
        private const int DITCH_POST_EVERY = 10;

        /// <summary>Room between the bottom of a ditch and its depth, in screen pixels.</summary>
        private const double DITCH_LABEL_GAP_PX = 34.0;

        /// <summary>
        /// Ground hides a ditch when it is nearer by more than this share of the view distance.
        /// The ground at a ditch must never hide it.
        /// </summary>
        private const double GROUND_IN_FRONT_SHARE = 0.01;

        /// <summary>Ground that covers less than this height of the screen above a ditch is only a bump, and does not hide it.</summary>
        private const float SMALL_BUMP_PX = 7f;

        /// <summary>Gaps and pieces of a ditch with fewer places than this are left out, so it is not cut to bits. A place is five feet.</summary>
        private const int SHORT_PIECE = 6;

        private static readonly IPen DitchPostPen = new Pen(new SolidColorBrush(Color.FromArgb(110, 20, 20, 20)), 1.0);
        private static readonly IPen DitchBottomPen = new Pen(new SolidColorBrush(Color.FromRgb(20, 20, 20)), 1.5, new DashStyle([4.0, 3.0], 0.0));
        private static readonly IBrush DitchSlotBrush = new SolidColorBrush(Color.FromRgb(24, 18, 12));
        private static readonly IPen DitchSlotPen = new Pen(DitchSlotBrush, 2.5);
        private static readonly IPen DitchCasingPen = new Pen(new SolidColorBrush(Color.FromRgb(20, 20, 20)), 8.0, lineCap: PenLineCap.Round);

        /// <summary>How near the ground is at each place of the screen, for the view it was worked out for.</summary>
        private MeshDepthBuffer? _GroundDepth;
        private double[]? _GroundDepthHeights;
        private TopoDepthBufferCache.TopoDepthCacheKey _GroundDepthKey;

        /// <summary>
        /// Draws the field exits, the one being marked, places where water is held, and the ditches to cut.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Features">Committed features.</param>
        /// <param name="Session">Open edit session, or null.</param>
        /// <param name="ShowSaved">False when saved features are hidden. A draft always shows.</param>
        private void DrawFieldExits
            (
            DrawingContext Context,
            FieldFeatureSet Features,
            FeatureEditSession? Session,
            bool ShowSaved
            )
        {
            string? EditingId = Session?.Mode == FeatureEditMode.EditExit ? Session.EditingFeatureId : null;
            foreach (FieldExitFeature Exit in Features.Exits)
            {
                if (ShowSaved && !string.Equals(Exit.Id, EditingId, StringComparison.Ordinal))
                {
                    DrawFieldExit(Context, Exit.Path, Exit.IsFinal ? FinalExitPen : ExitPen, Exit.IsFinal ? FinalExitBrush : ExitBrush);
                    if (Exit.IsFinal && TryProjectFeature(Exit.Path[0].Latitude, Exit.Path[0].Longitude, out Point Pipe))
                    {
                        DrawWaterNumber(Context, Pipe, "F", FinalExitBrush, Brushes.White);
                        DrawPipeLevel(Context, Pipe, Exit);
                    }
                }
            }

            if ((Session != null) && Session.IsMarkingExit)
            {
                bool Previewing = (Session.Mode == FeatureEditMode.AddExit) && _HasRoadPreview;
                DrawFieldExit(
                    Context,
                    Previewing ? Session.PreviewExit(_RoadPreviewLatitude, _RoadPreviewLongitude) : Session.ExitPath,
                    ExitEditPen,
                    ExitEditBrush);
                foreach (DraftVertex Click in Session.EditableVertices)
                {
                    if (TryProjectFeature(Click.Latitude, Click.Longitude, out Point Screen))
                        DrawFeatureHandle(Context, Screen, FeatureEditFillBrush);
                }
            }

            WaterLayerState Water = Project!.Water;
            DisplayUnitSystem Units = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;
            for (int Index = 0; Index < Water.Openings.Count; Index++)
            {
                FieldOpening Held = Water.Openings[Index];
                if (!TryProjectFeature(Held.Latitude, Held.Longitude, out Point Screen))
                    continue;

                DrawWaterNumber(Context, Screen, (Index + 1).ToString(CultureInfo.InvariantCulture), HeldWaterBrush, Brushes.White);
                DrawExclusionName(
                    Context,
                    [Screen + new Point(0.0, -(2.2 * WATER_NUMBER_RADIUS_PX))],
                    WaterDisplayUnitConverter.FormatVolume(Held.ReleasedM3, Units));
            }

            if ((Water.DrainPlan != null) && Project.ViewerState.Display.Ditches && (ResolveContentView() == FieldContentView.Haul))
                DrawDrainPlan(Context, Water.DrainPlan);
        }

        /// <summary>
        /// Writes the elevation of the bottom of a pipe beside its final exit.
        /// </summary>
        private void DrawPipeLevel
            (
            DrawingContext Context,
            Point At,
            FieldExitFeature Exit
            )
        {
            if (PipeLevels.Find(Project!, Exit) is not PipeLevels Levels)
                return;

            DisplayUnitSystem Units = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;
            DrawExclusionName(
                Context,
                [At + new Point(0.0, -(2.2 * WATER_NUMBER_RADIUS_PX))],
                $"Pipe bottom {DisplayUnitFormatter.FormatElevation(Levels.InletM, Units)}");
        }

        /// <summary>
        /// Draws one exit along the field edge, with arrows pointing out of the field.
        /// </summary>
        private void DrawFieldExit
            (
            DrawingContext Context,
            IReadOnlyList<FeatureVertex> Path,
            IPen Line,
            IBrush Fill
            )
        {
            List<Point> Points = new List<Point>(Path.Count);
            foreach (FeatureVertex Place in Path)
            {
                if (!TryProjectFeature(Place.Latitude, Place.Longitude, out Point Screen))
                    return;

                Points.Add(Screen);
            }

            if (Points.Count == 0)
                return;

            double[] Along = new double[Points.Count];
            for (int Index = 1; Index < Points.Count; Index++)
                Along[Index] = Along[Index - 1] + Point.Distance(Points[Index - 1], Points[Index]);

            if (Points.Count > 1)
            {
                PolylineGeometry Edge = new PolylineGeometry(Points, isFilled: false);
                Context.DrawGeometry(null, ExitCasingPen, Edge);
                Context.DrawGeometry(null, Line, Edge);
            }

            int Arrows = (int)Math.Clamp(Along[^1] / EXIT_ARROW_GAP_PX, 1.0, EXIT_MOST_ARROWS);
            for (int Arrow = 0; Arrow < Arrows; Arrow++)
            {
                double At = Along[^1] * (Arrow + 0.5) / Arrows;
                int After = Math.Max(0, Array.FindIndex(Along, Each => Each >= At));
                int Before = Math.Max(0, After - 1);
                double Share = Along[After] > Along[Before] ? (At - Along[Before]) / (Along[After] - Along[Before]) : 0.0;
                FeatureVertex Place = new FeatureVertex(
                    Path[Before].Latitude + ((Path[After].Latitude - Path[Before].Latitude) * Share),
                    Path[Before].Longitude + ((Path[After].Longitude - Path[Before].Longitude) * Share));
                Point From = Points[Before] + ((Points[After] - Points[Before]) * Share);
                if (!TryFindInside(Place, out FeatureVertex Inside) || !TryProjectFeature(Inside.Latitude, Inside.Longitude, out Point In))
                    continue;

                double Length = Point.Distance(In, From);
                if (Length > 0.0)
                    DrawWaterArrow(Context, From, From + ((From - In) * (EXIT_ARROW_PX / Length)), Line, ExitCasingPen, Fill);
            }
        }

        /// <summary>
        /// Finds a place in the field straight in from its edge.
        /// </summary>
        private bool TryFindInside
            (
            FeatureVertex Edge,
            out FeatureVertex Inside
            )
        {
            double NorthDeg = EXIT_INSIDE_M / Core.FieldConstants.METRES_PER_DEGREE_LAT;
            double EastDeg = NorthDeg / Math.Cos(Edge.Latitude * Math.PI / 180.0);
            double North = 0.0;
            double East = 0.0;
            for (int Index = 0; Index < EXIT_DIRECTIONS; Index++)
            {
                double Angle = 2.0 * Math.PI * Index / EXIT_DIRECTIONS;
                if (_Surface.IsInsideValidRegion(Edge.Latitude + (NorthDeg * Math.Cos(Angle)), Edge.Longitude + (EastDeg * Math.Sin(Angle))))
                {
                    North += Math.Cos(Angle);
                    East += Math.Sin(Angle);
                }
            }

            double Length = Math.Sqrt((North * North) + (East * East));
            Inside = Length > 0.0
                ? new FeatureVertex(Edge.Latitude + (NorthDeg * North / Length), Edge.Longitude + (EastDeg * East / Length))
                : Edge;
            return Length > 0.0;
        }

        /// <summary>
        /// Draws the ditches in 3D: black lines on the ground, as wide as the blade, and under them walls down to the bottom, in
        /// the color of their depth. A solid surface hides the walls, and higher ground hides the lines behind it. As the surface
        /// is faded out, the walls and the hidden lines fade in.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Plan">Ditches to draw.</param>
        /// <returns>The upper end of the part of each ditch that can be seen, or null when all of it is hidden.</returns>
        private Point?[] DrawSolidDitches
            (
            DrawingContext Context,
            DrainPlan Plan
            )
        {
            Point?[] Starts = new Point?[Plan.Ditches.Count];
            double BelowShare = Project!.ViewerState.Display.BelowSurfaceShare;
            DitchView?[] Views = Plan.Ditches.Select(Ditch => ViewOf(Ditch, Project.HaulSettings.BladeWidthMm / 2000.0)).ToArray();
            for (int Number = 0; Number < Views.Length; Number++)
            {
                if (Views[Number] is not DitchView View)
                    continue;

                int Last = View.Top.Length - 1;
                int From = 0;
                while (From < Last)
                {
                    int To = From;
                    while ((To < Last) && View.IsSeen[To] && View.IsSeen[To + 1])
                        To++;
                    if (To == From)
                    {
                        From++;
                        continue;
                    }

                    DrawDitchLine(Context, View, From, To);
                    Starts[Number] ??= View.Top[From];
                    if (To == Last)
                        DrawWaterArrow(Context, View.Top[^2], View.Top[^1], null, null, DitchBrush);
                    From = To;
                }

                if (BelowShare >= 0.5)
                    Starts[Number] = View.Top[0];
            }

            if (BelowShare > 0.0)
            {
                // A mask makes one layer of all of it. With a plain opacity, walls behind each other would add up.
                using (Context.PushOpacityMask(new SolidColorBrush(Colors.Black, BelowShare), new Rect(Bounds.Size)))
                    DrawBelowGround(Context, Plan, Views);
            }

            return Starts;
        }

        /// <summary>
        /// Draws the walls of the ditches with their lines, posts and depths, the far ones first.
        /// </summary>
        private static void DrawBelowGround
            (
            DrawingContext Context,
            DrainPlan Plan,
            DitchView?[] Views
            )
        {
            List<(double Depth, DitchView View, int Band, int From, int To)> Pieces = new List<(double Depth, DitchView View, int Band, int From, int To)>();
            for (int Number = 0; Number < Views.Length; Number++)
            {
                if (Views[Number] is not DitchView View)
                    continue;

                int From = 0;
                while (From < View.Top.Length - 1)
                {
                    int Band = BandAt(Plan.Ditches[Number], From);
                    int To = From + 1;
                    while ((To < View.Top.Length - 1) && (To % DITCH_POST_EVERY != 0) && (BandAt(Plan.Ditches[Number], To) == Band))
                        To++;
                    Pieces.Add((View.Depth[(From + To) / 2], View, Band, From, To));
                    From = To;
                }
            }

            foreach ((_, DitchView View, int Band, int From, int To) in Pieces.OrderBy(Piece => Piece.Depth))
            {
                Point[] Bottom = View.Bottom[From..(To + 1)];
                IEnumerable<Point> Wall = View.Top[From..(To + 1)].Concat(Bottom.Reverse());
                // The thin edge in the same color closes the seam to the next piece.
                Context.DrawGeometry(DitchDepthColors.Fills[Band], new Pen(DitchDepthColors.Fills[Band], 0.7), new PolylineGeometry(Wall, isFilled: true));
                if ((From > 0) && (From % DITCH_POST_EVERY == 0))
                    Context.DrawLine(DitchPostPen, View.Top[From], View.Bottom[From]);
                Context.DrawGeometry(null, DitchBottomPen, new PolylineGeometry(Bottom, isFilled: false));
                DrawDitchLine(Context, View, From, To);
            }

            DisplayUnitSystem Units = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;
            for (int Number = 0; Number < Views.Length; Number++)
            {
                if (Views[Number] is not DitchView View)
                    continue;

                DrawWaterArrow(Context, View.Top[^2], View.Top[^1], null, null, DitchBrush);
                IReadOnlyList<DitchPoint> Profile = Plan.Ditches[Number].Profile;
                int Deepest = Enumerable.Range(0, Profile.Count).MaxBy(Index => Profile[Index].DepthM);
                string Text = $"{FeatureLengthFormat.ToDisplay(Profile[Deepest].DepthM, Units).ToString("0.0", CultureInfo.InvariantCulture)} {FeatureLengthFormat.UnitLabel(Units)}";
                DrawExclusionName(Context, [View.Bottom[Deepest] + new Point(0.0, DITCH_LABEL_GAP_PX)], Text);
            }
        }

        /// <summary>
        /// A ditch on the screen, with one entry for each place along it.
        /// </summary>
        /// <param name="Top">Ground in the middle.</param>
        /// <param name="Bottom">Bottom of the ditch.</param>
        /// <param name="Left">Ground at the left edge.</param>
        /// <param name="Right">Ground at the right edge.</param>
        /// <param name="Depth">How near it is. More is nearer.</param>
        /// <param name="IsSeen">False where higher ground is in front.</param>
        private sealed record DitchView(Point[] Top, Point[] Bottom, Point[] Left, Point[] Right, double[] Depth, bool[] IsSeen);

        private DitchView? ViewOf
            (
            DrainDitch Ditch,
            double HalfWidthM
            )
        {
            int Count = Ditch.Profile.Count;
            if (Count < 2)
                return null;

            DitchView View = new DitchView(new Point[Count], new Point[Count], new Point[Count], new Point[Count], new double[Count], new bool[Count]);
            for (int Index = 0; Index < Count; Index++)
            {
                DitchPoint Place = Ditch.Profile[Index];
                // The ground on screen is coarser than the haul ground. The line has to be on the one that is seen.
                double GroundM = Math.Max(Place.BottomM, ResolveDrawnElevation(FieldContentView.Haul, Place.Latitude, Place.Longitude));
                (double NorthDeg, double EastDeg) = AcrossDitch(Ditch.Profile, Index, HalfWidthM);
                if (!TryProjectWithDepth(Place.Latitude, Place.Longitude, GroundM, out View.Top[Index], out View.Depth[Index], out View.IsSeen[Index]) ||
                    !TryProjectAt(Place.Latitude, Place.Longitude, Place.BottomM, out View.Bottom[Index]) ||
                    !TryProjectAt(Place.Latitude + NorthDeg, Place.Longitude + EastDeg, GroundM, out View.Left[Index]) ||
                    !TryProjectAt(Place.Latitude - NorthDeg, Place.Longitude - EastDeg, GroundM, out View.Right[Index]))
                {
                    return null;
                }
            }

            LeaveOutShortPieces(View.IsSeen, true);
            LeaveOutShortPieces(View.IsSeen, false);
            return View;
        }

        /// <summary>
        /// Draws the black line of a ditch on the ground between two places.
        /// </summary>
        private static void DrawDitchLine
            (
            DrawingContext Context,
            DitchView View,
            int From,
            int To
            )
        {
            Range Part = From..(To + 1);
            Context.DrawGeometry(DitchSlotBrush, null, new PolylineGeometry(View.Left[Part].Concat(View.Right[Part].Reverse()), isFilled: true));
            Context.DrawGeometry(null, DitchSlotPen, new PolylineGeometry(View.Top[Part], isFilled: false));
        }

        /// <summary>
        /// Changes short runs between two places to what is on both sides of them.
        /// </summary>
        /// <param name="IsSeen">For each place on a ditch, if it can be seen.</param>
        /// <param name="Fill">True to fill short hidden gaps. False to take out short pieces between hidden ones.</param>
        private static void LeaveOutShortPieces
            (
            bool[] IsSeen,
            bool Fill
            )
        {
            int Last = -1;
            for (int Index = 0; Index < IsSeen.Length; Index++)
            {
                if (IsSeen[Index] != Fill)
                    continue;

                if ((Last >= 0) && (Index - Last - 1 < SHORT_PIECE))
                    Array.Fill(IsSeen, Fill, Last, Index - Last);
                Last = Index;
            }
        }

        /// <summary>
        /// Draws the wall under a ditch between two places, with its posts and its bottom line.
        /// </summary>
        private static void DrawDitchWall
            (
            DrawingContext Context,
            DrainDitch Ditch,
            Point[] Top,
            Point[] Bottom,
            int From,
            int To
            )
        {
            // Stretches of one color are drawn as one piece, so no seams show between the places.
            int Start = From;
            while (Start < To)
            {
                int Band = BandAt(Ditch, Start);
                int End = Start + 1;
                while ((End < To) && (BandAt(Ditch, End) == Band))
                    End++;
                IEnumerable<Point> Wall = Top[Start..(End + 1)].Concat(Bottom[Start..(End + 1)].Reverse());
                Context.DrawGeometry(DitchDepthColors.Fills[Band], null, new PolylineGeometry(Wall, isFilled: true));
                Start = End;
            }

            for (int Index = From; Index <= To; Index++)
            {
                if ((Index > 0) && (Index < Top.Length - 1) && (Index % DITCH_POST_EVERY == 0))
                    Context.DrawLine(DitchPostPen, Top[Index], Bottom[Index]);
            }

            Context.DrawGeometry(null, DitchBottomPen, new PolylineGeometry(Bottom[From..(To + 1)], isFilled: false));
        }

        private bool TryProjectAt
            (
            double Latitude,
            double Longitude,
            double HeightM,
            out Point Screen
            )
        {
            bool IsPlaced = ProjectToolPointToScreen(Latitude, Longitude, out float X, out float Y, FlatPlane: false, HeightM);
            Screen = new Point(X, Y);
            return IsPlaced;
        }

        /// <summary>
        /// Finds the step from the middle of a ditch to its left side.
        /// </summary>
        /// <returns>Step in degrees north and east.</returns>
        private static (double NorthDeg, double EastDeg) AcrossDitch
            (
            IReadOnlyList<DitchPoint> Profile,
            int Index,
            double HalfWidthM
            )
        {
            DitchPoint From = Profile[Math.Max(0, Index - 1)];
            DitchPoint To = Profile[Math.Min(Profile.Count - 1, Index + 1)];
            double Shrink = Math.Cos(From.Latitude * Math.PI / 180.0);
            double North = To.Latitude - From.Latitude;
            double East = (To.Longitude - From.Longitude) * Shrink;
            double Length = Math.Sqrt((North * North) + (East * East));
            if (Length <= 0.0)
                return (0.0, 0.0);

            double SideDeg = HalfWidthM / Core.FieldConstants.METRES_PER_DEGREE_LAT;
            return (East / Length * SideDeg, -North / Length * SideDeg / Shrink);
        }

        /// <summary>
        /// Finds the color of a ditch from one place to the next, by the deeper end.
        /// </summary>
        private static int BandAt
            (
            DrainDitch Ditch,
            int Index
            )
        {
            return DitchDepthColors.BandOf(Math.Max(Ditch.Profile[Index].DepthM, Ditch.Profile[Index + 1].DepthM));
        }

        /// <summary>
        /// Projects a place in the 3D view and finds if higher ground hides it.
        /// </summary>
        private bool TryProjectWithDepth
            (
            double Latitude,
            double Longitude,
            double HeightM,
            out Point Screen,
            out double Depth,
            out bool IsSeen
            )
        {
            Depth = 0.0;
            IsSeen = false;
            bool IsPlaced = ProjectToolPointToScreen(Latitude, Longitude, out float X, out float Y, FlatPlane: false, HeightM);
            Screen = new Point(X, Y);
            if (!IsPlaced || (_FeatureOverlayCamera is not FieldCamera3D Camera))
                return false;

            (int Width, int Height) = IsPresentedFrameFittedForCurrentViewport()
                ? ((int)_PresentedFrameSourceSize.Width, (int)_PresentedFrameSourceSize.Height)
                : GetRenderDimensions();
            SKRect Viewport = SKRect.Create(0, 0, Width, Height);
            Camera.Project(Latitude, Longitude, HeightM, Viewport, FlatPlane: false, out float FrameX, out float FrameY, out Depth);
            MeshDepthBuffer Ground = GroundDepthFor(Viewport, Camera);
            double InFront = Depth + (Camera.DistanceM * GROUND_IN_FRONT_SHARE);
            IsSeen = Ground.IsVisible(FrameX, FrameY, InFront) || Ground.IsVisible(FrameX, FrameY - SMALL_BUMP_PX, InFront);
            return true;
        }

        /// <summary>
        /// Finds how near the ground on show is at each place of the screen. It is worked out again only when the view or the ground changes.
        /// </summary>
        private MeshDepthBuffer GroundDepthFor
            (
            SKRect Viewport,
            FieldCamera3D Camera
            )
        {
            // Ground that is faded out hides nothing.
            if (Project!.ViewerState.Display.IsSurfaceHidden)
                return MeshDepthBuffer.AlwaysVisible;

            FieldContentView View = ResolveContentView();
            double[] HeightsM = View switch
            {
                FieldContentView.Haul => _Surface.HaulLeveled,
                FieldContentView.Proposed => _Surface.Proposed,
                _ => _Surface.Existing
            };
            TopoDepthBufferCache.TopoDepthCacheKey Key = TopoDepthBufferCache.TopoDepthCacheKey.From(Viewport, _Surface, View, Camera);
            if ((_GroundDepth == null) || !ReferenceEquals(_GroundDepthHeights, HeightsM) || !_GroundDepthKey.Equals(Key))
            {
                _GroundDepth = FieldRenderer.BuildTopoDepthBufferForOcclusion(Viewport, _Surface, View, Camera);
                _GroundDepthHeights = HeightsM;
                _GroundDepthKey = Key;
            }

            return _GroundDepth;
        }

        /// <summary>
        /// Draws the ditches to cut before rain, with their numbers at the upper ends and arrows at the lower ends.
        /// </summary>
        private void DrawDrainPlan
            (
            DrawingContext Context,
            DrainPlan Plan
            )
        {
            bool IsSolid = ViewMode == ViewMode.ThreeD;
            Point?[] Starts = IsSolid ? DrawSolidDitches(Context, Plan) : new Point?[Plan.Ditches.Count];

            List<Point>[] Lines = new List<Point>[Plan.Ditches.Count];
            for (int Index = 0; Index < Lines.Length; Index++)
            {
                List<Point> Line = new List<Point>();
                foreach (FeatureVertex Place in FollowGround(Plan.Ditches[Index].Path, IsClosed: false))
                {
                    if (TryProjectFeature(Place.Latitude, Place.Longitude, out Point Screen))
                        Line.Add(Screen);
                }

                Lines[Index] = Line;
                if (!IsSolid && (Line.Count > 1))
                    Starts[Index] = Line[0];
            }

            // The numbers go over all the lines, so a branch never hides one.
            foreach (List<Point> Line in Lines)
            {
                if (!IsSolid && (Line.Count > 1))
                    Context.DrawGeometry(null, DitchCasingPen, new PolylineGeometry(Line, isFilled: false));
            }

            foreach (List<Point> Line in Lines)
            {
                if (IsSolid || (Line.Count < 2))
                    continue;

                Context.DrawGeometry(null, DitchPen, new PolylineGeometry(Line, isFilled: false));
                DrawWaterArrow(Context, Line[^2], Line[^1], null, null, DitchBrush);
            }

            for (int Index = 0; Index < Lines.Length; Index++)
            {
                if (Starts[Index] is Point Start)
                    DrawWaterNumber(Context, Start, (Index + 1).ToString(CultureInfo.InvariantCulture), DitchBrush, Brushes.Black);
            }

            for (int Index = 0; Index < Plan.NewExits.Count; Index++)
            {
                FeatureVertex At = Plan.NewExits[Index].At;
                if (!TryProjectFeature(At.Latitude, At.Longitude, out Point Screen))
                    continue;

                DrawWaterNumber(Context, Screen, ((char)('A' + Index)).ToString(), HeldWaterBrush, Brushes.White);
                DrawExclusionName(Context, [Screen + new Point(0.0, -(2.2 * WATER_NUMBER_RADIUS_PX))], "New exit?");
            }
        }

        /// <summary>
        /// Draws an arrow. Without pens only its head is drawn.
        /// </summary>
        private static void DrawWaterArrow
            (
            DrawingContext Context,
            Point From,
            Point To,
            IPen? Line,
            IPen? Casing,
            IBrush Fill
            )
        {
            double Length = Point.Distance(From, To);
            if (Length <= 0.0)
                return;

            Point Way = (To - From) / Length;
            Point Side = new Point(-Way.Y, Way.X);
            Point Neck = To - (Way * WATER_ARROW_HEAD_PX);
            if (Casing != null)
                Context.DrawLine(Casing, From, Neck);
            if (Line != null)
                Context.DrawLine(Line, From, Neck);

            PolylineGeometry Head = new PolylineGeometry(
                [To, Neck + (Side * (WATER_ARROW_HEAD_PX * 0.7)), Neck - (Side * (WATER_ARROW_HEAD_PX * 0.7)), To],
                isFilled: true);
            Context.DrawGeometry(Fill, Casing == null ? new Pen(Brushes.Black, 1.0) : new Pen(Brushes.White, 1.5), Head);
        }

        /// <summary>
        /// Draws a number or letter in a dot.
        /// </summary>
        private static void DrawWaterNumber
            (
            DrawingContext Context,
            Point At,
            string Number,
            IBrush Fill,
            IBrush Ink
            )
        {
            Context.DrawEllipse(Fill, new Pen(Ink, 1.5), At, WATER_NUMBER_RADIUS_PX, WATER_NUMBER_RADIUS_PX);
            FormattedText Text = new FormattedText(
                Number,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold),
                ROAD_NAME_FONT_SIZE,
                Ink);
            Context.DrawText(Text, new Point(At.X - (Text.Width / 2.0), At.Y - (Text.Height / 2.0)));
        }
    }
}
