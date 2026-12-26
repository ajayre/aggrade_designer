namespace AgGradeDesigner.Core.Geo
{
    /// <summary>
    /// A closed ring sorted into bands by its Y value, so that a test looks only at the edges beside the point.
    /// It gives the same answers as <see cref="BoundaryMask"/>, which looks at every edge.
    /// </summary>
    internal sealed class BoundaryRingLookup
    {
        private const int FEWEST_BANDS = 16;
        private const int MOST_BANDS = 4096;

        /// <summary>Ring vertices. X runs east and Y runs north.</summary>
        private readonly (double X, double Y)[] _Ring;

        /// <summary>For each band, the edges that touch it. An edge has the number of its end vertex.</summary>
        private readonly int[][] _Bands;

        private readonly double _MinY = double.MaxValue;
        private readonly double _MaxY = double.MinValue;
        private readonly double _BandsPerUnit;

        /// <summary>
        /// Sorts the edges into bands.
        /// </summary>
        /// <param name="Ring">Ring vertices.</param>
        private BoundaryRingLookup
            (
            (double X, double Y)[] Ring
            )
        {
            _Ring = Ring;
            foreach ((double _, double Y) in Ring)
            {
                _MinY = Math.Min(_MinY, Y);
                _MaxY = Math.Max(_MaxY, Y);
            }

            _Bands = new int[Math.Clamp(Ring.Length, FEWEST_BANDS, MOST_BANDS)][];
            _BandsPerUnit = _MaxY > _MinY ? _Bands.Length / (_MaxY - _MinY) : 0.0;
            List<int>[] Bands = new List<int>[_Bands.Length];
            for (int Band = 0; Band < Bands.Length; Band++)
                Bands[Band] = new List<int>();

            for (int Edge = 0; Edge < Ring.Length; Edge++)
            {
                ((double _, double FromY), (double _, double ToY)) = EdgeAt(Edge);
                int Last = BandOf(Math.Max(FromY, ToY));
                for (int Band = BandOf(Math.Min(FromY, ToY)); Band <= Last; Band++)
                    Bands[Band].Add(Edge);
            }

            for (int Band = 0; Band < Bands.Length; Band++)
                _Bands[Band] = Bands[Band].ToArray();
        }

        /// <summary>
        /// Prepares a ring in latitude and longitude. Test it with the longitude as X and the latitude as Y.
        /// </summary>
        /// <param name="Ring">Closed ring.</param>
        /// <returns>The lookup.</returns>
        static public BoundaryRingLookup FromLatLon
            (
            IReadOnlyList<(double Lat, double Lon)> Ring
            )
        {
            return new BoundaryRingLookup(Ring.Select(Vertex => (Vertex.Lon, Vertex.Lat)).ToArray());
        }

        /// <summary>
        /// Prepares a ring in easting and northing.
        /// </summary>
        /// <param name="Ring">Closed ring.</param>
        /// <returns>The lookup.</returns>
        static public BoundaryRingLookup FromMetres
            (
            IReadOnlyList<(double X, double Y)> Ring
            )
        {
            return new BoundaryRingLookup(Ring.ToArray());
        }

        /// <summary>
        /// Tests whether a point lies inside the ring.
        /// </summary>
        /// <param name="X">Easting or longitude.</param>
        /// <param name="Y">Northing or latitude.</param>
        /// <returns>True when inside. A ring of fewer than three vertices holds everything.</returns>
        public bool IsInside
            (
            double X,
            double Y
            )
        {
            if (_Ring.Length < GeoConstants.MIN_POLYGON_VERTICES)
                return true;

            if (!(Y >= _MinY && Y <= _MaxY))
                return false;

            bool Inside = false;
            foreach (int Edge in _Bands[BandOf(Y)])
            {
                ((double Xj, double Yj), (double Xi, double Yi)) = EdgeAt(Edge);
                if ((Yi > Y) == (Yj > Y))
                    continue;

                // Count edge crossings to the right of the test point for parity rule.
                double XAtY = ((Xj - Xi) * (Y - Yi) / ((Yj - Yi) + FieldConstants.EPSILON_FINE)) + Xi;
                if (X <= XAtY)
                    Inside = !Inside;
            }

            return Inside;
        }

        /// <summary>
        /// Finds the edges that a line between two Y values could cross.
        /// </summary>
        /// <param name="FromY">Y of one end.</param>
        /// <param name="ToY">Y of the other end.</param>
        /// <returns>Edge numbers, each once.</returns>
        public IEnumerable<int> EdgesBetween
            (
            double FromY,
            double ToY
            )
        {
            // One band more on each side, so rounding cannot leave out an edge that just touches.
            int First = Math.Max(0, BandOf(Math.Min(FromY, ToY)) - 1);
            int Last = Math.Min(_Bands.Length - 1, BandOf(Math.Max(FromY, ToY)) + 1);
            HashSet<int> Edges = new HashSet<int>();
            for (int Band = First; Band <= Last; Band++)
                Edges.UnionWith(_Bands[Band]);

            return Edges;
        }

        /// <summary>
        /// Gives the ends of an edge.
        /// </summary>
        /// <param name="Edge">Edge number.</param>
        /// <returns>The vertex it comes from and the vertex it goes to.</returns>
        public ((double X, double Y) From, (double X, double Y) To) EdgeAt
            (
            int Edge
            )
        {
            return (_Ring[Edge == 0 ? _Ring.Length - 1 : Edge - 1], _Ring[Edge]);
        }

        private int BandOf
            (
            double Y
            )
        {
            return Math.Clamp((int)((Y - _MinY) * _BandsPerUnit), 0, _Bands.Length - 1);
        }
    }
}
