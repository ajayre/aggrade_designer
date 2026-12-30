using AgGradeDesigner.Core.Geo;

using SkiaSharp;

namespace AgGradeDesigner.Core.Haul.Animation
{
    /// <summary>
    /// Satellite imagery of the field and the land around it, for the ground a haul animation stands on.
    /// Can be drawn by several threads at once.
    /// </summary>
    public sealed class HaulAnimationImagery : IDisposable
    {
        /// <summary>Closest zoom level fetched. Closer ones are missing in places.</summary>
        private const int CLOSEST_ZOOM = 18;

        /// <summary>Distance the sharp photo reaches from the field center, in field lengths.</summary>
        private const double NEAR_REACH = 1.1;

        /// <summary>Most tiles across the sharp photo.</summary>
        private const int NEAR_TILES = 16;

        /// <summary>Distance the coarse photo reaches from the field center, in field lengths. A low camera sees this far. Beyond it is the background.</summary>
        private const double FAR_REACH = 6.5;

        /// <summary>Most tiles across the coarse photo.</summary>
        private const int FAR_TILES = 16;

        /// <summary>Tiles downloaded at the same time.</summary>
        private const int DOWNLOADS_AT_ONCE = 8;

        /// <summary>Longest wait for all the tiles, in seconds.</summary>
        private const int LONGEST_WAIT_S = 60;

        /// <summary>Part of the sharp photo along each edge that fades into the coarse one.</summary>
        private const float FADE_SHARE = 0.12f;

        /// <summary>Photo from the center of the field outwards, coarse first.</summary>
        private readonly Photo[] _Photos;

        /// <summary>
        /// Keeps the photos.
        /// </summary>
        /// <param name="Photos">Photos, coarse first.</param>
        private HaulAnimationImagery
            (
            Photo[] Photos
            )
        {
            _Photos = Photos;
        }

        /// <summary>
        /// Downloads the imagery around a field.
        /// </summary>
        /// <param name="Data">Haul plan of the field.</param>
        /// <param name="Tiles">Tile downloads, which keeps the tiles it already has.</param>
        /// <param name="Token">Stops the download.</param>
        /// <returns>The imagery. The caller disposes it.</returns>
        /// <exception cref="IOException">Some of the imagery could not be downloaded.</exception>
        public static async Task<HaulAnimationImagery> LoadAsync
            (
            HaulData Data,
            SatelliteTileService Tiles,
            CancellationToken Token
            )
        {
            HaulAnimationGround Ground = await Task.Run(() => new HaulAnimationGround(Data), Token).ConfigureAwait(false);
            HaulGrid Grid = Data.Grid;
            (double East, double North) = Grid.CellCenterXy(0, 0);
            East += Ground.CenterCol * Ground.CellM;
            North += Ground.CenterRow * Ground.CellM;

            using CancellationTokenSource Limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
            Limit.CancelAfter(TimeSpan.FromSeconds(LONGEST_WAIT_S));
            Photo? Far = null;
            try
            {
                Far = await Photo.LoadAsync(Grid, East, North, Ground.SizeM * FAR_REACH, FAR_TILES, 0f, Tiles, Limit.Token).ConfigureAwait(false);
                Photo Near = await Photo.LoadAsync(Grid, East, North, Ground.SizeM * NEAR_REACH, NEAR_TILES, FADE_SHARE, Tiles, Limit.Token).ConfigureAwait(false);
                return new HaulAnimationImagery(new[] { Far, Near });
            }
            catch (Exception Error)
            {
                Far?.Dispose();
                Token.ThrowIfCancellationRequested();
                if (Error is OperationCanceledException)
                    throw new IOException("The satellite imagery took too long to download. Try again.", Error);
                throw;
            }
        }

        /// <summary>
        /// Draws the imagery as flat ground.
        /// </summary>
        /// <param name="Canvas">Canvas to draw on.</param>
        /// <param name="GroundToFrame">Places meters east and north of the field center on the frame.</param>
        /// <param name="MetersPerPixel">Ground meters in a frame pixel, along the less stretched direction.</param>
        /// <param name="Tilt">Depth of flat ground on the frame: 1 from straight above, less from the side.</param>
        /// <param name="Light">Light on the ground for each color channel, where 1 leaves the photo as it is.</param>
        public void Draw
            (
            SKCanvas Canvas,
            SKMatrix GroundToFrame,
            double MetersPerPixel,
            double Tilt,
            (float Red, float Green, float Blue) Light
            )
        {
            using SKColorFilter Lit = SKColorFilter.CreateColorMatrix(new[]
            {
                Light.Red, 0f, 0f, 0f, 0f,
                0f, Light.Green, 0f, 0f, 0f,
                0f, 0f, Light.Blue, 0f, 0f,
                0f, 0f, 0f, 1f, 0f
            });
            using SKPaint Paint = new SKPaint { ColorFilter = Lit };

            // Tilted ground is squeezed one way only. The mean of both ways is neither blurred nor flickering.
            double Footprint = MetersPerPixel / Math.Sqrt(Tilt);
            foreach (Photo Each in _Photos)
                Each.Draw(Canvas, GroundToFrame, Footprint, Paint);
        }

