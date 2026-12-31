using AgGradeDesigner.Core;
using AgGradeDesigner.Core.Geo;

namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// The center pivot of the field: where it stands, how long and wide its arm is, and which way the arm points.
    /// </summary>
    public sealed class PivotFeature
    {
        /// <summary>Id used while the pivot is edited. A field has one pivot, so it needs no number.</summary>
        public const string ID = "pivot";

        /// <summary>Width of a new arm over its wheels, in metres. Fourteen feet.</summary>
        public const double DEFAULT_ARM_WIDTH_M = 14.0 * FieldConstants.METERS_PER_FOOT;

        /// <summary>Degrees in a full turn.</summary>
        public const double FULL_TURN_DEG = 360.0;

        private double _AngleDeg;

        /// <summary>Latitude of the pivot point in decimal degrees.</summary>
        public double Latitude { get; set; }

        /// <summary>Longitude of the pivot point in decimal degrees.</summary>
        public double Longitude { get; set; }

        /// <summary>Length of the arm in metres.</summary>
        public double ArmLengthM { get; set; }

        /// <summary>True when the arm is kept as long as fits in the field.</summary>
        public bool IsFitted { get; set; } = true;

        /// <summary>Width of the arm over its wheels, in metres.</summary>
        public double ArmWidthM { get; set; } = DEFAULT_ARM_WIDTH_M;

        /// <summary>Compass direction the arm points, in degrees from 0 up to 360.</summary>
        public double AngleDeg
        {
            get => _AngleDeg;
            set => _AngleDeg = ((value % FULL_TURN_DEG) + FULL_TURN_DEG) % FULL_TURN_DEG;
        }

        /// <summary>
        /// Copies the pivot.
        /// </summary>
        /// <returns>Independent copy.</returns>
        public PivotFeature Clone
            (
            )
        {
            return (PivotFeature)MemberwiseClone();
        }

        /// <summary>
        /// Makes the arm as long as fits in the field, when that is what the user chose.
        /// The far corners of the arm stay inside at every angle. The haul engine uses the same rule.
        /// </summary>
        /// <param name="Edge">Field edge, or null to leave the length as it is.</param>
        public void Fit
            (
            FieldEdgeLine? Edge
            )
        {
            if (!IsFitted || (Edge == null))
                return;

            double HalfWidthM = ArmWidthM / 2.0;
            ArmLengthM = Math.Max(HalfWidthM, Edge.DistanceM(Latitude, Longitude) - HalfWidthM);
        }

        /// <summary>
        /// Lists places round the circle the end of the arm travels.
        /// </summary>
        /// <param name="Latitude">Latitude of the pivot point in decimal degrees.</param>
        /// <param name="Longitude">Longitude of the pivot point in decimal degrees.</param>
        /// <param name="ArmLengthM">Length of the arm in metres.</param>
        /// <param name="Count">Number of places. The last one is next to the first.</param>
        /// <returns>The places, clockwise from north.</returns>
        static public List<FeatureVertex> Circle
            (
            double Latitude,
            double Longitude,
            double ArmLengthM,
            int Count
            )
        {
            return Around(
                Latitude,
                Longitude,
                Enumerable.Range(0, Count).Select(Index =>
                {
                    (double Sin, double Cos) = Math.SinCos(2.0 * Math.PI * Index / Count);
                    return (ArmLengthM * Sin, ArmLengthM * Cos);
                }));
        }

        /// <summary>
        /// Lists places along the arm, or along a line beside it.
        /// </summary>
        /// <param name="Latitude">Latitude of the pivot point in decimal degrees.</param>
        /// <param name="Longitude">Longitude of the pivot point in decimal degrees.</param>
        /// <param name="ArmLengthM">Length of the arm in metres.</param>
        /// <param name="AngleDeg">Compass direction the arm points, in degrees.</param>
        /// <param name="RightM">How far the line is to the right of the middle of the arm, in metres. Less than zero is to the left.</param>
        /// <param name="Pieces">Number of pieces to split the line into.</param>
        /// <returns>The places, from the pivot point outward.</returns>
        static public List<FeatureVertex> ArmLine
            (
            double Latitude,
            double Longitude,
            double ArmLengthM,
            double AngleDeg,
            double RightM,
            int Pieces
            )
        {
            (double Sin, double Cos) = Math.SinCos(AngleDeg * Math.PI / (FULL_TURN_DEG / 2.0));
            return Around(
                Latitude,
                Longitude,
                Enumerable.Range(0, Pieces + 1).Select(Index =>
                {
                    double OutM = ArmLengthM * Index / Pieces;
                    return ((OutM * Sin) + (RightM * Cos), (OutM * Cos) - (RightM * Sin));
                }));
        }

        /// <summary>
        /// Turns distances from the pivot point into places.
        /// </summary>
        private static List<FeatureVertex> Around
            (
            double Latitude,
            double Longitude,
            IEnumerable<(double EastM, double NorthM)> Steps
            )
        {
            UTM.UTMCoordinate Middle = UTM.FromLatLon(Latitude, Longitude);
            List<FeatureVertex> Places = new List<FeatureVertex>();
            foreach ((double EastM, double NorthM) in Steps)
            {
                UTM.ToLatLon(Middle.Zone, Middle.IsNorthernHemisphere, Middle.Easting + EastM, Middle.Northing + NorthM, out double Lat, out double Lon);
                Places.Add(new FeatureVertex(Lat, Lon));
            }

            return Places;
        }
    }
}
