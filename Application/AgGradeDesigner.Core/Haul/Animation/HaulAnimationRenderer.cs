using AgGradeDesigner.Core.Export.CutSheet;

using SkiaSharp;

namespace AgGradeDesigner.Core.Haul.Animation
{
    /// <summary>
    /// Draws one animation frame from the haul grid. It does not use the graphics card, so that
    /// frames can be drawn on several threads and do not depend on the main view.
    /// One renderer must not be used by two threads at once.
    /// </summary>
    public sealed class HaulAnimationRenderer
    {
        /// <summary>Samples per pixel along each side, which smooths the edges.</summary>
        private const int SAMPLES = 2;

        /// <summary>Samples in a pixel.</summary>
        private const int SAMPLES_PER_PIXEL = SAMPLES * SAMPLES;

        /// <summary>Part of the frame the field may fill.</summary>
        private const double FILL_SHARE = 0.92;

        /// <summary>Relief height at exaggeration 1, as a part of the field size. Same as the 3D view.</summary>
        private const double RELIEF_SHARE = 0.25;

        /// <summary>Cells looked at on each side to find which way the edge of the field faces.</summary>
        private const int EDGE_REACH = 8;

        /// <summary>Corners of the square between four cell centers.</summary>
        private const int SQUARE_CORNERS = 4;

        /// <summary>Smallest height range used for scaling, in meters.</summary>
        private const double MIN_RELIEF_M = 1e-6;

        /// <summary>Light on ground that faces away from the light.</summary>
        private const float SHADE_LIGHT = 0.35f;

        /// <summary>Direct light on ground that faces the light. Flat ground under a 45° light gets normal color.</summary>
        private const float DIRECT_LIGHT = 0.92f;

        /// <summary>Smallest triangle worth drawing, in square samples.</summary>
        private const float MIN_TRIANGLE_AREA = 1e-6f;

        /// <summary>Largest color channel value.</summary>
        private const float CHANNEL_MAX = 255f;

        /// <summary>Solid alpha of a packed color.</summary>
        private const uint SOLID = 0xFF000000;

        /// <summary>One channel of a packed color.</summary>
        private const uint CHANNEL_MASK = 0xFF;

        /// <summary>Bit position of red in a packed color.</summary>
        private const int RED_SHIFT = 16;

        /// <summary>Bit position of green in a packed color.</summary>
        private const int GREEN_SHIFT = 8;

        /// <summary>Bit position of alpha in a packed color.</summary>
        private const int ALPHA_SHIFT = 24;

        /// <summary>Label text height, as a part of the frame height.</summary>
        private const float TEXT_SHARE = 0.036f;

        /// <summary>Space around the label text, as a part of the text height.</summary>
        private const float TEXT_PADDING = 0.55f;

        /// <summary>Line height of the labels, as a part of the text height.</summary>
        private const float LINE_SPACING = 1.35f;

        /// <summary>Radius of the north arrow panel, as a part of the frame height.</summary>
        private const float ARROW_PANEL_SHARE = 0.075f;

        /// <summary>Tip of the north arrow, as a part of the panel radius from its center.</summary>
        private const double ARROW_TIP = 0.42;

        /// <summary>Middle of the letter N beyond the tip, as a part of the panel radius.</summary>
        private const float ARROW_LETTER_GAP = 0.3f;

        /// <summary>Height of the letter N, as a part of the panel radius.</summary>
        private const float ARROW_LETTER_SIZE = 0.44f;

        /// <summary>Height of a capital letter, as a part of the text height.</summary>
        private const float CAPITAL_SHARE = 0.7f;

        /// <summary>Least depth of the north arrow on the frame, so that it can still be read with a low camera.</summary>
        private const double MIN_ARROW_TILT = 0.35;

        /// <summary>Color of the shaded half of the north arrow.</summary>
        private static readonly SKColor ArrowShadeColor = new SKColor(150, 150, 150);

        /// <summary>Text height of the imagery credit, as a part of the frame height.</summary>
        private const float CREDIT_SHARE = 0.016f;

        /// <summary>Label panel color. Dark and part see-through, so the text reads on any background.</summary>
        private static readonly SKColor LabelPanelColor = new SKColor(0, 0, 0, 150);

        /// <summary>Color of the solid ground below the field.</summary>
        private static readonly SKColor EarthColor = new SKColor(134, 90, 52);

        /// <summary>Light and relief used for hill shading in the plan view. The relief is low, so the shade does not hide the colors.</summary>
        private static readonly HaulAnimationSettings PlanLight = new HaulAnimationSettings { HeightExaggeration = 0.4 };

        /// <summary>Camera direction that puts north at the top.</summary>
        private const double PLAN_VIEW_DIRECTION_DEG = 180.0;

        /// <summary>Label typeface.</summary>
        private static readonly SKTypeface LabelTypeface = SKTypeface.FromFamilyName("Segoe UI") ?? SKTypeface.Default;

        /// <summary>Ground being drawn. Only its fixed parts are read here.</summary>
        private readonly HaulAnimationGround _Ground;

        /// <summary>Label texts.</summary>
        private readonly HaulAnimationTimeline _Timeline;

