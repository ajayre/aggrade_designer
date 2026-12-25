using Avalonia.Media;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// One place to park the pivot arm, in the statistics panel.
    /// </summary>
    /// <param name="Hauls">Hauls driven while it is there.</param>
    /// <param name="Bearing">Where the arm points.</param>
    /// <param name="Turn">How to turn it to get there, or empty for the first place.</param>
    /// <param name="Weight">Bold for the place the arm is in now.</param>
    public sealed record PivotStopRow
        (
        string Hauls,
        string Bearing,
        string Turn,
        FontWeight Weight
        )
    {
        /// <summary>Whether there is a turn to show.</summary>
        public bool HasTurn => Turn.Length > 0;
    }
}
