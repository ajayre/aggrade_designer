using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// The outlines of a project's obstructions in project metres, as the haul engine gets them.
    /// It is a copy, so a background thread can use it while the user goes on editing.
    /// Two are equal when they have the same outlines in the same order.
    /// </summary>
    public sealed class ObstructionRings : IEquatable<ObstructionRings>
    {
        /// <summary>Corners this close together are the same. It is far finer than a click.</summary>
        private const double SAME_PLACE_M = 0.001;

        /// <summary>From the corner of a bin to its middle, in bins.</summary>
        private const double BIN_MIDDLE = 0.5;

        /// <summary>One ring of corners for each obstruction.</summary>
        private readonly List<List<(double X, double Y)>> _Rings;

        /// <summary>
        /// Keeps a set of rings.
        /// </summary>
        /// <param name="Rings">Rings in project metres.</param>
        public ObstructionRings
            (
            IEnumerable<IEnumerable<(double X, double Y)>> Rings
            )
        {
            _Rings = Rings.Select(Ring => Ring.ToList()).ToList();
        }

        /// <summary>One ring of corners for each obstruction, in project metres.</summary>
        public IReadOnlyList<List<(double X, double Y)>> Rings => _Rings;

        /// <summary>
        /// Projects the obstructions of a project. One without an inside is left out.
        /// </summary>
        /// <param name="Features">Committed features.</param>
        /// <returns>The outlines.</returns>
        static public ObstructionRings FromFeatures
            (
            FieldFeatureSet Features
            )
        {
            // The views build on background threads, so this reads a copy in case one is added meanwhile.
            return new ObstructionRings(Features.Obstructions.ToArray()
                .Where(Obstruction => Obstruction.Vertices.Count >= FieldFeatureSet.MIN_OBSTRUCTION_VERTICES)
                .Select(Obstruction => Obstruction.Vertices.Select(Vertex =>
                {
                    UTM.UTMCoordinate Point = UTM.FromLatLon(Vertex.Latitude, Vertex.Longitude);
                    return (Point.Easting, Point.Northing);
                })));
        }

        /// <summary>
        /// Tells whether a place is inside any of the outlines.
        /// </summary>
        /// <param name="X">Easting in metres.</param>
        /// <param name="Y">Northing in metres.</param>
        /// <returns>True inside an obstruction.</returns>
        public bool Contains
            (
            double X,
            double Y
            )
        {
            foreach (List<(double X, double Y)> Ring in _Rings)
            {
                // A ring too short to have an inside would otherwise count as the whole field.
                if ((Ring.Count >= FieldFeatureSet.MIN_OBSTRUCTION_VERTICES) && BoundaryMask.IsInsideBoundary(X, Y, Ring))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Tells whether the middle of a design bin is inside any of the outlines.
        /// </summary>
        /// <param name="Grid">Design grid the bin belongs to.</param>
        /// <param name="Bin">Bin to look at.</param>
        /// <returns>True inside an obstruction.</returns>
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
            ObstructionRings? Other
            )
        {
            return (Other != null) &&
                (_Rings.Count == Other._Rings.Count) &&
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
            return Equals(Other as ObstructionRings);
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
            List<(double X, double Y)> First,
            List<(double X, double Y)> Second
            )
        {
            return (First.Count == Second.Count) &&
                First.Zip(Second).All(Pair =>
                    (Math.Abs(Pair.First.X - Pair.Second.X) < SAME_PLACE_M) &&
                    (Math.Abs(Pair.First.Y - Pair.Second.Y) < SAME_PLACE_M));
        }
    }
}
