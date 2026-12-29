namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// Measures relief and slope, and compares the ground with its best-fit plane.
    /// </summary>
    static public class FieldAnalyzer
    {
        /// <summary>Approximate number of spots to measure across the field.</summary>
        private const int TARGET_SAMPLES = 20000;

        /// <summary>Share of samples ignored at each end when finding relief, so one ditch or pile does not dominate.</summary>
        private const double OUTLIER_FRACTION = 0.01;

        /// <summary>Converts a ratio to percent.</summary>
        private const double PERCENT = 100.0;

        /// <summary>
        /// Analyzes a field
        /// </summary>
        /// <param name="Boundary">Field outline</param>
        /// <param name="Grid">Elevations covering the field</param>
        /// <returns>Summary of the field</returns>
        /// <exception cref="FieldException">There is no elevation for part of the field</exception>
        static public FieldAnalysis Analyze
            (
            FieldBoundary Boundary,
            ElevationGrid Grid
            )
        {
            List<(PlanePoint Position, double ElevationM)> Samples = CollectSamples(Boundary, Grid);

            // The samples are centred first, which keeps the plane fit well conditioned.
            double MeanX = Samples.Average(Sample => Sample.Position.X);
            double MeanY = Samples.Average(Sample => Sample.Position.Y);
            double MeanZ = Samples.Average(Sample => Sample.ElevationM);
            double SumXX = 0;
            double SumXY = 0;
            double SumYY = 0;
            double SumXZ = 0;
            double SumYZ = 0;
            foreach ((PlanePoint Position, double ElevationM) in Samples)
            {
                double X = Position.X - MeanX;
                double Y = Position.Y - MeanY;
                double Z = ElevationM - MeanZ;
                SumXX += X * X;
                SumXY += X * Y;
                SumYY += Y * Y;
                SumXZ += X * Z;
                SumYZ += Y * Z;
            }

            double Determinant = (SumXX * SumYY) - (SumXY * SumXY);
            double SlopeEast = ((SumXZ * SumYY) - (SumYZ * SumXY)) / Determinant;
            double SlopeNorth = ((SumYZ * SumXX) - (SumXZ * SumXY)) / Determinant;

            double SumSquares = 0;
            double SumAbove = 0;
            foreach ((PlanePoint Position, double ElevationM) in Samples)
            {
                double AbovePlane = ElevationM - MeanZ - (SlopeEast * (Position.X - MeanX)) - (SlopeNorth * (Position.Y - MeanY));
                SumSquares += AbovePlane * AbovePlane;
                SumAbove += Math.Max(AbovePlane, 0);
            }

            double[] Sorted = Samples.Select(Sample => Sample.ElevationM).Order().ToArray();
            int Ignored = (int)(Sorted.Length * OUTLIER_FRACTION);

            // The plane falls opposite to its gradient. Compass bearings run clockwise from north, hence X before Y.
            double FallDirection = Math.Atan2(-SlopeEast, -SlopeNorth) / LidarUnits.RADIANS_PER_DEGREE;
            if (FallDirection < 0) FallDirection += LidarUnits.DEGREES_IN_FULL_CIRCLE;

            return new FieldAnalysis(
                Boundary.Acres,
                Sorted[Ignored] / LidarUnits.METERS_PER_FOOT,
                Sorted[Sorted.Length - 1 - Ignored] / LidarUnits.METERS_PER_FOOT,
                FieldBoundary.Hypotenuse(SlopeEast, SlopeNorth) * PERCENT,
                FallDirection,
                Math.Sqrt(SumSquares / Samples.Count) / LidarUnits.METERS_PER_FOOT,
                SumAbove / Samples.Count * LidarUnits.SQUARE_METERS_PER_ACRE * LidarUnits.CUBIC_YARDS_PER_CUBIC_METER);
        }

        /// <summary>
        /// Reads evenly spaced elevations inside the field
        /// </summary>
        /// <param name="Boundary">Field outline</param>
        /// <param name="Grid">Elevations covering the field</param>
        /// <returns>Positions and elevations in metres</returns>
        static private List<(PlanePoint Position, double ElevationM)> CollectSamples
            (
            FieldBoundary Boundary,
            ElevationGrid Grid
            )
        {
            double Step = Math.Sqrt(Boundary.AreaM2 / TARGET_SAMPLES);
            double MinX = Boundary.PlaneVertices.Min(Vertex => Vertex.X);
            double MaxX = Boundary.PlaneVertices.Max(Vertex => Vertex.X);
            double MinY = Boundary.PlaneVertices.Min(Vertex => Vertex.Y);
            double MaxY = Boundary.PlaneVertices.Max(Vertex => Vertex.Y);

            List<(PlanePoint Position, double ElevationM)> Samples = new List<(PlanePoint Position, double ElevationM)>();
            for (double Y = MinY + (Step / 2); Y < MaxY; Y += Step)
            {
                for (double X = MinX + (Step / 2); X < MaxX; X += Step)
                {
                    PlanePoint Position = new PlanePoint(X, Y);
                    if (!Boundary.Contains(Position)) continue;

                    double ElevationM = Grid.GetElevation(Boundary.Projection.ToGeo(Position));
                    if (double.IsNaN(ElevationM)) throw new FieldException(SurveyGenerator.NO_ELEVATION_MESSAGE);
                    Samples.Add((Position, ElevationM));
                }
            }

            return Samples;
        }
    }
}
