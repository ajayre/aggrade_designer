using SkiaSharp;

namespace AgGradeDesigner.Core.Haul.Animation
{
    /// <summary>
    /// The logo drawn on haul animations, with a white outline. The outline cannot be seen on white, and sets the
    /// logo apart from satellite imagery and dark backgrounds. Can be drawn by several threads at once.
    /// </summary>
    public sealed class HaulAnimationLogo
    {
        /// <summary>Logo height, as a part of the frame height.</summary>
        private const float HEIGHT_SHARE = 0.14f;

        /// <summary>Distance from the frame edges, as a part of the frame height.</summary>
        private const float MARGIN_SHARE = 0.025f;

        /// <summary>Strength of the logo, where 255 hides what is behind it.</summary>
        private const byte OPACITY = 235;

        /// <summary>Softness that spreads the outline, as a part of the logo height.</summary>
        private const float OUTLINE_SPREAD = 0.028f;

        /// <summary>Factor that turns the soft spread into a firm outline.</summary>
        private const float OUTLINE_GAIN = 8f;

        /// <summary>Room for the outline on each side, as a part of the logo height.</summary>
        private const float OUTLINE_ROOM = 0.08f;

        /// <summary>Logo with its outline, in full size.</summary>
        private readonly SKImage _Stamp;

        /// <summary>
        /// Adds the outline to a logo.
        /// </summary>
        /// <param name="Png">Logo with a see-through background.</param>
        public HaulAnimationLogo
            (
            byte[] Png
            )
        {
            using SKBitmap Logo = SKBitmap.Decode(Png) ?? throw new InvalidDataException("The logo could not be read.");
            int Room = (int)MathF.Ceiling(Logo.Height * OUTLINE_ROOM);
            using SKBitmap Stamp = new SKBitmap(new SKImageInfo(Logo.Width + (Room * 2), Logo.Height + (Room * 2), SKColorType.Bgra8888, SKAlphaType.Premul));
            using (SKCanvas Canvas = new SKCanvas(Stamp))
            {
                // The spread shape turns white, and its soft edge firm.
                using SKColorFilter White = SKColorFilter.CreateColorMatrix(new[]
                {
                    0f, 0f, 0f, 0f, 1f,
                    0f, 0f, 0f, 0f, 1f,
                    0f, 0f, 0f, 0f, 1f,
                    0f, 0f, 0f, OUTLINE_GAIN, 0f
                });
                using SKImageFilter Spread = SKImageFilter.CreateBlur(Logo.Height * OUTLINE_SPREAD, Logo.Height * OUTLINE_SPREAD);
                using SKImageFilter Outline = SKImageFilter.CreateColorFilter(White, Spread);
                using SKPaint Paint = new SKPaint { ImageFilter = Outline };
                using SKImage Picture = SKImage.FromBitmap(Logo);
                Canvas.Clear(SKColors.Transparent);
                Canvas.DrawImage(Picture, Room, Room, SKSamplingOptions.Default, Paint);
                Canvas.DrawImage(Picture, Room, Room, SKSamplingOptions.Default);
            }

            _Stamp = SKImage.FromBitmap(Stamp);
        }

        /// <summary>
        /// Draws the logo in the top right corner of a frame.
        /// </summary>
        /// <param name="Frame">Frame to draw on.</param>
        public void Draw
            (
            SKBitmap Frame
            )
        {
            float Height = Frame.Height * HEIGHT_SHARE;
            float Width = Height * _Stamp.Width / _Stamp.Height;
            float Margin = Frame.Height * MARGIN_SHARE;
            using SKCanvas Canvas = new SKCanvas(Frame);
            using SKPaint Paint = new SKPaint { Color = SKColors.Black.WithAlpha(OPACITY) };
            Canvas.DrawImage(
                _Stamp,
                SKRect.Create(Frame.Width - Margin - Width, Margin, Width, Height),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear),
                Paint);
        }
    }
}
