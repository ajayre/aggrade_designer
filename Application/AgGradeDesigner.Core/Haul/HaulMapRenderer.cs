using System.Runtime.InteropServices;

using SkiaSharp;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Draws the cut and fill still to do as a map picture.
    /// </summary>
    internal static class HaulMapRenderer
    {
        private static readonly SKColor Violet = new SKColor(0x80, 0x00, 0x80);
        private static readonly SKColor Indigo = new SKColor(0x9A, 0x31, 0xFF);
        private static readonly SKColor Blue = new SKColor(0x00, 0x66, 0xFF);
        private static readonly SKColor Cyan = new SKColor(0x36, 0xF5, 0xF5);
        private static readonly SKColor Green = new SKColor(0x00, 0xCD, 0x00);
        private static readonly SKColor Yellow = new SKColor(0xFF, 0xFF, 0x00);
        private static readonly SKColor Orange = new SKColor(0xFF, 0x80, 0x00);
        private static readonly SKColor Red = new SKColor(0xFF, 0x00, 0x00);
        private static readonly SKColor DarkRed = new SKColor(0xB4, 0x00, 0x00);

        /// <summary>
        /// Draws the grid with north at the top.
        /// </summary>
        /// <param name="Grid">Ground to draw.</param>
        /// <param name="PixelsPerBin">Picture pixels along one cell.</param>
        /// <returns>PNG bytes. Cells outside the field are clear.</returns>
        public static byte[] RenderPng
            (
            HaulGrid Grid,
            int PixelsPerBin
            )
        {
            using SKBitmap Cells = new SKBitmap(Grid.Width, Grid.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
            byte[] Pixels = new byte[Cells.RowBytes * Grid.Height];
            for (int Row = 0; Row < Grid.Height; Row++)
            {
                int Line = (Grid.Height - 1 - Row) * Cells.RowBytes;
                for (int Col = 0; Col < Grid.Width; Col++)
                {
                    if (!Grid.Valid[Row, Col])
                        continue;

                    SKColor Color = CutFillColor(Grid.Existing[Row, Col] - Grid.Target[Row, Col]);
                    int At = Line + (Col * 4);
                    Pixels[At] = Color.Red;
                    Pixels[At + 1] = Color.Green;
                    Pixels[At + 2] = Color.Blue;
                    Pixels[At + 3] = Color.Alpha;
                }
            }

            Marshal.Copy(Pixels, 0, Cells.GetPixels(), Pixels.Length);
            int Scale = Math.Max(1, PixelsPerBin);
            using SKBitmap Map = new SKBitmap(Grid.Width * Scale, Grid.Height * Scale, SKColorType.Rgba8888, SKAlphaType.Premul);
            Cells.ScalePixels(Map, new SKSamplingOptions(SKFilterMode.Nearest));
            using SKImage Image = SKImage.FromBitmap(Map);
            using SKData Data = Image.Encode(SKEncodedImageFormat.Png, 100);
            return Data.ToArray();
        }

        /// <summary>
        /// Colour for one height difference, in the same bands as the map legend.
        /// </summary>
        /// <param name="CutM">Ground above the finished height in metres. Negative needs fill.</param>
        /// <returns>Band colour.</returns>
        internal static SKColor CutFillColor
            (
            double CutM
            )
        {
            if (CutM < -0.80) return Violet;
            if (CutM < -0.50) return Indigo;
            if (CutM < -0.05) return Blue;
            if (CutM < -0.01) return Cyan;
            if (CutM <= 0.01) return Green;
            if (CutM <= 0.05) return Yellow;
            if (CutM <= 0.50) return Orange;
            if (CutM <= 0.80) return Red;
            return DarkRed;
        }
    }
}
