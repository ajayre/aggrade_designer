using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// The edge of the field as a line to put things on: the field boundary, and round the ignored areas in it.
    /// </summary>
    public sealed class FieldEdgeLine
    {
        /// <summary>One closed ring, with the distance along it to each corner.</summary>
        private sealed record Ring((double X, double Y)[] Corners, double[] At, double LengthM);

        /// <summary>A place on a ring.</summary>
        private readonly record struct Place(int Ring, double AtM, double X, double Y, double AwayM);

        private readonly List<Ring> _Rings = new List<Ring>();
        private readonly int _Zone;
        private readonly bool _IsNorthern;

        /// <summary>
        /// Takes over the rings of a field.
        /// </summary>
        /// <param name="Boundary">Field boundary, in decimal degrees.</param>
        /// <param name="Ignored">Areas inside it that are outside the field.</param>
        public FieldEdgeLine
            (
            IReadOnlyList<(double Lat, double Lon)> Boundary,
            ExclusionRings Ignored
            )
        {
            UTM.UTMCoordinate First = UTM.FromLatLon(Boundary[0].Lat, Boundary[0].Lon);
            _Zone = First.Zone;
            _IsNorthern = First.IsNorthernHemisphere;
            AddRing(Boundary.Select(Corner =>
            {
                UTM.UTMCoordinate Point = UTM.FromLatLon(Corner.Lat, Corner.Lon);
                return (Point.Easting, Point.Northing);
            }));
            foreach (List<(double X, double Y)> Area in Ignored.Rings)
                AddRing(Area);
        }

        /// <summary>
        /// Finds the edge of a project's field.
        /// </summary>
        /// <param name="Project">Open project.</param>
        /// <returns>The edge, or null when there is no field yet.</returns>
        public static FieldEdgeLine? ForProject
            (
            ProjectDocument Project
            )
        {
            List<(double Lat, double Lon)>? Boundary = FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid);
            return (Boundary == null) || (Boundary.Count < GeoConstants.MIN_POLYGON_VERTICES)
                ? null
                : new FieldEdgeLine(Boundary, ExclusionRings.FromFeatures(Project.Features).Ignored);
        }

        /// <summary>
        /// Finds the place on the edge nearest to a click.
        /// </summary>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <returns>The place on the edge.</returns>
        public FeatureVertex Snap
            (
            double Latitude,
            double Longitude
            )
        {
            Place Found = Nearest(Latitude, Longitude);
            return ToVertex(Found.X, Found.Y);
        }

        /// <summary>
        /// Measures from a place to the nearest part of the edge.
        /// </summary>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <returns>Metres.</returns>
        public double DistanceM
            (
            double Latitude,
            double Longitude
            )
        {
            return Nearest(Latitude, Longitude).AwayM;
        }

        /// <summary>
        /// Follows the edge from click to click, the short way round.
        /// </summary>
        /// <param name="Clicks">Places on or near the edge.</param>
        /// <returns>The places, with every corner of the edge between them.</returns>
        public List<FeatureVertex> Along
            (
            IReadOnlyList<FeatureVertex> Clicks
            )
        {
            List<FeatureVertex> Path = new List<FeatureVertex>();
            Place? Before = null;
            foreach (FeatureVertex Click in Clicks)
            {
                Place Now = Nearest(Click.Latitude, Click.Longitude);
                if (Before is Place From)
                {
                    // Two clicks on different rings have no edge between them.
                    if (From.Ring != Now.Ring)
                        continue;

                    foreach ((double X, double Y) in CornersBetween(_Rings[Now.Ring], From.AtM, Now.AtM))
                        Path.Add(ToVertex(X, Y));
                }

                Path.Add(ToVertex(Now.X, Now.Y));
                Before = Now;
            }

            return Path;
        }

        private void AddRing
            (
            IEnumerable<(double X, double Y)> Corners
            )
        {
            List<(double X, double Y)> Kept = new List<(double X, double Y)>();
            foreach ((double X, double Y) Corner in Corners)
            {
                if ((Kept.Count == 0) || (Distance(Kept[^1], Corner) > 0.0))
                    Kept.Add(Corner);
            }

            if ((Kept.Count > 1) && (Distance(Kept[0], Kept[^1]) == 0.0))
                Kept.RemoveAt(Kept.Count - 1);
            if (Kept.Count < GeoConstants.MIN_POLYGON_VERTICES)
                return;

            double[] At = new double[Kept.Count];
            for (int Index = 1; Index < Kept.Count; Index++)
                At[Index] = At[Index - 1] + Distance(Kept[Index - 1], Kept[Index]);
            _Rings.Add(new Ring(Kept.ToArray(), At, At[^1] + Distance(Kept[^1], Kept[0])));
        }

        private Place Nearest
            (
            double Latitude,
            double Longitude
            )
        {
            UTM.UTMCoordinate Point = UTM.FromLatLon(Latitude, Longitude);
            Place Best = new Place(0, 0.0, Point.Easting, Point.Northing, double.PositiveInfinity);
            for (int Number = 0; Number < _Rings.Count; Number++)
            {
                Ring Each = _Rings[Number];
                for (int Index = 0; Index < Each.Corners.Length; Index++)
                {
                    (double X, double Y) A = Each.Corners[Index];
                    (double X, double Y) B = Each.Corners[(Index + 1) % Each.Corners.Length];
                    double Length = Distance(A, B);
                    double Along = Math.Clamp((((Point.Easting - A.X) * (B.X - A.X)) + ((Point.Northing - A.Y) * (B.Y - A.Y))) / Length, 0.0, Length);
                    (double X, double Y) On = (A.X + ((B.X - A.X) * Along / Length), A.Y + ((B.Y - A.Y) * Along / Length));
                    double Away = Distance(On, (Point.Easting, Point.Northing));
                    if (Away < Best.AwayM)
                        Best = new Place(Number, Each.At[Index] + Along, On.X, On.Y, Away);
                }
            }

            return Best;
        }

        /// <summary>
        /// Lists the corners passed on the short way from one place on a ring to another.
        /// </summary>
        private static IEnumerable<(double X, double Y)> CornersBetween
            (
            Ring On,
            double FromM,
            double ToM
            )
        {
            double Forward = (ToM - FromM + On.LengthM) % On.LengthM;
            bool Ahead = Forward <= On.LengthM / 2.0;
            double Length = Ahead ? Forward : On.LengthM - Forward;
            return Enumerable.Range(0, On.Corners.Length)
                .Select(Index => (Corner: On.Corners[Index], Passed: ((Ahead ? On.At[Index] - FromM : FromM - On.At[Index]) + On.LengthM) % On.LengthM))
                .Where(Each => (Each.Passed > 0.0) && (Each.Passed < Length))
                .OrderBy(Each => Each.Passed)
                .Select(Each => Each.Corner);
        }

        private FeatureVertex ToVertex
            (
            double X,
            double Y
            )
        {
            UTM.ToLatLon(_Zone, _IsNorthern, X, Y, out double Latitude, out double Longitude);
            return new FeatureVertex(Latitude, Longitude);
        }

        private static double Distance
            (
            (double X, double Y) A,
            (double X, double Y) B
            )
        {
            return Math.Sqrt(((A.X - B.X) * (A.X - B.X)) + ((A.Y - B.Y) * (A.Y - B.Y)));
        }
    }
}