        /// <summary>Position, depth, light and cut of each cell center.</summary>
        private readonly Vertex[] _Vertices;

        /// <summary>Color of each sample.</summary>
        private uint[] _Colors = Array.Empty<uint>();

        /// <summary>Nearness of each sample. Larger is nearer to the camera.</summary>
        private float[] _Depths = Array.Empty<float>();

        /// <summary>Frame width in samples.</summary>
        private int _SampleWidth;

        /// <summary>Frame height in samples.</summary>
        private int _SampleHeight;

        /// <summary>Light color, from 0 to 1 per channel.</summary>
        private (float Red, float Green, float Blue) _LightColor;

        /// <summary>Whether the frame being drawn has light and shade.</summary>
        private bool _IsLit;

        /// <summary>Whether the triangles being drawn are the solid ground below the field.</summary>
        private bool _IsEarth;

        /// <summary>Whether the ground is colored by elevation.</summary>
        private bool _IsAtlas;

        /// <summary>Height of the bottom of the solid ground, in drawn meters.</summary>
        private double _EarthBottom;

        /// <summary>Samples down the frame for each drawn meter of height.</summary>
        private double _SamplesPerUp;

        /// <summary>Nearness to the camera gained with each drawn meter of height.</summary>
        private double _DepthPerUp;

        /// <summary>East and north parts of the direction of the light.</summary>
        private (double East, double North) _LightFrom;

        /// <summary>Strength of the direct light.</summary>
        private double _LightStrength;

        /// <summary>Compass direction the camera of the frame stands in, in radians.</summary>
        private double _ViewTurn;

        /// <summary>Depth of flat ground on the frame: 1 from straight above, less from the side.</summary>
        private double _ViewTilt;

        /// <summary>Places meters east and north of the field center, at the bottom of the block, on the frame.</summary>
        private SKMatrix _GroundToFrame;

        /// <summary>Frame pixels in a meter.</summary>
        private double _PixelsPerMeter;

        /// <summary>Direct light on flat ground.</summary>
        private float _FlatLight;

        /// <summary>
        /// Prepares to draw a haul plan.
        /// </summary>
        /// <param name="Ground">Ground of the plan.</param>
        /// <param name="Timeline">Label texts of the plan.</param>
        public HaulAnimationRenderer
            (
            HaulAnimationGround Ground,
            HaulAnimationTimeline Timeline
            )
        {
            _Ground = Ground;
            _Timeline = Timeline;
            _Vertices = new Vertex[Ground.Width * Ground.Height];
        }

        /// <summary>Satellite imagery for frames that show it, or null while there is none.</summary>
        public HaulAnimationImagery? Imagery { get; set; }

        /// <summary>Logo for frames that show it, or null when there is none.</summary>
        public HaulAnimationLogo? Logo { get; init; }

        /// <summary>One cell center as it appears on the frame.</summary>
        private struct Vertex
        {
            /// <summary>Position across, in samples.</summary>
            public float X;

            /// <summary>Position down, in samples.</summary>
            public float Y;

            /// <summary>Nearness to the camera, in meters.</summary>
            public float Depth;

            /// <summary>Height from the middle of the relief, in drawn meters.</summary>
            public float Up;

            /// <summary>Direct light on the ground.</summary>
            public float Light;

            /// <summary>What the color shows: height above the design in meters, or place in the height range from 0 to 1.</summary>
            public float ColorValue;

            /// <summary>Whether the cell is drawn.</summary>
            public bool Shown;
        }

        /// <summary>
        /// Draws a frame.
        /// </summary>
        /// <param name="Settings">Animation settings.</param>
        /// <param name="Heights">Ground heights at the step, in meters.</param>
        /// <param name="Step">Step, from 0, for the labels.</param>
        /// <param name="Seconds">Time since the start of the animation, which sets the camera of a rotating view.</param>
        /// <param name="Width">Frame width in pixels.</param>
        /// <param name="Height">Frame height in pixels.</param>
        /// <returns>The frame. The caller disposes it.</returns>
        public SKBitmap Render
            (
            HaulAnimationSettings Settings,
            float[] Heights,
            int Step,
            double Seconds,
            int Width,
            int Height
            )
        {
            // A relief map needs hill shading, but the plan view has no light settings, so it gets the usual light.
            if (Settings.UseAtlasColors && !Settings.IsThreeD)
            {
                Settings = Settings with
                {
                    LightDirectionDeg = PlanLight.LightDirectionDeg,
                    LightHeightDeg = PlanLight.LightHeightDeg,
                    LightIntensity = PlanLight.LightIntensity,
                    LightColor = PlanLight.LightColor,
                    HeightExaggeration = PlanLight.HeightExaggeration
                };
            }

            _IsAtlas = Settings.UseAtlasColors;
            _SampleWidth = Width * SAMPLES;
            _SampleHeight = Height * SAMPLES;
            int SampleCount = _SampleWidth * _SampleHeight;
            if (_Colors.Length != SampleCount)
            {
                _Colors = new uint[SampleCount];
                _Depths = new float[SampleCount];
            }

            Array.Clear(_Colors);
            Array.Fill(_Depths, float.MinValue);
            _LightColor = (Settings.LightColor.Red / CHANNEL_MAX, Settings.LightColor.Green / CHANNEL_MAX, Settings.LightColor.Blue / CHANNEL_MAX);

            int Stride = PlaceVertices(Settings, Heights, Seconds);
            DrawGround(Stride);
            if (Settings.IsThreeD)
                DrawEarth(Stride);

            SKBitmap Frame = new SKBitmap(Width, Height, SKColorType.Bgra8888, Settings.IsTransparent ? SKAlphaType.Premul : SKAlphaType.Opaque);
            HaulAnimationImagery? Shown = Settings.ShowSatellite ? Imagery : null;
            using (SKBitmap? Land = Shown == null ? null : DrawLand(Shown, Settings, Width, Height))
                Resolve(Frame, Settings, Land);
            if (Shown != null)
                DrawCredit(Frame);
            DrawLabels(Frame, Settings, Step);
            if (Settings.ShowNorthArrow)
                DrawNorthArrow(Frame);
            if (Settings.ShowLogo)
                Logo?.Draw(Frame);
            return Frame;
        }

