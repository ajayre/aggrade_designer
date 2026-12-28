using System.Collections.Concurrent;

using AgGradeDesigner.Core;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Rendering
{
    /// <summary>
    /// Evenly spaced contour extraction (AgGrade cold-open marching squares).
    /// </summary>

    static public class ContourRenderer
    {
        /// <summary>Side of a grid square for merging points, as a multiple of the merge distance.</summary>
        private const double MERGE_SQUARE_FACTOR = 1.01;

        /// <summary>
        /// Supersample factor applied when building the fine contour grid.
        /// </summary>

        private const int RESOLUTION_MULTIPLIER = 4;

        /// <summary>
        /// Fraction of fine-grid cell size used as endpoint merge tolerance.
        /// </summary>

        private const double MERGE_EPSILON_CELL_FACTOR = 0.38;

        /// <summary>
        /// Number of evenly spaced contour levels between display range endpoints.
        /// </summary>

        private const int CONTOUR_COUNT = 32;

        /// <summary>
        /// Interior band count plus one, used to space contour levels.
        /// </summary>

        private const int BAND_COUNT = CONTOUR_COUNT + 1;

        /// <summary>
        /// Maximum gap in metres before clipped chains are split.
        /// </summary>

        private const double CLIP_JOIN_EPSILON_METRES = 0.05;

        /// <summary>
        /// Progress reporter value indicating completion.
        /// </summary>

        private const int PROGRESS_COMPLETE_PERCENT = 100;

        /// <summary>
        /// Progress percent after fine-grid construction finishes.
        /// </summary>

        private const int PROGRESS_FINE_GRID_END_PERCENT = 35;

        /// <summary>
        /// Progress percent where per-level polyline tracing begins.
        /// </summary>

        private const int PROGRESS_POLYLINE_START_PERCENT = 35;

        /// <summary>
        /// Minimum endpoint merge tolerance in metres.
        /// </summary>

        private const double MERGE_EPSILON_MIN_METRES = 0.05;

        /// <summary>
        /// Number of scalar samples per marching-squares cell.
        /// </summary>

        private const int MARCHING_SQUARES_CORNER_COUNT = 4;

        /// <summary>
        /// Marching-squares case index with no contour crossing.
        /// </summary>

        private const int MARCHING_SQUARES_EMPTY_CASE = 0;

        /// <summary>
        /// Marching-squares case index fully above the contour level.
        /// </summary>

        private const int MARCHING_SQUARES_FULL_CASE = 15;

        /// <summary>
        /// Minimum vertices required to emit a contour polyline.
        /// </summary>

        private const int MIN_POLYLINE_VERTEX_COUNT = 2;

        /// <summary>
        /// Minimum vertices required for polygon boundary clipping.
        /// </summary>

        private const int MIN_BOUNDARY_VERTEX_COUNT = 3;

        /// <summary>
        /// Sample count along a segment when clipping to the valid mesh region.
        /// </summary>

        private const int CLIP_VALID_REGION_SAMPLES = 32;

        /// <summary>
        /// Binary-search iterations when refining valid-region crossings.
        /// </summary>

        private const int REFINE_CROSSING_ITERATIONS = 20;

        /// <summary>
        /// Minimum parametric segment length retained after clipping.
        /// </summary>

        private const double PARAM_SEGMENT_MIN_LENGTH = 1e-10;

        /// <summary>
        /// Minimum interior parametric value for polygon edge intersections.
        /// </summary>

        private const double INTERSECTION_PARAM_INTERIOR_MIN = 1e-9;

        /// <summary>
        /// Initial progress reporter value.
        /// </summary>

        private const int PROGRESS_START_PERCENT = 0;

        /// <summary>
        /// Minimum grid span in vertices when normalizing cell size.
        /// </summary>

        private const int GRID_MIN_VERTEX_SPAN = 1;

        /// <summary>
        /// Bit weight assigned to one marching-squares corner.
        /// </summary>

        private const int MARCHING_SQUARES_BIT = 1;

        /// <summary>
        /// Lower ambiguous marching-squares case index.
        /// </summary>

        private const int MARCHING_SQUARES_AMBIGUOUS_CASE_LOW = 5;

        /// <summary>
        /// Upper ambiguous marching-squares case index.
        /// </summary>

        private const int MARCHING_SQUARES_AMBIGUOUS_CASE_HIGH = 10;

        /// <summary>
        /// Marching-squares bottom-left corner index.
        /// </summary>

        private const int CORNER_BOTTOM_LEFT = 0;

        /// <summary>
        /// Marching-squares bottom-right corner index.
        /// </summary>

        private const int CORNER_BOTTOM_RIGHT = 1;

        /// <summary>
        /// Marching-squares top-right corner index.
        /// </summary>

        private const int CORNER_TOP_RIGHT = 2;

        /// <summary>
        /// Marching-squares top-left corner index.
        /// </summary>

        private const int CORNER_TOP_LEFT = 3;

        /// <summary>
        /// Marching-squares bottom edge index.
        /// </summary>

        private const int EDGE_BOTTOM = 0;

        /// <summary>
        /// Marching-squares right edge index.
        /// </summary>

        private const int EDGE_RIGHT = 1;

        /// <summary>
        /// Marching-squares top edge index.
        /// </summary>

        private const int EDGE_TOP = 2;

        /// <summary>
        /// Marching-squares left edge index.
        /// </summary>

        private const int EDGE_LEFT = 3;

        /// <summary>
        /// Minimum parametric coordinate along a clipped segment.
        /// </summary>

        private const double SEGMENT_PARAM_MIN = 0.0;

        /// <summary>
        /// Maximum parametric coordinate along a clipped segment.
        /// </summary>

        private const double SEGMENT_PARAM_MAX = 1.0;

        /// <summary>
        /// Parametric step size when sampling along a segment for clipping.
        /// </summary>

        private const double CLIP_SAMPLE_STEP = 1.0 / CLIP_VALID_REGION_SAMPLES;

        /// <summary>
        /// Required unique neighbour count to continue tracing a polyline chain.
        /// </summary>

        private const int UNIQUE_CHAIN_NEIGHBOR_COUNT = 1;

        /// <summary>
        /// Marching-squares edge-pair lookup table indexed by 4-bit cell case.
        /// </summary>

        static private readonly (int A, int B)[][] SegmentTable =
        {
            Array.Empty<(int, int)>(),
            new[] { (EDGE_LEFT, EDGE_BOTTOM) },
            new[] { (EDGE_BOTTOM, EDGE_RIGHT) },
            new[] { (EDGE_LEFT, EDGE_RIGHT) },
            new[] { (EDGE_RIGHT, EDGE_TOP) },
            new[] { (EDGE_LEFT, EDGE_BOTTOM), (EDGE_RIGHT, EDGE_TOP) },
            new[] { (EDGE_BOTTOM, EDGE_TOP) },
            new[] { (EDGE_LEFT, EDGE_TOP) },
            new[] { (EDGE_TOP, EDGE_LEFT) },
            new[] { (EDGE_BOTTOM, EDGE_LEFT) },
            new[] { (EDGE_BOTTOM, EDGE_RIGHT), (EDGE_TOP, EDGE_LEFT) },
            new[] { (EDGE_RIGHT, EDGE_LEFT) },
            new[] { (EDGE_RIGHT, EDGE_LEFT) },
            new[] { (EDGE_BOTTOM, EDGE_RIGHT) },
            new[] { (EDGE_BOTTOM, EDGE_TOP) },
            Array.Empty<(int, int)>()
        };

        /// <summary>
        /// Extracts smoothed contour polylines grouped by elevation level.
        /// </summary>
        /// <param name="Surface">Sampled scalar field.</param>
        /// <param name="ContentView">Scalar channel to contour.</param>
        /// <param name="VMin">Minimum value of the display range.</param>
        /// <param name="VMax">Maximum value of the display range.</param>
        /// <returns>Level and polyline pairs for each contour elevation.</returns>
        static public IReadOnlyList<(double Level, IReadOnlyList<(double Lat, double Lon)> Points)> ExtractPolylinesByLevel
            (
            FieldSurfaceSampler Surface,
            FieldContentView ContentView,
            double VMin,
            double VMax,
            IProgress<int>? Progress = null
            )
        {
            double[] Levels = GetContourLevels(VMin, VMax);
            if (Levels.Length == 0)
            {
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                return Array.Empty<(double, IReadOnlyList<(double Lat, double Lon)>)>();
            }

            if (Surface.SampleWidth <= 0 || Surface.SampleHeight <= 0)
            {
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                return Array.Empty<(double, IReadOnlyList<(double Lat, double Lon)>)>();
            }

            Progress?.Report(PROGRESS_START_PERCENT);
            int FineWidth = (Surface.SampleWidth - 1) * RESOLUTION_MULTIPLIER + 1;
            int FineHeight = (Surface.SampleHeight - 1) * RESOLUTION_MULTIPLIER + 1;
            double[,] HeightGrid = new double[FineHeight, FineWidth];
            bool[,] InsideField = new bool[FineHeight, FineWidth];
            Surface.BuildContourFineGrid(ContentView, RESOLUTION_MULTIPLIER, HeightGrid, InsideField, ProgressMapper.Subrange(Progress, PROGRESS_START_PERCENT, PROGRESS_FINE_GRID_END_PERCENT));

            double CentreLat = (Surface.MinLat + Surface.MaxLat) * FieldConstants.EXTENT_MIDPOINT_FRACTION;
            double MergeEpsilonMetres = ComputeMergeEpsilonMetres(Surface, FineWidth, FineHeight, CentreLat);
            IReadOnlyList<(double Lat, double Lon)>? FieldRing = Surface.BoundaryLatLon;
            BoundaryRingLookup? Boundary = FieldRing != null && FieldRing.Count >= MIN_BOUNDARY_VERTEX_COUNT
                ? BoundaryRingLookup.FromMetres(BoundaryMask.BuildUtmRing(FieldRing))
                : null;

            var LevelResults = new ConcurrentBag<(double Level, IReadOnlyList<(double Lat, double Lon)> Points)>();
            int CompletedLevels = 0;

            Parallel.For(0, Levels.Length, LevelIndex =>
            {
                double Level = Levels[LevelIndex];
                List<(double LatA, double LonA, double LatB, double LonB)> Segments =
                    new List<(double LatA, double LonA, double LatB, double LonB)>();

                for (int Y = 0; Y < FineHeight - 1; Y++)
                {
                    for (int X = 0; X < FineWidth - 1; X++)
                    {
                        CollectCellSegments(
                            HeightGrid,
                            FineWidth,
                            FineHeight,
                            Surface,
                            X,
                            Y,
                            Level,
                            Segments);
                    }
                }

                foreach (IReadOnlyList<(double Lat, double Lon)> Polyline in TracePolylines(Segments, CentreLat, MergeEpsilonMetres))
                {
                    List<(double Lat, double Lon)> Smoothed = ContourSmoother.Smooth(Polyline);
                    foreach (List<(double Lat, double Lon)> Clipped in ClipPolylineToBoundary(Smoothed, Surface, Boundary, CentreLat))
                    {
                        if (Clipped.Count >= MIN_POLYLINE_VERTEX_COUNT)
                            LevelResults.Add((Level, Clipped));
                    }
                }

                int Done = Interlocked.Increment(ref CompletedLevels);
                ProgressMapper.ReportSegment(Progress, PROGRESS_POLYLINE_START_PERCENT, PROGRESS_COMPLETE_PERCENT, Done * PROGRESS_COMPLETE_PERCENT / Levels.Length);
            });

            List<(double Level, IReadOnlyList<(double Lat, double Lon)> Points)> Result =
                LevelResults.OrderBy(Entry => Entry.Level).ToList();

            Progress?.Report(PROGRESS_COMPLETE_PERCENT);
            return Result;
        }

        /// <summary>
        /// Extracts all contour polylines flattened across elevation levels.
        /// </summary>
        /// <param name="Surface">Sampled scalar field.</param>
        /// <param name="ContentView">Scalar channel to contour.</param>
        /// <param name="VMin">Minimum value of the display range.</param>
        /// <param name="VMax">Maximum value of the display range.</param>
        /// <returns>Flat list of contour polylines.</returns>
        static public IReadOnlyList<IReadOnlyList<(double Lat, double Lon)>> ExtractPolylines
            (
            FieldSurfaceSampler Surface,
            FieldContentView ContentView,
            double VMin,
            double VMax
            )
        {
            List<IReadOnlyList<(double Lat, double Lon)>> Flat = new List<IReadOnlyList<(double Lat, double Lon)>>();
            foreach ((double _, IReadOnlyList<(double Lat, double Lon)> Points) in ExtractPolylinesByLevel(Surface, ContentView, VMin, VMax))
                Flat.Add(Points);
            return Flat;
        }

        /// <summary>
        /// Computes evenly spaced contour levels between display range endpoints.
        /// </summary>
        /// <param name="VMin">Minimum value of the display range.</param>
        /// <param name="VMax">Maximum value of the display range.</param>
        /// <returns>Contour elevations, or empty when the range is degenerate.</returns>
        static public double[] GetContourLevels
            (
            double VMin,
            double VMax
            )
        {
            double Span = VMax - VMin;
            if (Span <= 0)
                return Array.Empty<double>();

            double[] Levels = new double[CONTOUR_COUNT];
            for (int Band = 1; Band <= CONTOUR_COUNT; Band++)
                Levels[Band - 1] = VMin + Span * Band / BAND_COUNT;
            return Levels;
        }

        /// <summary>
        /// Computes the height between neighbouring contour lines for a display range.
        /// </summary>
        /// <param name="VMin">Minimum value of the display range.</param>
        /// <param name="VMax">Maximum value of the display range.</param>
        /// <returns>Spacing in the units of the range, or 0 when the range is degenerate.</returns>
        static public double GetContourSpacing
            (
            double VMin,
            double VMax
            )
        {
            return VMax > VMin ? (VMax - VMin) / BAND_COUNT : 0.0;
        }

        /// <summary>
        /// Computes endpoint merge tolerance from the fine-grid cell size in metres.
        /// </summary>
        /// <param name="Surface">Surface sampler defining geographic extent.</param>
        /// <param name="FineWidth">Fine grid width in samples.</param>
        /// <param name="FineHeight">Fine grid height in samples.</param>
        /// <param name="CentreLat">Map centre latitude for distance scaling.</param>
        /// <returns>Merge tolerance in metres.</returns>
        static private double ComputeMergeEpsilonMetres
            (
            FieldSurfaceSampler Surface,
            int FineWidth,
            int FineHeight,
            double CentreLat
            )
        {
            double MetresPerDegreeLat = FieldConstants.METRES_PER_DEGREE_LAT;
            double MetresPerDegreeLon = MetresPerDegreeLat * Math.Cos(CentreLat * Math.PI / FieldConstants.DEGREES_PER_RADIAN);
            double CellLat = (Surface.MaxLat - Surface.MinLat) / Math.Max(GRID_MIN_VERTEX_SPAN, FineHeight - 1);
            double CellLon = (Surface.MaxLon - Surface.MinLon) / Math.Max(GRID_MIN_VERTEX_SPAN, FineWidth - 1);
            double CellSizeM = Math.Sqrt(
                (CellLat * MetresPerDegreeLat) * (CellLat * MetresPerDegreeLat)
                + (CellLon * MetresPerDegreeLon) * (CellLon * MetresPerDegreeLon));
            return Math.Max(MERGE_EPSILON_MIN_METRES, CellSizeM * MERGE_EPSILON_CELL_FACTOR);
        }

        /// <summary>
        /// Emits line segments crossing one grid cell at a contour level via marching squares.
        /// </summary>
        /// <param name="Heights">Supersampled scalar height grid.</param>
        /// <param name="Width">Fine grid width in samples.</param>
        /// <param name="Height">Fine grid height in samples.</param>
        /// <param name="Surface">Surface sampler for lat/lon corner mapping.</param>
        /// <param name="X">Cell column index.</param>
        /// <param name="Y">Cell row index.</param>
        /// <param name="Level">Contour elevation to extract.</param>
        /// <param name="Segments">Output segment list to append to.</param>
        static private void CollectCellSegments
            (
            double[,] Heights,
            int Width,
            int Height,
            FieldSurfaceSampler Surface,
            int X,
            int Y,
            double Level,
            List<(double LatA, double LonA, double LatB, double LonB)> Segments
            )
        {
            double VBl = Heights[Y + 1, X];
            double VBr = Heights[Y + 1, X + 1];
            double VTr = Heights[Y, X + 1];
            double VTl = Heights[Y, X];
            if (!double.IsFinite(VBl) || !double.IsFinite(VBr) || !double.IsFinite(VTr) || !double.IsFinite(VTl))
                return;

            double[] Values = { VBl, VBr, VTr, VTl };
            int CaseIndex = 0;
            for (int I = 0; I < MARCHING_SQUARES_CORNER_COUNT; I++)
            {
                if (Values[I] >= Level)
                    CaseIndex |= MARCHING_SQUARES_BIT << I;
            }

            if (CaseIndex is MARCHING_SQUARES_EMPTY_CASE or MARCHING_SQUARES_FULL_CASE)
                return;

            (double Lat, double Lon) Bl = CellLatLon(Surface, Width, Height, X, Y + 1);
            (double Lat, double Lon) Br = CellLatLon(Surface, Width, Height, X + 1, Y + 1);
            (double Lat, double Lon) Tr = CellLatLon(Surface, Width, Height, X + 1, Y);
            (double Lat, double Lon) Tl = CellLatLon(Surface, Width, Height, X, Y);
            (double Lat, double Lon)[] Corners = { Bl, Br, Tr, Tl };

            (double Lat, double Lon)[] EdgePoints =
            {
                InterpolateEdge(Corners[0], Corners[1], Values[0], Values[1], Level),
                InterpolateEdge(Corners[1], Corners[2], Values[1], Values[2], Level),
                InterpolateEdge(Corners[3], Corners[2], Values[3], Values[2], Level),
                InterpolateEdge(Corners[0], Corners[3], Values[0], Values[3], Level)
            };

            (int A, int B)[] Edges;
            if (CaseIndex is MARCHING_SQUARES_AMBIGUOUS_CASE_LOW or MARCHING_SQUARES_AMBIGUOUS_CASE_HIGH)
            {
                double Decider = (Values[CORNER_BOTTOM_LEFT] - Level) * (Values[CORNER_TOP_RIGHT] - Level)
                    - (Values[CORNER_BOTTOM_RIGHT] - Level) * (Values[CORNER_TOP_LEFT] - Level);
                if (CaseIndex == MARCHING_SQUARES_AMBIGUOUS_CASE_LOW)
                    Edges = Decider < 0 ? SegmentTable[MARCHING_SQUARES_AMBIGUOUS_CASE_LOW] : SegmentTable[MARCHING_SQUARES_AMBIGUOUS_CASE_HIGH];
                else
                    Edges = Decider < 0 ? SegmentTable[MARCHING_SQUARES_AMBIGUOUS_CASE_HIGH] : SegmentTable[MARCHING_SQUARES_AMBIGUOUS_CASE_LOW];
            }
            else
            {
                Edges = SegmentTable[CaseIndex];
            }

            foreach ((int A, int B) in Edges)
            {
                (double LatA, double LonA) = EdgePoints[A];
                (double LatB, double LonB) = EdgePoints[B];
                Segments.Add((LatA, LonA, LatB, LonB));
            }
        }

        /// <summary>
        /// Maps a fine-grid cell corner to geographic coordinates.
        /// </summary>
        /// <param name="Surface">Surface sampler defining the geographic extent.</param>
        /// <param name="Width">Fine grid width.</param>
        /// <param name="Height">Fine grid height.</param>
        /// <param name="X">Corner column index.</param>
        /// <param name="Y">Corner row index.</param>
        /// <returns>Latitude and longitude of the corner.</returns>
        static private (double Lat, double Lon) CellLatLon
            (
            FieldSurfaceSampler Surface,
            int Width,
            int Height,
            int X,
            int Y
            )
        {
            double Lon = Surface.MinLon + (Surface.MaxLon - Surface.MinLon) * X / (Width - 1);
            double Lat = Surface.MaxLat - (Surface.MaxLat - Surface.MinLat) * Y / (Height - 1);
            return (Lat, Lon);
        }

        /// <summary>
        /// Linearly interpolates a contour crossing along an edge between two corners.
        /// </summary>
        /// <param name="A">First corner location.</param>
        /// <param name="B">Second corner location.</param>
        /// <param name="Va">Scalar value at corner A.</param>
        /// <param name="Vb">Scalar value at corner B.</param>
        /// <param name="Level">Contour elevation.</param>
        /// <returns>Geographic location of the edge crossing.</returns>
        static private (double Lat, double Lon) InterpolateEdge
            (
            (double Lat, double Lon) A,
            (double Lat, double Lon) B,
            double Va,
            double Vb,
            double Level
            )
        {
            if (Math.Abs(Vb - Va) < FieldConstants.EPSILON_FINE)
                return ((A.Lat + B.Lat) * FieldConstants.EXTENT_MIDPOINT_FRACTION, (A.Lon + B.Lon) * FieldConstants.EXTENT_MIDPOINT_FRACTION);

            double T = Math.Clamp((Level - Va) / (Vb - Va), SEGMENT_PARAM_MIN, SEGMENT_PARAM_MAX);
            return (A.Lat + (B.Lat - A.Lat) * T, A.Lon + (B.Lon - A.Lon) * T);
        }

        /// <summary>
        /// Chains segment endpoints into polylines with sub-cell vertex merging.
        /// </summary>
        /// <param name="Segments">Raw contour segments in geographic coordinates.</param>
        /// <param name="CentreLat">Map centre latitude for distance scaling.</param>
        /// <param name="MergeEpsilonMetres">Endpoint merge tolerance in metres.</param>
        /// <returns>Traced polylines ready for smoothing.</returns>
        static private List<IReadOnlyList<(double Lat, double Lon)>> TracePolylines
            (
            List<(double LatA, double LonA, double LatB, double LonB)> Segments,
            double CentreLat,
            double MergeEpsilonMetres
            )
        {
            if (Segments.Count == 0)
                return new List<IReadOnlyList<(double Lat, double Lon)>>();

            List<(double Lat, double Lon)> Points = new List<(double Lat, double Lon)>();

            // Points are kept by grid square, a little larger than the merge distance, so only near ones are compared.
            double MetresPerLat = FieldConstants.METRES_PER_DEGREE_LAT;
            double MetresPerLon = MetresPerLat * Math.Cos(CentreLat * Math.PI / FieldConstants.DEGREES_PER_RADIAN);
            double SquareM = MergeEpsilonMetres * MERGE_SQUARE_FACTOR;
            (double Lat, double Lon) Corner = (Segments[0].LatA, Segments[0].LonA);
            Dictionary<(int X, int Y), List<int>> Squares = new Dictionary<(int X, int Y), List<int>>();

            int Register
                (
                double Lat,
                double Lon
                )
            {
                int SquareX = (int)Math.Floor((Lon - Corner.Lon) * MetresPerLon / SquareM);
                int SquareY = (int)Math.Floor((Lat - Corner.Lat) * MetresPerLat / SquareM);
                int First = int.MaxValue;
                for (int Y = SquareY - 1; Y <= SquareY + 1; Y++)
                {
                    for (int X = SquareX - 1; X <= SquareX + 1; X++)
                    {
                        if (!Squares.TryGetValue((X, Y), out List<int>? Near))
                            continue;

                        foreach (int I in Near)
                        {
                            // The point registered first wins when more than one is close enough.
                            if ((I < First) && (DistanceMetres(Points[I].Lat, Points[I].Lon, Lat, Lon, CentreLat) <= MergeEpsilonMetres))
                                First = I;
                        }
                    }
                }

                if (First != int.MaxValue)
                    return First;

                Points.Add((Lat, Lon));
                if (!Squares.TryGetValue((SquareX, SquareY), out List<int>? Square))
                {
                    Square = new List<int>();
                    Squares[(SquareX, SquareY)] = Square;
                }

                Square.Add(Points.Count - 1);
                return Points.Count - 1;
            }

            Dictionary<int, List<int>> Adjacency = new Dictionary<int, List<int>>();
            HashSet<(int, int)> Edges = new HashSet<(int, int)>();

            foreach ((double LatA, double LonA, double LatB, double LonB) Segment in Segments)
            {
                int Start = Register(Segment.LatA, Segment.LonA);
                int End = Register(Segment.LatB, Segment.LonB);
                if (Start == End)
                    continue;

                AddEdge(Adjacency, Start, End);
                Edges.Add(Start < End ? (Start, End) : (End, Start));
            }

            HashSet<(int, int)> VisitedEdges = new HashSet<(int, int)>();
            List<IReadOnlyList<(double Lat, double Lon)>> Polylines = new List<IReadOnlyList<(double Lat, double Lon)>>();

            foreach ((int A, int B) in Edges)
            {
                if (VisitedEdges.Contains(A < B ? (A, B) : (B, A)))
                    continue;

                List<int> Chain = WalkChain(A, B, Adjacency, VisitedEdges);
                if (Chain.Count >= MIN_POLYLINE_VERTEX_COUNT)
                {
                    List<(double Lat, double Lon)> Polyline = new List<(double Lat, double Lon)>(Chain.Count);
                    foreach (int Index in Chain)
                        Polyline.Add(Points[Index]);
                    Polylines.Add(Polyline);
                }
            }

            return Polylines;
        }

        /// <summary>
        /// Clips a polyline to the field boundary, returning one or more inside chains.
        /// </summary>
        /// <param name="Polyline">Input polyline in geographic coordinates.</param>
        /// <param name="Surface">Surface whose valid region clips the line when there is no boundary.</param>
        /// <param name="Boundary">Field boundary in metres, or null when the field has none.</param>
        /// <param name="CentreLat">Map centre latitude for distance scaling.</param>
        /// <returns>Boundary-clipped polylines.</returns>
        static private List<List<(double Lat, double Lon)>> ClipPolylineToBoundary
            (
            IReadOnlyList<(double Lat, double Lon)> Polyline,
            FieldSurfaceSampler Surface,
            BoundaryRingLookup? Boundary,
            double CentreLat
            )
        {
            if (Polyline.Count < MIN_POLYLINE_VERTEX_COUNT)
                return new List<List<(double Lat, double Lon)>>();

            if (Boundary != null)
                return ClipPolylineToPolygon(Polyline, Boundary, CentreLat);

            return ClipPolylineToValidRegion(Polyline, Surface, CentreLat);
        }

        /// <summary>
        /// Clips a polyline to an explicit boundary polygon, returning one or more inside chains.
        /// </summary>
        static private List<List<(double Lat, double Lon)>> ClipPolylineToPolygon
            (
            IReadOnlyList<(double Lat, double Lon)> Polyline,
            BoundaryRingLookup Boundary,
            double CentreLat
            )
        {
            if (Polyline.Count < MIN_POLYLINE_VERTEX_COUNT)
                return new List<List<(double Lat, double Lon)>>();

            List<List<(double Lat, double Lon)>> Chains = new List<List<(double Lat, double Lon)>>();
            List<(double Lat, double Lon)>? Current = null;

            for (int I = 0; I < Polyline.Count - 1; I++)
            {
                foreach (( (double Lat, double Lon) Start, (double Lat, double Lon) End) Segment in ClipSegmentToPolygon(Polyline[I], Polyline[I + 1], Boundary))
                {
                    if (Current == null)
                    {
                        Current = new List<(double Lat, double Lon)> { Segment.Start, Segment.End };
                        continue;
                    }

                    (double Lat, double Lon) Last = Current[^1];
                    if (DistanceMetres(Last.Lat, Last.Lon, Segment.Start.Lat, Segment.Start.Lon, CentreLat) > CLIP_JOIN_EPSILON_METRES)
                    {
                        if (Current.Count >= MIN_POLYLINE_VERTEX_COUNT)
                            Chains.Add(Current);
                        Current = new List<(double Lat, double Lon)> { Segment.Start, Segment.End };
                        continue;
                    }

                    if (DistanceMetres(Last.Lat, Last.Lon, Segment.Start.Lat, Segment.Start.Lon, CentreLat) > FieldConstants.EPSILON)
                        Current.Add(Segment.Start);
                    Current.Add(Segment.End);
                }
            }

            if (Current != null && Current.Count >= MIN_POLYLINE_VERTEX_COUNT)
                Chains.Add(Current);

            return Chains;
        }

        /// <summary>
        /// Clips a polyline to the valid mesh region when no explicit boundary exists.
        /// </summary>
        static private List<List<(double Lat, double Lon)>> ClipPolylineToValidRegion
            (
            IReadOnlyList<(double Lat, double Lon)> Polyline,
            FieldSurfaceSampler Surface,
            double CentreLat
            )
        {
            List<List<(double Lat, double Lon)>> Chains = new List<List<(double Lat, double Lon)>>();
            List<(double Lat, double Lon)>? Current = null;

            for (int I = 0; I < Polyline.Count - 1; I++)
            {
                foreach (((double Lat, double Lon) Start, (double Lat, double Lon) End) Segment in
                         ClipSegmentToValidRegion(Polyline[I], Polyline[I + 1], Surface))
                {
                    if (Current == null)
                    {
                        Current = new List<(double Lat, double Lon)> { Segment.Start, Segment.End };
                        continue;
                    }

                    (double Lat, double Lon) Last = Current[^1];
                    if (DistanceMetres(Last.Lat, Last.Lon, Segment.Start.Lat, Segment.Start.Lon, CentreLat) > CLIP_JOIN_EPSILON_METRES)
                    {
                        if (Current.Count >= MIN_POLYLINE_VERTEX_COUNT)
                            Chains.Add(Current);
                        Current = new List<(double Lat, double Lon)> { Segment.Start, Segment.End };
                        continue;
                    }

                    if (DistanceMetres(Last.Lat, Last.Lon, Segment.Start.Lat, Segment.Start.Lon, CentreLat) > FieldConstants.EPSILON)
                        Current.Add(Segment.Start);
                    Current.Add(Segment.End);
                }
            }

            if (Current != null && Current.Count >= MIN_POLYLINE_VERTEX_COUNT)
                Chains.Add(Current);

            return Chains;
        }

        /// <summary>
        /// Returns the inside portions of a segment clipped to the valid mesh region.
        /// </summary>
        static private List<((double Lat, double Lon) Start, (double Lat, double Lon) End)> ClipSegmentToValidRegion
            (
            (double Lat, double Lon) Start,
            (double Lat, double Lon) End,
            FieldSurfaceSampler Surface
            )
        {
            List<double> Params = new List<double> { SEGMENT_PARAM_MIN, SEGMENT_PARAM_MAX };
            bool PrevInside = Surface.IsInsideValidRegion(Start.Lat, Start.Lon);
            for (int I = 1; I <= CLIP_VALID_REGION_SAMPLES; I++)
            {
                double T = (double)I / CLIP_VALID_REGION_SAMPLES;
                (double Lat, double Lon) Point = InterpolateLatLon(Start, End, T);
                bool Inside = Surface.IsInsideValidRegion(Point.Lat, Point.Lon);
                if (Inside != PrevInside)
                {
                    double CrossT = RefineValidRegionCrossing(Start, End, T - CLIP_SAMPLE_STEP, T, Surface, Inside);
                    Params.Add(CrossT);
                    PrevInside = Inside;
                }
            }

            Params.Sort();
            List<double> Unique = new List<double>();
            foreach (double T in Params)
            {
                if (Unique.Count == 0 || Math.Abs(T - Unique[^1]) > FieldConstants.EPSILON)
                    Unique.Add(T);
            }

            List<((double Lat, double Lon) Start, (double Lat, double Lon) End)> Segments =
                new List<((double Lat, double Lon), (double Lat, double Lon))>();

            for (int I = 0; I < Unique.Count - 1; I++)
            {
                double T0 = Unique[I];
                double T1 = Unique[I + 1];
                if (T1 - T0 < PARAM_SEGMENT_MIN_LENGTH)
                    continue;

                (double Lat, double Lon) Mid = InterpolateLatLon(Start, End, (T0 + T1) * FieldConstants.EXTENT_MIDPOINT_FRACTION);
                if (!Surface.IsInsideValidRegion(Mid.Lat, Mid.Lon))
                    continue;

                Segments.Add((InterpolateLatLon(Start, End, T0), InterpolateLatLon(Start, End, T1)));
            }

            return Segments;
        }

        static private (double Lat, double Lon) InterpolateLatLon
            (
            (double Lat, double Lon) Start,
            (double Lat, double Lon) End,
            double T
            )
        {
            return (
                Start.Lat + (End.Lat - Start.Lat) * T,
                Start.Lon + (End.Lon - Start.Lon) * T);
        }

        static private double RefineValidRegionCrossing
            (
            (double Lat, double Lon) Start,
            (double Lat, double Lon) End,
            double T0,
            double T1,
            FieldSurfaceSampler Surface,
            bool TargetInside
            )
        {
            for (int I = 0; I < REFINE_CROSSING_ITERATIONS; I++)
            {
                double MidT = (T0 + T1) * FieldConstants.EXTENT_MIDPOINT_FRACTION;
                (double Lat, double Lon) Mid = InterpolateLatLon(Start, End, MidT);
                if (Surface.IsInsideValidRegion(Mid.Lat, Mid.Lon) == TargetInside)
                    T1 = MidT;
                else
                    T0 = MidT;
            }

            return (T0 + T1) * FieldConstants.EXTENT_MIDPOINT_FRACTION;
        }

        /// <summary>
        /// Returns the inside portions of a segment clipped to a closed polygon.
        /// </summary>
        /// <param name="Start">Segment start in geographic coordinates.</param>
        /// <param name="End">Segment end in geographic coordinates.</param>
        /// <param name="Boundary">Closed polygon in UTM coordinates.</param>
        /// <returns>Inside sub-segments.</returns>
        static private List<((double Lat, double Lon) Start, (double Lat, double Lon) End)> ClipSegmentToPolygon
            (
            (double Lat, double Lon) Start,
            (double Lat, double Lon) End,
            BoundaryRingLookup Boundary
            )
        {
            UTM.UTMCoordinate UtmStart = UTM.FromLatLon(Start.Lat, Start.Lon);
            UTM.UTMCoordinate UtmEnd = UTM.FromLatLon(End.Lat, End.Lon);
            double Ax = UtmStart.Easting;
            double Ay = UtmStart.Northing;
            double Bx = UtmEnd.Easting;
            double By = UtmEnd.Northing;
            double Dx = Bx - Ax;
            double Dy = By - Ay;

            List<double> Params = new List<double> { SEGMENT_PARAM_MIN, SEGMENT_PARAM_MAX };
            foreach (int Edge in Boundary.EdgesBetween(Ay, By))
            {
                ((double X, double Y) From, (double X, double Y) To) = Boundary.EdgeAt(Edge);
                if (TrySegmentEdgeIntersection(Ax, Ay, Dx, Dy, From.X, From.Y, To.X, To.Y, out double T)
                    && T > INTERSECTION_PARAM_INTERIOR_MIN && T < SEGMENT_PARAM_MAX - INTERSECTION_PARAM_INTERIOR_MIN)
                {
                    Params.Add(T);
                }
            }

            Params.Sort();
            List<double> Unique = new List<double>();
            foreach (double T in Params)
            {
                if (Unique.Count == 0 || Math.Abs(T - Unique[^1]) > FieldConstants.EPSILON)
                    Unique.Add(T);
            }

            List<((double Lat, double Lon), (double Lat, double Lon))> Segments =
                new List<((double Lat, double Lon), (double Lat, double Lon))>();

            for (int I = 0; I < Unique.Count - 1; I++)
            {
                double T0 = Unique[I];
                double T1 = Unique[I + 1];
                if (T1 - T0 < PARAM_SEGMENT_MIN_LENGTH)
                    continue;

                double MidX = Ax + Dx * (T0 + T1) * FieldConstants.EXTENT_MIDPOINT_FRACTION;
                double MidY = Ay + Dy * (T0 + T1) * FieldConstants.EXTENT_MIDPOINT_FRACTION;
                if (!Boundary.IsInside(MidX, MidY))
                    continue;

                (double Lat, double Lon) Pa = (
                    Start.Lat + (End.Lat - Start.Lat) * T0,
                    Start.Lon + (End.Lon - Start.Lon) * T0);
                (double Lat, double Lon) Pb = (
                    Start.Lat + (End.Lat - Start.Lat) * T1,
                    Start.Lon + (End.Lon - Start.Lon) * T1);
                Segments.Add((Pa, Pb));
            }

            return Segments;
        }

        /// <summary>
        /// Computes the parametric intersection of a segment with a polygon edge.
        /// </summary>
        /// <param name="Ax">Segment start easting.</param>
        /// <param name="Ay">Segment start northing.</param>
        /// <param name="Dx">Segment delta easting.</param>
        /// <param name="Dy">Segment delta northing.</param>
        /// <param name="Ex0">Edge start easting.</param>
        /// <param name="Ey0">Edge start northing.</param>
        /// <param name="Ex1">Edge end easting.</param>
        /// <param name="Ey1">Edge end northing.</param>
        /// <param name="T">Output intersection parameter along the segment.</param>
        /// <returns>True when the edges intersect within both segments.</returns>
        static private bool TrySegmentEdgeIntersection
            (
            double Ax,
            double Ay,
            double Dx,
            double Dy,
            double Ex0,
            double Ey0,
            double Ex1,
            double Ey1,
            out double T
            )
        {
            T = SEGMENT_PARAM_MIN;
            double EdgeDx = Ex1 - Ex0;
            double EdgeDy = Ey1 - Ey0;
            double Denominator = (Dx * EdgeDy) - (Dy * EdgeDx);
            if (Math.Abs(Denominator) < FieldConstants.EPSILON_FINE)
                return false;

            double Qpx = Ex0 - Ax;
            double Qpy = Ey0 - Ay;
            T = ((Qpx * EdgeDy) - (Qpy * EdgeDx)) / Denominator;
            double S = ((Qpx * Dy) - (Qpy * Dx)) / Denominator;
            return T >= SEGMENT_PARAM_MIN && T <= SEGMENT_PARAM_MAX && S >= SEGMENT_PARAM_MIN && S <= SEGMENT_PARAM_MAX;
        }

        /// <summary>
        /// Computes approximate ground distance between two lat/lon points.
        /// </summary>
        /// <param name="LatA">First latitude in decimal degrees.</param>
        /// <param name="LonA">First longitude in decimal degrees.</param>
        /// <param name="LatB">Second latitude in decimal degrees.</param>
        /// <param name="LonB">Second longitude in decimal degrees.</param>
        /// <param name="CentreLat">Reference latitude for longitude scale correction.</param>
        /// <returns>Approximate distance in metres.</returns>
        static private double DistanceMetres
            (
            double LatA,
            double LonA,
            double LatB,
            double LonB,
            double CentreLat
            )
        {
            double MetresPerDegreeLat = FieldConstants.METRES_PER_DEGREE_LAT;
            double MetresPerDegreeLon = MetresPerDegreeLat * Math.Cos(CentreLat * Math.PI / FieldConstants.DEGREES_PER_RADIAN);
            double Dy = (LatA - LatB) * MetresPerDegreeLat;
            double Dx = (LonA - LonB) * MetresPerDegreeLon;
            return Math.Sqrt(Dx * Dx + Dy * Dy);
        }

        /// <summary>
        /// Adds an undirected edge to the segment adjacency graph.
        /// </summary>
        /// <param name="Adjacency">Vertex adjacency lists.</param>
        /// <param name="A">First vertex index.</param>
        /// <param name="B">Second vertex index.</param>
        static private void AddEdge
            (
            Dictionary<int, List<int>> Adjacency,
            int A,
            int B
            )
        {
            if (!Adjacency.TryGetValue(A, out List<int>? ListA))
            {
                ListA = new List<int>();
                Adjacency[A] = ListA;
            }

            if (!Adjacency.TryGetValue(B, out List<int>? ListB))
            {
                ListB = new List<int>();
                Adjacency[B] = ListB;
            }

            ListA.Add(B);
            ListB.Add(A);
        }

        /// <summary>
        /// Walks a degree-two chain from a seed edge to form one polyline.
        /// </summary>
        /// <param name="Start">Seed chain start vertex.</param>
        /// <param name="Next">Seed chain next vertex.</param>
        /// <param name="Adjacency">Segment adjacency graph.</param>
        /// <param name="VisitedEdges">Edges already consumed by prior chains.</param>
        /// <returns>Ordered vertex indices along the chain.</returns>
        static private List<int> WalkChain
            (
            int Start,
            int Next,
            Dictionary<int, List<int>> Adjacency,
            HashSet<(int, int)> VisitedEdges
            )
        {
            List<int> Chain = new List<int> { Start, Next };
            MarkVisited(VisitedEdges, Start, Next);

            while (true)
            {
                int Tip = Chain[^1];
                int Prev = Chain[^2];
                List<int>? Neighbours = Adjacency.GetValueOrDefault(Tip);
                if (Neighbours == null)
                    break;

                List<int> Candidates = Neighbours.Where(N => N != Prev).ToList();
                if (Candidates.Count != UNIQUE_CHAIN_NEIGHBOR_COUNT)
                    break;

                int Candidate = Candidates[0];
                if (Candidate == Chain[0])
                {
                    MarkVisited(VisitedEdges, Tip, Candidate);
                    break;
                }

                if (IsVisited(VisitedEdges, Tip, Candidate))
                    break;

                MarkVisited(VisitedEdges, Tip, Candidate);
                Chain.Add(Candidate);
            }

            if (Chain[0] != Chain[^1])
            {
                while (true)
                {
                    int Tip = Chain[0];
                    int Prev = Chain[1];
                    List<int>? Neighbours = Adjacency.GetValueOrDefault(Tip);
                    if (Neighbours == null)
                        break;

                    List<int> Candidates = Neighbours.Where(N => N != Prev).ToList();
                    if (Candidates.Count != 1)
                        break;

                    int Candidate = Candidates[0];
                    if (Candidate == Chain[^1])
                    {
                        MarkVisited(VisitedEdges, Tip, Candidate);
                        break;
                    }

                    if (IsVisited(VisitedEdges, Tip, Candidate))
                        break;

                    MarkVisited(VisitedEdges, Tip, Candidate);
                    Chain.Insert(0, Candidate);
                }
            }

            return Chain;
        }

        /// <summary>
        /// Records an undirected edge as visited in canonical order.
        /// </summary>
        /// <param name="Visited">Visited edge set.</param>
        /// <param name="A">First vertex index.</param>
        /// <param name="B">Second vertex index.</param>
        static private void MarkVisited
            (
            HashSet<(int, int)> Visited,
            int A,
            int B
            )
        {
            Visited.Add(A < B ? (A, B) : (B, A));
        }

        /// <summary>
        /// Returns whether an undirected edge was already visited.
        /// </summary>
        /// <param name="Visited">Visited edge set.</param>
        /// <param name="A">First vertex index.</param>
        /// <param name="B">Second vertex index.</param>
        /// <returns>True when the edge is in the visited set.</returns>
        static private bool IsVisited
            (
            HashSet<(int, int)> Visited,
            int A,
            int B
            )
        {
            return Visited.Contains(A < B ? (A, B) : (B, A));
        }
    }
}
