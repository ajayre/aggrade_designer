using AgGradeDesigner.Core.Lidar;

namespace AgGradeDesigner.Core.Tests.Lidar
{
    /// <summary>
    /// Made-up outlines and ground surfaces shared by the tests.
    /// </summary>
    static internal class TestFields
    {
        /// <summary>Centre of the made-up fields.</summary>
        static public readonly GeoPoint CENTER = new GeoPoint(34.5, -91.55);

        /// <summary>Elevation at the centre of the sloping ground, in metres.</summary>
        public const double CENTER_ELEVATION_M = 60.0;

        /// <summary>Web Mercator pixels on each side of the ground grid.</summary>
        private const int GRID_PIXELS = 700;

        /// <summary>
        /// Builds an outline from positions in metres around the centre
        /// </summary>
        /// <param name="Corners">East and north offsets in metres</param>
        /// <returns>Validated outline</returns>
        static public FieldBoundary Outline
            (
            params (double X, double Y)[] Corners
            )
        {
            LocalProjection Projection = new LocalProjection(CENTER);
            return new FieldBoundary(Corners.Select(Corner => Projection.ToGeo(new PlanePoint(Corner.X, Corner.Y))));
        }

        /// <summary>
        /// Builds a 400 m by 200 m L-shaped field with a 200 m by 100 m notch in its north-east corner
        /// </summary>
        /// <returns>Concave outline</returns>
        static public FieldBoundary LShape
            (
            )
        {
            return Outline((-200, -100), (200, -100), (200, 0), (0, 0), (0, 100), (-200, 100));
        }

        /// <summary>
        /// Builds ground that rises steadily to the east and north
        /// </summary>
        /// <param name="SlopeEast">Rise per metre to the east</param>
        /// <param name="SlopeNorth">Rise per metre to the north</param>
        /// <returns>Elevation grid around the centre</returns>
        static public ElevationGrid SlopingGround
            (
            double SlopeEast,
            double SlopeNorth
            )
        {
            double MinX = LidarMercator.ToX(CENTER.Longitude) - (GRID_PIXELS / 2);
            double MaxY = LidarMercator.ToY(CENTER.Latitude) + (GRID_PIXELS / 2);
            ElevationGrid Locator = new ElevationGrid(MinX, MaxY, 1, GRID_PIXELS, GRID_PIXELS, new float[GRID_PIXELS * GRID_PIXELS]);
            LocalProjection Projection = new LocalProjection(CENTER);
            float[] Elevations = new float[GRID_PIXELS * GRID_PIXELS];
            for (int Row = 0; Row < GRID_PIXELS; Row++)
            {
                for (int Column = 0; Column < GRID_PIXELS; Column++)
                {
                    PlanePoint Position = Projection.ToPlane(Locator.GetPixelCenter(Column, Row));
                    Elevations[(Row * GRID_PIXELS) + Column] = (float)(CENTER_ELEVATION_M + (SlopeEast * Position.X) + (SlopeNorth * Position.Y));
                }
            }

            return new ElevationGrid(MinX, MaxY, 1, GRID_PIXELS, GRID_PIXELS, Elevations);
        }
    }
}
