using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Slices;

namespace AgGradeDesigner.Core.Design
{
    /// <summary>
    /// An arrow on the map that points down one slope of an area.
    /// </summary>
    /// <param name="IsAreaA">True for area A, and for the whole field without a ridge.</param>
    /// <param name="IsMain">True for the main slope, false for the cross slope.</param>
    /// <param name="Line">From the tail of the arrow to its tip.</param>
    /// <param name="Percent">Grade in percent, never negative. The arrow always points downhill.</param>
    public sealed record SlopeArrow(bool IsAreaA, bool IsMain, SliceEnds Line, double Percent);

    /// <summary>
    /// Lays out the slope arrows on both sides of a ridge, or in the middle of a field without one.
    /// </summary>
    static public class SlopeArrows
    {
        /// <summary>Smallest grade that gets an arrow, in percent. Less than this is level.</summary>
        private const double LEVEL_PERCENT = 0.0005;

        /// <summary>Turn to the opposite direction, in degrees.</summary>
        private const double OPPOSITE_TURN_DEG = 180.0;

        // Lengths are shares of the distance from the ridge to the middle of the area, where its name is.
        private const double TAIL_SHARE = 0.3;
        private const double MAIN_SHARE = 1.1;
        private const double CROSS_SHARE = 0.8;

        // Without a ridge the lengths are shares of the shorter side of the field.
        private const double FIELD_MAIN_SHARE = 0.3;
        private const double FIELD_CROSS_SHARE = 0.2;

        /// <summary>Length of the line that shows how far the design grid is turned from true north, in metres.</summary>
        private const double NORTH_LINE_M = 100.0;

        // A long arrow is made shorter until it fits in the field.
        private const double SHORTEN = 0.85;
        private const int MAX_SHORTENINGS = 12;

        /// <summary>Times the room another place must have before it is used instead of an earlier one.</summary>
        private const double MUCH_MORE_ROOM = 1.25;

        /// <summary>
        /// Places to try beside the name of area A, as shares of the length of the ridge. Area B tries the opposite ones,
        /// so the arrows of the two areas stay apart.
        /// </summary>
        static private readonly double[] SidewaysShares = { 0.2, -0.2, 0.12, -0.12, 0.0 };

        /// <summary>
        /// Lays out the arrows.
        /// </summary>
        /// <param name="Design">Design settings.</param>
        /// <param name="Field">Field the ridge crosses.</param>
        /// <returns>A main slope and a cross slope arrow for each area, without those that are level. Empty without a ridge.</returns>
        static public IReadOnlyList<SlopeArrow> Build
            (
            DesignParameters Design,
            SliceGeometry Field
            )
        {
            List<SlopeArrow> Arrows = new List<SlopeArrow>();
            if (Design.Ridge == null || Design.AreaB == null || Design.UseExistingTopology)
                return Arrows;

            // Slope directions are measured on the design grid, which is turned a little from true north. The map is not.
            SliceEnds Ends = Design.Ridge.Ends;
            double ToMapDeg = SliceGeometry.BearingDeg(Ends) - new RidgeGeometry(Ends).BearingDeg;
            AddArea(Arrows, Field, Ends, Design.ToAreaA(), IsAreaA: true, ToMapDeg);
            AddArea(Arrows, Field, Ends, Design.AreaB, IsAreaA: false, ToMapDeg);
            return Arrows;
        }

