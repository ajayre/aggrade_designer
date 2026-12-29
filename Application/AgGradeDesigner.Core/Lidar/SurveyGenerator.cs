namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// Turns a field outline and its elevations into points that look like a driven RTK survey:
    /// a benchmark, one lap of the outline, then back-and-forth passes across the field.
    /// </summary>
    static public class SurveyGenerator
    {
        /// <summary>Shown when the elevation data does not cover the whole field.</summary>
        internal const string NO_ELEVATION_MESSAGE = "USGS has no elevation data for part of this field. Move the outline or choose another field.";

        /// <summary>Most points allowed in one survey.</summary>
        private const int MAX_POINTS = 500000;

        /// <summary>Shortest distance over which steering wanders from side to side, in metres.</summary>
        private const double MIN_WANDER_LENGTH_M = 60.0;

        /// <summary>Longest distance over which steering wanders from side to side, in metres.</summary>
        private const double MAX_WANDER_LENGTH_M = 200.0;

        /// <summary>Uneven spacing along a pass, as a share of the point spacing in each direction.</summary>
        private const double SPACING_JITTER = 0.05;

        /// <summary>Share of the end clearance that a point must keep after wandering toward the outline.</summary>
        private const double MIN_CLEARANCE_FRACTION = 0.5;

        /// <summary>
        /// Generates a survey
        /// </summary>
        /// <param name="Boundary">Field outline</param>
        /// <param name="Grid">Elevations covering the field</param>
        /// <param name="Settings">How the survey is driven</param>
        /// <returns>Benchmark first, then outline points, then interior points in driving order</returns>
        /// <exception cref="FieldException">A setting is out of range, or there is no elevation for part of the field</exception>
        static public IReadOnlyList<SurveyPoint> Generate
            (
            FieldBoundary Boundary,
            ElevationGrid Grid,
            SurveySettings Settings
            )
        {
            Settings.Validate();

            double PassSpacingM = Settings.PassSpacingFt * LidarUnits.METERS_PER_FOOT;
            double PointSpacingM = Settings.PointSpacingFt * LidarUnits.METERS_PER_FOOT;
            if (Boundary.AreaM2 / (PassSpacingM * PointSpacingM) > MAX_POINTS)
                throw new FieldException($"These settings would create more than {MAX_POINTS:N0} points. Increase the pass or point spacing.");

            Random Noise = new Random(Settings.Seed);
            List<SurveyPoint> Points = new List<SurveyPoint>();

            // The benchmark carries no GPS error because it defines the survey's vertical reference.
            GeoPoint BenchmarkLocation = Boundary.Vertices[0];
            Points.Add(new SurveyPoint(SurveyPointKind.MasterBenchmark, BenchmarkLocation, ReadElevation(Grid, BenchmarkLocation)));

            foreach (PlanePoint Position in DriveOutline(Boundary, Settings.BoundarySpacingFt * LidarUnits.METERS_PER_FOOT))
            {
                Points.Add(Measure(SurveyPointKind.Boundary, Position, Boundary, Grid, Settings, Noise));
            }

            foreach (PlanePoint Position in DrivePasses(Boundary, Settings, PassSpacingM, PointSpacingM, Noise))
            {
                Points.Add(Measure(SurveyPointKind.Interior, Position, Boundary, Grid, Settings, Noise));
            }

            return Points;
        }

        /// <summary>
        /// Finds the direction that covers a field with the fewest turns
        /// </summary>
        /// <param name="Boundary">Field outline</param>
        /// <returns>Compass direction in degrees, from 0 up to 180</returns>
        static public double FindLongDirection
            (
            FieldBoundary Boundary
            )
        {
            double SmallestArea = double.MaxValue;
            double BestDirection = 0;

            // The tightest box around a polygon always lines up with one of its edges or hull edges, so trying
            // every drawn edge finds the natural "square with the field" direction for any irregular shape.
            for (int Corner = 0; Corner < Boundary.PlaneVertices.Count; Corner++)
            {
                PlanePoint Start = Boundary.PlaneVertices[Corner];
                PlanePoint End = Boundary.PlaneVertices[(Corner + 1) % Boundary.PlaneVertices.Count];
                double Direction = Math.Atan2(End.X - Start.X, End.Y - Start.Y) / LidarUnits.RADIANS_PER_DEGREE;
                PlanePoint[] Rotated = Boundary.PlaneVertices.Select(Vertex => ToPassFrame(Vertex, Direction)).ToArray();
                double Along = Rotated.Max(Vertex => Vertex.X) - Rotated.Min(Vertex => Vertex.X);
                double Across = Rotated.Max(Vertex => Vertex.Y) - Rotated.Min(Vertex => Vertex.Y);
                if (Along * Across >= SmallestArea) continue;

                SmallestArea = Along * Across;
                BestDirection = (Along >= Across) ? Direction : Direction + (LidarUnits.DEGREES_IN_HALF_CIRCLE / 2);
            }

            double Wrapped = BestDirection % LidarUnits.DEGREES_IN_HALF_CIRCLE;
            return (Wrapped < 0) ? Wrapped + LidarUnits.DEGREES_IN_HALF_CIRCLE : Wrapped;
        }

        /// <summary>
        /// Lays out evenly spaced points around the outline
        /// </summary>
        /// <param name="Boundary">Field outline</param>
        /// <param name="SpacingM">Largest distance between points in metres</param>
        /// <returns>Positions in driving order. The first point is not repeated at the end</returns>
        static private IEnumerable<PlanePoint> DriveOutline
            (
            FieldBoundary Boundary,
            double SpacingM
            )
        {
            for (int Corner = 0; Corner < Boundary.PlaneVertices.Count; Corner++)
            {
                PlanePoint Start = Boundary.PlaneVertices[Corner];
                PlanePoint End = Boundary.PlaneVertices[(Corner + 1) % Boundary.PlaneVertices.Count];
                double Length = FieldBoundary.Hypotenuse(End.X - Start.X, End.Y - Start.Y);

                // Each edge is split evenly from its own corner so the exact drawn shape survives in the file.
                int Steps = (int)Math.Ceiling(Length / SpacingM);
                for (int Step = 0; Step < Steps; Step++)
                {
                    double Fraction = (double)Step / Steps;
                    yield return new PlanePoint(Start.X + (Fraction * (End.X - Start.X)), Start.Y + (Fraction * (End.Y - Start.Y)));
                }
            }
        }

        /// <summary>
        /// Lays out back-and-forth passes inside the outline
        /// </summary>
        /// <param name="Boundary">Field outline</param>
        /// <param name="Settings">How the survey is driven</param>
        /// <param name="PassSpacingM">Distance between passes in metres</param>
        /// <param name="PointSpacingM">Distance between points in metres</param>
        /// <param name="Noise">Random source</param>
        /// <returns>Positions in driving order</returns>
        static private IEnumerable<PlanePoint> DrivePasses
            (
            FieldBoundary Boundary,
            SurveySettings Settings,
            double PassSpacingM,
            double PointSpacingM,
            Random Noise
            )
        {
            // Work in a frame where X runs along the passes and Y steps across them.
            double Direction = Settings.PassDirectionDegrees ?? FindLongDirection(Boundary);
            PlanePoint[] Corners = Boundary.PlaneVertices.Select(Vertex => ToPassFrame(Vertex, Direction)).ToArray();
            double FarSide = Corners.Max(Corner => Corner.Y);
            double WanderM = Settings.WanderFt * LidarUnits.METERS_PER_FOOT;
            double EndClearanceM = PointSpacingM / 2;
            bool Reverse = false;

            for (double Across = Corners.Min(Corner => Corner.Y) + (PassSpacingM / 2); Across < FarSide; Across += PassSpacingM)
            {
                double WanderLength = MIN_WANDER_LENGTH_M + (Noise.NextDouble() * (MAX_WANDER_LENGTH_M - MIN_WANDER_LENGTH_M));
                double WanderPhase = Noise.NextDouble() * Math.Tau;

                // A concave field cuts one pass into several pieces. Each piece is driven separately so no
                // points land in the notch.
                List<(double Start, double End)> Pieces = FindInsidePieces(Corners, Across);
                if (Reverse) Pieces.Reverse();
                foreach ((double Start, double End) in Pieces)
                {
                    double Usable = End - Start - (2 * EndClearanceM);
                    if (Usable < 0) continue;

                    int Steps = (int)(Usable / PointSpacingM);
                    for (int Step = 0; Step <= Steps; Step++)
                    {
                        double Jitter = ((Noise.NextDouble() * 2) - 1) * SPACING_JITTER * PointSpacingM;
                        double Travelled = EndClearanceM + (Step * PointSpacingM) + Jitter;
                        double Along = Reverse ? End - Travelled : Start + Travelled;
                        double Sideways = WanderM * Math.Sin((Along / WanderLength * Math.Tau) + WanderPhase);
                        PlanePoint Position = FromPassFrame(new PlanePoint(Along, Across + Sideways), Direction);

                        // Wander can push a pass over an edge it runs alongside, so those points are dropped.
                        bool IsClear = Boundary.Contains(Position) && (Boundary.DistanceToEdge(Position) >= EndClearanceM * MIN_CLEARANCE_FRACTION);
                        if (IsClear) yield return Position;
                    }
                }

                Reverse = !Reverse;
            }
        }

        /// <summary>
        /// Finds the parts of a pass that are inside the field
        /// </summary>
        /// <param name="Corners">Outline in the pass frame</param>
        /// <param name="Across">Position of the pass across the field</param>
        /// <returns>Start and end of each piece, in order along the pass</returns>
        static private List<(double Start, double End)> FindInsidePieces
            (
            PlanePoint[] Corners,
            double Across
            )
        {
            List<double> Crossings = new List<double>();
            for (int Corner = 0; Corner < Corners.Length; Corner++)
            {
                PlanePoint Start = Corners[Corner];
                PlanePoint End = Corners[(Corner + 1) % Corners.Length];
                if ((Start.Y > Across) == (End.Y > Across)) continue;
                Crossings.Add(Start.X + ((Across - Start.Y) / (End.Y - Start.Y) * (End.X - Start.X)));
            }

            // A closed outline is always crossed an even number of times, so crossings pair up as in and out.
            Crossings.Sort();
            List<(double Start, double End)> Pieces = new List<(double Start, double End)>();
            for (int Crossing = 0; Crossing + 1 < Crossings.Count; Crossing += 2)
            {
                Pieces.Add((Crossings[Crossing], Crossings[Crossing + 1]));
            }

            return Pieces;
        }

        /// <summary>
        /// Rotates a position into the pass frame
        /// </summary>
        /// <param name="Point">Position on the local plane</param>
        /// <param name="DirectionDegrees">Compass direction of the passes</param>
        /// <returns>X along the pass, Y across it</returns>
        static private PlanePoint ToPassFrame
            (
            PlanePoint Point,
            double DirectionDegrees
            )
        {
            double Sin = Math.Sin(DirectionDegrees * LidarUnits.RADIANS_PER_DEGREE);
            double Cos = Math.Cos(DirectionDegrees * LidarUnits.RADIANS_PER_DEGREE);
            return new PlanePoint((Point.X * Sin) + (Point.Y * Cos), (Point.X * Cos) - (Point.Y * Sin));
        }

        /// <summary>
        /// Rotates a position out of the pass frame
        /// </summary>
        /// <param name="Point">X along the pass, Y across it</param>
        /// <param name="DirectionDegrees">Compass direction of the passes</param>
        /// <returns>Position on the local plane</returns>
        static private PlanePoint FromPassFrame
            (
            PlanePoint Point,
            double DirectionDegrees
            )
        {
            // This frame change is its own inverse.
            return ToPassFrame(Point, DirectionDegrees);
        }

        /// <summary>
        /// Records a point the way an RTK receiver would
        /// </summary>
        /// <param name="Kind">What the point represents</param>
        /// <param name="Position">Position on the local plane</param>
        /// <param name="Boundary">Field outline</param>
        /// <param name="Grid">Elevations covering the field</param>
        /// <param name="Settings">How the survey is driven</param>
        /// <param name="Noise">Random source</param>
        /// <returns>Recorded point</returns>
        static private SurveyPoint Measure
            (
            SurveyPointKind Kind,
            PlanePoint Position,
            FieldBoundary Boundary,
            ElevationGrid Grid,
            SurveySettings Settings,
            Random Noise
            )
        {
            GeoPoint Location = Boundary.Projection.ToGeo(Position);
            double ErrorM = NextGaussian(Noise) * Settings.ElevationNoiseFt * LidarUnits.METERS_PER_FOOT;
            return new SurveyPoint(Kind, Location, ReadElevation(Grid, Location) + ErrorM);
        }

        /// <summary>
        /// Reads an elevation that must exist
        /// </summary>
        /// <param name="Grid">Elevations covering the field</param>
        /// <param name="Location">Position to read</param>
        /// <returns>Elevation in metres</returns>
        static private double ReadElevation
            (
            ElevationGrid Grid,
            GeoPoint Location
            )
        {
            double ElevationM = Grid.GetElevation(Location);
            if (double.IsNaN(ElevationM)) throw new FieldException(NO_ELEVATION_MESSAGE);
            return ElevationM;
        }

        /// <summary>
        /// Draws a normally distributed random number (Box-Muller)
        /// </summary>
        /// <param name="Noise">Random source</param>
        /// <returns>Value with mean 0 and standard deviation 1</returns>
        static private double NextGaussian
            (
            Random Noise
            )
        {
            // NextDouble can return 0, whose logarithm is infinite, so it is flipped to the range (0, 1].
            double Radius = Math.Sqrt(-2 * Math.Log(1 - Noise.NextDouble()));
            return Radius * Math.Cos(Math.Tau * Noise.NextDouble());
        }
    }
}
