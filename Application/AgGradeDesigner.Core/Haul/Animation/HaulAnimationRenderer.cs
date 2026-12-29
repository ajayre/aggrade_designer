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

        /// <summary>Label panel color. Dark and part see-through, so the text reads on any background.</summary>
        private static readonly SKColor LabelPanelColor = new SKColor(0, 0, 0, 150);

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

        /// <summary>One cell center as it appears on the frame.</summary>
        private struct Vertex
        {
            /// <summary>Position across, in samples.</summary>
            public float X;

            /// <summary>Position down, in samples.</summary>
            public float Y;

            /// <summary>Nearness to the camera, in meters.</summary>
            public float Depth;

            /// <summary>Direct light on the ground.</summary>
            public float Light;

            /// <summary>Height above the design, in meters.</summary>
            public float Cut;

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

            SKBitmap Frame = new SKBitmap(Width, Height, SKColorType.Bgra8888, Settings.IsTransparent ? SKAlphaType.Premul : SKAlphaType.Opaque);
            Resolve(Frame, Settings);
            DrawLabels(Frame, Settings, Step);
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

            // The camera looks from its direction towards the center.
            double AheadEast = -Math.Sin(Turn);
            double AheadNorth = -Math.Cos(Turn);
            double RightEast = AheadNorth;
            double RightNorth = -AheadEast;

            double HeightScale = Settings.IsThreeD ? ResolveHeightScale(Settings.HeightExaggeration) : 0.0;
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

            double Scale = FILL_SHARE / 2.0 * Math.Min(
                _SampleWidth / Across,
                _SampleHeight / ((Along * SinPitch) + (HalfRelief * CosPitch)));
            int Stride = Math.Max(1, (int)(1.0 / (Scale * _Ground.CellM)));

            double LightTurn = double.DegreesToRadians(Settings.LightDirectionDeg);
            double LightHeight = double.DegreesToRadians(Settings.LightHeightDeg);
            double LightEast = Math.Sin(LightTurn) * Math.Cos(LightHeight);
            double LightNorth = Math.Cos(LightTurn) * Math.Cos(LightHeight);
            double LightUp = Math.Sin(LightHeight);
            double Strength = DIRECT_LIGHT * Settings.LightIntensity;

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
                    double Up = (Heights[Cell] - MiddleHeight) * HeightScale;
                    double Ahead = (East * AheadEast) + (North * AheadNorth);
                    Point.X = (float)((_SampleWidth / 2.0) + (((East * RightEast) + (North * RightNorth)) * Scale));
                    Point.Y = (float)((_SampleHeight / 2.0) - (((Ahead * SinPitch) + (Up * CosPitch)) * Scale));
                    Point.Depth = (float)((Up * SinPitch) - (Ahead * CosPitch));
                    Point.Cut = Heights[Cell] - _Ground.Target[Cell];
                    if (!Settings.IsThreeD)
                        continue;

                    double SlopeEast = Slope(Heights, Cell, Col, Width, 1, Stride) * HeightScale;
                    double SlopeNorth = Slope(Heights, Cell, Row, _Ground.Height, Width, Stride) * HeightScale;
                    double Facing = (LightUp - (SlopeEast * LightEast) - (SlopeNorth * LightNorth)) /
                        Math.Sqrt(1.0 + (SlopeEast * SlopeEast) + (SlopeNorth * SlopeNorth));
                    Point.Light = (float)(Math.Max(0.0, Facing) * Strength);
                }
            }

            // The plan view is not lit, so its colors match the haul map.
            _IsLit = Settings.IsThreeD;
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

            double Size = Math.Max(
                _Ground.Outline.Max(Point => Math.Abs(Point.East)),
                _Ground.Outline.Max(Point => Math.Abs(Point.North))) * 2.0;
            return Exaggeration * RELIEF_SHARE * Size / Math.Max(MIN_RELIEF_M, _Ground.MaxHeightM - _Ground.MinHeightM);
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
                        (ShareA * A.Cut) + (ShareB * B.Cut) + (ShareC * C.Cut),
                        (ShareA * A.Light) + (ShareB * B.Light) + (ShareC * C.Light));
                }
            }
        }

        /// <summary>
        /// Gives the color of the ground, in the colors of the haul map.
        /// </summary>
        /// <param name="CutM">Height above the design, in meters.</param>
        /// <param name="Light">Direct light on the ground.</param>
        /// <returns>Packed solid color.</returns>
        private uint Shade
            (
            float CutM,
            float Light
            )
        {
            SKColor Color = HaulMapRenderer.CutFillColor(CutM);
            if (!_IsLit)
                return (uint)Color;

            uint Red = (uint)Math.Min(CHANNEL_MAX, Color.Red * (SHADE_LIGHT + (Light * _LightColor.Red)));
            uint Green = (uint)Math.Min(CHANNEL_MAX, Color.Green * (SHADE_LIGHT + (Light * _LightColor.Green)));
            uint Blue = (uint)Math.Min(CHANNEL_MAX, Color.Blue * (SHADE_LIGHT + (Light * _LightColor.Blue)));
            return SOLID | (Red << RED_SHIFT) | (Green << GREEN_SHIFT) | Blue;
        }

        /// <summary>
        /// Averages the samples into pixels, over the background.
        /// </summary>
        /// <param name="Frame">Frame that receives the pixels.</param>
        /// <param name="Settings">Animation settings.</param>
        private unsafe void Resolve
            (
            SKBitmap Frame,
            HaulAnimationSettings Settings
            )
        {
            uint Empty = Settings.IsTransparent ? 0u : (uint)Settings.BackgroundColor.WithAlpha(byte.MaxValue);
            uint* Pixels = (uint*)Frame.GetPixels();
            for (int Y = 0; Y < Frame.Height; Y++)
            {
                uint* Line = Pixels + ((long)Y * (Frame.RowBytes / sizeof(uint)));
                for (int X = 0; X < Frame.Width; X++)
                {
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
        /// Draws the haul number and the time in the bottom left corner.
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
            float TextWidth = Lines.Concat(LabelLines(Settings, _Timeline.LastStep)).Concat(LabelLines(Settings, _Timeline.LastHaulStep))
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
            return Lines;
        }
    }
}
