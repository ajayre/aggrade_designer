using SkiaSharp;

namespace AgGradeDesigner.Core.Haul.Animation
{
    /// <summary>
    /// Elevation colors like those of a relief map in an atlas: green for low ground, then yellow, then red-brown for high ground.
    /// </summary>
    internal static class AtlasColorRamp
    {
        /// <summary>Number of colors worked out in advance.</summary>
        private const int SHADES = 1024;

        /// <summary>Colors from the lowest ground to the highest, evenly spaced.</summary>
        private static readonly SKColor[] Stops =
        {
            new SKColor(14, 97, 1),
            new SKColor(66, 148, 14),
            new SKColor(125, 179, 40),
            new SKColor(186, 215, 48),
            new SKColor(250, 250, 66),
            new SKColor(228, 199, 54),
            new SKColor(198, 143, 30),
            new SKColor(170, 81, 12),
            new SKColor(137, 19, 0)
        };

        /// <summary>The ramp in small steps, because a color is needed for every sample of a frame.</summary>
        private static readonly SKColor[] Ramp = Enumerable.Range(0, SHADES).Select(Shade => Blend(Shade / (double)(SHADES - 1))).ToArray();

        /// <summary>
        /// Gives the color of an elevation.
        /// </summary>
        /// <param name="Fraction">Place between the lowest ground, 0, and the highest, 1. Values outside get the end colors.</param>
        /// <returns>Solid color.</returns>
        public static SKColor ColorAt
            (
            float Fraction
            )
        {
            return Ramp[(int)(Math.Clamp(Fraction, 0f, 1f) * (SHADES - 1))];
        }

        /// <summary>
        /// Mixes the two stops around a place on the ramp.
        /// </summary>
        /// <param name="Fraction">Place on the ramp, from 0 to 1.</param>
        /// <returns>Solid color.</returns>
        private static SKColor Blend
            (
            double Fraction
            )
        {
            double Place = Fraction * (Stops.Length - 1);
            int Lower = Math.Min((int)Place, Stops.Length - 2);
            double Share = Place - Lower;
            SKColor From = Stops[Lower];
            SKColor To = Stops[Lower + 1];
            return new SKColor(
                (byte)Math.Round(double.Lerp(From.Red, To.Red, Share)),
                (byte)Math.Round(double.Lerp(From.Green, To.Green, Share)),
                (byte)Math.Round(double.Lerp(From.Blue, To.Blue, Share)));
        }
    }
}
