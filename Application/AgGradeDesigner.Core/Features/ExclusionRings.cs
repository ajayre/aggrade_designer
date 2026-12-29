using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// The outlines of a project's exclusions in project metres, as the haul engine gets them.
    /// It is a copy, so a background thread can use it while the user goes on editing.
    /// Two are equal when they have the same outlines in the same order, and the same ones are ignored.
    /// </summary>
    public sealed class ExclusionRings : IEquatable<ExclusionRings>
    {
        /// <summary>Corners this close together are the same. It is far finer than a click.</summary>
        private const double SAME_PLACE_M = 0.001;

        /// <summary>From the corner of a bin to its middle, in bins.</summary>
        private const double BIN_MIDDLE = 0.5;

        /// <summary>Rows and columns of places looked at to measure an area.</summary>
        private const int AREA_STEPS = 400;

        /// <summary>One ring of corners for each exclusion.</summary>
        private readonly List<List<(double X, double Y)>> _Rings;

        /// <summary>For each ring, whether its area counts as outside the field.</summary>
        private readonly List<bool> _IsIgnored;

        /// <summary>No outlines.</summary>
        static public ExclusionRings None { get; } = new ExclusionRings(Array.Empty<List<(double X, double Y)>>());

        /// <summary>
        /// Keeps a set of rings.
        /// </summary>
        /// <param name="Rings">Rings in project metres.</param>
        /// <param name="IsIgnored">For each ring, whether its area counts as outside the field. Null when none does.</param>
        public ExclusionRings
            (
            IEnumerable<IEnumerable<(double X, double Y)>> Rings,
            IEnumerable<bool>? IsIgnored = null
            )
        {
            _Rings = Rings.Select(Ring => Ring.ToList()).ToList();
            _IsIgnored = IsIgnored?.ToList() ?? _Rings.Select(_ => false).ToList();
            Ignored = _IsIgnored.TrueForAll(Each => Each)
                ? this
                : new ExclusionRings(_Rings.Where((_, Index) => _IsIgnored[Index]), _IsIgnored.Where(Each => Each));
        }

        /// <summary>The outlines whose areas count as outside the field.</summary>
        public ExclusionRings Ignored { get; }

        /// <summary>One ring of corners for each exclusion, in project metres.</summary>
        public IReadOnlyList<List<(double X, double Y)>> Rings => _Rings;

        /// <summary>
        /// Projects the exclusions of a project. One without an inside is left out.
        /// </summary>
        /// <param name="Features">Committed features.</param>
        /// <returns>The outlines.</returns>
        static public ExclusionRings FromFeatures
            (
            FieldFeatureSet Features
            )
        {
            // The views build on background threads, so this reads a copy in case one is added meanwhile.
            List<ExclusionFeature> Areas = Features.Exclusions.ToArray()
                .Where(Exclusion => Exclusion.Vertices.Count >= FieldFeatureSet.MIN_EXCLUSION_VERTICES)
                .ToList();
            return new ExclusionRings(
                Areas.Select(Exclusion => Exclusion.Vertices.Select(Vertex =>
                {
                    UTM.UTMCoordinate Point = UTM.FromLatLon(Vertex.Latitude, Vertex.Longitude);
                    return (Point.Easting, Point.Northing);
                })),
                Areas.Select(Exclusion => Exclusion.IsIgnored));
        }

        /// <summary>
        /// Tells whether an outline is one of these.
        /// </summary>
        /// <param name="Ring">Corners in project metres.</param>
        /// <returns>True when one has the same corners.</returns>
        public bool HasRing
            (
            IReadOnlyList<(double X, double Y)> Ring
            )
        {
            return _Rings.Exists(Each => SameRing(Each, Ring));
        }

        /// <summary>
        /// Measures how much of a field is inside the outlines. Areas that overlap count once.
        /// </summary>
        /// <param name="Field">Field edge in project metres.</param>
        /// <returns>Square metres.</returns>
        public double AreaWithinM2
            (
            IReadOnlyList<(double X, double Y)> Field
            )
        {
            if (_Rings.Count == 0)
                return 0.0;

            double MinX = _Rings.Min(Ring => Ring.Min(Corner => Corner.X));
            double MinY = _Rings.Min(Ring => Ring.Min(Corner => Corner.Y));
            double StepX = (_Rings.Max(Ring => Ring.Max(Corner => Corner.X)) - MinX) / AREA_STEPS;
            double StepY = (_Rings.Max(Ring => Ring.Max(Corner => Corner.Y)) - MinY) / AREA_STEPS;
            int Inside = 0;
            Parallel.For(0, AREA_STEPS, Row =>
            {
                int Found = 0;
                for (int Col = 0; Col < AREA_STEPS; Col++)
                {
                    double X = MinX + ((Col + BIN_MIDDLE) * StepX);
                    double Y = MinY + ((Row + BIN_MIDDLE) * StepY);
                    Found += Contains(X, Y) && BoundaryMask.IsInsideBoundary(X, Y, Field) ? 1 : 0;
                }

                Interlocked.Add(ref Inside, Found);
            });
            return Inside * StepX * StepY;
        }

        /// <summary>
        /// Tells whether a place is inside any of the outlines.
        /// </summary>
        /// <param name="X">Easting in metres.</param>
        /// <param name="Y">Northing in metres.</param>
        /// <returns>True inside an exclusion.</returns>
        public bool Contains
            (
            double X,
            double Y
            )
        {
            foreach (List<(double X, double Y)> Ring in _Rings)
            {
                // A ring too short to have an inside would otherwise count as the whole field.
                if ((Ring.Count >= FieldFeatureSet.MIN_EXCLUSION_VERTICES) && BoundaryMask.IsInsideBoundary(X, Y, Ring))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Tells whether the middle of a design bin is inside any of the outlines.
        /// </summary>
        /// <param name="Grid">Design grid the bin belongs to.</param>
        /// <param name="Bin">Bin to look at.</param>
        /// <returns>True inside an exclusion.</returns>
        public bool ContainsBin
            (
            DesignGrid Grid,
            GridBinData Bin
            )
        {
            return (_Rings.Count > 0) && Contains(
                Grid.OriginEastingM + ((Bin.X + BIN_MIDDLE) * Grid.BinSizeM),
                Grid.OriginNorthingM + ((Bin.Y + BIN_MIDDLE) * Grid.BinSizeM));
        }

        /// <summary>
        /// Compares every corner.
        /// </summary>
        /// <param name="Other">Outlines to compare with.</param>
        /// <returns>True when nothing has moved, been added, or been removed.</returns>
        public bool Equals
            (
            ExclusionRings? Other
            )
        {
            return (Other != null) &&
                (_Rings.Count == Other._Rings.Count) &&
                _IsIgnored.SequenceEqual(Other._IsIgnored) &&
                _Rings.Zip(Other._Rings).All(Pair => SameRing(Pair.First, Pair.Second));
        }

        /// <summary>
        /// Compares with any object.
        /// </summary>
        /// <param name="Other">Object to compare with.</param>
        /// <returns>True for equal outlines.</returns>
        public override bool Equals
            (
            object? Other
            )
        {
            return Equals(Other as ExclusionRings);
        }

        /// <summary>
        /// Hashes the number of outlines. Corners compare with a tolerance, so they cannot be part of a hash.
        /// </summary>
        /// <returns>Hash code.</returns>
        public override int GetHashCode
            (
            )
        {
            return _Rings.Count;
        }

        /// <summary>
        /// Compares two rings corner by corner.
        /// </summary>
        /// <param name="First">One ring.</param>
        /// <param name="Second">The other ring.</param>
        /// <returns>True when every corner is in the same place.</returns>
        static private bool SameRing
            (
            IReadOnlyList<(double X, double Y)> First,
            IReadOnlyList<(double X, double Y)> Second
            )
        {
            return (First.Count == Second.Count) &&
                First.Zip(Second).All(Pair =>
                    (Math.Abs(Pair.First.X - Pair.Second.X) < SAME_PLACE_M) &&
                    (Math.Abs(Pair.First.Y - Pair.Second.Y) < SAME_PLACE_M));
        }
    }
}
