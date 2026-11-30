using AgGradeDesigner.Core.Features;

namespace AgGradeDesigner.Core.Tests.Features
{
    /// <summary>
    /// Tests for clipping a road centreline to a field boundary.
    /// </summary>
    public sealed class RoadFieldClipTests
    {
        /// <summary>South edge of the test field, in decimal degrees.</summary>
        private const double SOUTH = 40.00;

        /// <summary>North edge of the test field, in decimal degrees.</summary>
        private const double NORTH = 40.02;

        /// <summary>West edge of the test field, in decimal degrees.</summary>
        private const double WEST = -93.00;

        /// <summary>East edge of the test field, in decimal degrees.</summary>
        private const double EAST = -92.98;

        /// <summary>Latitude of the road that crosses the field from west to east.</summary>
        private const double ROAD_LATITUDE = 40.01;

        /// <summary>How close a clipped endpoint must be to the boundary, in decimal degrees.</summary>
        private const double BOUNDARY_TOLERANCE_DEG = 0.0002;

        /// <summary>
        /// Verifies a road that starts and ends outside the field is cut to the two boundary crossings,
        /// and the vertex inside the field is kept.
        /// </summary>
        [Fact]
        public void Clip_CutsARoadThatCrossesTheField
            (
            )
        {
            List<(double Lat, double Lon)> Boundary = Square();
            List<FeatureVertex> Road = new List<FeatureVertex>
            {
                new FeatureVertex(ROAD_LATITUDE, WEST - 0.01),
                new FeatureVertex(ROAD_LATITUDE, -92.99),
                new FeatureVertex(ROAD_LATITUDE, EAST + 0.01)
            };

            List<List<FeatureVertex>> Pieces = RoadFieldClip.Clip(Road, Boundary);

            List<FeatureVertex> Piece = Assert.Single(Pieces);
            Assert.Equal(3, Piece.Count);
            Assert.Equal(ROAD_LATITUDE, Piece[1].Latitude, 6);
            Assert.Equal(-92.99, Piece[1].Longitude, 6);
            Assert.InRange(Piece[0].Longitude, WEST - BOUNDARY_TOLERANCE_DEG, WEST + BOUNDARY_TOLERANCE_DEG);
            Assert.InRange(Piece[2].Longitude, EAST - BOUNDARY_TOLERANCE_DEG, EAST + BOUNDARY_TOLERANCE_DEG);
            Assert.True(Piece[0].Longitude > Road[0].Longitude);
            Assert.True(Piece[2].Longitude < Road[2].Longitude);
        }

        /// <summary>
        /// Verifies a road that stays inside the field is unchanged.
        /// </summary>
        [Fact]
        public void Clip_KeepsARoadInsideTheField
            (
            )
        {
            List<FeatureVertex> Road = new List<FeatureVertex>
            {
                new FeatureVertex(ROAD_LATITUDE, -92.995),
                new FeatureVertex(ROAD_LATITUDE, -92.985)
            };

            List<List<FeatureVertex>> Pieces = RoadFieldClip.Clip(Road, Square());

            List<FeatureVertex> Piece = Assert.Single(Pieces);
            Assert.Equal(Road[0].Latitude, Piece[0].Latitude, 8);
            Assert.Equal(Road[0].Longitude, Piece[0].Longitude, 8);
            Assert.Equal(Road[1].Latitude, Piece[1].Latitude, 8);
            Assert.Equal(Road[1].Longitude, Piece[1].Longitude, 8);
        }

        /// <summary>
        /// Verifies a road that never enters the field is not a haul centreline.
        /// </summary>
        [Fact]
        public void Clip_DropsARoadOutsideTheField
            (
            )
        {
            List<FeatureVertex> Road = new List<FeatureVertex>
            {
                new FeatureVertex(ROAD_LATITUDE, WEST - 0.02),
                new FeatureVertex(ROAD_LATITUDE, WEST - 0.01)
            };

            List<List<FeatureVertex>> Pieces = RoadFieldClip.Clip(Road, Square());

            Assert.Empty(Pieces);
        }

        /// <summary>
        /// Verifies a road that leaves the field and comes back becomes two pieces, each ending on the boundary.
        /// </summary>
        [Fact]
        public void Clip_SplitsARoadThatLeavesAndReturns
            (
            )
        {
            List<FeatureVertex> Road = new List<FeatureVertex>
            {
                new FeatureVertex(ROAD_LATITUDE, WEST - 0.01),
                new FeatureVertex(ROAD_LATITUDE, -92.99),
                new FeatureVertex(NORTH + 0.01, -92.99),
                new FeatureVertex(NORTH + 0.01, -92.985),
                new FeatureVertex(ROAD_LATITUDE, -92.985),
                new FeatureVertex(ROAD_LATITUDE, EAST + 0.01)
            };

            List<List<FeatureVertex>> Pieces = RoadFieldClip.Clip(Road, Square());

            Assert.Equal(2, Pieces.Count);
            Assert.True(Pieces[0].Count >= FieldFeatureSet.MIN_ROAD_VERTICES);
            Assert.True(Pieces[1].Count >= FieldFeatureSet.MIN_ROAD_VERTICES);
            Assert.Contains(Pieces[0], Vertex => Math.Abs(Vertex.Longitude - (-92.99)) < 0.000001);
            Assert.Contains(Pieces[1], Vertex => Math.Abs(Vertex.Longitude - (-92.985)) < 0.000001);
        }

        /// <summary>
        /// Builds the test field, west edge first, in boundary order.
        /// </summary>
        /// <returns>Four corners of the field.</returns>
        private static List<(double Lat, double Lon)> Square
            (
            )
        {
            return new List<(double Lat, double Lon)>
            {
                (SOUTH, WEST),
                (SOUTH, EAST),
                (NORTH, EAST),
                (NORTH, WEST)
            };
        }
    }
}
