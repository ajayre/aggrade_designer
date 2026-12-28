using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Slices;

namespace AgGradeDesigner.Core.Design
{
    /// <summary>
    /// Directions and distances from a ridge line, on the same metre grid the design is calculated on.
    /// </summary>
    public sealed class RidgeGeometry
    {
        /// <summary>Largest difference in grade along the ridge between the two areas, in percent. It is 10 mm in a kilometre.</summary>
        public const double MATCH_TOLERANCE_PERCENT = 0.001;

        /// <summary>Turn from the ridge to the direction straight away from it, in degrees.</summary>
        private const double SQUARE_TURN_DEG = 90.0;

        /// <summary>Multiplier from a gradient to a slope in percent.</summary>
        private const double PERCENT = 100.0;

        // The line is measured between two places well inside the field, because its ends can be past the edge of the UTM zone.
        private const double MEASURE_FROM = 0.25;
        private const double MEASURE_TO = 0.75;

        /// <summary>Smallest share of a cross slope that has to run along the ridge before it can be used to match the areas.</summary>
        private const double MIN_CROSS_SHARE = 0.05;

        private readonly double _EastingM;
        private readonly double _NorthingM;
        private readonly double _AlongE;
        private readonly double _AlongN;

        /// <summary>
        /// Measures a ridge line.
        /// </summary>
        /// <param name="Ends">Where the ridge starts and ends.</param>
        public RidgeGeometry
            (
            SliceEnds Ends
            )
        {
            UTM.UTMCoordinate From = PlaceOn(Ends, MEASURE_FROM);
            UTM.UTMCoordinate To = PlaceOn(Ends, MEASURE_TO);
            double East = To.Easting - From.Easting;
            double North = To.Northing - From.Northing;
            double Length = Math.Sqrt((East * East) + (North * North));
            _EastingM = From.Easting;
            _NorthingM = From.Northing;
            _AlongE = Length > 0.0 ? East / Length : 0.0;
            _AlongN = Length > 0.0 ? North / Length : 1.0;
        }

        /// <summary>Direction the line runs, in degrees clockwise from north, 0 to 360.</summary>
        public double BearingDeg => Normalize(Math.Atan2(_AlongE, _AlongN) * FieldConstants.DEGREES_PER_RADIAN / Math.PI);

        /// <summary>Angle of the ridge in degrees clockwise from north, 0 to 180. A ridge has no front, so 30 and 210 are the same.</summary>
        public double AngleDeg => BearingDeg % FieldConstants.DEGREES_PER_RADIAN;

        /// <summary>Direction straight away from the ridge into area A, in degrees clockwise from north.</summary>
        public double AwayDegA => Normalize(BearingDeg - SQUARE_TURN_DEG);

        /// <summary>Direction straight away from the ridge into area B, in degrees clockwise from north.</summary>
        public double AwayDegB => Normalize(BearingDeg + SQUARE_TURN_DEG);

        /// <summary>
        /// Brings an angle into the range 0 to 360.
        /// </summary>
        /// <param name="Degrees">Angle in degrees.</param>
        /// <returns>Same direction, at least 0 and less than 360.</returns>
        static public double Normalize
            (
            double Degrees
            )
        {
            return ((Degrees % FieldConstants.DEGREES_FULL_CIRCLE) + FieldConstants.DEGREES_FULL_CIRCLE) % FieldConstants.DEGREES_FULL_CIRCLE;
        }

        /// <summary>
        /// Makes a moved line run the same way as before, so area A stays on its own side when the ridge is turned past north.
        /// </summary>
        /// <param name="Moved">Line after it was moved. Slice lines always run from west to east.</param>
        /// <param name="Before">Line before it was moved.</param>
        /// <returns>The moved line, with its ends swapped when it ran the other way.</returns>
        static public SliceEnds KeepDirection
            (
            SliceEnds Moved,
            SliceEnds Before
            )
        {
            double Shrink = Math.Cos(Moved.StartLatitude * Math.PI / FieldConstants.DEGREES_PER_RADIAN);
            double East = (Moved.EndLongitude - Moved.StartLongitude) * (Before.EndLongitude - Before.StartLongitude) * Shrink * Shrink;
            double North = (Moved.EndLatitude - Moved.StartLatitude) * (Before.EndLatitude - Before.StartLatitude);
            return East + North >= 0.0
                ? Moved
                : new SliceEnds(Moved.EndLatitude, Moved.EndLongitude, Moved.StartLatitude, Moved.StartLongitude);
        }

