namespace AgGradeDesigner.Core.Slices
{
    /// <summary>
    /// What changed in a slice session.
    /// </summary>
    public enum SliceChangeKind
    {
        /// <summary>A line was added, removed or selected, or drawing started or stopped.</summary>
        Structure,

        /// <summary>A line moved, or the line being drawn follows the pointer.</summary>
        Geometry
    }

    /// <summary>
    /// Slice lines being shown and changed, shared by the map and the Slice panel.
    /// </summary>
    public sealed class SliceEditSession
    {
        private SliceSet _Slices = new SliceSet();
        private SliceEnds _DragStart;
        private bool _DragMoved;

        /// <summary>Raised when the map or the panel has to be drawn again.</summary>
        public event Action<SliceChangeKind>? Changed;

        /// <summary>Raised when something that is saved with the project has changed. A drag raises it once, at the end.</summary>
        public event Action? Edited;

        /// <summary>True while the Slice panel is open. The lines only show then.</summary>
        public bool IsOpen { get; private set; }

        /// <summary>Field the lines cross, or null without one.</summary>
        public SliceGeometry? Geometry { get; private set; }

        /// <summary>Slice lines of the project.</summary>
        public IReadOnlyList<SliceLine> Lines => _Slices.Lines;

        /// <summary>Selected line, or null when there are none.</summary>
        public SliceLine? Selected { get; private set; }

        /// <summary>True while two points are being picked for a new line.</summary>
        public bool IsDrawing { get; private set; }

        /// <summary>First point of the line being drawn, or null before it is picked.</summary>
        public (double Latitude, double Longitude)? FirstPoint { get; private set; }

        /// <summary>Line that would be made at the pointer, or null.</summary>
        public SliceEnds? Preview { get; private set; }

        /// <summary>
        /// Shows the lines of a project, and fits them to its field.
        /// </summary>
        /// <param name="Slices">Lines of the project.</param>
        /// <param name="Geometry">Field, or null without one.</param>
        public void Attach
            (
            SliceSet Slices,
            SliceGeometry? Geometry
            )
        {
            bool SameLines = ReferenceEquals(_Slices, Slices);
            _Slices = Slices;
            this.Geometry = Geometry;
            // A new survey can have another shape, and every line has to cross it.
            if (Geometry != null)
            {
                foreach (SliceLine Line in Slices.Lines)
                    Line.Ends = Geometry.MoveSideways(Line.Ends, 0.0);
            }

            Selected = (SameLines ? Slices.Find(Selected?.Id) : null) ?? Slices.Lines.FirstOrDefault();
            StopDrawing();
            Changed?.Invoke(SliceChangeKind.Structure);
        }

        /// <summary>
        /// Shows or hides the lines.
        /// </summary>
        /// <param name="Open">True when the Slice panel opens.</param>
        public void SetOpen
            (
            bool Open
            )
        {
            if (IsOpen == Open)
                return;

            IsOpen = Open;
            StopDrawing();
            Changed?.Invoke(SliceChangeKind.Structure);
        }

        /// <summary>
        /// Adds a north-south or east-west line through the middle of the field.
        /// </summary>
        /// <param name="Kind">Direction of the line.</param>
        public void AddThroughMiddle
            (
            SliceKind Kind
            )
        {
            if (Geometry != null)
                Add(Kind, Geometry.ThroughMiddle(Kind));
        }

        /// <summary>
        /// Starts picking two points for a new line.
        /// </summary>
        public void BeginDrawing
            (
            )
        {
            if (Geometry == null)
                return;

            StopDrawing();
            IsDrawing = true;
            Changed?.Invoke(SliceChangeKind.Structure);
        }

        /// <summary>
        /// Stops drawing without making a line.
        /// </summary>
        public void CancelDrawing
            (
            )
        {
            if (!IsDrawing)
                return;

            StopDrawing();
            Changed?.Invoke(SliceChangeKind.Structure);
        }

        /// <summary>
        /// Picks a point of the line being drawn. The second point makes the line.
        /// </summary>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <returns>True when the point made a line.</returns>
        public bool PickPoint
            (
            double Latitude,
            double Longitude
            )
        {
            if (!IsDrawing || Geometry == null)
                return false;

            if (FirstPoint == null)
            {
                FirstPoint = (Latitude, Longitude);
                Changed?.Invoke(SliceChangeKind.Structure);
                return false;
            }

            // A second point on top of the first, or a line that misses the field, waits for a better second point.
            if (!Geometry.TryThrough(FirstPoint.Value.Latitude, FirstPoint.Value.Longitude, Latitude, Longitude, out SliceEnds Ends))
                return false;

            StopDrawing();
            Add(SliceKind.Custom, Ends);
            return true;
        }

        /// <summary>
        /// Shows the line that a second point at the pointer would make.
        /// </summary>
        /// <param name="Latitude">Latitude of the pointer.</param>
        /// <param name="Longitude">Longitude of the pointer.</param>
        public void HoverPoint
            (
            double Latitude,
            double Longitude
            )
        {
            if (!IsDrawing || FirstPoint == null || Geometry == null)
                return;

            Preview = Geometry.TryThrough(FirstPoint.Value.Latitude, FirstPoint.Value.Longitude, Latitude, Longitude, out SliceEnds Ends)
                ? Ends
                : null;
            Changed?.Invoke(SliceChangeKind.Geometry);
        }