        /// <summary>
        /// Works out where each cell center is on the frame, and its light.
        /// </summary>
        /// <param name="Settings">Animation settings.</param>
        /// <param name="Heights">Ground heights in meters.</param>
        /// <param name="Seconds">Time since the start of the animation.</param>
        /// <returns>Cells between the vertices used. More than 1 when the cells are smaller than the samples.</returns>
        private int PlaceVertices
            (
            HaulAnimationSettings Settings,
            float[] Heights,
            double Seconds
            )
        {
            bool IsTurning = Settings.IsThreeD && Settings.IsRotating;
            double Azimuth = Settings.IsThreeD ? Settings.CameraDirectionDeg : PLAN_VIEW_DIRECTION_DEG;
            if (IsTurning)
                Azimuth += Settings.RotationDegPerSecond * Seconds;

            double Turn = double.DegreesToRadians(Azimuth);
            double Pitch = double.DegreesToRadians(Settings.IsThreeD
                ? Math.Clamp(Settings.CameraHeightDeg, HaulAnimationSettings.MIN_CAMERA_HEIGHT_DEG, HaulAnimationSettings.MAX_CAMERA_HEIGHT_DEG)
                : HaulAnimationSettings.MAX_CAMERA_HEIGHT_DEG);
            double SinPitch = Math.Sin(Pitch);
            double CosPitch = Math.Cos(Pitch);
            _ViewTurn = Turn;
            _ViewTilt = SinPitch;

            // The camera looks from its direction towards the center.
            double AheadEast = -Math.Sin(Turn);
            double AheadNorth = -Math.Cos(Turn);
            double RightEast = AheadNorth;
            double RightNorth = -AheadEast;

            // The plan view of the haul map is not lit, so its colors match the haul map.
            _IsLit = Settings.IsThreeD || Settings.UseAtlasColors;
            double ShadeScale = _IsLit ? ResolveHeightScale(Settings.HeightExaggeration) : 0.0;
            double HeightScale = Settings.IsThreeD ? ShadeScale : 0.0;
            double ColorRange = Math.Max(MIN_RELIEF_M, _Ground.HighGroundM - _Ground.LowGroundM);
            double MiddleHeight = (_Ground.MinHeightM + _Ground.MaxHeightM) / 2.0;
            double HalfRelief = (_Ground.MaxHeightM - _Ground.MinHeightM) / 2.0 * HeightScale;

            double Across = _Ground.CellM;
            double Along = _Ground.CellM;
            foreach ((double East, double North) in _Ground.Outline)
            {
                // A rotating view keeps one scale, so it must fit whichever way the field is turned.
                double Radius = Math.Sqrt((East * East) + (North * North));
                Across = Math.Max(Across, IsTurning ? Radius : Math.Abs((East * RightEast) + (North * RightNorth)));
                Along = Math.Max(Along, IsTurning ? Radius : Math.Abs((East * AheadEast) + (North * AheadNorth)));
            }

            // The block runs from the bottom of the solid ground to the highest point, and its middle goes in the middle of the frame.
            _EarthBottom = Settings.IsThreeD ? -HalfRelief - (_Ground.SizeM * Settings.BlockDepth) : 0.0;
            double BlockMiddle = (HalfRelief + _EarthBottom) / 2.0;
            double HalfBlock = (HalfRelief - _EarthBottom) / 2.0;
            double Scale = FILL_SHARE / 2.0 * Math.Min(
                _SampleWidth / Across,
                _SampleHeight / ((Along * SinPitch) + (HalfBlock * CosPitch)));
            _SamplesPerUp = CosPitch * Scale;
            _PixelsPerMeter = Scale / SAMPLES;
            _GroundToFrame = new SKMatrix(
                (float)(RightEast * _PixelsPerMeter),
                (float)(RightNorth * _PixelsPerMeter),
                _SampleWidth / 2f / SAMPLES,
                (float)(-AheadEast * SinPitch * _PixelsPerMeter),
                (float)(-AheadNorth * SinPitch * _PixelsPerMeter),
                (float)((_SampleHeight / 2.0 / SAMPLES) - ((_EarthBottom - BlockMiddle) * CosPitch * _PixelsPerMeter)),
                0f,
                0f,
                1f);
            _DepthPerUp = SinPitch;
            int Stride = Math.Max(1, (int)(1.0 / (Scale * _Ground.CellM)));

            double LightTurn = double.DegreesToRadians(Settings.LightDirectionDeg);
            double LightHeight = double.DegreesToRadians(Settings.LightHeightDeg);
            double LightEast = Math.Sin(LightTurn) * Math.Cos(LightHeight);
            double LightNorth = Math.Cos(LightTurn) * Math.Cos(LightHeight);
            double LightUp = Math.Sin(LightHeight);
            double Strength = DIRECT_LIGHT * Settings.LightIntensity;
            _LightFrom = (LightEast, LightNorth);
            _LightStrength = Strength;
            _FlatLight = (float)(LightUp * Strength);

            int Width = _Ground.Width;
            for (int Row = 0; Row < _Ground.Height; Row += Stride)
            {
                double North = (Row - _Ground.CenterRow) * _Ground.CellM;
                for (int Col = 0; Col < Width; Col += Stride)
                {
                    int Cell = (Row * Width) + Col;
                    ref Vertex Point = ref _Vertices[Cell];
                    Point.Shown = _Ground.Shown[Cell];
                    if (!Point.Shown)
                        continue;

                    double East = (Col - _Ground.CenterCol) * _Ground.CellM;
                    // A haul can cut a little below the lowest elevation. It must not come out of the bottom of the block.
                    double Up = Math.Max(_EarthBottom, (Heights[Cell] - MiddleHeight) * HeightScale);
                    double Ahead = (East * AheadEast) + (North * AheadNorth);
                    Point.X = (float)((_SampleWidth / 2.0) + (((East * RightEast) + (North * RightNorth)) * Scale));
                    Point.Y = (float)((_SampleHeight / 2.0) - (((Ahead * SinPitch) + ((Up - BlockMiddle) * CosPitch)) * Scale));
                    Point.Depth = (float)((Up * SinPitch) - (Ahead * CosPitch));
                    Point.Up = (float)Up;
                    Point.ColorValue = Settings.UseAtlasColors
                        ? (float)((Heights[Cell] - _Ground.LowGroundM) / ColorRange)
                        : Heights[Cell] - _Ground.Target[Cell];
                    if (!_IsLit)
                        continue;

                    double SlopeEast = Slope(Heights, Cell, Col, Width, 1, Stride) * ShadeScale;
                    double SlopeNorth = Slope(Heights, Cell, Row, _Ground.Height, Width, Stride) * ShadeScale;
                    double Facing = (LightUp - (SlopeEast * LightEast) - (SlopeNorth * LightNorth)) /
                        Math.Sqrt(1.0 + (SlopeEast * SlopeEast) + (SlopeNorth * SlopeNorth));
                    Point.Light = (float)(Math.Max(0.0, Facing) * Strength);
                }
            }

            return Stride;
        }