        /// <summary>
        /// Releases the photos.
        /// </summary>
        public void Dispose
            (
            )
        {
            foreach (Photo Each in _Photos)
                Each.Dispose();
        }

        /// <summary>One square photo made of map tiles, kept in several sizes.</summary>
        private sealed class Photo : IDisposable
        {
            /// <summary>Smallest size kept, in pixels.</summary>
            private const int SMALLEST_PX = 256;

            /// <summary>The photo in full size, then each half as large as the one before.</summary>
            private readonly List<SKImage> _Sizes;

            /// <summary>Places a pixel of the full size photo on the ground, in meters east and north of the field center.</summary>
            private readonly SKMatrix _PixelToGround;

            /// <summary>Ground meters in a pixel of the full size photo.</summary>
            private readonly double _MetersPerPixel;

            /// <summary>
            /// Keeps the photo and makes its smaller sizes.
            /// </summary>
            /// <param name="Full">Full size photo.</param>
            /// <param name="GroundToPixel">Places meters east and north of the field center on the photo.</param>
            private Photo
                (
                SKBitmap Full,
                SKMatrix GroundToPixel
                )
            {
                _PixelToGround = GroundToPixel.Invert();
                _MetersPerPixel = Math.Sqrt((_PixelToGround.ScaleX * _PixelToGround.ScaleX) + (_PixelToGround.SkewY * _PixelToGround.SkewY));
                _Sizes = new List<SKImage> { SKImage.FromBitmap(Full) };
                int Width = Full.Width / 2;
                int Height = Full.Height / 2;
                SKBitmap Larger = Full;
                while (Math.Min(Width, Height) >= SMALLEST_PX)
                {
                    SKBitmap Smaller = new SKBitmap(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul));
                    Larger.ScalePixels(Smaller, new SKSamplingOptions(SKFilterMode.Linear));
                    _Sizes.Add(SKImage.FromBitmap(Smaller));
                    if (!ReferenceEquals(Larger, Full))
                        Larger.Dispose();
                    Larger = Smaller;
                    Width /= 2;
                    Height /= 2;
                }

                if (!ReferenceEquals(Larger, Full))
                    Larger.Dispose();
            }

            /// <summary>
            /// Downloads a photo around a point.
            /// </summary>
            /// <param name="Grid">Haul grid, for its UTM zone.</param>
            /// <param name="East">Easting of the middle in meters.</param>
            /// <param name="North">Northing of the middle in meters.</param>
            /// <param name="ReachM">Distance from the middle to each side in meters.</param>
            /// <param name="MostTiles">Most tiles across.</param>
            /// <param name="FadeShare">Part along each edge that fades out.</param>
            /// <param name="Tiles">Tile downloads.</param>
            /// <param name="Token">Stops the download.</param>
            /// <returns>The photo. The caller disposes it.</returns>
            public static async Task<Photo> LoadAsync
                (
                HaulGrid Grid,
                double East,
                double North,
                double ReachM,
                int MostTiles,
                float FadeShare,
                SatelliteTileService Tiles,
                CancellationToken Token
                )
            {
                const int TILE_PX = WebMercator.TILE_SIZE_PX;

                (double X, double Y) ToWorldPixel(double EastM, double NorthM, int Zoom)
                {
                    UTM.ToLatLon(Grid.Zone, Grid.IsNorthern, East + EastM, North + NorthM, out double Lat, out double Lon);
                    WebMercator.LatLonToWorldPixel(Lon, Lat, Zoom, out double X, out double Y);
                    return (X, Y);
                }

                int Zoom = CLOSEST_ZOOM + 1;
                int Left;
                int Right;
                int Top;
                int Bottom;
                do
                {
                    Zoom--;
                    (double X, double Y)[] Corners =
                    {
                        ToWorldPixel(-ReachM, -ReachM, Zoom),
                        ToWorldPixel(ReachM, -ReachM, Zoom),
                        ToWorldPixel(-ReachM, ReachM, Zoom),
                        ToWorldPixel(ReachM, ReachM, Zoom)
                    };
                    Left = (int)(Corners.Min(Corner => Corner.X) / TILE_PX);
                    Right = (int)(Corners.Max(Corner => Corner.X) / TILE_PX);
                    Top = (int)(Corners.Min(Corner => Corner.Y) / TILE_PX);
                    Bottom = (int)(Corners.Max(Corner => Corner.Y) / TILE_PX);
                }
                while ((Zoom > 0) && (Math.Max(Right - Left, Bottom - Top) >= MostTiles));

                using SKBitmap Joined = new SKBitmap(
                    new SKImageInfo((Right - Left + 1) * TILE_PX, (Bottom - Top + 1) * TILE_PX, SKColorType.Bgra8888, SKAlphaType.Premul));
                using (SKCanvas Canvas = new SKCanvas(Joined))
                {
                    List<(int X, int Y)> Places = Enumerable.Range(Top, Bottom - Top + 1)
                        .SelectMany(Y => Enumerable.Range(Left, Right - Left + 1).Select(X => (X, Y)))
                        .ToList();
                    ParallelOptions Options = new ParallelOptions { MaxDegreeOfParallelism = DOWNLOADS_AT_ONCE, CancellationToken = Token };
                    await Parallel.ForEachAsync(Places, Options, async (Place, Stop) =>
                    {
                        byte[]? Data = await Tiles.EnsureTileAsync(Zoom, Place.X, Place.Y, Stop).ConfigureAwait(false);
                        using SKBitmap? Tile = Data == null ? null : SKBitmap.Decode(Data);

                        // Imagery with holes looks like a mistake in the field, so it is all or nothing.
                        Stop.ThrowIfCancellationRequested();
                        if (Tile == null)
                            throw new IOException("The satellite imagery could not be downloaded. Check the internet connection.");

                        lock (Canvas)
                            Canvas.DrawBitmap(Tile, SKRect.Create((Place.X - Left) * TILE_PX, (Place.Y - Top) * TILE_PX, TILE_PX, TILE_PX), new SKSamplingOptions(SKFilterMode.Linear));
                    }).ConfigureAwait(false);
                    FadeEdges(Canvas, Joined.Width, Joined.Height, FadeShare);
                }

                // Over a few miles the map projection only scales and turns the ground, which a matrix can do.
                (double X, double Y) Middle = ToWorldPixel(0.0, 0.0, Zoom);
                (double X, double Y) EastSide = ToWorldPixel(ReachM, 0.0, Zoom);
                (double X, double Y) NorthSide = ToWorldPixel(0.0, ReachM, Zoom);
                SKMatrix GroundToPixel = new SKMatrix(
                    (float)((EastSide.X - Middle.X) / ReachM), (float)((NorthSide.X - Middle.X) / ReachM), (float)(Middle.X - (Left * (double)TILE_PX)),
                    (float)((EastSide.Y - Middle.Y) / ReachM), (float)((NorthSide.Y - Middle.Y) / ReachM), (float)(Middle.Y - (Top * (double)TILE_PX)),
                    0f, 0f, 1f);
                return new Photo(Joined, GroundToPixel);
            }