        /// <summary>
        /// Selects a line.
        /// </summary>
        /// <param name="Id">Line identifier.</param>
        public void Select
            (
            string Id
            )
        {
            SliceLine? Line = _Slices.Find(Id);
            if (Line == null || ReferenceEquals(Line, Selected))
                return;

            Selected = Line;
            Changed?.Invoke(SliceChangeKind.Structure);
        }

        /// <summary>
        /// Names a line. A blank name is ignored.
        /// </summary>
        /// <param name="Id">Line identifier.</param>
        /// <param name="Name">New name.</param>
        public void Rename
            (
            string Id,
            string Name
            )
        {
            SliceLine? Line = _Slices.Find(Id);
            string Trimmed = Name.Trim();
            if (Line == null || Trimmed.Length == 0 || Trimmed == Line.Name)
                return;

            Line.Name = Trimmed;
            Edited?.Invoke();
        }

        /// <summary>
        /// Keeps the cross section's axes the same for every place on the field, or fits them to each slice.
        /// </summary>
        /// <param name="Lock">True to keep them the same.</param>
        public void SetLockAxes
            (
            bool Lock
            )
        {
            if (_Slices.LockAxes == Lock)
                return;

            _Slices.LockAxes = Lock;
            Edited?.Invoke();
        }

        /// <summary>
        /// Views the cross section of the selected line from the opposite side.
        /// </summary>
        public void FlipSelected
            (
            )
        {
            if (Selected == null)
                return;

            Selected.IsFlipped = !Selected.IsFlipped;
            Edited?.Invoke();
        }

        /// <summary>
        /// Removes a line, and selects the one next to it if it was selected.
        /// </summary>
        /// <param name="Id">Line identifier.</param>
        public void Remove
            (
            string Id
            )
        {
            int Index = _Slices.Lines.ToList().FindIndex(Line => Line.Id == Id);
            if (Index < 0)
                return;

            _Slices.Remove(Id);
            if (Selected?.Id == Id)
                Selected = Lines.Count == 0 ? null : Lines[Math.Min(Index, Lines.Count - 1)];
            Changed?.Invoke(SliceChangeKind.Structure);
            Edited?.Invoke();
        }

        /// <summary>
        /// Starts dragging the selected line.
        /// </summary>
        public void BeginDrag
            (
            )
        {
            _DragStart = Selected?.Ends ?? default;
            _DragMoved = false;
        }

        /// <summary>
        /// Moves the selected line sideways from where the drag started.
        /// </summary>
        /// <param name="DistanceM">Metres since the drag started.</param>
        public void DragSideways
            (
            double DistanceM
            )
        {
            if (Selected != null && Geometry != null)
                PlaceDragged(Geometry.MoveSideways(_DragStart, DistanceM));
        }

        /// <summary>
        /// Turns the selected line about a fixed point.
        /// </summary>
        /// <param name="FixedLatitude">Latitude of the point that stays on the line.</param>
        /// <param name="FixedLongitude">Longitude of the point that stays on the line.</param>
        /// <param name="Latitude">Latitude of the pointer.</param>
        /// <param name="Longitude">Longitude of the pointer.</param>
        public void DragEnd
            (
            double FixedLatitude,
            double FixedLongitude,
            double Latitude,
            double Longitude
            )
        {
            if (Selected?.Kind == SliceKind.Custom &&
                Geometry != null &&
                Geometry.TryThrough(FixedLatitude, FixedLongitude, Latitude, Longitude, out SliceEnds Ends))
                PlaceDragged(Ends);
        }

        /// <summary>
        /// Ends a drag.
        /// </summary>
        public void FinishDrag
            (
            )
        {
            if (!_DragMoved)
                return;

            _DragMoved = false;
            Edited?.Invoke();
        }

        /// <summary>
        /// Puts the selected line in its new place.
        /// </summary>
        /// <param name="Ends">New ends.</param>
        private void PlaceDragged
            (
            SliceEnds Ends
            )
        {
            if (Selected!.Ends == Ends)
                return;

            Selected.Ends = Ends;
            _DragMoved = true;
            Changed?.Invoke(SliceChangeKind.Geometry);
        }

        /// <summary>
        /// Adds a line and selects it.
        /// </summary>
        /// <param name="Kind">How the line was made.</param>
        /// <param name="Ends">Ends of the line.</param>
        private void Add
            (
            SliceKind Kind,
            SliceEnds Ends
            )
        {
            StopDrawing();
            Selected = _Slices.Add(Kind, Ends);
            Changed?.Invoke(SliceChangeKind.Structure);
            Edited?.Invoke();
        }

        /// <summary>
        /// Forgets the line being drawn.
        /// </summary>
        private void StopDrawing
            (
            )
        {
            IsDrawing = false;
            FirstPoint = null;
            Preview = null;
        }
    }
}