        /// <summary>
        /// Gives the height scale of an exaggeration. Same rule as the 3D view, where 0 is true scale.
        /// </summary>
        /// <param name="Exaggeration">Height exaggeration.</param>
        /// <returns>Drawn meters per meter of height.</returns>
        private double ResolveHeightScale
            (
            double Exaggeration
            )
        {
            if (Exaggeration <= 0.0)
                return 1.0;

            return Exaggeration * RELIEF_SHARE * _Ground.SizeM / Math.Max(MIN_RELIEF_M, _Ground.MaxHeightM - _Ground.MinHeightM);
        }

        /// <summary>
        /// Measures the slope of the ground along a row or a column, from the drawn cells on each side.
        /// </summary>
        /// <param name="Heights">Ground heights in meters.</param>
        /// <param name="Cell">Cell index.</param>
        /// <param name="Place">Column or row of the cell.</param>
        /// <param name="Count">Number of columns or rows.</param>
        /// <param name="CellStep">Index distance to the next cell.</param>
        /// <param name="Stride">Cells between the vertices used.</param>
        /// <returns>Rise per meter.</returns>
        private double Slope
            (
            float[] Heights,
            int Cell,
            int Place,
            int Count,
            int CellStep,
            int Stride
            )
        {
            int Before = (Place >= Stride) && _Ground.Shown[Cell - (CellStep * Stride)] ? Stride : 0;
            int After = (Place + Stride < Count) && _Ground.Shown[Cell + (CellStep * Stride)] ? Stride : 0;
            return Before + After == 0
                ? 0.0
                : (Heights[Cell + (CellStep * After)] - Heights[Cell - (CellStep * Before)]) / ((Before + After) * _Ground.CellM);
        }

