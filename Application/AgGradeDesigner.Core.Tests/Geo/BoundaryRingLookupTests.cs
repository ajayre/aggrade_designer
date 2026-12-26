using AgGradeDesigner.Core.Geo;

namespace AgGradeDesigner.Core.Tests.Geo
{
    /// <summary>
    /// The prepared ring must answer exactly as the plain test does.
    /// </summary>
    public sealed class BoundaryRingLookupTests
    {
        [Theory]
        [InlineData(3)]
        [InlineData(40)]
        [InlineData(2500)]
        public void IsInside_MatchesBoundaryMask
            (
            int VertexCount
            )
        {
            Random Numbers = new Random(VertexCount);
            List<(double X, double Y)> Ring = new List<(double X, double Y)>();
            for (int Index = 0; Index < VertexCount; Index++)
            {
                double Angle = Math.Tau * Index / VertexCount;
                double Radius = 100.0 + (Numbers.NextDouble() * 40.0);
                // Rounded, so there are level edges and vertices in line with test points.
                Ring.Add((Math.Round(Radius * Math.Cos(Angle)), Math.Round(Radius * Math.Sin(Angle))));
            }

            BoundaryRingLookup Metres = BoundaryRingLookup.FromMetres(Ring);
            List<(double Lat, double Lon)> Geographic = Ring.Select(Vertex => (Vertex.Y, Vertex.X)).ToList();
            BoundaryRingLookup Degrees = BoundaryRingLookup.FromLatLon(Geographic);
            for (int Trial = 0; Trial < 20000; Trial++)
            {
                double X = (Numbers.NextDouble() * 320.0) - 160.0;
                double Y = (Trial % 2) == 0 ? Numbers.Next(-150, 151) : (Numbers.NextDouble() * 320.0) - 160.0;
                Assert.Equal(BoundaryMask.IsInsideBoundary(X, Y, Ring), Metres.IsInside(X, Y));
                Assert.Equal(BoundaryMask.IsInsideBoundaryLatLon(Y, X, Geographic), Degrees.IsInside(X, Y));
            }
        }
    }
}
