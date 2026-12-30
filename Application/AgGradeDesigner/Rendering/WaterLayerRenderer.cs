using System.Runtime.CompilerServices;

using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Core.Water;
using AgGradeDesigner.Services;

using SkiaSharp;

namespace AgGradeDesigner.Rendering
{
    /// <summary>
    /// Draws cached water layer decorations in 2D and 3D field views (WATER-SPEC §7.4).
    /// </summary>
    public static class WaterLayerRenderer
    {
        /// <summary>RGBA bytes per overlay cell.</summary>
        private const int RGBA_BYTES_PER_CELL = 4;

        /// <summary>Smallest doubled screen area of a ground triangle that is worth drawing.</summary>
        private const float MIN_TRIANGLE_AREA_PX = 1e-6f;

        /// <summary>Coats of the overlay colour laid on 3D water, so that it stands out from shaded ground.</summary>
        private const int WATER_3D_COATS = 4;

        /// <summary>Largest value of one colour channel.</summary>
        private const double CHANNEL_MAX = 255.0;

        /// <summary>Offset from the corner of a pixel to its centre.</summary>
        private const float PIXEL_CENTRE = 0.5f;

        /// <summary>Sizes of the pond labels, in screen pixels.</summary>
        private const float POND_LABEL_TEXT_PX = 13f;
        private const float POND_LABEL_HEIGHT_PX = 20f;
        private const float POND_LABEL_PAD_PX = 6f;
        private const float POND_LABEL_GAP_PX = 7f;
        private const float POND_DOT_PX = 3.5f;

        /// <summary>Color of the lines and words of the pond labels.</summary>
        private static readonly SKColor PondLabelInk = new SKColor(10, 30, 90);

        /// <summary>Reuses decoded overlay bitmaps while the cache entry overlay buffer is unchanged.</summary>
        private static readonly ConditionalWeakTable<WaterLayerCacheEntry, OverlayBitmapCache> OverlayBitmapCaches = new ConditionalWeakTable<WaterLayerCacheEntry, OverlayBitmapCache>();

        /// <summary>
        /// Draws the water layer map overlay in 2D plan view.
        /// </summary>
        /// <param name="Canvas">Target canvas.</param>
        /// <param name="Viewport">Viewport rectangle in pixels.</param>
        /// <param name="Entry">Cached water layer to draw.</param>
        /// <param name="DisplaySettings">Display settings controlling minimum depth and colour scale.</param>
        /// <param name="CentreLat">Map centre latitude.</param>
        /// <param name="CentreLon">Map centre longitude.</param>
        /// <param name="MetresPerPixel">Ground metres per screen pixel.</param>
        public static void Draw2D
            (
            SKCanvas Canvas,
            SKRect Viewport,
            WaterLayerCacheEntry Entry,
            WaterSettings DisplaySettings,
            double CentreLat,
            double CentreLon,
            double MetresPerPixel
            )
        {
            if ((MetresPerPixel <= 0.0) || !Entry.IsValidForDisplay())
                return;

            MapViewport MapViewport = new MapViewport { Width = Viewport.Width, Height = Viewport.Height };
            if (!MapProjection.LatLonToScreen(Entry.MinLat, Entry.MinLon, CentreLat, CentreLon, MetresPerPixel, MapViewport, out float X0, out float Y0))
                return;

            if (!MapProjection.LatLonToScreen(Entry.MaxLat, Entry.MaxLon, CentreLat, CentreLon, MetresPerPixel, MapViewport, out float X1, out float Y1))
                return;

            SKRect Dest = SKRect.Create(Math.Min(X0, X1), Math.Min(Y0, Y1), Math.Abs(X1 - X0), Math.Abs(Y1 - Y0));
            if ((Dest.Width <= 0f) || (Dest.Height <= 0f))
                return;

            SKBitmap Bitmap = GetOrCreateOverlayBitmap(Entry);
            using SKPaint Paint = new SKPaint
            {
                IsAntialias = true,
            };
            Canvas.DrawBitmap(Bitmap, Dest, Paint);
            DrawPondLabels(Canvas, Viewport, Entry, CentreLat, CentreLon, MetresPerPixel);
        }