        /// <summary>
        /// Draws the ground between the cell centers.
        /// </summary>
        /// <param name="Stride">Cells between the vertices used.</param>
        private void DrawGround
            (
            int Stride
            )
        {
            int Width = _Ground.Width;
            for (int Row = 0; Row + Stride < _Ground.Height; Row += Stride)
            {
                for (int Col = 0; Col + Stride < Width; Col += Stride)
                {
                    int Cell = (Row * Width) + Col;
                    ref Vertex SouthWest = ref _Vertices[Cell];
                    ref Vertex SouthEast = ref _Vertices[Cell + Stride];
                    ref Vertex NorthWest = ref _Vertices[Cell + (Stride * Width)];
                    ref Vertex NorthEast = ref _Vertices[Cell + (Stride * Width) + Stride];

                    // With a corner missing, the other three still make one triangle.
                    if (SouthWest.Shown && NorthEast.Shown)
                    {
                        if (SouthEast.Shown)
                            DrawTriangle(SouthWest, SouthEast, NorthEast);
                        if (NorthWest.Shown)
                            DrawTriangle(SouthWest, NorthEast, NorthWest);
                    }
                    else if (SouthEast.Shown && NorthWest.Shown)
                    {
                        if (SouthWest.Shown)
                            DrawTriangle(SouthWest, SouthEast, NorthWest);
                        if (NorthEast.Shown)
                            DrawTriangle(SouthEast, NorthEast, NorthWest);
                    }
                }
            }
        }

        /// <summary>
        /// Draws solid ground below the field, as if it were cut out of the planet. Only its sides are drawn,
        /// because the camera is never low enough to see the bottom.
        /// </summary>
        /// <param name="Stride">Cells between the vertices used.</param>
        private void DrawEarth
            (
            int Stride
            )
        {
            _IsEarth = true;
            int Width = _Ground.Width;
            for (int Row = 0; Row < _Ground.Height; Row += Stride)
            {
                for (int Col = 0; Col < Width; Col += Stride)
                {
                    // A side of a square is an edge of the field when there is ground on one side of it only.
                    bool HasGround = CountCorners(Row, Col, Stride) >= SQUARE_CORNERS - 1;
                    bool HasGroundSouth = CountCorners(Row - Stride, Col, Stride) >= SQUARE_CORNERS - 1;
                    bool HasGroundWest = CountCorners(Row, Col - Stride, Stride) >= SQUARE_CORNERS - 1;
                    if ((HasGround != HasGroundSouth) && IsShown(Row, Col) && IsShown(Row, Col + Stride))
                        DrawEarthSide(Row, Col, Row, Col + Stride);
                    if ((HasGround != HasGroundWest) && IsShown(Row, Col) && IsShown(Row + Stride, Col))
                        DrawEarthSide(Row, Col, Row + Stride, Col);

                    // A square with a corner missing has its edge along the diagonal.
                    if (CountCorners(Row, Col, Stride) != SQUARE_CORNERS - 1)
                        continue;

                    if (IsShown(Row, Col) && IsShown(Row + Stride, Col + Stride))
                        DrawEarthSide(Row, Col, Row + Stride, Col + Stride);
                    else
                        DrawEarthSide(Row, Col + Stride, Row + Stride, Col);
                }
            }

            _IsEarth = false;
        }

        /// <summary>
        /// Counts the drawn corners of a square between four cell centers.
        /// </summary>
        /// <param name="Row">Row of its south side.</param>
        /// <param name="Col">Column of its west side.</param>
        /// <param name="Stride">Cells between the vertices used.</param>
        /// <returns>Number of drawn corners.</returns>
        private int CountCorners
            (
            int Row,
            int Col,
            int Stride
            )
        {
            return (IsShown(Row, Col) ? 1 : 0) +
                (IsShown(Row, Col + Stride) ? 1 : 0) +
                (IsShown(Row + Stride, Col) ? 1 : 0) +
                (IsShown(Row + Stride, Col + Stride) ? 1 : 0);
        }

        /// <summary>
        /// Tells whether a cell is drawn.
        /// </summary>
        /// <param name="Row">Row, which may be outside the grid.</param>
        /// <param name="Col">Column, which may be outside the grid.</param>
        /// <returns>True for a drawn cell.</returns>
        private bool IsShown
            (
            int Row,
            int Col
            )
        {
            return (Row >= 0) && (Col >= 0) && (Row < _Ground.Height) && (Col < _Ground.Width) && _Ground.Shown[(Row * _Ground.Width) + Col];
        }

        /// <summary>
        /// Draws the solid ground below one piece of the field edge.
        /// </summary>
        /// <param name="FirstRow">Row of the first cell.</param>
        /// <param name="FirstCol">Column of the first cell.</param>
        /// <param name="SecondRow">Row of the second cell.</param>
        /// <param name="SecondCol">Column of the second cell.</param>
        private void DrawEarthSide
            (
            int FirstRow,
            int FirstCol,
            int SecondRow,
            int SecondCol
            )
        {
            Vertex FirstTop = _Vertices[(FirstRow * _Ground.Width) + FirstCol];
            Vertex SecondTop = _Vertices[(SecondRow * _Ground.Width) + SecondCol];
            FirstTop.Light = EdgeLight(FirstRow, FirstCol);
            SecondTop.Light = EdgeLight(SecondRow, SecondCol);
            Vertex FirstBottom = DropToBottom(FirstTop);
            Vertex SecondBottom = DropToBottom(SecondTop);
            DrawTriangle(FirstTop, SecondTop, SecondBottom);
            DrawTriangle(FirstTop, SecondBottom, FirstBottom);
        }

