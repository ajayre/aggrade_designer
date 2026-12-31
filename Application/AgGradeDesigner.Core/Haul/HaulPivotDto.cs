using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// One place the pivot arm is parked, and the hauls driven while it is there.
    /// </summary>
    public sealed class HaulPivotStopDto
    {
        /// <summary>First haul, from 1.</summary>
        public int FirstHaul { get; set; }

        /// <summary>Last haul.</summary>
        public int LastHaul { get; set; }

        /// <summary>Compass direction the arm points, in degrees.</summary>
        public double BearingDeg { get; set; }

        /// <summary>How far to turn the arm to get here, clockwise when positive. Zero for the first place.</summary>
        public double TurnDeg { get; set; }
    }

    /// <summary>
    /// The center pivot the hauls were planned around.
    /// </summary>
    public sealed class HaulPivotDto
    {
        /// <summary>A pivot moved less than this is in the same place, in metres.</summary>
        private const double SAME_PLACE_M = 0.1;

        /// <summary>Arm sizes closer than this are the same, in metres.</summary>
        private const double SAME_SIZE_M = 0.01;

        /// <summary>Latitude of the pivot point in degrees.</summary>
        public double Latitude { get; set; }

        /// <summary>Longitude of the pivot point in degrees.</summary>
        public double Longitude { get; set; }

        /// <summary>Length of the arm in metres.</summary>
        public double ArmM { get; set; }

        /// <summary>Width of the arm over its wheels, in metres. A plan saved before this was kept has the usual one.</summary>
        public double ArmWidthM { get; set; } = PivotFeature.DEFAULT_ARM_WIDTH_M;

        /// <summary>Arm length asked for in metres, zero for as long as fits, or null in a plan saved before this was kept.</summary>
        public double? AskedArmM { get; set; }

        /// <summary>Distance the landplane has to stay from the pivot point, in metres.</summary>
        public double KeepAwayM { get; set; }

        /// <summary>Where to park the arm, in order.</summary>
        public List<HaulPivotStopDto> Stops { get; set; } = new List<HaulPivotStopDto>();

        /// <summary>
        /// Tells whether the plan was made around a pivot as it is now. The angle does not matter, because the plan says where to park the arm.
        /// </summary>
        /// <param name="Now">Pivot of the project.</param>
        /// <returns>False when the hauls have to be planned again.</returns>
        public bool IsPlannedAround
            (
            PivotFeature Now
            )
        {
            double AskedNowM = Now.IsFitted ? 0.0 : Now.ArmLengthM;
            return IsAt(Now) &&
                (Math.Abs(ArmWidthM - Now.ArmWidthM) < SAME_SIZE_M) &&
                (Math.Abs((AskedArmM ?? AskedNowM) - AskedNowM) < SAME_SIZE_M);
        }

        /// <summary>
        /// Tells whether a pivot stands where the plan has it.
        /// </summary>
        /// <param name="Now">Pivot of the project.</param>
        /// <returns>True when it is in the same place.</returns>
        public bool IsAt
            (
            PivotFeature Now
            )
        {
            UTM.UTMCoordinate A = UTM.FromLatLon(Latitude, Longitude);
            UTM.UTMCoordinate B = UTM.FromLatLon(Now.Latitude, Now.Longitude);
            return Math.Sqrt(Math.Pow(A.Easting - B.Easting, 2.0) + Math.Pow(A.Northing - B.Northing, 2.0)) < SAME_PLACE_M;
        }

        /// <summary>
        /// Finds where the arm is parked during a haul.
        /// </summary>
        /// <param name="Haul">Haul number, from 1.</param>
        /// <returns>Position in <see cref="Stops"/>, or -1.</returns>
        public int StopOf
            (
            int Haul
            )
        {
            return Stops.FindIndex(Stop => Haul >= Stop.FirstHaul && Haul <= Stop.LastHaul);
        }
    }
}
