using SkiaSharp;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// Font and logo files from the application. Any that are missing fall back to the system font or are left out.
    /// </summary>
    public sealed class CutSheetAssets
    {
        /// <summary>Regular font file.</summary>
        public byte[]? RegularFont { get; init; }

        /// <summary>Semibold font file.</summary>
        public byte[]? SemiBoldFont { get; init; }

        /// <summary>Bold font file.</summary>
        public byte[]? BoldFont { get; init; }

        /// <summary>Logo as a PNG.</summary>
        public byte[]? LogoPng { get; init; }
    }

    /// <summary>
    /// Weight of cut sheet text.
    /// </summary>
    public enum CutSheetWeight
    {
        /// <summary>Body text.</summary>
        Regular,

        /// <summary>Labels.</summary>
        SemiBold,

        /// <summary>Titles and figures.</summary>
        Bold
    }

    /// <summary>
    /// The cut sheet's colours and type.
    /// </summary>
    public sealed class CutSheetInk : IDisposable
    {
        /// <summary>System font used when the application's font is missing.</summary>
        private const string FALLBACK_FONT = "Segoe UI";

        /// <summary>White edge around text on a map, as a share of the text size.</summary>
        private const float HALO_SHARE = 0.32f;

        /// <summary>Main text.</summary>
        static public readonly SKColor Text = new SKColor(0xFF1C211C);

        /// <summary>Secondary text.</summary>
        static public readonly SKColor Muted = new SKColor(0xFF5E665E);

        /// <summary>Thin rules.</summary>
        static public readonly SKColor Rule = new SKColor(0xFFDCE0DA);

        /// <summary>Panel background.</summary>
        static public readonly SKColor Panel = new SKColor(0xFFF5F7F3);

        /// <summary>Green of the logo.</summary>
        static public readonly SKColor Green = new SKColor(0xFF377D2B);

        /// <summary>Tan of the logo.</summary>
        static public readonly SKColor Tan = new SKColor(0xFFBF8A38);

        /// <summary>Text that says cut.</summary>
        static public readonly SKColor Cut = new SKColor(0xFFA32420);

        /// <summary>Text that says fill.</summary>
        static public readonly SKColor Fill = new SKColor(0xFF1757AC);

        private readonly SKTypeface[] _Faces;

        /// <summary>
        /// Loads the fonts.
        /// </summary>
        /// <param name="Assets">Font files.</param>
        public CutSheetInk
            (
            CutSheetAssets Assets
            )
        {
            _Faces = new[]
            {
                Load(Assets.RegularFont, SKFontStyleWeight.Normal),
                Load(Assets.SemiBoldFont, SKFontStyleWeight.SemiBold),
                Load(Assets.BoldFont, SKFontStyleWeight.Bold)
            };
        }

        /// <summary>
        /// Loads one font.
        /// </summary>
        /// <param name="File">Font file, or null.</param>
        /// <param name="Weight">Weight to ask the system for when there is no file.</param>
        /// <returns>Font.</returns>
        static private SKTypeface Load
            (
            byte[]? File,
            SKFontStyleWeight Weight
            )
        {
            SKTypeface? Face = File == null ? null : SKTypeface.FromData(SKData.CreateCopy(File));
            return Face
                ?? SKTypeface.FromFamilyName(FALLBACK_FONT, Weight, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
                ?? SKTypeface.Default;
        }

        /// <summary>
        /// Creates a font.
        /// </summary>
        /// <param name="Weight">Weight.</param>
        /// <param name="Size">Size in points.</param>
        /// <returns>Font. The caller disposes it.</returns>
        private SKFont CreateFont
            (
            CutSheetWeight Weight,
            float Size
            )
        {
            return new SKFont(_Faces[(int)Weight], Size) { Subpixel = true, Hinting = SKFontHinting.None };
        }

        /// <summary>
        /// Measures text.
        /// </summary>
        /// <param name="Value">Text.</param>
        /// <param name="Weight">Weight.</param>
        /// <param name="Size">Size in points.</param>
        /// <returns>Width in points.</returns>
        public float Measure
            (
            string Value,
            CutSheetWeight Weight,
            float Size
            )
        {
            using SKFont Font = CreateFont(Weight, Size);
            return Font.MeasureText(Value);
        }

        /// <summary>
        /// Draws a line of text.
        /// </summary>
        /// <param name="Canvas">Page.</param>
        /// <param name="Value">Text.</param>
        /// <param name="X">Left, middle or right of the text.</param>
        /// <param name="Y">Baseline.</param>
        /// <param name="Weight">Weight.</param>
        /// <param name="Size">Size in points.</param>
        /// <param name="Color">Colour.</param>
        /// <param name="Align">Which part of the text X is.</param>
        /// <param name="Halo">Whether to draw a white edge, for text on a map.</param>
        public void Draw
            (
            SKCanvas Canvas,
            string Value,
            float X,
            float Y,
            CutSheetWeight Weight,
            float Size,
            SKColor Color,
            SKTextAlign Align = SKTextAlign.Left,
            bool Halo = false
            )
        {
            using SKFont Font = CreateFont(Weight, Size);
            if (Halo)
            {
                using SKPaint Edge = new SKPaint
                {
                    Color = SKColors.White,
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = Size * HALO_SHARE,
                    StrokeJoin = SKStrokeJoin.Round
                };
                Canvas.DrawText(Value, X, Y, Align, Font, Edge);
            }

            using SKPaint Paint = new SKPaint { Color = Color, IsAntialias = true };
            Canvas.DrawText(Value, X, Y, Align, Font, Paint);
        }

        /// <summary>
        /// Shortens text that is too wide.
        /// </summary>
        /// <param name="Value">Text.</param>
        /// <param name="Weight">Weight.</param>
        /// <param name="Size">Size in points.</param>
        /// <param name="Width">Room in points.</param>
        /// <returns>The text, or its start and an ellipsis.</returns>
        public string Shorten
            (
            string Value,
            CutSheetWeight Weight,
            float Size,
            float Width
            )
        {
            if (Measure(Value, Weight, Size) <= Width)
                return Value;

            int Length = Value.Length - 1;
            while (Length > 0 && Measure(Value.Substring(0, Length).TrimEnd() + "…", Weight, Size) > Width)
                Length--;
            return Value.Substring(0, Length).TrimEnd() + "…";
        }

        /// <summary>
        /// Breaks text into lines.
        /// </summary>
        /// <param name="Value">Text.</param>
        /// <param name="Weight">Weight.</param>
        /// <param name="Size">Size in points.</param>
        /// <param name="Width">Room in points.</param>
        /// <returns>Lines.</returns>
        public List<string> Wrap
            (
            string Value,
            CutSheetWeight Weight,
            float Size,
            float Width
            )
        {
            List<string> Lines = new List<string>();
            string Line = string.Empty;
            foreach (string Word in Value.Split(' '))
            {
                string Longer = Line.Length == 0 ? Word : Line + " " + Word;
                if (Line.Length > 0 && Measure(Longer, Weight, Size) > Width)
                {
                    Lines.Add(Line);
                    Longer = Word;
                }

                Line = Longer;
            }

            Lines.Add(Line);
            return Lines;
        }

        /// <summary>
        /// Creates a line paint.
        /// </summary>
        /// <param name="Color">Colour.</param>
        /// <param name="Width">Width in points.</param>
        /// <returns>Paint. The caller disposes it.</returns>
        static public SKPaint Stroke
            (
            SKColor Color,
            float Width
            )
        {
            return new SKPaint
            {
                Color = Color,
                StrokeWidth = Width,
                Style = SKPaintStyle.Stroke,
                IsAntialias = true,
                StrokeCap = SKStrokeCap.Round,
                StrokeJoin = SKStrokeJoin.Round
            };
        }

        /// <summary>
        /// Creates a fill paint.
        /// </summary>
        /// <param name="Color">Colour.</param>
        /// <returns>Paint. The caller disposes it.</returns>
        static public SKPaint Solid
            (
            SKColor Color
            )
        {
            return new SKPaint { Color = Color, Style = SKPaintStyle.Fill, IsAntialias = true };
        }

        /// <summary>
        /// Releases the fonts.
        /// </summary>
        public void Dispose
            (
            )
        {
            foreach (SKTypeface Face in _Faces)
            {
                if (!ReferenceEquals(Face, SKTypeface.Default))
                    Face.Dispose();
            }
        }
    }
}