        /// <summary>
        /// Lays out the arrows of a field without a ridge. Both start in the middle of the field.
        /// </summary>
        /// <param name="Design">Design settings.</param>
        /// <param name="Field">Field.</param>
        /// <returns>
        /// The main slope and the cross slope arrow. A level slope has one too, the way it would fall with a positive grade,
        /// so its direction can be seen before the grade is typed. Empty with a ridge, or when the design copies the ground.
        /// </returns>
        static public IReadOnlyList<SlopeArrow> BuildWholeField
            (
            DesignParameters Design,
            SliceGeometry Field
            )
        {
            List<SlopeArrow> Arrows = new List<SlopeArrow>();
            if (Design.HasRidge || Design.UseExistingTopology || Field.MiddleOfField() is not (double Latitude, double Longitude))
                return Arrows;

            (double X, double Y) Tail = Field.ToMetres(Latitude, Longitude);
            (double Latitude, double Longitude) North = Field.ToLatLon(Tail.X, Tail.Y + NORTH_LINE_M);
            double ToMapDeg = -new RidgeGeometry(new SliceEnds(Latitude, Longitude, North.Latitude, North.Longitude)).BearingDeg;
            foreach ((bool IsMain, double Percent, double HeadingDeg, double LengthShare) in new[]
            {
                (true, Design.MainSlopePercent, Design.MainSlopeDirectionDeg, FIELD_MAIN_SHARE),
                (false, Design.CrossSlopePercent, Design.MainSlopeDirectionDeg + DesignParameters.CROSS_TURN_DEG, FIELD_CROSS_SHARE)
            })
            {
                double Radians = (HeadingDeg + ToMapDeg + (Percent < 0.0 ? OPPOSITE_TURN_DEG : 0.0)) * Math.PI / FieldConstants.DEGREES_PER_RADIAN;
                (double X, double Y) Way = (Math.Sin(Radians), Math.Cos(Radians));
                double FitM = FitLengthM(Field.IsInside, Tail, Way, Field.ShortSideM * LengthShare);
                if (FitM <= 0.0)
                    continue;

                (double Latitude, double Longitude) Tip = Field.ToLatLon(Tail.X + (Way.X * FitM), Tail.Y + (Way.Y * FitM));
                Arrows.Add(new SlopeArrow(true, IsMain, new SliceEnds(Latitude, Longitude, Tip.Latitude, Tip.Longitude), Math.Abs(Percent)));
            }

            return Arrows;
        }

