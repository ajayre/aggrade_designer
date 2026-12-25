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
        /// <summary>Latitude of the pivot point in degrees.</summary>
        public double Latitude { get; set; }

        /// <summary>Longitude of the pivot point in degrees.</summary>
        public double Longitude { get; set; }

        /// <summary>Length of the arm in metres.</summary>
        public double ArmM { get; set; }

        /// <summary>Distance the landplane has to stay from the pivot point, in metres.</summary>
        public double KeepAwayM { get; set; }

        /// <summary>Where to park the arm, in order.</summary>
        public List<HaulPivotStopDto> Stops { get; set; } = new List<HaulPivotStopDto>();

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