        /// <summary>
        /// Numbers the largest ponds and says how much water is in them. The numbers match the list in the statistics panel.
        /// </summary>
        /// <param name="Canvas">Map canvas.</param>
        /// <param name="Viewport">Map area in pixels.</param>
        /// <param name="Entry">Water layer with its ponds.</param>
        /// <param name="CentreLat">Map centre latitude.</param>
        /// <param name="CentreLon">Map centre longitude.</param>
        /// <param name="MetresPerPixel">Ground metres per screen pixel.</param>
        private static void DrawPondLabels
            (
            SKCanvas Canvas,
            SKRect Viewport,
            WaterLayerCacheEntry Entry,
            double CentreLat,
            double CentreLon,
            double MetresPerPixel
            )
        {
            DisplayUnitSystem Units = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;
            MapViewport Map = new MapViewport { Width = Viewport.Width, Height = Viewport.Height };
            using SKPaint Fill = new SKPaint { Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.Fill };
            using SKPaint Line = new SKPaint { Color = PondLabelInk, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f };
            using SKPaint Ink = new SKPaint { Color = PondLabelInk, IsAntialias = true, Style = SKPaintStyle.Fill };
            using SKTypeface Face = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
            using SKFont Font = new SKFont(Face, POND_LABEL_TEXT_PX);
            List<SKRect> Taken = new List<SKRect>();
            for (Int32 Index = 0; Index < Entry.Ponds.Numbered.Count; Index++)
            {
                Pond Pond = Entry.Ponds.Numbered[Index];
                if (!MapProjection.LatLonToScreen(Pond.Latitude, Pond.Longitude, CentreLat, CentreLon, MetresPerPixel, Map, out float X, out float Y) ||
                    !Viewport.Contains(X, Y))
                {
                    continue;
                }

                string Number = (Index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                string Full = $"{Number}:  {WaterDisplayUnitConverter.FormatVolume(Pond.VolumeM3, Units)}";

                // The number always shows. The amount only shows where it does not cover another label.
                string Text = Full;
                if (!TryPlaceLabel(X, Y, Font.MeasureText(Full), Taken, out SKRect Box))
                {
                    Text = Number;
                    TryPlaceLabel(X, Y, Font.MeasureText(Number), Taken, out Box);
                }

                Taken.Add(Box);
                Canvas.DrawLine(X, Y, Math.Clamp(X, Box.Left, Box.Right), Math.Clamp(Y, Box.Top, Box.Bottom), Line);
                Canvas.DrawCircle(X, Y, POND_DOT_PX, Fill);
                Canvas.DrawCircle(X, Y, POND_DOT_PX, Line);
                Canvas.DrawRoundRect(Box, POND_LABEL_PAD_PX, POND_LABEL_PAD_PX, Fill);
                Canvas.DrawRoundRect(Box, POND_LABEL_PAD_PX, POND_LABEL_PAD_PX, Line);
                Canvas.DrawText(Text, Box.Left + POND_LABEL_PAD_PX, Box.MidY + (POND_LABEL_TEXT_PX * 0.36f), SKTextAlign.Left, Font, Ink);
            }
        }

        /// <summary>
        /// Finds room for a label at one of the four corners of a place.
        /// </summary>
        /// <param name="X">Place, in pixels from the left.</param>
        /// <param name="Y">Place, in pixels from the top.</param>
        /// <param name="TextWidth">Width of the words.</param>
        /// <param name="Taken">Labels already placed.</param>
        /// <param name="Box">The first corner with room, or the last one tried.</param>
        /// <returns>False when every corner covers another label.</returns>
        private static bool TryPlaceLabel
            (
            float X,
            float Y,
            float TextWidth,
            List<SKRect> Taken,
            out SKRect Box
            )
        {
            float Width = TextWidth + (2f * POND_LABEL_PAD_PX);
            float Above = Y - POND_LABEL_GAP_PX - POND_LABEL_HEIGHT_PX;
            float Below = Y + POND_LABEL_GAP_PX;
            float Right = X + POND_LABEL_GAP_PX;
            float Left = X - POND_LABEL_GAP_PX - Width;
            Box = SKRect.Empty;
            foreach ((float BoxLeft, float BoxTop) in new[] { (Right, Above), (Right, Below), (Left, Above), (Left, Below) })
            {
                SKRect Corner = SKRect.Create(BoxLeft, BoxTop, Width, POND_LABEL_HEIGHT_PX);
                Box = Corner;
                if (!Taken.Any(Other => Other.IntersectsWith(Corner)))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Draws the water layer draped on the active basis surface in 3D orbit view with camera-view clipping.
        /// Water is painted on the ground that each pixel shows, so closer ground always hides it.
        /// </summary>
        /// <param name="Canvas">Target canvas.</param>
        /// <param name="Viewport">Viewport rectangle in pixels.</param>
        /// <param name="Entry">Cached water layer to draw.</param>
        /// <param name="Surface">Active basis surface sampler.</param>
        /// <param name="ContentView">Active field content view.</param>
        /// <param name="Camera">Orbit camera.</param>
        /// <param name="HiddenByGround">False when the ground is faded out and must not hide water behind it.</param>
        internal static void Draw3D
            (
            SKCanvas Canvas,
            SKRect Viewport,
            WaterLayerCacheEntry Entry,
            FieldSurfaceSampler Surface,
            FieldContentView ContentView,
            FieldCamera3D Camera,
            bool HiddenByGround
            )
        {
            if (!Entry.IsValidForDisplay())
                return;

            int Width = (int)Math.Ceiling(Viewport.Width);
            int Height = (int)Math.Ceiling(Viewport.Height);
            if ((Entry.MaxLat <= Entry.MinLat) || (Entry.MaxLon <= Entry.MinLon) || (Width <= 0) || (Height <= 0))
                return;

            GroundVertex[] Ground = ProjectGround(Viewport, Entry, Surface, ContentView, Camera, out int Columns);
            if (Ground.Length == 0)
                return;

            int[] Pixels = new int[Width * Height];
            int BandCount = Math.Min(Environment.ProcessorCount, Height);
            Parallel.For(0, BandCount, Band =>
            {
                int FirstRow = (int)((long)Height * Band / BandCount);
                int EndRow = (int)((long)Height * (Band + 1) / BandCount);
                DrawBand(Pixels, Width, FirstRow, EndRow, Ground, Columns, Entry, HiddenByGround);
            });

            using SKBitmap Bitmap = new SKBitmap(Width, Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            System.Runtime.InteropServices.Marshal.Copy(Pixels, 0, Bitmap.GetPixels(), Pixels.Length);
            Canvas.DrawBitmap(Bitmap, Viewport.Left, Viewport.Top);
        }

        /// <summary>
        /// Projects the ground samples to the screen and finds where each one lies on the water overlay.
        /// </summary>
        /// <param name="Viewport">Viewport rectangle in pixels.</param>
        /// <param name="Entry">Water layer whose overlay covers the ground.</param>
        /// <param name="Surface">Active basis surface sampler.</param>
        /// <param name="ContentView">Active field content view.</param>
        /// <param name="Camera">Orbit camera.</param>
        /// <param name="Columns">Samples in one row of the result.</param>
        /// <returns>Projected samples, row by row from the north-west; empty when there is no ground grid.</returns>
        private static GroundVertex[] ProjectGround
            (
            SKRect Viewport,
            WaterLayerCacheEntry Entry,
            FieldSurfaceSampler Surface,
            FieldContentView ContentView,
            FieldCamera3D Camera,
            out int Columns
            )
        {
            int Width = Surface.SampleWidth;
            int Height = Surface.SampleHeight;
            Columns = Width;
            if ((Width < 2) || (Height < 2))
                return Array.Empty<GroundVertex>();

            // The cut/fill map is drawn on a flat plane, so its water lies on that plane too.
            bool FlatPlane = ContentView == FieldContentView.CutFill;
            double OverlayColumnsPerDegree = (Entry.ResolveOverlayRasterWidth() - 1) / (Entry.MaxLon - Entry.MinLon);
            double OverlayRowsPerDegree = (Entry.ResolveOverlayRasterHeight() - 1) / (Entry.MaxLat - Entry.MinLat);
            GroundVertex[] Ground = new GroundVertex[Width * Height];
            Parallel.For(0, Height, Row =>
            {
                double Lat = Surface.MaxLat - ((Surface.MaxLat - Surface.MinLat) * Row / (Height - 1));
                for (Int32 Column = 0; Column < Width; Column++)
                {
                    int Index = (Row * Width) + Column;
                    double Elevation = Surface.Valid[Index] ? Surface.GetScalarAtIndex(ContentView, Index) : double.NaN;
                    if (double.IsNaN(Elevation))
                        continue;

                    double Lon = Surface.MinLon + ((Surface.MaxLon - Surface.MinLon) * Column / (Width - 1));
                    Camera.Project(Lat, Lon, Elevation, Viewport, FlatPlane, out float X, out float Y, out double Depth);
                    Ground[Index] = new GroundVertex
                    {
                        HasGround = true,
                        X = X - Viewport.Left,
                        Y = Y - Viewport.Top,
                        Depth = (float)Depth,
                        OverlayColumn = (float)((Lon - Entry.MinLon) * OverlayColumnsPerDegree),
                        OverlayRow = (float)((Entry.MaxLat - Lat) * OverlayRowsPerDegree),
                    };
                }
            });

            return Ground;
        }

        /// <summary>
        /// Draws the water in one horizontal band of the viewport.
        /// </summary>
        /// <param name="Pixels">RGBA pixels of the whole viewport.</param>
        /// <param name="Width">Viewport width in pixels.</param>
        /// <param name="FirstRow">First pixel row of the band.</param>
        /// <param name="EndRow">Pixel row just past the band.</param>
        /// <param name="Ground">Projected ground samples.</param>
        /// <param name="Columns">Samples in one row of <paramref name="Ground"/>.</param>
        /// <param name="Entry">Water layer to draw.</param>
        /// <param name="HiddenByGround">False when only water may hide water.</param>
        private static void DrawBand
            (
            int[] Pixels,
            int Width,
            int FirstRow,
            int EndRow,
            GroundVertex[] Ground,
            int Columns,
            WaterLayerCacheEntry Entry,
            bool HiddenByGround
            )
        {
            GroundPixel[] Nearest = new GroundPixel[Width * (EndRow - FirstRow)];
            Array.Fill(Nearest, new GroundPixel { Depth = float.NegativeInfinity });

            int Rows = Ground.Length / Columns;
            for (Int32 Row = 0; Row < Rows - 1; Row++)
            {
                for (Int32 Column = 0; Column < Columns - 1; Column++)
                {
                    int Index = (Row * Columns) + Column;
                    ref readonly GroundVertex NorthWest = ref Ground[Index];
                    ref readonly GroundVertex NorthEast = ref Ground[Index + 1];
                    ref readonly GroundVertex SouthWest = ref Ground[Index + Columns];
                    ref readonly GroundVertex SouthEast = ref Ground[Index + Columns + 1];
                    if (!NorthWest.HasGround || !NorthEast.HasGround || !SouthWest.HasGround || !SouthEast.HasGround)
                        continue;

                    DrawTriangle(Nearest, Width, FirstRow, EndRow, NorthWest, NorthEast, SouthEast, Entry, HiddenByGround);
                    DrawTriangle(Nearest, Width, FirstRow, EndRow, NorthWest, SouthEast, SouthWest, Entry, HiddenByGround);
                }
            }

            for (Int32 Index = 0; Index < Nearest.Length; Index++)
            {
                GroundPixel Shown = Nearest[Index];
                if (!Shown.FromAbove || !TrySampleWater(Entry, Shown.OverlayColumn, Shown.OverlayRow, out WaterOverlayPixel Water))
                    continue;

                double SeeThrough = Math.Pow(1.0 - (Water.A / CHANNEL_MAX), WATER_3D_COATS);
                int Alpha = (int)Math.Round((1.0 - SeeThrough) * CHANNEL_MAX);
                Pixels[(FirstRow * Width) + Index] = Water.R | (Water.G << 8) | (Water.B << 16) | (Alpha << 24);
            }
        }

        /// <summary>
        /// Keeps, for each pixel of a band, the ground triangle closest to the camera.
        /// </summary>
        /// <param name="Nearest">Closest ground found so far for each pixel of the band.</param>
        /// <param name="Width">Viewport width in pixels.</param>
        /// <param name="FirstRow">First pixel row of the band.</param>
        /// <param name="EndRow">Pixel row just past the band.</param>
        /// <param name="A">First corner; corners run clockwise when seen from above.</param>
        /// <param name="B">Second corner.</param>
        /// <param name="C">Third corner.</param>
        /// <param name="Entry">Water layer to draw.</param>
        /// <param name="HiddenByGround">False when dry ground and the underside must not hide water.</param>
        private static void DrawTriangle
            (
            GroundPixel[] Nearest,
            int Width,
            int FirstRow,
            int EndRow,
            in GroundVertex A,
            in GroundVertex B,
            in GroundVertex C,
            WaterLayerCacheEntry Entry,
            bool HiddenByGround
            )
        {
            int MinY = Math.Max(FirstRow, (int)Math.Floor(Math.Min(A.Y, Math.Min(B.Y, C.Y))));
            int MaxY = Math.Min(EndRow - 1, (int)Math.Ceiling(Math.Max(A.Y, Math.Max(B.Y, C.Y))));
            if (MinY > MaxY)
                return;

            int MinX = Math.Max(0, (int)Math.Floor(Math.Min(A.X, Math.Min(B.X, C.X))));
            int MaxX = Math.Min(Width - 1, (int)Math.Ceiling(Math.Max(A.X, Math.Max(B.X, C.X))));
            float Area = ((B.X - A.X) * (C.Y - A.Y)) - ((B.Y - A.Y) * (C.X - A.X));
            if ((MinX > MaxX) || (Math.Abs(Area) < MIN_TRIANGLE_AREA_PX))
                return;

            // Water lies on top of the ground, so it cannot be seen where the camera looks at the underside.
            bool FromAbove = Area > 0f;
            for (Int32 Y = MinY; Y <= MaxY; Y++)
            {
                float PointY = Y + PIXEL_CENTRE;
                for (Int32 X = MinX; X <= MaxX; X++)
                {
                    float PointX = X + PIXEL_CENTRE;
                    float WeightA = (((B.X - PointX) * (C.Y - PointY)) - ((B.Y - PointY) * (C.X - PointX))) / Area;
                    float WeightB = (((C.X - PointX) * (A.Y - PointY)) - ((C.Y - PointY) * (A.X - PointX))) / Area;
                    float WeightC = 1f - WeightA - WeightB;
                    if ((WeightA < 0f) || (WeightB < 0f) || (WeightC < 0f))
                        continue;

                    ref GroundPixel Pixel = ref Nearest[((Y - FirstRow) * Width) + X];
                    float Depth = (WeightA * A.Depth) + (WeightB * B.Depth) + (WeightC * C.Depth);
                    if (Depth <= Pixel.Depth)
                        continue;

                    float OverlayColumn = (WeightA * A.OverlayColumn) + (WeightB * B.OverlayColumn) + (WeightC * C.OverlayColumn);
                    float OverlayRow = (WeightA * A.OverlayRow) + (WeightB * B.OverlayRow) + (WeightC * C.OverlayRow);
                    if (!HiddenByGround && !TrySampleWater(Entry, OverlayColumn, OverlayRow, out _))
                        continue;

                    Pixel.Depth = Depth;
                    Pixel.OverlayColumn = OverlayColumn;
                    Pixel.OverlayRow = OverlayRow;
                    Pixel.FromAbove = FromAbove || !HiddenByGround;
                }
            }
        }

        /// <summary>
        /// Reads the water colour at a position on the overlay.
        /// </summary>
        /// <param name="Entry">Water layer to read.</param>
        /// <param name="OverlayColumn">Overlay column.</param>
        /// <param name="OverlayRow">Overlay row.</param>
        /// <param name="Water">Water colour when there is water.</param>
        /// <returns>True when there is water to show at the position.</returns>
        private static bool TrySampleWater
            (
            WaterLayerCacheEntry Entry,
            float OverlayColumn,
            float OverlayRow,
            out WaterOverlayPixel Water
            )
        {
            int Width = Entry.ResolveOverlayRasterWidth();
            int Height = Entry.ResolveOverlayRasterHeight();
            if ((OverlayColumn < 0f) || (OverlayRow < 0f) || (OverlayColumn > Width - 1) || (OverlayRow > Height - 1))
            {
                Water = WaterOverlayPixel.Transparent;
                return false;
            }

            return PondingAnalysisEngine.TrySampleOverlayBilinear(Entry.OverlayRgba, Width, Height, OverlayColumn, OverlayRow, out Water);
        }

        /// <summary>
        /// Returns a cached Skia bitmap for the entry overlay, rebuilding when the RGBA buffer changes.
        /// </summary>
        /// <param name="Entry">Cache entry whose overlay should be drawn.</param>
        /// <returns>Non-disposable cached bitmap owned by the renderer cache.</returns>
        private static SKBitmap GetOrCreateOverlayBitmap
            (
            WaterLayerCacheEntry Entry
            )
        {
            OverlayBitmapCache Cache = OverlayBitmapCaches.GetOrCreateValue(Entry);
            lock (Cache)
            {
                if ((Cache.Bitmap != null) && ReferenceEquals(Cache.Source, Entry.OverlayRgba))
                    return Cache.Bitmap;

                Cache.Bitmap?.Dispose();
                Cache.Bitmap = CreateOverlayBitmap(Entry);
                Cache.Source = Entry.OverlayRgba;
                return Cache.Bitmap;
            }
        }

        /// <summary>
        /// Creates an Skia bitmap from cached overlay RGBA bytes.
        /// </summary>
        /// <param name="Entry">Cache entry with overlay bytes.</param>
        /// <returns>Bitmap, or empty bitmap when dimensions are invalid.</returns>
        private static SKBitmap CreateOverlayBitmap
            (
            WaterLayerCacheEntry Entry
            )
        {
            int Width = Entry.ResolveOverlayRasterWidth();
            int Height = Entry.ResolveOverlayRasterHeight();
            if ((Width <= 0) || (Height <= 0))
                return new SKBitmap(1, 1, SKColorType.Rgba8888, SKAlphaType.Unpremul);

            SKBitmap Bitmap = new SKBitmap(Width, Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            IntPtr Pixels = Bitmap.GetPixels();
            System.Runtime.InteropServices.Marshal.Copy(Entry.OverlayRgba, 0, Pixels, Entry.OverlayRgba.Length);
            return Bitmap;
        }

        /// <summary>One ground sample on the screen and on the water overlay.</summary>
        private struct GroundVertex
        {
            /// <summary>False where the field has no ground.</summary>
            public bool HasGround;

            /// <summary>Pixels from the left of the viewport.</summary>
            public float X;

            /// <summary>Pixels from the top of the viewport.</summary>
            public float Y;

            /// <summary>Camera depth; larger is closer.</summary>
            public float Depth;

            /// <summary>Column on the water overlay.</summary>
            public float OverlayColumn;

            /// <summary>Row on the water overlay.</summary>
            public float OverlayRow;
        }

        /// <summary>The closest ground that one pixel shows.</summary>
        private struct GroundPixel
        {
            /// <summary>Camera depth; larger is closer.</summary>
            public float Depth;

            /// <summary>Column on the water overlay.</summary>
            public float OverlayColumn;

            /// <summary>Row on the water overlay.</summary>
            public float OverlayRow;

            /// <summary>True when the top of the ground is seen, where water can lie.</summary>
            public bool FromAbove;
        }

        /// <summary>Cached overlay bitmap keyed by source RGBA buffer identity.</summary>
        private sealed class OverlayBitmapCache
        {
            /// <summary>Overlay RGBA buffer currently represented by <see cref="Bitmap"/>.</summary>
            public byte[]? Source;

            /// <summary>Cached Skia bitmap for fast 2D compositing.</summary>
            public SKBitmap? Bitmap;
        }
    }
}
