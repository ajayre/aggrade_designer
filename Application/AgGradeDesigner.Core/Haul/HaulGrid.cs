using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Ground heights on a square UTM grid, used to draw and export the field between hauls.
    /// Row 0 is the south edge.
    /// </summary>
    public sealed class HaulGrid
    {
        private const double CELL_CENTRE_OFFSET = 0.5;

        /// <summary>
        /// Creates a grid.
        /// </summary>
        /// <param name="GridSizeM">Cell size in metres.</param>
        /// <param name="Width">Width in cells.</param>
        /// <param name="Height">Height in cells.</param>
        /// <param name="MinX">West edge easting in metres.</param>
        /// <param name="MinY">South edge northing in metres.</param>
        /// <param name="Zone">UTM zone.</param>
        /// <param name="IsNorthern">True in the northern hemisphere.</param>
        /// <param name="Existing">Ground heights in metres, by row then column.</param>
        /// <param name="Target">Finished heights in metres, by row then column.</param>
        /// <param name="Valid">True where the cell is part of the field.</param>
        public HaulGrid
            (
            double GridSizeM,
            int Width,
            int Height,
            double MinX,
            double MinY,
            int Zone,
            bool IsNorthern,
            double[,] Existing,
            double[,] Target,
            bool[,] Valid
            )
        {
            this.GridSizeM = GridSizeM;
            this.Width = Width;
            this.Height = Height;
            this.MinX = MinX;
            this.MinY = MinY;
            this.Zone = Zone;
            this.IsNorthern = IsNorthern;
            this.Existing = Existing;
            this.Target = Target;
            this.Valid = Valid;
        }

        /// <summary>Cell size in metres.</summary>
        public double GridSizeM { get; }

        /// <summary>Width in cells.</summary>
        public int Width { get; }

        /// <summary>Height in cells.</summary>
        public int Height { get; }

        /// <summary>West edge easting in metres.</summary>
        public double MinX { get; }

        /// <summary>South edge northing in metres.</summary>
        public double MinY { get; }

        /// <summary>UTM zone.</summary>
        public int Zone { get; }

        /// <summary>True in the northern hemisphere.</summary>
        public bool IsNorthern { get; }

        /// <summary>Ground heights in metres, by row then column.</summary>
        public double[,] Existing { get; }

        /// <summary>Finished heights in metres, by row then column. Roads and pads are included.</summary>
        public double[,] Target { get; }

        /// <summary>True where the cell is part of the field.</summary>
        public bool[,] Valid { get; }

        /// <summary>
        /// Returns the centre of a cell.
        /// </summary>
        /// <param name="Col">Cell column.</param>
        /// <param name="Row">Cell row.</param>
        /// <returns>Easting and northing in metres.</returns>
        public (double X, double Y) CellCenterXy
            (
            int Col,
            int Row
            )
        {
            return (
                MinX + ((Col + CELL_CENTRE_OFFSET) * GridSizeM),
                MinY + ((Row + CELL_CENTRE_OFFSET) * GridSizeM));
        }

        /// <summary>
        /// Leaves areas out of the field. The heights are shared.
        /// </summary>
        /// <param name="Areas">Outlines of the areas.</param>
        /// <returns>This grid when there are none, otherwise one whose cells there are not part of the field.</returns>
        public HaulGrid Without
            (
            ExclusionRings Areas
            )
        {
            if (Areas.Rings.Count == 0)
                return this;

            bool[,] Left = (bool[,])Valid.Clone();
            for (int Row = 0; Row < Height; Row++)
            {
                for (int Col = 0; Col < Width; Col++)
                {
                    (double X, double Y) = CellCenterXy(Col, Row);
                    Left[Row, Col] &= !Areas.Contains(X, Y);
                }
            }

            return new HaulGrid(GridSizeM, Width, Height, MinX, MinY, Zone, IsNorthern, Existing, Target, Left);
        }

        /// <summary>
        /// Copies the grid with its own ground heights. The finished heights and the field mask are shared.
        /// </summary>
        /// <returns>Grid whose ground can be changed.</returns>
        public HaulGrid WithOwnGround
            (
            )
        {
            return new HaulGrid(
                GridSizeM,
                Width,
                Height,
                MinX,
                MinY,
                Zone,
                IsNorthern,
                (double[,])Existing.Clone(),
                Target,
                Valid);
        }
    }

    /// <summary>
    /// Which way the plan moves dirt over the field, on a coarse grid of its own.
    /// </summary>
    public sealed class HaulFlowField
    {
        /// <summary>
        /// Creates a flow field.
        /// </summary>
        /// <param name="Fx">Unit east component, by row then column.</param>
        /// <param name="Fy">Unit north component, by row then column.</param>
        /// <param name="Magnitude">Strength of the movement, by row then column.</param>
        /// <param name="HasArrow">True where an arrow is drawn.</param>
        /// <param name="Mode">Where the directions came from.</param>
        public HaulFlowField
            (
            double[,] Fx,
            double[,] Fy,
            double[,] Magnitude,
            bool[,] HasArrow,
            string Mode
            )
        {
            this.Fx = Fx;
            this.Fy = Fy;
            this.Magnitude = Magnitude;
            this.HasArrow = HasArrow;
            this.Mode = Mode;
        }

        /// <summary>Unit east component, by row then column.</summary>
        public double[,] Fx { get; }

        /// <summary>Unit north component, by row then column.</summary>
        public double[,] Fy { get; }

        /// <summary>Strength of the movement, by row then column.</summary>
        public double[,] Magnitude { get; }

        /// <summary>True where an arrow is drawn.</summary>
        public bool[,] HasArrow { get; }

        /// <summary>Where the directions came from.</summary>
        public string Mode { get; }

        /// <summary>
        /// Compass direction of the movement in a cell.
        /// </summary>
        /// <param name="Col">Cell column.</param>
        /// <param name="Row">Cell row.</param>
        /// <returns>Degrees clockwise from north, 0 to 360.</returns>
        public double DirectionDeg
            (
            int Col,
            int Row
            )
        {
            double Degrees = Math.Atan2(Fx[Row, Col], Fy[Row, Col]) * FieldConstants.DEGREES_PER_RADIAN / Math.PI;
            return (Degrees + FieldConstants.DEGREES_FULL_CIRCLE) % FieldConstants.DEGREES_FULL_CIRCLE;
        }
    }
}
