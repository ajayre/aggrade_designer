using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Slices
{
    /// <summary>
    /// A named place on the map that also shows on cross sections.
    /// </summary>
    /// <param name="Name">Name of the place.</param>
    /// <param name="IsBenchmark">True for a benchmark, false for a reference point.</param>
    /// <param name="Latitude">Latitude in decimal degrees.</param>
    /// <param name="Longitude">Longitude in decimal degrees.</param>
    /// <param name="HeightM">Height in metres, or null when the place has none of its own and sits on the existing ground.</param>
    public readonly record struct SlicePlace(string Name, bool IsBenchmark, double Latitude, double Longitude, double? HeightM)
    {
        /// <summary>
        /// Lists the benchmarks and reference points that the map shows.
        /// </summary>
        /// <param name="Project">Open project.</param>
        /// <returns>Benchmarks when they are turned on, then reference points.</returns>
        public static List<SlicePlace> ShownOnMap
            (
            ProjectDocument Project
            )
        {
            List<SlicePlace> Places = new List<SlicePlace>();
            if (Project.ViewerState.Display.Benchmarks && Project.Survey != null)
            {
                foreach (Benchmark Mark in Project.Survey.Benchmarks)
                    Places.Add(new SlicePlace(Mark.Name, true, Mark.Location.Latitude, Mark.Location.Longitude, Mark.Elevation));
            }

            foreach (ReferencePointFeature Point in Project.Features.ReferencePoints)
                Places.Add(new SlicePlace(Point.Name, false, Point.Latitude, Point.Longitude, null));

            return Places;
        }
    }

    /// <summary>
    /// A benchmark or reference point on a cross section, at the nearest place on the line.
    /// </summary>
    /// <param name="Name">Name of the place.</param>
    /// <param name="IsBenchmark">True for a benchmark, false for a reference point.</param>
    /// <param name="DistanceM">Distance along the slice in metres.</param>
    /// <param name="HeightM">Height in metres.</param>
    /// <param name="OffLineM">How far the place is from the line in metres.</param>
    public readonly record struct SliceMark(string Name, bool IsBenchmark, double DistanceM, double HeightM, double OffLineM);
}
