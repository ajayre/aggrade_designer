using SkiaSharp;

namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// Draws a field's elevations as a colored picture that the map lays over the imagery.
    /// Blue is low and red is high.
    /// </summary>
    static public class LidarReliefRenderer
    {
        /// <summary>Largest picture dimension in pixels. More detail than this is not visible on screen.</summary>
        private const int MAX_PICTURE_PIXELS = 900;

        /// <summary>PNG ignores quality, but the encoder requires a value.</summary>
        private const int PNG_QUALITY = 100;

        /// <summary>Colors from the lowest ground to the highest, evenly spaced. The page's legend uses the same ones.</summary>
        static private readonly SKColor[] ColorRamp = new SKColor[]
        {
            new SKColor(49, 54, 149),
            new SKColor(116, 173, 209),
            new SKColor(224, 243, 219),
            new SKColor(254, 224, 144),
            new SKColor(244, 109, 67),
            new SKColor(165, 0, 38)
        };

        /// <summary>
        /// Draws the field. Everything outside the outline is transparent.
        /// </summary>
        /// <param name="Boundary">Field outline</param>
        /// <param name="Grid">Elevations covering the field</param>
        /// <param name="Analysis">Supplies the elevations at each end of the color scale</param>
        /// <returns>PNG file content covering exactly the area of the grid</returns>
        static public byte[] DrawPng
            (
            FieldBoundary Boundary,
            ElevationGrid Grid,
            FieldAnalysis Analysis
            )
        {
            double Scale = Math.Max(1.0, (double)Math.Max(Grid.Width, Grid.Height) / MAX_PICTURE_PIXELS);
            int Width = (int)(Grid.Width / Scale);
            int Height = (int)(Grid.Height / Scale);

            SKColor[] Pixels = new SKColor[Width * Height];
            for (int Row = 0; Row < Height; Row++)
            {
                for (int Column = 0; Column < Width; Column++)
                {
                    int GridColumn = (int)(Column * Scale);
                    int GridRow = (int)(Row * Scale);
                    if (!Boundary.Contains(Boundary.Projection.ToPlane(Grid.GetPixelCenter(GridColumn, GridRow)))) continue;

                    double ElevationFt = Grid.GetPixel(GridColumn, GridRow) / LidarUnits.METERS_PER_FOOT;
                    if (double.IsNaN(ElevationFt)) continue;
                    Pixels[(Row * Width) + Column] = PickColor((ElevationFt - Analysis.LowFt) / Analysis.ReliefFt);
                }
            }

            using SKBitmap Picture = new SKBitmap(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
            Picture.Pixels = Pixels;
            using SKData Encoded = Picture.Encode(SKEncodedImageFormat.Png, PNG_QUALITY);
            return Encoded.ToArray();
        }

        /// <summary>
        /// Picks a color from the ramp
        /// </summary>
        /// <param name="Fraction">0 for the lowest ground, 1 for the highest</param>
        /// <returns>Blended color</returns>
        static private SKColor PickColor
            (
            double Fraction
            )
        {
            // A perfectly flat field divides zero by zero, so it is drawn in the lowest color.
            double Position = (double.IsNaN(Fraction) ? 0 : Math.Clamp(Fraction, 0, 1)) * (ColorRamp.Length - 1);
            int Lower = Math.Min((int)Position, ColorRamp.Length - 2);
            double Blend = Position - Lower;
            SKColor From = ColorRamp[Lower];
            SKColor To = ColorRamp[Lower + 1];
            return new SKColor(
                (byte)(From.Red + (Blend * (To.Red - From.Red))),
                (byte)(From.Green + (Blend * (To.Green - From.Green))),
                (byte)(From.Blue + (Blend * (To.Blue - From.Blue))));
        }
    }
}
