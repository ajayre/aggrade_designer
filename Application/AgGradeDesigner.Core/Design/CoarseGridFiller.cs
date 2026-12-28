using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Design
{
    /// <summary>
    /// One design point read from a file, in UTM metres.
    /// </summary>
    /// <param name="EastingM">UTM easting.</param>
    /// <param name="NorthingM">UTM northing.</param>
    /// <param name="ExistingM">Existing ground elevation.</param>
    /// <param name="ProposedM">Proposed elevation.</param>
    /// <param name="Measured">
    /// False when the file gives no existing elevation. OptiSurface writes a row of such points just outside
    /// the field edge, so that the design reaches the boundary.
    /// </param>
    internal readonly record struct DesignSample
        (
        double EastingM,
        double NorthingM,
        double ExistingM,
        double ProposedM,
        bool Measured
        );

    /// <summary>
    /// Fills a design grid from points that are further apart than its bins.
    /// Other programs write design points 3 m to 10 m apart, at any angle. Without this, only the bins that
    /// hold a point get an elevation, and the field shows as scattered specks.
    /// </summary>
    static internal class CoarseGridFiller
    {
        /// <summary>Points further apart than this many bin widths leave empty bins between them.</summary>
        private const double COARSE_SPACING_BINS = 1.1;

        /// <summary>Number of points whose nearest neighbour is measured to find the spacing.</summary>
        private const int SPACING_PROBES = 40;

        /// <summary>
        /// How far a bin may be from a point when the file has a boundary, in point spacings.
        /// A larger gap in the points is a real hole in the design.
        /// </summary>
        private const double REACH_WITH_BOUNDARY = 2.0;

        /// <summary>
        /// The same without a boundary. It has to cover the triangles of a square grid, see <see cref="COVER_FACTOR"/>.
        /// </summary>
        private const double REACH_WITHOUT_BOUNDARY = 0.85;

        /// <summary>
        /// No place in a triangle is further from its nearest corner than the longest side divided by this.
        /// </summary>
        static private readonly double COVER_FACTOR = Math.Sqrt(3.0);

        /// <summary>A boundary that holds fewer of the measured points than this is not the boundary of the design.</summary>
        private const double MIN_SHARE_INSIDE_BOUNDARY = 0.5;

        /// <summary>
        /// Finds the usual distance between neighbouring points.
        /// </summary>
        /// <param name="Samples">Design points.</param>
        /// <returns>Median distance to the nearest neighbour in metres, or 0 with fewer than two points.</returns>
        static public double MeasureSpacingM
            (
            IReadOnlyList<DesignSample> Samples
            )
        {
            (double X, double Y)[] Positions = Samples.Select(Sample => (Sample.EastingM, Sample.NorthingM)).ToArray();
            List<double> Nearest = new List<double>(SPACING_PROBES);
            int Stride = Math.Max(1, Positions.Length / SPACING_PROBES);
            for (int Probe = 0; Probe < Positions.Length; Probe += Stride)
            {
                (double ProbeX, double ProbeY) = Positions[Probe];
                double Best = double.MaxValue;
                foreach ((double X, double Y) in Positions)
                {
                    double DistanceSq = ((X - ProbeX) * (X - ProbeX)) + ((Y - ProbeY) * (Y - ProbeY));
                    if (DistanceSq > FieldConstants.EPSILON && DistanceSq < Best)
                        Best = DistanceSq;
                }

                if (Best < double.MaxValue)
                    Nearest.Add(Math.Sqrt(Best));
            }

            if (Nearest.Count == 0)
                return 0.0;

            Nearest.Sort();
            return Nearest[Nearest.Count / 2];
        }

        /// <summary>
        /// Tests whether points this far apart would leave empty bins between them.
        /// </summary>
        /// <param name="SpacingM">Distance between neighbouring points.</param>
        /// <returns>True when the grid has to be filled.</returns>
        static public bool IsCoarse
            (
            double SpacingM
            )
        {
            return SpacingM > FieldConstants.BIN_SIZE_M * COARSE_SPACING_BINS;
        }

        /// <summary>
        /// Adds a bin for every cell of the field, with elevations taken from the triangles between the points.
        /// </summary>
        /// <param name="Grid">Empty grid with its origin, size and UTM zone set.</param>
        /// <param name="Samples">Design points.</param>
        /// <param name="SpacingM">Distance between neighbouring points.</param>
        /// <param name="Ring">Field boundary in UTM metres. Fewer than three vertices means no boundary.</param>
        /// <returns>False when the boundary does not go around the design and was not used.</returns>
        static public bool Fill
            (
            DesignGrid Grid,
            IReadOnlyList<DesignSample> Samples,
            double SpacingM,
            IReadOnlyList<(double X, double Y)> Ring
            )
        {
            // With a boundary, the design-only points outside it support the edge and the ring cuts them off.
            // Without one, only measured ground shows where the field is.
            List<DesignSample> Measured = Samples.Where(Sample => Sample.Measured).ToList();
            BoundaryRingLookup? Boundary = null;
            if (Ring.Count >= GeoConstants.MIN_POLYGON_VERTICES)
            {
                Boundary = BoundaryRingLookup.FromMetres(Ring);
                if (Measured.Count(Sample => Boundary.IsInside(Sample.EastingM, Sample.NorthingM)) < Measured.Count * MIN_SHARE_INSIDE_BOUNDARY)
                    Boundary = null;
            }

            double ReachM = SpacingM * (Boundary != null ? REACH_WITH_BOUNDARY : REACH_WITHOUT_BOUNDARY);
            NearestSampleLookup Nearby = new NearestSampleLookup(Boundary != null ? Samples : Measured, ReachM);
            TriangleCell[] Cells = FillFromTriangles(Grid, Samples, ReachM, MeasuredOnly: Boundary == null);

            List<GridBinData>[] Rows = new List<GridBinData>[Grid.Height];
            Parallel.For(0, Grid.Height, By =>
            {
                List<GridBinData> Row = Rows[By] = new List<GridBinData>();
                double NorthingM = Grid.OriginNorthingM + ((By + FieldConstants.BIN_CENTER_OFFSET) * Grid.BinSizeM);
                for (int Bx = 0; Bx < Grid.Width; Bx++)
                {
                    double EastingM = Grid.OriginEastingM + ((Bx + FieldConstants.BIN_CENTER_OFFSET) * Grid.BinSizeM);
                    if (Boundary != null && !Boundary.IsInside(EastingM, NorthingM))
                        continue;

                    TriangleCell Cell = Cells[(By * Grid.Width) + Bx];
                    if (!Cell.WithinReach)
                    {
                        if (!Nearby.TryFind(EastingM, NorthingM, out DesignSample Nearest))
                            continue;

                        // A sliver of the field can lie outside every triangle, so it takes the nearest point.
                        if (!Cell.HasElevation)
                            Cell = new TriangleCell(Nearest.ExistingM, Nearest.ProposedM, HasElevation: true, WithinReach: true);
                    }

                    UTM.ToLatLon(Grid.UtmZone, Grid.UtmNorth, EastingM, NorthingM, out double Lat, out double Lon);
                    Row.Add(new GridBinData
                    {
                        X = Bx,
                        Y = By,
                        ExistingM = Cell.ExistingM,
                        ProposedM = Cell.ProposedM,
                        CentroidLat = Lat,
                        CentroidLon = Lon,
                        Valid = true
                    });
                }
            });

            foreach (List<GridBinData> Row in Rows)
                Grid.Bins.AddRange(Row);

            return Boundary != null || Ring.Count < GeoConstants.MIN_POLYGON_VERTICES;
        }

        /// <summary>
        /// Joins the points into triangles and reads both surfaces off them at the bin centres.
        /// </summary>
        /// <param name="Grid">Grid with its origin and size set.</param>
        /// <param name="Samples">Design points.</param>
        /// <param name="ReachM">How far a bin may be from a point.</param>
        /// <param name="MeasuredOnly">True when only points with measured ground count for the reach.</param>
        /// <returns>One entry for each cell, in row-major order.</returns>
        static private TriangleCell[] FillFromTriangles
            (
            DesignGrid Grid,
            IReadOnlyList<DesignSample> Samples,
            double ReachM,
            bool MeasuredOnly
            )
        {
            TriangleCell[] Cells = new TriangleCell[Grid.Width * Grid.Height];

            List<(double X, double Y)> Positions = Samples
                .Select(Sample => (
                    (Sample.EastingM - Grid.OriginEastingM) / Grid.BinSizeM,
                    (Sample.NorthingM - Grid.OriginNorthingM) / Grid.BinSizeM))
                .ToList();
            PointTriangles.VisitCells(Positions, CellAspect: 1.0, Grid.Width, Grid.Height, Hit =>
            {
                DesignSample A = Samples[Hit.A];
                DesignSample B = Samples[Hit.B];
                DesignSample C = Samples[Hit.C];
                Cells[(Hit.Row * Grid.Width) + Hit.Column] = new TriangleCell(
                    (Hit.WeightA * A.ExistingM) + (Hit.WeightB * B.ExistingM) + (Hit.WeightC * C.ExistingM),
                    (Hit.WeightA * A.ProposedM) + (Hit.WeightB * B.ProposedM) + (Hit.WeightC * C.ProposedM),
                    HasElevation: true,
                    WithinReach: Hit.LongestSide * Grid.BinSizeM <= ReachM * COVER_FACTOR
                        && (!MeasuredOnly || (A.Measured && B.Measured && C.Measured)));
            });

            return Cells;
        }

        /// <summary>
        /// Squared distance from a point to a position.
        /// </summary>
        static private double DistanceSquared
            (
            DesignSample Sample,
            double EastingM,
            double NorthingM
            )
        {
            double Dx = Sample.EastingM - EastingM;
            double Dy = Sample.NorthingM - NorthingM;
            return (Dx * Dx) + (Dy * Dy);
        }

        /// <summary>
        /// What the triangles say about one cell of the grid.
        /// </summary>
        /// <param name="ExistingM">Existing ground elevation.</param>
        /// <param name="ProposedM">Proposed elevation.</param>
        /// <param name="HasElevation">False when no triangle covers the cell.</param>
        /// <param name="WithinReach">True when the triangle is small enough that a point is surely within reach.</param>
        private readonly record struct TriangleCell
            (
            double ExistingM,
            double ProposedM,
            bool HasElevation,
            bool WithinReach
            );

        /// <summary>
        /// Finds the nearest point within a fixed reach.
        /// </summary>
        private sealed class NearestSampleLookup
        {
            /// <summary>Points by the square they lie in. The squares are as wide as the reach.</summary>
            private readonly Dictionary<(int X, int Y), List<DesignSample>> _Squares = new Dictionary<(int X, int Y), List<DesignSample>>();

            private readonly double _ReachM;

            /// <summary>
            /// Sorts the points into squares.
            /// </summary>
            /// <param name="Samples">Points to look among.</param>
            /// <param name="ReachM">Furthest distance to look.</param>
            public NearestSampleLookup
                (
                IReadOnlyList<DesignSample> Samples,
                double ReachM
                )
            {
                _ReachM = ReachM;
                foreach (DesignSample Sample in Samples)
                {
                    (int X, int Y) Square = SquareOf(Sample.EastingM, Sample.NorthingM);
                    if (!_Squares.TryGetValue(Square, out List<DesignSample>? Members))
                        _Squares[Square] = Members = new List<DesignSample>();

                    Members.Add(Sample);
                }
            }

            /// <summary>
            /// Finds the nearest point.
            /// </summary>
            /// <param name="EastingM">Easting to look from.</param>
            /// <param name="NorthingM">Northing to look from.</param>
            /// <param name="Nearest">The point found.</param>
            /// <returns>False when no point is within reach.</returns>
            public bool TryFind
                (
                double EastingM,
                double NorthingM,
                out DesignSample Nearest
                )
            {
                Nearest = default;
                double Best = _ReachM * _ReachM;
                bool Found = false;
                (int X, int Y) = SquareOf(EastingM, NorthingM);
                for (int Sy = Y - 1; Sy <= Y + 1; Sy++)
                {
                    for (int Sx = X - 1; Sx <= X + 1; Sx++)
                    {
                        if (!_Squares.TryGetValue((Sx, Sy), out List<DesignSample>? Members))
                            continue;

                        foreach (DesignSample Sample in Members)
                        {
                            double DistanceSq = DistanceSquared(Sample, EastingM, NorthingM);
                            if (DistanceSq > Best)
                                continue;

                            Best = DistanceSq;
                            Nearest = Sample;
                            Found = true;
                        }
                    }
                }

                return Found;
            }

            private (int X, int Y) SquareOf
                (
                double EastingM,
                double NorthingM
                )
            {
                return ((int)Math.Floor(EastingM / _ReachM), (int)Math.Floor(NorthingM / _ReachM));
            }
        }
    }
}