namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// A block of ground elevations downloaded for one field, stored as square Web Mercator pixels.
    /// </summary>
    public class ElevationGrid
    {
        /// <summary>Lowest believable ground elevation in metres. Anything lower is a no-data marker.</summary>
        private const float MIN_VALID_ELEVATION_M = -500f;

        /// <summary>Highest believable ground elevation in metres.</summary>
        private const float MAX_VALID_ELEVATION_M = 9000f;

        /// <summary>Offset from a pixel's edge to its centre, in pixels.</summary>
        private const double PIXEL_CENTER_OFFSET = 0.5;

        /// <summary>Elevations in metres, row by row from the north-west corner.</summary>
        private readonly float[] _ElevationsM;

        /// <summary>
        /// Creates a grid
        /// </summary>
        /// <param name="MinX">Web Mercator X of the west edge</param>
        /// <param name="MaxY">Web Mercator Y of the north edge</param>
        /// <param name="PixelSize">Pixel size in Web Mercator metres</param>
        /// <param name="Width">Pixels across</param>
        /// <param name="Height">Pixels down</param>
        /// <param name="ElevationsM">Elevations in metres, row by row from the north-west corner</param>
        public ElevationGrid
            (
            double MinX,
            double MaxY,
            double PixelSize,
            int Width,
            int Height,
            float[] ElevationsM
            )
        {
            if (ElevationsM.Length != Width * Height) throw new ArgumentException("Elevation count does not match the grid size.", nameof(ElevationsM));

            this.MinX = MinX;
            this.MaxY = MaxY;
            this.PixelSize = PixelSize;
            this.Width = Width;
            this.Height = Height;
            _ElevationsM = ElevationsM;
        }

        /// <summary>Web Mercator X of the west edge.</summary>
        public double MinX { get; }

        /// <summary>Web Mercator Y of the north edge.</summary>
        public double MaxY { get; }

        /// <summary>Pixel size in Web Mercator metres.</summary>
        public double PixelSize { get; }

        /// <summary>Pixels across.</summary>
        public int Width { get; }

        /// <summary>Pixels down.</summary>
        public int Height { get; }

        /// <summary>
        /// Finds the position of a pixel's centre
        /// </summary>
        /// <param name="Column">Column from the west edge</param>
        /// <param name="Row">Row from the north edge</param>
        /// <returns>Geographic position</returns>
        public GeoPoint GetPixelCenter
            (
            int Column,
            int Row
            )
        {
            return LidarMercator.ToGeo(
                MinX + ((Column + PIXEL_CENTER_OFFSET) * PixelSize),
                MaxY - ((Row + PIXEL_CENTER_OFFSET) * PixelSize));
        }

        /// <summary>
        /// Reads one pixel
        /// </summary>
        /// <param name="Column">Column from the west edge</param>
        /// <param name="Row">Row from the north edge</param>
        /// <returns>Elevation in metres, or NaN when there is no data</returns>
        public double GetPixel
            (
            int Column,
            int Row
            )
        {
            float Value = _ElevationsM[(Row * Width) + Column];
            bool IsValid = (Value > MIN_VALID_ELEVATION_M) && (Value < MAX_VALID_ELEVATION_M);
            return IsValid ? Value : double.NaN;
        }

        /// <summary>
        /// Reads the ground elevation at a position by blending the four nearest pixels
        /// </summary>
        /// <param name="Point">Position to read</param>
        /// <returns>Elevation in metres, or NaN when outside the grid or without data</returns>
        public double GetElevation
            (
            GeoPoint Point
            )
        {
            double ColumnPosition = ((LidarMercator.ToX(Point.Longitude) - MinX) / PixelSize) - PIXEL_CENTER_OFFSET;
            double RowPosition = ((MaxY - LidarMercator.ToY(Point.Latitude)) / PixelSize) - PIXEL_CENTER_OFFSET;
            int Column = (int)Math.Floor(ColumnPosition);
            int Row = (int)Math.Floor(RowPosition);
            if ((Column < 0) || (Row < 0) || (Column >= Width - 1) || (Row >= Height - 1)) return double.NaN;

            double AcrossFraction = ColumnPosition - Column;
            double DownFraction = RowPosition - Row;

            // A missing neighbour is NaN, which carries through the blend and marks the result as missing too.
            double North = (GetPixel(Column, Row) * (1 - AcrossFraction)) + (GetPixel(Column + 1, Row) * AcrossFraction);
            double South = (GetPixel(Column, Row + 1) * (1 - AcrossFraction)) + (GetPixel(Column + 1, Row + 1) * AcrossFraction);
            return (North * (1 - DownFraction)) + (South * DownFraction);
        }
    }
}
