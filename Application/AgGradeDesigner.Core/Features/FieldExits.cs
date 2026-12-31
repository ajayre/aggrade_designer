using AgGradeDesigner.Core.Geo;

namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// One current field exit in project metres.
    /// </summary>
    /// <param name="Path">The field edge water can leave over. One place for a single opening.</param>
    /// <param name="DepthM">How far the ditch or pipe is below the field edge.</param>
    public sealed record FieldExitLine(IReadOnlyList<(double X, double Y)> Path, double DepthM);

    /// <summary>
    /// The pipe of one final exit in project metres.
    /// </summary>
    /// <param name="Under">Place on the middle of the road over it, or on the field edge when there is no road.</param>
    /// <param name="Mouths">Places on the field side of the road where it can start.</param>
    /// <param name="DepthM">How far the pipe is below the field edge.</param>
    public sealed record FinalExitPipe((double X, double Y) Under, IReadOnlyList<(double X, double Y)> Mouths, double DepthM);

    /// <summary>
    /// Where water can leave a field. Once there is one exit water can use, every other part of the field edge holds water.
    /// </summary>
    public sealed class FieldExits : IEquatable<FieldExits>
    {
        /// <summary>No exits marked, so water runs off every edge.</summary>
        public static readonly FieldExits None = new FieldExits(Array.Empty<FieldExitLine>());

        /// <summary>
        /// Keeps a set of exits.
        /// </summary>
        /// <param name="Lines">The current exits.</param>
        /// <param name="Pipes">The pipes of the final exits.</param>
        /// <param name="Berms">The roads that hold the water in, by the line along the middle of each.</param>
        public FieldExits
            (
            IReadOnlyList<FieldExitLine> Lines,
            IReadOnlyList<FinalExitPipe>? Pipes = null,
            IReadOnlyList<IReadOnlyList<(double X, double Y)>>? Berms = null
            )
        {
            this.Berms = Berms ?? Array.Empty<IReadOnlyList<(double X, double Y)>>();
            this.Lines = Lines;
            this.Pipes = Pipes ?? Array.Empty<FinalExitPipe>();
        }

        /// <summary>The current exits, in the order they were marked.</summary>
        public IReadOnlyList<FieldExitLine> Lines { get; }

        /// <summary>The pipes of the final exits, in the order they were marked.</summary>
        public IReadOnlyList<FinalExitPipe> Pipes { get; }

        /// <summary>The roads that hold the water in once there are final exits. Empty without any.</summary>
        internal IReadOnlyList<IReadOnlyList<(double X, double Y)>> Berms { get; }

        /// <summary>True when a current exit is marked. Without one every edge is taken to drain.</summary>
        public bool AreMarked => Lines.Count > 0;

        /// <summary>
        /// Projects the exits of a project.
        /// </summary>
        /// <param name="Features">Committed features.</param>
        /// <returns>The exits.</returns>
        public static FieldExits FromFeatures
            (
            FieldFeatureSet Features
            )
        {
            // Background work reads this, so it works on a copy in case an exit is added meanwhile.
            FieldExitFeature[] Marked = Features.Exits.ToArray().Where(Exit => Exit.Path.Count > 0).ToArray();
            RoadFeature[] Roads = Features.Roads.ToArray();
            return Marked.Length == 0
                ? None
                : new FieldExits(
                    Marked.Where(Exit => !Exit.IsFinal).Select(Exit => new FieldExitLine(Project(Exit.Path), Exit.DepthM)).ToList(),
                    Marked.Where(Exit => Exit.IsFinal).Select(Exit => ExitRoads.PipeOf(Exit, Roads)).ToList(),
                    Marked.Any(Exit => Exit.IsFinal)
                        ? Roads.Select(Road => Project(Road.Vertices)).ToList()
                        : null);
        }

        /// <summary>
        /// Leaves out the pipes that are not there yet.
        /// </summary>
        /// <param name="IsBuilt">Tells whether the road over a pipe is built at a place.</param>
        /// <returns>The exits water can use.</returns>
        internal FieldExits WithBuiltPipes
            (
            Func<(double X, double Y), bool> IsBuilt
            )
        {
            return Pipes.Count == 0 ? this : new FieldExits(Lines, Pipes.Where(Pipe => IsBuilt(Pipe.Under)).ToList(), Berms);
        }

        /// <summary>
        /// Lists the exits the way the haul planner takes them.
        /// </summary>
        /// <returns>The current exits and then where each pipe can start. Empty while every edge is taken to drain.</returns>
        internal List<List<(double X, double Y)>> ForHaulPlan
            (
            )
        {
            return !AreMarked
                ? new List<List<(double X, double Y)>>()
                : Lines.Select(Exit => Exit.Path.ToList())
                    .Concat(Pipes.SelectMany(Pipe => Pipe.Mouths).Select(Mouth => new List<(double X, double Y)> { Mouth }))
                    .ToList();
        }

        /// <summary>
        /// Measures a line.
        /// </summary>
        /// <param name="Line">Places in decimal degrees.</param>
        /// <returns>Length in metres.</returns>
        public static double LengthM
            (
            IReadOnlyList<FeatureVertex> Line
            )
        {
            List<(double X, double Y)> Places = Project(Line);
            return Places.Zip(Places.Skip(1)).Sum(Pair => Math.Sqrt(Math.Pow(Pair.Second.X - Pair.First.X, 2.0) + Math.Pow(Pair.Second.Y - Pair.First.Y, 2.0)));
        }

        /// <summary>
        /// Projects a line.
        /// </summary>
        /// <param name="Line">Places in decimal degrees.</param>
        /// <returns>The places in metres.</returns>
        internal static List<(double X, double Y)> Project
            (
            IReadOnlyList<FeatureVertex> Line
            )
        {
            return Line.Select(Place =>
            {
                UTM.UTMCoordinate Point = UTM.FromLatLon(Place.Latitude, Place.Longitude);
                return (Point.Easting, Point.Northing);
            }).ToList();
        }

        /// <summary>
        /// Lists places along a line, no farther apart than a step.
        /// </summary>
        /// <param name="Path">Line in metres.</param>
        /// <param name="StepM">Longest distance between two places.</param>
        /// <returns>The places, with both ends.</returns>
        internal static IEnumerable<(double X, double Y)> Walk
            (
            IReadOnlyList<(double X, double Y)> Path,
            double StepM
            )
        {
            for (int Index = 0; Index < Path.Count; Index++)
            {
                (double X, double Y) From = Path[Math.Max(0, Index - 1)];
                (double X, double Y) To = Path[Index];
                int Steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(((To.X - From.X) * (To.X - From.X)) + ((To.Y - From.Y) * (To.Y - From.Y))) / StepM));
                for (int Step = 1; Step <= Steps; Step++)
                    yield return (From.X + ((To.X - From.X) * Step / Steps), From.Y + ((To.Y - From.Y) * Step / Steps));
            }
        }

        /// <summary>
        /// Tells whether water leaves in the same places.
        /// </summary>
        /// <param name="Other">Exits to compare with.</param>
        /// <returns>True when they are the same.</returns>
        public bool Equals
            (
            FieldExits? Other
            )
        {
            return (Other != null) &&
                (Lines.Count == Other.Lines.Count) &&
                (Pipes.Count == Other.Pipes.Count) &&
                (Berms.Count == Other.Berms.Count) &&
                Berms.Zip(Other.Berms).All(Pair => Pair.First.SequenceEqual(Pair.Second)) &&
                Lines.Zip(Other.Lines).All(Pair => (Pair.First.DepthM == Pair.Second.DepthM) && Pair.First.Path.SequenceEqual(Pair.Second.Path)) &&
                Pipes.Zip(Other.Pipes).All(Pair =>
                    (Pair.First.DepthM == Pair.Second.DepthM) &&
                    (Pair.First.Under == Pair.Second.Under) &&
                    Pair.First.Mouths.SequenceEqual(Pair.Second.Mouths));
        }

        /// <inheritdoc/>
        public override bool Equals
            (
            object? Other
            )
        {
            return Equals(Other as FieldExits);
        }

        /// <inheritdoc/>
        public override int GetHashCode
            (
            )
        {
            return HashCode.Combine(Lines.Count, Pipes.Count);
        }
    }
}