        /// <summary>
        /// Moves a point straight down to the bottom of the solid ground.
        /// </summary>
        /// <param name="Top">Point on the ground.</param>
        /// <returns>The point below it.</returns>
        private Vertex DropToBottom
            (
            Vertex Top
            )
        {
            double Drop = Math.Max(0.0, Top.Up - _EarthBottom);
            Top.Y += (float)(Drop * _SamplesPerUp);
            Top.Depth -= (float)(Drop * _DepthPerUp);
            return Top;
        }

        /// <summary>
        /// Gives the light on the side of the solid ground. The side faces away from the drawn cells around it,
        /// which evens out the steps of an edge that does not follow the grid. The light is softer than on the
        /// ground, so that a side facing away from it still looks brown and not black.
        /// </summary>
        /// <param name="Row">Row of a cell on the edge.</param>
        /// <param name="Col">Column of a cell on the edge.</param>
        /// <returns>Direct light.</returns>
        private float EdgeLight
            (
            int Row,
            int Col
            )
        {
            double East = 0.0;
            double North = 0.0;
            for (int NorthStep = -EDGE_REACH; NorthStep <= EDGE_REACH; NorthStep++)
            {
                for (int EastStep = -EDGE_REACH; EastStep <= EDGE_REACH; EastStep++)
                {
                    if (!IsShown(Row + NorthStep, Col + EastStep))
                        continue;

                    East -= EastStep;
                    North -= NorthStep;
                }
            }

            double Length = Math.Sqrt((East * East) + (North * North));
            double Facing = Length == 0.0 ? 0.0 : ((East * _LightFrom.East) + (North * _LightFrom.North)) / Length;
            return (float)((1.0 + Facing) / 2.0 * _LightStrength);
        }

        /// <summary>
        /// Draws a triangle where it is nearer than what is there.
        /// </summary>
        /// <param name="A">First corner.</param>
        /// <param name="B">Second corner.</param>
        /// <param name="C">Third corner.</param>
        private void DrawTriangle
            (
            in Vertex A,
            in Vertex B,
            in Vertex C
            )
        {
            float Area = ((B.X - A.X) * (C.Y - A.Y)) - ((B.Y - A.Y) * (C.X - A.X));
            if (Math.Abs(Area) < MIN_TRIANGLE_AREA)
                return;

            int MinX = Math.Max(0, (int)MathF.Floor(Math.Min(A.X, Math.Min(B.X, C.X))));
            int MaxX = Math.Min(_SampleWidth - 1, (int)MathF.Ceiling(Math.Max(A.X, Math.Max(B.X, C.X))));
            int MinY = Math.Max(0, (int)MathF.Floor(Math.Min(A.Y, Math.Min(B.Y, C.Y))));
            int MaxY = Math.Min(_SampleHeight - 1, (int)MathF.Ceiling(Math.Max(A.Y, Math.Max(B.Y, C.Y))));

            // Shares of B and C at each sample. A has the rest.
            float StepBx = (C.Y - A.Y) / Area;
            float StepBy = -(C.X - A.X) / Area;
            float StepCx = -(B.Y - A.Y) / Area;
            float StepCy = (B.X - A.X) / Area;
            for (int Y = MinY; Y <= MaxY; Y++)
            {
                float ShareB = ((MinX - A.X) * StepBx) + ((Y - A.Y) * StepBy);
                float ShareC = ((MinX - A.X) * StepCx) + ((Y - A.Y) * StepCy);
                int Sample = (Y * _SampleWidth) + MinX;
                for (int X = MinX; X <= MaxX; X++, Sample++, ShareB += StepBx, ShareC += StepCx)
                {
                    float ShareA = 1f - ShareB - ShareC;
                    if ((ShareA < 0f) || (ShareB < 0f) || (ShareC < 0f))
                        continue;

                    float Depth = (ShareA * A.Depth) + (ShareB * B.Depth) + (ShareC * C.Depth);
                    if (Depth <= _Depths[Sample])
                        continue;

                    _Depths[Sample] = Depth;
                    _Colors[Sample] = Shade(
                        (ShareA * A.ColorValue) + (ShareB * B.ColorValue) + (ShareC * C.ColorValue),
                        (ShareA * A.Light) + (ShareB * B.Light) + (ShareC * C.Light));
                }
            }
        }

        /// <summary>
        /// Gives the color of the ground, in the colors of the haul map or an atlas, or of the solid ground below it.
        /// </summary>
        /// <param name="ColorValue">Height above the design in meters, or place in the height range for atlas colors.</param>
        /// <param name="Light">Direct light on the ground.</param>
        /// <returns>Packed solid color.</returns>
        private uint Shade
            (
            float ColorValue,
            float Light
            )
        {
            SKColor Color = _IsEarth ? EarthColor
                : _IsAtlas ? AtlasColorRamp.ColorAt(ColorValue)
                : HaulMapRenderer.CutFillColor(ColorValue);
            if (!_IsLit)
                return (uint)Color;

            uint Red = (uint)Math.Min(CHANNEL_MAX, Color.Red * (SHADE_LIGHT + (Light * _LightColor.Red)));
            uint Green = (uint)Math.Min(CHANNEL_MAX, Color.Green * (SHADE_LIGHT + (Light * _LightColor.Green)));
            uint Blue = (uint)Math.Min(CHANNEL_MAX, Color.Blue * (SHADE_LIGHT + (Light * _LightColor.Blue)));
            return SOLID | (Red << RED_SHIFT) | (Green << GREEN_SHIFT) | Blue;
        }

