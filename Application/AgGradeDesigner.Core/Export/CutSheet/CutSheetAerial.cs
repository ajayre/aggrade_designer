using AgGradeDesigner.Core.Geo;

using SkiaSharp;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// Aerial photo behind the cut sheet's maps.
    /// </summary>
    public sealed class CutSheetAerial
    {
        /// <summary>Credit the imagery's terms ask for.</summary>
        public const string CREDIT = "Imagery: Esri, Maxar, Earthstar Geographics";

        /// <summary>Longest side to ask for, in tiles.</summary>
        private const int MOST_TILES_ACROSS = 9;

        /// <summary>Closest zoom level the imagery service has everywhere.</summary>
        private const int CLOSEST_ZOOM = 18;

        /// <summary>Downloads at the same time.</summary>
        private const int DOWNLOADS_AT_ONCE = 8;

        /// <summary>Longest wait for the whole photo in seconds.</summary>
        private const int LONGEST_WAIT_S = 20;

        /// <summary>JPEG quality of the photo in the document.</summary>
        private const int JPEG_QUALITY = 85;

        private CutSheetAerial
            (
            SKImage Photo,
            double West,
            double South,
            double East,
            double North
            )
        {
            this.Photo = Photo;
            this.West = West;
            this.South = South;
            this.East = East;
            this.North = North;
        }

        /// <summary>Photo.</summary>
        public SKImage Photo { get; }

        /// <summary>West edge in metres from the origin.</summary>
        public double West { get; }

        /// <summary>South edge in metres from the origin.</summary>
        public double South { get; }

        /// <summary>East edge in metres from the origin.</summary>
        public double East { get; }

        /// <summary>North edge in metres from the origin.</summary>
        public double North { get; }

        /// <summary>
        /// Downloads the photo of an area.
        /// </summary>
        /// <param name="Tiles">Imagery service.</param>
        /// <param name="Frame">Metres from the origin.</param>
        /// <param name="Area">Area in metres. Top is south, because it has the smaller number.</param>
        /// <returns>Photo, or null when any of it could not be downloaded.</returns>
        static public async Task<CutSheetAerial?> FetchAsync
            (
            SatelliteTileService Tiles,
            CutSheetFrame Frame,
            SKRect Area
            )
        {
            (double SouthLat, double WestLon) = Frame.ToLatLon(Area.Left, Area.Top);
            (double NorthLat, double EastLon) = Frame.ToLatLon(Area.Right, Area.Bottom);
            int Zoom = CLOSEST_ZOOM;
            int Left;
            int Right;
            int Top;
            int Bottom;
            while (true)
            {
                WebMercator.TilesCoveringBounds(SouthLat, NorthLat, WestLon, EastLon, Zoom, out Left, out Right, out Top, out Bottom);
                if (Zoom == 0 || Math.Max(Right - Left, Bottom - Top) < MOST_TILES_ACROSS)
                    break;

                Zoom--;
            }

            using CancellationTokenSource Timeout = new CancellationTokenSource(TimeSpan.FromSeconds(LONGEST_WAIT_S));
            using SemaphoreSlim Turn = new SemaphoreSlim(DOWNLOADS_AT_ONCE);
            List<Task<(int X, int Y, byte[]? Data)>> Downloads = new List<Task<(int X, int Y, byte[]? Data)>>();
            for (int Y = Top; Y <= Bottom; Y++)
            {
                for (int X = Left; X <= Right; X++)
                    Downloads.Add(FetchTileAsync(Tiles, Turn, Zoom, X, Y, Timeout.Token));
            }

            (int X, int Y, byte[]? Data)[] Received = await Task.WhenAll(Downloads).ConfigureAwait(false);

            // A photo with holes looks like a mistake in the field, so it is all or nothing.
            if (Received.Any(Tile => Tile.Data == null))
                return null;

            const int TILE_PX = WebMercator.TILE_SIZE_PX;
            using SKBitmap Joined = new SKBitmap(
                new SKImageInfo((Right - Left + 1) * TILE_PX, (Bottom - Top + 1) * TILE_PX, SKColorType.Bgra8888, SKAlphaType.Opaque));
            using (SKCanvas Canvas = new SKCanvas(Joined))
            {
                foreach ((int X, int Y, byte[]? Data) in Received)
                {
                    using SKBitmap? Tile = SKBitmap.Decode(Data);
                    if (Tile == null)
                        return null;

                    Canvas.DrawBitmap(Tile, (X - Left) * TILE_PX, (Y - Top) * TILE_PX);
                }
            }

            using SKImage Raw = SKImage.FromBitmap(Joined);
            using SKData Jpeg = Raw.Encode(SKEncodedImageFormat.Jpeg, JPEG_QUALITY);
            WebMercator.WorldPixelToLatLon((double)Left * TILE_PX, (double)Top * TILE_PX, Zoom, out double PhotoWest, out double PhotoNorth);
            WebMercator.WorldPixelToLatLon((Right + 1.0) * TILE_PX, (Bottom + 1.0) * TILE_PX, Zoom, out double PhotoEast, out double PhotoSouth);
            (double WestM, double NorthM) = Frame.ToLocal(PhotoNorth, PhotoWest);
            (double EastM, double SouthM) = Frame.ToLocal(PhotoSouth, PhotoEast);

            // The JPEG goes into the document as it is.
            return new CutSheetAerial(SKImage.FromEncodedData(Jpeg), WestM, SouthM, EastM, NorthM);
        }

        /// <summary>
        /// Downloads one tile.
        /// </summary>
        /// <param name="Tiles">Imagery service.</param>
        /// <param name="Turn">Limits the downloads at the same time.</param>
        /// <param name="Zoom">Zoom level.</param>
        /// <param name="X">Tile column.</param>
        /// <param name="Y">Tile row.</param>
        /// <param name="Token">Stops the download.</param>
        /// <returns>Tile, without data when it could not be downloaded.</returns>
        static private async Task<(int X, int Y, byte[]? Data)> FetchTileAsync
            (
            SatelliteTileService Tiles,
            SemaphoreSlim Turn,
            int Zoom,
            int X,
            int Y,
            CancellationToken Token
            )
        {
            try
            {
                await Turn.WaitAsync(Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return (X, Y, null);
            }

            try
            {
                return (X, Y, await Tiles.EnsureTileAsync(Zoom, X, Y, Token).ConfigureAwait(false));
            }
            finally
            {
                Turn.Release();
            }
        }
    }
}