        /// <summary>
        /// Measures a place from the ridge line.
        /// </summary>
        /// <param name="EastingM">Easting in metres.</param>
        /// <param name="NorthingM">Northing in metres.</param>
        /// <returns>Metres along the ridge, and metres away from it. Area A is positive.</returns>
        public (double AlongM, double AwayM) Measure
            (
            double EastingM,
            double NorthingM
            )
        {
            double East = EastingM - _EastingM;
            double North = NorthingM - _NorthingM;
            return ((East * _AlongE) + (North * _AlongN), (North * _AlongE) - (East * _AlongN));
        }

        /// <summary>
        /// Finds a place measured from the ridge line.
        /// </summary>
        /// <param name="AlongM">Metres along the ridge.</param>
        /// <param name="AwayM">Metres away from it. Area A is positive.</param>
        /// <returns>Easting and northing in metres.</returns>
        public (double EastingM, double NorthingM) PlaceAt
            (
            double AlongM,
            double AwayM
            )
        {
            return (_EastingM + (_AlongE * AlongM) - (_AlongN * AwayM), _NorthingM + (_AlongN * AlongM) + (_AlongE * AwayM));
        }

        /// <summary>
        /// Finds how far a grid cell reaches from its middle towards the ridge.
        /// </summary>
        /// <param name="CellM">Width of the cell in metres.</param>
        /// <returns>Metres, measured straight away from the ridge.</returns>
        public double CellReachM
            (
            double CellM
            )
        {
            return CellM * FieldConstants.BIN_CENTER_OFFSET * (Math.Abs(_AlongE) + Math.Abs(_AlongN));
        }

        /// <summary>
        /// Splits the slopes of an area into the part along the ridge and the part away from it.
        /// </summary>
        /// <param name="Area">Design settings of the area.</param>
        /// <param name="IsAreaA">True for area A.</param>
        /// <returns>Rise in metres per metre along the ridge, and away from it into the area.</returns>
        public (double Along, double Away) Resolve
            (
            DesignArea Area,
            bool IsAreaA
            )
        {
            FieldCreator.ComputePlaneSlopes(Area.MainSlopePercent, Area.CrossSlopePercent, Area.MainSlopeDirectionDeg, out double A, out double B);
            double TowardsA = (B * _AlongE) - (A * _AlongN);
            return ((A * _AlongE) + (B * _AlongN), IsAreaA ? TowardsA : -TowardsA);
        }

        /// <summary>
        /// Finds how much steeper area A climbs along the ridge than area B. The areas only meet at one height when it is zero.
        /// </summary>
        /// <param name="AreaA">Settings of area A.</param>
        /// <param name="AreaB">Settings of area B.</param>
        /// <returns>Difference in percent.</returns>
        public double MismatchPercent
            (
            DesignArea AreaA,
            DesignArea AreaB
            )
        {
            return (Resolve(AreaA, IsAreaA: true).Along - Resolve(AreaB, IsAreaA: false).Along) * PERCENT;
        }

        /// <summary>
        /// Finds the cross slope that makes area B meet area A along the whole ridge.
        /// </summary>
        /// <param name="AreaA">Settings of area A.</param>
        /// <param name="AreaB">Settings of area B.</param>
        /// <returns>Cross slope of area B in percent, or null when its cross slope runs away from the ridge and cannot do it.</returns>
        public double? MatchingCrossPercentB
            (
            DesignArea AreaA,
            DesignArea AreaB
            )
        {
            double Share = Resolve(AreaB with { MainSlopePercent = 0.0, CrossSlopePercent = PERCENT }, IsAreaA: false).Along;
            if (Math.Abs(Share) < MIN_CROSS_SHARE)
                return null;

            double FromMain = Resolve(AreaB with { CrossSlopePercent = 0.0 }, IsAreaA: false).Along;
            return (Resolve(AreaA, IsAreaA: true).Along - FromMain) / Share * PERCENT;
        }

        /// <summary>
        /// Finds a place on the line.
        /// </summary>
        /// <param name="Ends">Ends of the line.</param>
        /// <param name="Along">Share of the length, 0 to 1.</param>
        /// <returns>Place in metres.</returns>
        static private UTM.UTMCoordinate PlaceOn
            (
            SliceEnds Ends,
            double Along
            )
        {
            return UTM.FromLatLon(
                Ends.StartLatitude + ((Ends.EndLatitude - Ends.StartLatitude) * Along),
                Ends.StartLongitude + ((Ends.EndLongitude - Ends.StartLongitude) * Along));
        }
    }
}