        /// <summary>
        /// Draws the satellite imagery that lies under the block. The camera is always above it, so the block hides it wherever they meet.
        /// </summary>
        /// <param name="Shown">Satellite imagery.</param>
        /// <param name="Settings">Animation settings.</param>
        /// <param name="Width">Frame width in pixels.</param>
        /// <param name="Height">Frame height in pixels.</param>
        /// <returns>The background with the imagery. The caller disposes it.</returns>
        private SKBitmap DrawLand
            (
            HaulAnimationImagery Shown,
            HaulAnimationSettings Settings,
            int Width,
            int Height
            )
        {
            SKBitmap Land = new SKBitmap(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using SKCanvas Canvas = new SKCanvas(Land);
            Canvas.Clear(Settings.IsTransparent ? SKColors.Transparent : Settings.BackgroundColor);

            // The plan view has no light settings, so its photo stays as it is.
            (float Red, float Green, float Blue) Light = Settings.IsThreeD
                ? (SHADE_LIGHT + (_FlatLight * _LightColor.Red), SHADE_LIGHT + (_FlatLight * _LightColor.Green), SHADE_LIGHT + (_FlatLight * _LightColor.Blue))
                : (1f, 1f, 1f);
            Shown.Draw(Canvas, _GroundToFrame, 1.0 / _PixelsPerMeter, _ViewTilt, Light);
            return Land;
        }

        /// <summary>
        /// Names the owners of the imagery in the bottom right corner, as their terms ask.
        /// </summary>
        /// <param name="Frame">Frame to draw on.</param>
        private static void DrawCredit
            (
            SKBitmap Frame
            )
        {
            float Size = Frame.Height * CREDIT_SHARE;
            using SKCanvas Canvas = new SKCanvas(Frame);
            using SKFont Font = new SKFont(LabelTypeface, Size) { Subpixel = true };
            using SKPaint Paint = new SKPaint { Color = LabelPanelColor, IsAntialias = true };
            float Width = Font.MeasureText(CutSheetAerial.CREDIT);
            Canvas.DrawRect(Frame.Width - Width - (Size * 1.2f), Frame.Height - (Size * 1.5f), Width + (Size * 1.2f), Size * 1.5f, Paint);
            Paint.Color = SKColors.White;
            Canvas.DrawText(CutSheetAerial.CREDIT, Frame.Width - (Size * 0.6f), Frame.Height - (Size * 0.45f), SKTextAlign.Right, Font, Paint);
        }

        /// <summary>
        /// Averages the samples into pixels, over the background.
        /// </summary>
        /// <param name="Frame">Frame that receives the pixels.</param>
        /// <param name="Settings">Animation settings.</param>
        /// <param name="Land">Background with satellite imagery, or null for the plain one.</param>
        private unsafe void Resolve
            (
            SKBitmap Frame,
            HaulAnimationSettings Settings,
            SKBitmap? Land
            )
        {
            uint* LandPixels = Land == null ? null : (uint*)Land.GetPixels();
            uint Empty = Settings.IsTransparent ? 0u : (uint)Settings.BackgroundColor.WithAlpha(byte.MaxValue);
            uint* Pixels = (uint*)Frame.GetPixels();
            for (int Y = 0; Y < Frame.Height; Y++)
            {
                uint* Line = Pixels + ((long)Y * (Frame.RowBytes / sizeof(uint)));
                for (int X = 0; X < Frame.Width; X++)
                {
                    if (LandPixels != null)
                        Empty = LandPixels[(Y * Frame.Width) + X];

                    int First = (Y * SAMPLES * _SampleWidth) + (X * SAMPLES);
                    uint Alpha = 0;
                    uint Red = 0;
                    uint Green = 0;
                    uint Blue = 0;
                    for (int Sample = 0; Sample < SAMPLES_PER_PIXEL; Sample++)
                    {
                        uint Color = _Colors[First + (Sample / SAMPLES * _SampleWidth) + (Sample % SAMPLES)];
                        if (Color == 0)
                            Color = Empty;
                        Alpha += Color >> ALPHA_SHIFT;
                        Red += (Color >> RED_SHIFT) & CHANNEL_MASK;
                        Green += (Color >> GREEN_SHIFT) & CHANNEL_MASK;
                        Blue += Color & CHANNEL_MASK;
                    }

                    Line[X] = ((Alpha / SAMPLES_PER_PIXEL) << ALPHA_SHIFT) |
                        ((Red / SAMPLES_PER_PIXEL) << RED_SHIFT) |
                        ((Green / SAMPLES_PER_PIXEL) << GREEN_SHIFT) |
                        (Blue / SAMPLES_PER_PIXEL);
                }
            }
        }

        /// <summary>
        /// Draws the haul number, the time and the volume in the bottom left corner.
        /// </summary>
        /// <param name="Frame">Frame to draw on.</param>
        /// <param name="Settings">Animation settings.</param>
        /// <param name="Step">Step, from 0.</param>
        private void DrawLabels
            (
            SKBitmap Frame,
            HaulAnimationSettings Settings,
            int Step
            )
        {
            List<string> Lines = LabelLines(Settings, Step);
            if (Lines.Count == 0)
                return;

            float Size = Frame.Height * TEXT_SHARE;
            float Padding = Size * TEXT_PADDING;
            using SKCanvas Canvas = new SKCanvas(Frame);
            using SKFont Font = new SKFont(LabelTypeface, Size) { Subpixel = true };
            using SKPaint Paint = new SKPaint { Color = LabelPanelColor, IsAntialias = true };

            // The panel is as wide as its longest text, so it does not change size as the numbers grow.
            float TextWidth = Lines.Concat(LabelLines(Settings, _Timeline.LastStep(Settings.OmitLandplane))).Concat(LabelLines(Settings, _Timeline.LastHaulStep))
                .Max(Line => Font.MeasureText(Line));
            float PanelHeight = (Lines.Count * Size * LINE_SPACING) + Padding;
            float Top = Frame.Height - Size - PanelHeight;
            Canvas.DrawRoundRect(new SKRect(Size, Top, Size + TextWidth + (Padding * 2f), Top + PanelHeight), Padding, Padding, Paint);

            Paint.Color = SKColors.White;
            for (int Line = 0; Line < Lines.Count; Line++)
                Canvas.DrawText(Lines[Line], Size + Padding, Top + (Padding / 2f) + (((Line * LINE_SPACING) + 1f) * Size), SKTextAlign.Left, Font, Paint);
        }

        /// <summary>
        /// Lists the labels switched on.
        /// </summary>
        /// <param name="Settings">Animation settings.</param>
        /// <param name="Step">Step, from 0.</param>
        /// <returns>Label texts, top to bottom.</returns>
        private List<string> LabelLines
            (
            HaulAnimationSettings Settings,
            int Step
            )
        {
            List<string> Lines = new List<string>();
            if (Settings.ShowHaulNumber)
                Lines.Add(_Timeline.HaulLabel(Step));
            if (Settings.ShowTime && _Timeline.HasTime)
                Lines.Add(_Timeline.TimeLabel(Step));
            if (Settings.ShowCut && _Timeline.HasTime)
                Lines.Add(_Timeline.CutLabel(Step));
            return Lines;
        }

        /// <summary>
        /// Draws the north arrow in the bottom right corner. It lies flat like the field, so it turns with the camera.
        /// </summary>
        /// <param name="Frame">Frame to draw on.</param>
        private void DrawNorthArrow
            (
            SKBitmap Frame
            )
        {
            float Radius = Frame.Height * ARROW_PANEL_SHARE;
            float Margin = Frame.Height * TEXT_SHARE;
            SKPoint Center = new SKPoint(Frame.Width - Margin - Radius, Frame.Height - Margin - Radius);
            double Tilt = Math.Max(MIN_ARROW_TILT, _ViewTilt);

            // Places a point given towards north and east, in parts of the panel radius.
            SKPoint Place(double North, double East)
            {
                double Right = (North * Math.Sin(_ViewTurn)) - (East * Math.Cos(_ViewTurn));
                double Ahead = (-North * Math.Cos(_ViewTurn)) - (East * Math.Sin(_ViewTurn));
                return new SKPoint(Center.X + (float)(Right * Radius), Center.Y - (float)(Ahead * Tilt * Radius));
            }

            using SKCanvas Canvas = new SKCanvas(Frame);
            using SKPaint Paint = new SKPaint { Color = LabelPanelColor, IsAntialias = true };
            Canvas.DrawCircle(Center, Radius, Paint);

            SKPoint Tip = Place(ARROW_TIP, 0.0);
            SKPoint Notch = Place(-0.38, 0.0);
            foreach ((double Side, SKColor Color) in new[] { (-0.3, SKColors.White), (0.3, ArrowShadeColor) })
            {
                using SKPathBuilder Half = new SKPathBuilder();
                Half.MoveTo(Tip);
                Half.LineTo(Place(-0.6, Side));
                Half.LineTo(Notch);
                Half.Close();
                using SKPath Shape = Half.Detach();
                Paint.Color = Color;
                Canvas.DrawPath(Shape, Paint);
            }

            // The letter stands upright just beyond the tip.
            SKPoint Out = Tip - Center;
            float Reach = 1f + (ARROW_LETTER_GAP * Radius / Out.Length);
            float LetterSize = Radius * ARROW_LETTER_SIZE;
            using SKFont Font = new SKFont(LabelTypeface, LetterSize) { Embolden = true };
            Paint.Color = SKColors.White;
            Canvas.DrawText(
                "N",
                Center.X + (Out.X * Reach),
                Center.Y + (Out.Y * Reach) + (LetterSize * CAPITAL_SHARE / 2f),
                SKTextAlign.Center,
                Font,
                Paint);
        }
    }
}