            /// <summary>
            /// Draws the photo as flat ground.
            /// </summary>
            /// <param name="Canvas">Canvas to draw on.</param>
            /// <param name="GroundToFrame">Places meters east and north of the field center on the frame.</param>
            /// <param name="FootprintM">Ground meters in a frame pixel.</param>
            /// <param name="Paint">Paint with the light.</param>
            public void Draw
                (
                SKCanvas Canvas,
                SKMatrix GroundToFrame,
                double FootprintM,
                SKPaint Paint
                )
            {
                int Size = Math.Clamp((int)Math.Round(Math.Log2(FootprintM / _MetersPerPixel)), 0, _Sizes.Count - 1);
                SKImage Image = _Sizes[Size];
                SKMatrix ToFullSize = SKMatrix.CreateScale(_Sizes[0].Width / (float)Image.Width, _Sizes[0].Height / (float)Image.Height);
                Canvas.Save();
                Canvas.SetMatrix(GroundToFrame.PreConcat(_PixelToGround).PreConcat(ToFullSize));
                Canvas.DrawImage(Image, 0f, 0f, new SKSamplingOptions(SKFilterMode.Linear), Paint);
                Canvas.Restore();
            }

            /// <summary>
            /// Releases every size of the photo.
            /// </summary>
            public void Dispose
                (
                )
            {
                foreach (SKImage Each in _Sizes)
                    Each.Dispose();
            }

            /// <summary>
            /// Fades the edges of a photo out.
            /// </summary>
            /// <param name="Canvas">Canvas of the photo.</param>
            /// <param name="Width">Photo width in pixels.</param>
            /// <param name="Height">Photo height in pixels.</param>
            /// <param name="Share">Part along each edge that fades. 0 leaves the edges as they are.</param>
            private static void FadeEdges
                (
                SKCanvas Canvas,
                int Width,
                int Height,
                float Share
                )
            {
                if (Share <= 0f)
                    return;

                SKColor[] Colors = { SKColors.Transparent, SKColors.Black, SKColors.Black, SKColors.Transparent };
                float[] Places = { 0f, Share, 1f - Share, 1f };
                foreach (SKPoint End in new[] { new SKPoint(Width, 0f), new SKPoint(0f, Height) })
                {
                    using SKShader Fade = SKShader.CreateLinearGradient(SKPoint.Empty, End, Colors, Places, SKShaderTileMode.Clamp);
                    using SKPaint Paint = new SKPaint { Shader = Fade, BlendMode = SKBlendMode.DstIn };
                    Canvas.DrawRect(0f, 0f, Width, Height, Paint);
                }
            }
        }
    }
}