        /// <summary>
        /// Lays out the arrows of one area. Both start at the same place, a little away from the ridge.
        /// </summary>
        /// <param name="Arrows">Receives the arrows.</param>
        /// <param name="Field">Field.</param>
        /// <param name="Ends">Ridge line.</param>
        /// <param name="Area">Settings of the area.</param>
        /// <param name="IsAreaA">True for area A.</param>
        /// <param name="ToMapDeg">Turn from the design grid to the map in degrees.</param>
        static private void AddArea
            (
            List<SlopeArrow> Arrows,
            SliceGeometry Field,
            SliceEnds Ends,
            DesignArea Area,
            bool IsAreaA,
            double ToMapDeg
            )
        {
            if (Field.MiddleOfSide(Ends, Left: IsAreaA) is not (double Latitude, double Longitude))
                return;

            (double X, double Y) Start = Field.ToMetres(Ends.StartLatitude, Ends.StartLongitude);
            (double X, double Y) End = Field.ToMetres(Ends.EndLatitude, Ends.EndLongitude);
            (double X, double Y) Middle = Field.ToMetres(Latitude, Longitude);
            double LengthM = Math.Sqrt(((End.X - Start.X) * (End.X - Start.X)) + ((End.Y - Start.Y) * (End.Y - Start.Y)));
            (double X, double Y) Along = ((End.X - Start.X) / LengthM, (End.Y - Start.Y) / LengthM);
            double FootM = ((Middle.X - Start.X) * Along.X) + ((Middle.Y - Start.Y) * Along.Y);
            (double X, double Y) Foot = (Start.X + (Along.X * FootM), Start.Y + (Along.Y * FootM));
            (double X, double Y) ToMiddle = (Middle.X - Foot.X, Middle.Y - Foot.Y);
            double DepthM = Math.Sqrt((ToMiddle.X * ToMiddle.X) + (ToMiddle.Y * ToMiddle.Y));

            List<(bool IsMain, (double X, double Y) Way, double LengthM, double Percent)> Slopes =
                new List<(bool IsMain, (double X, double Y) Way, double LengthM, double Percent)>();
            foreach ((bool IsMain, double Percent, double HeadingDeg, double LengthShare) in new[]
            {
                (true, Area.MainSlopePercent, Area.MainSlopeDirectionDeg, MAIN_SHARE),
                (false, Area.CrossSlopePercent, Area.MainSlopeDirectionDeg + DesignParameters.CROSS_TURN_DEG, CROSS_SHARE)
            })
            {
                if (Math.Abs(Percent) < LEVEL_PERCENT)
                    continue;

                double Radians = (HeadingDeg + ToMapDeg + (Percent < 0.0 ? OPPOSITE_TURN_DEG : 0.0)) * Math.PI / FieldConstants.DEGREES_PER_RADIAN;
                Slopes.Add((IsMain, (Math.Sin(Radians), Math.Cos(Radians)), DepthM * LengthShare, Math.Abs(Percent)));
            }

            if (Slopes.Count == 0)
                return;

            (double X, double Y) BestTail = Middle;
            double BestRoomM = -1.0;
            // An arrow that runs back to the ridge ends before it, because the ground falls another way on the other side.
            bool HasRoomAt
                (
                (double X, double Y) Tip
                )
            {
                return Field.IsInside(Tip) &&
                    (((Tip.X - Foot.X) * ToMiddle.X) + ((Tip.Y - Foot.Y) * ToMiddle.Y)) > 0.0;
            }

            foreach (double Share in SidewaysShares)
            {
                double Sideways = IsAreaA ? Share : -Share;
                (double X, double Y) Tail = (
                    Foot.X + (ToMiddle.X * TAIL_SHARE) + (Along.X * Sideways * LengthM),
                    Foot.Y + (ToMiddle.Y * TAIL_SHARE) + (Along.Y * Sideways * LengthM));
                if (!HasRoomAt(Tail))
                    continue;

                double RoomM = Slopes.Sum(Slope => FitLengthM(HasRoomAt, Tail, Slope.Way, Slope.LengthM));
                if (BestRoomM < 0.0 || RoomM > BestRoomM * MUCH_MORE_ROOM)
                {
                    BestRoomM = RoomM;
                    BestTail = Tail;
                }
            }

            (double Latitude, double Longitude) From = Field.ToLatLon(BestTail.X, BestTail.Y);
            foreach ((bool IsMain, (double X, double Y) Way, double WantedM, double Percent) in Slopes)
            {
                double FitM = FitLengthM(HasRoomAt, BestTail, Way, WantedM);
                if (FitM <= 0.0)
                    continue;

                (double Latitude, double Longitude) To = Field.ToLatLon(BestTail.X + (Way.X * FitM), BestTail.Y + (Way.Y * FitM));
                Arrows.Add(new SlopeArrow(IsAreaA, IsMain, new SliceEnds(From.Latitude, From.Longitude, To.Latitude, To.Longitude), Percent));
            }
        }

        /// <summary>
        /// Shortens an arrow until its tip is in its own area.
        /// </summary>
        /// <param name="HasRoomAt">Tells whether a place in metres is in the area.</param>
        /// <param name="Tail">Tail of the arrow in metres.</param>
        /// <param name="Way">Unit direction of the arrow.</param>
        /// <param name="WantedM">Length without the edge in the way, in metres.</param>
        /// <returns>Length in metres, or zero when there is no room.</returns>
        static private double FitLengthM
            (
            Func<(double X, double Y), bool> HasRoomAt,
            (double X, double Y) Tail,
            (double X, double Y) Way,
            double WantedM
            )
        {
            double LengthM = WantedM;
            for (int Shortening = 0; Shortening < MAX_SHORTENINGS; Shortening++)
            {
                if (HasRoomAt((Tail.X + (Way.X * LengthM), Tail.Y + (Way.Y * LengthM))))
                    return LengthM;

                LengthM *= SHORTEN;
            }

            return 0.0;
        }
    }
}
