using System.Drawing.Imaging;

using TestFieldGenerator.Core;

namespace TestFieldGenerator
{
    /// <summary>
    /// Draws a field's elevations as a colored picture that the map lays over the imagery.
    /// Blue is low and red is high.
    /// </summary>
    static internal class ReliefRenderer
    {
        /// <summary>Largest picture dimension in pixels. More detail than this is not visible on screen.</summary>
        private const int MAX_PICTURE_PIXELS = 900;

        /// <summary>Colors from the lowest ground to the highest, evenly spaced.</summary>
        static private readonly Color[] ColorRamp = new Color[]
        {
            Color.FromArgb(49, 54, 149),
            Color.FromArgb(116, 173, 209),
            Color.FromArgb(224, 243, 219),
            Color.FromArgb(254, 224, 144),
            Color.FromArgb(244, 109, 67),
            Color.FromArgb(165, 0, 38)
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

            using Bitmap Picture = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            int[] Pixels = new int[Width * Height];
            for (int Row = 0; Row < Height; Row++)
            {
                for (int Column = 0; Column < Width; Column++)
                {
                    int GridColumn = (int)(Column * Scale);
                    int GridRow = (int)(Row * Scale);
                    if (!Boundary.Contains(Boundary.Projection.ToPlane(Grid.GetPixelCenter(GridColumn, GridRow)))) continue;

                    double ElevationFt = Grid.GetPixel(GridColumn, GridRow) / Units.METERS_PER_FOOT;
                    if (double.IsNaN(ElevationFt)) continue;
                    Pixels[(Row * Width) + Column] = PickColor((ElevationFt - Analysis.LowFt) / Analysis.ReliefFt).ToArgb();
                }
            }

            BitmapData Locked = Picture.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            System.Runtime.InteropServices.Marshal.Copy(Pixels, 0, Locked.Scan0, Pixels.Length);
            Picture.UnlockBits(Locked);

            using MemoryStream Output = new MemoryStream();
            Picture.Save(Output, ImageFormat.Png);
            return Output.ToArray();
        }

        /// <summary>
        /// Picks a color from the ramp
        /// </summary>
        /// <param name="Fraction">0 for the lowest ground, 1 for the highest</param>
        /// <returns>Blended color</returns>
        static private Color PickColor
            (
            double Fraction
            )
        {
            // A perfectly flat field divides zero by zero, so it is drawn in the lowest color.
            double Position = (double.IsNaN(Fraction) ? 0 : Math.Clamp(Fraction, 0, 1)) * (ColorRamp.Length - 1);
            int Lower = Math.Min((int)Position, ColorRamp.Length - 2);
            double Blend = Position - Lower;
            Color From = ColorRamp[Lower];
            Color To = ColorRamp[Lower + 1];
            return Color.FromArgb(
                (int)(From.R + (Blend * (To.R - From.R))),
                (int)(From.G + (Blend * (To.G - From.G))),
                (int)(From.B + (Blend * (To.B - From.B))));
        }
    }
}
