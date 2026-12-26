using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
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

        /// <summary>Picture pixels across one cell of the reach map. More than one lets the shading be hatched.</summary>
        private const int REACH_PIXELS_PER_CELL = 3;

        /// <summary>Distance between hatch lines in picture pixels.</summary>
        private const int REACH_HATCH_PERIOD_PX = 15;

        /// <summary>Thickness of a hatch line in picture pixels.</summary>
        private const int REACH_HATCH_LINE_PX = 5;

        /// <summary>Between the hatch lines where no road can be built. Alpha is in the top byte, and the colour is multiplied by it.</summary>
        private const uint REACH_NOWHERE_FILL = 0xC8000000;

        /// <summary>Hatch lines where no road can be built.</summary>
        private const uint REACH_NOWHERE_LINE = 0xC8A0A0A0;

        /// <summary>Hatch lines where a road can be built in some directions only.</summary>
        private const uint REACH_SOME_LINE = 0x96141414;

        /// <summary>Size of the letters in a road's name.</summary>
        private const double ROAD_NAME_FONT_SIZE = 12.0;

        /// <summary>Space between a road's name and the sides of its box, in pixels.</summary>
        private const double ROAD_NAME_PADDING_PX = 4.0;

        /// <summary>Space between a road and the box with its name, in pixels.</summary>
        private const double ROAD_NAME_GAP_PX = 10.0;

        /// <summary>Box behind a road's name, so it can be read over any map colours.</summary>
        private static readonly IBrush RoadNameBoxBrush = new SolidColorBrush(Color.FromArgb(225, 255, 255, 255));

        /// <summary>Results already worked out, by the road they belong to.</summary>
        private readonly Dictionary<string, List<RoadBuildStretch>> _CheckedRoads = new Dictionary<string, List<RoadBuildStretch>>();

        /// <summary>The check in use, or null when none is ready.</summary>
        private RoadBuildCheck? _RoadCheck;

        /// <summary>What <see cref="_RoadCheck"/>, or the one being made, was made for.</summary>
        private RoadBuildCheckKey? _RoadCheckKey;

        /// <summary>Reach map in use, or null when none is ready.</summary>
        private RoadReachArea? _RoadReach;

        /// <summary>Picture of <see cref="_RoadReach"/>.</summary>
        private WriteableBitmap? _RoadReachPicture;

        /// <summary>Blade widths the reach map, or the one being made, is for. 0 when there is none.</summary>
        private int _RoadReachLanes;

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
            ClearRoadReach();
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
        /// Drops the reach map, so the next drawing makes another.
        /// </summary>
        private void ClearRoadReach
            (
            )
        {
            _RoadReach = null;
            _RoadReachPicture?.Dispose();
            _RoadReachPicture = null;
            _RoadReachLanes = 0;
        }

        /// <summary>
        /// Shades the ground where the machine cannot build the road being drawn or edited.
        /// The map is worked out on a background thread, and again when the road becomes wider or narrower by a blade width.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Session">Open edit session.</param>
        private void DrawRoadReach
            (
            DrawingContext Context,
            FeatureEditSession Session
            )
        {
            RoadBuildCheck? Check = _RoadCheck;
            if (Check == null)
                return;

            int Lanes = Check.LanesAcross(Session.RoadBedWidthM, Session.RoadHeightM, Session.RoadSideSlope);
            if (Lanes != _RoadReachLanes)
            {
                ClearRoadReach();
                _RoadReachLanes = Lanes;
                Task.Run(() =>
                {
                    RoadReachArea Made = Check.Reach(Lanes);
                    uint[] Pixels = ReachPixels(Made);
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (!ReferenceEquals(Check, _RoadCheck) || (Lanes != _RoadReachLanes))
                            return;

                        _RoadReach = Made;
                        _RoadReachPicture = ReachPicture(Made, Pixels);
                        InvalidateVisual();
                    });
                });
            }

            if ((_RoadReach == null) ||
                (_RoadReachPicture == null) ||
                !TryProjectFeature(_RoadReach.NorthWest.Latitude, _RoadReach.NorthWest.Longitude, out Point NorthWest) ||
                !TryProjectFeature(_RoadReach.NorthEast.Latitude, _RoadReach.NorthEast.Longitude, out Point NorthEast) ||
                !TryProjectFeature(_RoadReach.SouthWest.Latitude, _RoadReach.SouthWest.Longitude, out Point SouthWest))
                return;

            // The three corners place the picture, whichever way the map is turned.
            Size Picture = _RoadReachPicture.Size;
            Vector Across = (NorthEast - NorthWest) / Picture.Width;
            Vector Down = (SouthWest - NorthWest) / Picture.Height;
            using (Context.PushTransform(new Matrix(Across.X, Across.Y, Down.X, Down.Y, NorthWest.X, NorthWest.Y)))
                Context.DrawImage(_RoadReachPicture, new Rect(Picture));
        }

        /// <summary>
        /// Colours the reach map, with the north row first. Hatching shows over any map colours, where a plain tint would not.
        /// </summary>
        /// <param name="Area">Map to colour.</param>
        /// <returns>Pixels with blue in the lowest byte and alpha in the highest.</returns>
        private static uint[] ReachPixels
            (
            RoadReachArea Area
            )
        {
            int Width = Area.Width * REACH_PIXELS_PER_CELL;
            int Height = Area.Height * REACH_PIXELS_PER_CELL;
            uint[] Pixels = new uint[Width * Height];
            for (int Row = 0; Row < Height; Row++)
            {
                int CellRow = Area.Height - 1 - (Row / REACH_PIXELS_PER_CELL);
                for (int Column = 0; Column < Width; Column++)
                {
                    bool Line = ((Row + Column) % REACH_HATCH_PERIOD_PX) < REACH_HATCH_LINE_PX;
                    Pixels[(Row * Width) + Column] = Area.Cells[(CellRow * Area.Width) + (Column / REACH_PIXELS_PER_CELL)] switch
                    {
                        RoadReachKind.Nowhere => Line ? REACH_NOWHERE_LINE : REACH_NOWHERE_FILL,
                        RoadReachKind.SomeDirections => Line ? REACH_SOME_LINE : 0u,
                        _ => 0u
                    };
                }
            }

            return Pixels;
        }

        /// <summary>
        /// Puts the coloured reach map in a picture that can be drawn.
        /// </summary>
        /// <param name="Area">Map the pixels were made from.</param>
        /// <param name="Pixels">Pixels, row by row.</param>
        /// <returns>The picture.</returns>
        private static WriteableBitmap ReachPicture
            (
            RoadReachArea Area,
            uint[] Pixels
            )
        {
            int Width = Area.Width * REACH_PIXELS_PER_CELL;
            int Height = Area.Height * REACH_PIXELS_PER_CELL;
            WriteableBitmap Picture = new WriteableBitmap(
                new PixelSize(Width, Height),
                new Vector(96.0, 96.0),
                PixelFormat.Bgra8888,
                AlphaFormat.Premul);
            int[] Row = new int[Width];
            using ILockedFramebuffer Target = Picture.Lock();
            for (int Index = 0; Index < Height; Index++)
            {
                Buffer.BlockCopy(Pixels, Index * Width * sizeof(uint), Row, 0, Width * sizeof(uint));
                System.Runtime.InteropServices.Marshal.Copy(Row, 0, Target.Address + (Index * Target.RowBytes), Width);
            }

            return Picture;
        }

        /// <summary>
        /// Writes a road's name in a box above the middle of its centreline.
        /// </summary>
        /// <param name="Context">Avalonia drawing context.</param>
        /// <param name="Vertices">Centreline vertices.</param>
        /// <param name="Name">Name to write.</param>
        private void DrawRoadName
            (
            DrawingContext Context,
            IReadOnlyList<FeatureVertex> Vertices,
            string Name
            )
        {
            List<Point> Line = new List<Point>(Vertices.Count);
            for (int Index = 0; Index < Vertices.Count; Index++)
            {
                if (TryProjectFeature(Vertices[Index].Latitude, Vertices[Index].Longitude, out Point Screen))
                    Line.Add(Screen);
            }

            if (Line.Count < FieldFeatureSet.MIN_ROAD_VERTICES)
                return;

            double Left = 0.0;
            for (int Index = 1; Index < Line.Count; Index++)
                Left += Point.Distance(Line[Index - 1], Line[Index]) / 2.0;

            for (int Index = 1; Index < Line.Count; Index++)
            {
                double Length = Point.Distance(Line[Index - 1], Line[Index]);
                if ((Left <= Length) && (Length > 0.0))
                {
                    Point Middle = Line[Index - 1] + ((Line[Index] - Line[Index - 1]) * (Left / Length));
                    FormattedText Text = new FormattedText(
                        Name,
                        System.Globalization.CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight,
                        new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold),
                        ROAD_NAME_FONT_SIZE,
                        ReferenceLabelBrush);
                    Point TextAt = new Point(
                        Middle.X - (Text.Width / 2.0),
                        Middle.Y - ROAD_NAME_GAP_PX - ROAD_NAME_PADDING_PX - Text.Height);
                    Context.DrawRectangle(
                        RoadNameBoxBrush,
                        null,
                        new Rect(TextAt, new Size(Text.Width, Text.Height)).Inflate(ROAD_NAME_PADDING_PX),
                        ROAD_NAME_PADDING_PX,
                        ROAD_NAME_PADDING_PX);
                    Context.DrawText(Text, TextAt);
                    return;
                }

                Left -= Length;
            }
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

            DrawRoadName(Context, Road, Session.RoadName);
            for (int Index = 0; Index < Session.EdgeRoadClicks.Count; Index++)
            {
                FeatureVertex Click = Session.EdgeRoadClicks[Index];
                if (TryProjectFeature(Click.Latitude, Click.Longitude, out Point Screen))
                    DrawFeatureMarker(Context, Screen, FEATURE_WELL_RADIUS_PX, FeatureEditFillBrush);
            }
        }
    }
}
