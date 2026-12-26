using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;

using AgGradeDesigner.Core.Features;

namespace AgGradeDesigner.Controls
{
    /// <summary>
    /// Colours roads by whether the machine can build them, and feeds the edge-road tool.
    /// The check is made on a background thread. Until it is ready roads are drawn in their usual colour.
    /// </summary>
    public partial class FieldViewerControl
    {
        /// <summary>Roads remembered before the oldest results are dropped. Dragging a vertex makes a new one each step.</summary>
        private const int MOST_CHECKED_ROADS = 64;

        /// <summary>Centreline where the machine has room to build the road.</summary>
        private static readonly IPen RoadCanBuildPen = new Pen(FeatureFillBrush, 2.5);

        /// <summary>Centreline where it does not.</summary>
        private static readonly IPen RoadCannotBuildPen = new Pen(new SolidColorBrush(Color.FromRgb(230, 40, 40)), 4.0);

        /// <summary>Results already worked out, by the road they belong to.</summary>
        private readonly Dictionary<string, List<RoadBuildStretch>> _CheckedRoads = new Dictionary<string, List<RoadBuildStretch>>();

        /// <summary>The check in use, or null when none is ready.</summary>
        private RoadBuildCheck? _RoadCheck;

        /// <summary>What <see cref="_RoadCheck"/>, or the one being made, was made for.</summary>
        private RoadBuildCheckKey? _RoadCheckKey;

        /// <summary>
        /// Makes a new check when the field or the machine has changed.
        /// </summary>
        private void EnsureRoadCheck
            (
            )
        {
            RoadBuildCheckKey? Key = Project == null ? null : RoadBuildCheck.KeyFor(Project);
            if (Equals(Key, _RoadCheckKey))
                return;

            _RoadCheckKey = Key;
            _RoadCheck = null;
            _CheckedRoads.Clear();
            FeatureEditSession?.SetEdgeRoadPlanner(null);
            if (Key == null)
                return;

            Task.Run(() =>
            {
                RoadBuildCheck? Made = null;
                try
                {
                    Made = new RoadBuildCheck(Key);
                }
                catch (Exception Problem) when ((Problem is ArgumentException) || (Problem is InvalidOperationException) || (Problem is InvalidDataException))
                {
                    // The haul would refuse this field or machine too, and says why. Roads keep their usual colour.
                }

                Dispatcher.UIThread.Post(() =>
                {
                    if ((Made == null) || !Equals(Key, _RoadCheckKey))
                        return;

                    _RoadCheck = Made;
                    FeatureEditSession?.SetEdgeRoadPlanner(Made.FollowEdge);
                    InvalidateVisual();
                });
            });
        }

        /// <summary>
        /// Strokes a road centreline green where it can be built and red where it cannot.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Vertices">Centreline vertices.</param>
        /// <param name="BedWidthM">Full road bed width in metres.</param>
        /// <param name="HeightM">Embankment height in metres.</param>
        /// <param name="SideSlope">Horizontal run per one vertical.</param>
        /// <param name="UncheckedPen">Stroke used until the check is ready.</param>
        private void DrawCheckedCentreline
            (
            DrawingContext Context,
            IReadOnlyList<FeatureVertex> Vertices,
            double BedWidthM,
            double HeightM,
            double SideSlope,
            IPen UncheckedPen
            )
        {
            if (_RoadCheck == null)
            {
                DrawCentreline(Context, Vertices, UncheckedPen);
                return;
            }

            string Road = string.Join(";", Vertices.Select(Vertex => $"{Vertex.Latitude:R},{Vertex.Longitude:R}")) + $"|{BedWidthM:R}|{HeightM:R}|{SideSlope:R}";
            if (!_CheckedRoads.TryGetValue(Road, out List<RoadBuildStretch>? Stretches))
            {
                if (_CheckedRoads.Count >= MOST_CHECKED_ROADS)
                    _CheckedRoads.Clear();

                Stretches = _RoadCheck.Check(Vertices, BedWidthM, HeightM, SideSlope);
                _CheckedRoads[Road] = Stretches;
            }

            for (int Index = 0; Index < Stretches.Count; Index++)
            {
                RoadBuildStretch Stretch = Stretches[Index];
                if (TryProjectFeature(Stretch.From.Latitude, Stretch.From.Longitude, out Point From) &&
                    TryProjectFeature(Stretch.To.Latitude, Stretch.To.Longitude, out Point To))
                    Context.DrawLine(Stretch.CanBuild ? RoadCanBuildPen : RoadCannotBuildPen, From, To);
            }
        }

        /// <summary>
        /// Draws the edge road being laid, out to the pointer when it is over the map, with a marker at each click.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Session">Open edit session.</param>
        private void DrawEdgeRoadDraft
            (
            DrawingContext Context,
            FeatureEditSession Session
            )
        {
            List<FeatureVertex> Road = _HasRoadPreview
                ? Session.PreviewEdgeRoad(_RoadPreviewLatitude, _RoadPreviewLongitude)
                : DraftCentreline(Session.EditableVertices);
            List<List<FeatureVertex>> Pieces = RoadFieldClip.Clip(Road, _Surface.BoundaryLatLon);
            for (int Index = 0; Index < Pieces.Count; Index++)
            {
                DrawRoadGuides(Context, Pieces[Index], Session.RoadBedWidthM, Session.RoadHeightM, Session.RoadSideSlope);
                DrawCheckedCentreline(Context, Pieces[Index], Session.RoadBedWidthM, Session.RoadHeightM, Session.RoadSideSlope, FeatureEditRoadPen);
            }

            for (int Index = 0; Index < Session.EdgeRoadClicks.Count; Index++)
            {
                FeatureVertex Click = Session.EdgeRoadClicks[Index];
                if (TryProjectFeature(Click.Latitude, Click.Longitude, out Point Screen))
                    DrawFeatureMarker(Context, Screen, FEATURE_WELL_RADIUS_PX, FeatureEditFillBrush);
            }
        }
    }
}
