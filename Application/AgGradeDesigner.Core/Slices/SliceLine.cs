namespace AgGradeDesigner.Core.Slices
{
    /// <summary>
    /// How a slice line was made. North-south and east-west lines keep their direction.
    /// </summary>
    public enum SliceKind
    {
        /// <summary>Runs north and south.</summary>
        NorthSouth,

        /// <summary>Runs east and west.</summary>
        EastWest,

        /// <summary>Drawn through two points. Its ends can be dragged to turn it.</summary>
        Custom
    }

    /// <summary>
    /// The two ends of a line across the whole field. The start is the west end, or the south end of a north-south line.
    /// </summary>
    /// <param name="StartLatitude">Latitude of the start in decimal degrees.</param>
    /// <param name="StartLongitude">Longitude of the start in decimal degrees.</param>
    /// <param name="EndLatitude">Latitude of the end in decimal degrees.</param>
    /// <param name="EndLongitude">Longitude of the end in decimal degrees.</param>
    public readonly record struct SliceEnds(double StartLatitude, double StartLongitude, double EndLatitude, double EndLongitude);

    /// <summary>
    /// One saved slice line.
    /// </summary>
    public sealed class SliceLine
    {
        /// <summary>
        /// Creates a slice line.
        /// </summary>
        /// <param name="Id">Stable identifier such as slice_1.</param>
        /// <param name="Name">Name shown in the list and on the map.</param>
        /// <param name="Kind">How the line was made.</param>
        /// <param name="Ends">Where the line starts and ends.</param>
        public SliceLine
            (
            string Id,
            string Name,
            SliceKind Kind,
            SliceEnds Ends
            )
        {
            this.Id = Id;
            this.Name = Name;
            this.Kind = Kind;
            this.Ends = Ends;
        }

        /// <summary>Stable identifier unique among slices in the project.</summary>
        public string Id { get; }

        /// <summary>Name shown in the list and on the map.</summary>
        public string Name { get; set; }

        /// <summary>How the line was made.</summary>
        public SliceKind Kind { get; }

        /// <summary>Where the line starts and ends.</summary>
        public SliceEnds Ends { get; set; }

        /// <summary>True when the cross section is viewed from the opposite side, with the end of the line on the left.</summary>
        public bool IsFlipped { get; set; }
    }

    /// <summary>
    /// Slice lines saved with a project.
    /// </summary>
    public sealed class SliceSet
    {
        private const string ID_PREFIX = "slice_";
        private const string NAME_PREFIX = "Slice ";

        private readonly List<SliceLine> _Lines = new List<SliceLine>();

        /// <summary>Slice lines in the order they were made.</summary>
        public IReadOnlyList<SliceLine> Lines => _Lines;

        /// <summary>
        /// True when the cross section keeps the same axes wherever a slice is dragged. False fits them to the ground on the slice.
        /// </summary>
        public bool LockAxes { get; set; } = true;

        /// <summary>Number the next slice gets.</summary>
        public int NextNumber { get; private set; } = 1;

        /// <summary>
        /// Adds a line with the next number in its name.
        /// </summary>
        /// <param name="Kind">How the line was made.</param>
        /// <param name="Ends">Where the line starts and ends.</param>
        /// <returns>The new line.</returns>
        public SliceLine Add
            (
            SliceKind Kind,
            SliceEnds Ends
            )
        {
            string Number = NextNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
            SliceLine Line = new SliceLine(ID_PREFIX + Number, NAME_PREFIX + Number, Kind, Ends);
            _Lines.Add(Line);
            NextNumber++;
            return Line;
        }

        /// <summary>
        /// Finds a line.
        /// </summary>
        /// <param name="Id">Line identifier.</param>
        /// <returns>The line, or null.</returns>
        public SliceLine? Find
            (
            string? Id
            )
        {
            return _Lines.Find(Line => Line.Id == Id);
        }

        /// <summary>
        /// Removes a line.
        /// </summary>
        /// <param name="Id">Line identifier.</param>
        /// <returns>True when the line was there.</returns>
        public bool Remove
            (
            string Id
            )
        {
            return _Lines.RemoveAll(Line => Line.Id == Id) > 0;
        }

        /// <summary>
        /// Replaces the lines with ones read from a file.
        /// </summary>
        /// <param name="Lines">Saved lines.</param>
        /// <param name="NextNumber">Saved next number.</param>
        public void Restore
            (
            IEnumerable<SliceLine> Lines,
            int NextNumber
            )
        {
            _Lines.Clear();
            _Lines.AddRange(Lines);
            this.NextNumber = Math.Max(NextNumber, _Lines.Count + 1);
        }
    }
}
