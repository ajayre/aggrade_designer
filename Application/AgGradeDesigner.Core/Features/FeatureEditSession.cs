namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// Places and edits wells, roads, reference points, and exclusions. Clicks add points the way the point and polyline
    /// tools do, but this session does not call those tools. Save writes the draft into the project.
    /// </summary>
    public sealed class FeatureEditSession
    {
        /// <summary>Wells clicked during <see cref="FeatureEditMode.AddWells"/>.</summary>
        private readonly List<WellDraft> _DraftWells = new List<WellDraft>();

        /// <summary>Reference points clicked during <see cref="FeatureEditMode.AddReferencePoints"/>.</summary>
        private readonly List<ReferencePointDraft> _DraftReferencePoints = new List<ReferencePointDraft>();

        /// <summary>Centreline or single pad centre being drawn or dragged.</summary>
        private readonly List<DraftVertex> _EditableVertices = new List<DraftVertex>();

        /// <summary>Places clicked along the field edge during <see cref="FeatureEditMode.AddEdgeRoad"/>.</summary>
        private readonly List<FeatureVertex> _EdgeRoadClicks = new List<FeatureVertex>();

        /// <summary>Lays a road along the field edge through the clicks, for a bed width, height, and side slope. Null until it is ready.</summary>
        private Func<IReadOnlyList<FeatureVertex>, double, double, double, List<FeatureVertex>>? _EdgeRoadPlanner;

        /// <summary>Pad diameter copied onto each new well click.</summary>
        private double _NewWellPadDiameterM = FieldFeatureSet.DefaultPadDiameterM;

        /// <summary>Name for the road currently being drawn or edited.</summary>
        private string _RoadName = "";

        /// <summary>Name for the exclusion currently being drawn or edited.</summary>
        private string _ExclusionName = "";

        /// <summary>Field edge the clicks of a field exit are put on. Null when no exit is being marked.</summary>
        private FieldEdgeLine? _FieldEdge;

        /// <summary>The field edge from the first click to the last while a field exit is being marked.</summary>
        private List<FeatureVertex> _ExitPath = new List<FeatureVertex>();

        /// <summary>The center pivot being placed or edited. Its place only counts once there is a vertex.</summary>
        private PivotFeature _Pivot = new PivotFeature();

        /// <summary>True when the map shades where the machine cannot build a road.</summary>
        private bool _ShowRoadReach = true;

        /// <summary>Road bed width for the road currently being drawn or edited, in metres.</summary>
        private double _RoadBedWidthM = RoadCrossSection.DefaultBedWidthM(0.0, RoadCrossSection.DEFAULT_SIDE_SLOPE);

        /// <summary>Embankment height for the road currently being drawn or edited, in metres.</summary>
        private double _RoadHeightM = RoadCrossSection.DefaultHeightM;

        /// <summary>Side slope for the road currently being drawn or edited, as horizontal run per one vertical.</summary>
        private double _RoadSideSlope = RoadCrossSection.DEFAULT_SIDE_SLOPE;

        /// <summary>Name copied onto the next reference point, and the name of the point being edited.</summary>
        private string _NewReferenceName = "";

        /// <summary>True while the next reference-point name should advance after each click.</summary>
        private bool _ReferenceNameFollowsDefault;

        /// <summary>Number used for the next generated reference-point name.</summary>
        private int _NextReferenceNameNumber = 1;

        /// <summary>Name of the reference point currently being edited.</summary>
        private string _EditingReferenceName = "";

        /// <summary>Raised after the draft or the mode changes.</summary>
        public event Action<FeatureEditChangeKind>? Changed;

        /// <summary>Current edit operation.</summary>
        public FeatureEditMode Mode { get; private set; } = FeatureEditMode.None;

        /// <summary>Identifier of the committed feature being edited, or null while adding.</summary>
        public string? EditingFeatureId { get; private set; }

        /// <summary>True while an add or edit operation is open.</summary>
        public bool IsActive => Mode != FeatureEditMode.None;

        /// <summary>True while a new road is being placed, point by point or along the field edge.</summary>
        public bool IsAddingRoad => (Mode == FeatureEditMode.AddRoad) || (Mode == FeatureEditMode.AddEdgeRoad);

        /// <summary>True while the corners of a new or existing exclusion are being placed.</summary>
        public bool IsDrawingExclusion => (Mode == FeatureEditMode.AddExclusion) || (Mode == FeatureEditMode.EditExclusion);

        /// <summary>True while a new or existing field exit is being marked.</summary>
        public bool IsMarkingExit => (Mode == FeatureEditMode.AddExit) || (Mode == FeatureEditMode.EditExit);

        /// <summary>True while the center pivot is being placed or edited.</summary>
        public bool IsPlacingPivot => (Mode == FeatureEditMode.AddPivot) || (Mode == FeatureEditMode.EditPivot);

        /// <summary>Arm of the center pivot being placed or edited. Its place only counts when <see cref="IsPivotPlaced"/> is true.</summary>
        public PivotFeature Pivot => _Pivot;

        /// <summary>True when the center pivot being placed or edited has a place.</summary>
        public bool IsPivotPlaced => IsPlacingPivot && (_EditableVertices.Count == 1);

        /// <summary>The field edge from the first click to the last while a field exit is being marked.</summary>
        public IReadOnlyList<FeatureVertex> ExitPath => _ExitPath;

        /// <summary>True while the exit being marked is a pipe of the finished field.</summary>
        public bool IsFinalExit { get; private set; }

        /// <summary>Name of the field exit being marked.</summary>
        public string ExitName { get; private set; } = "";

        /// <summary>How far the ditch or pipe of the exit being marked is below the field edge, in metres.</summary>
        public double ExitDepthM { get; private set; } = FieldExitFeature.DEFAULT_DEPTH_M;

        /// <summary>Places clicked along the field edge for the road being laid.</summary>
        public IReadOnlyList<FeatureVertex> EdgeRoadClicks => _EdgeRoadClicks;

        /// <summary>
        /// True when the map shades where the machine cannot build a road while one is being drawn or edited.
        /// It is a choice about the view, so it stays as it is from one road to the next.
        /// </summary>
        public bool ShowRoadReach
        {
            get => _ShowRoadReach;
            set
            {
                if (_ShowRoadReach == value)
                    return;

                _ShowRoadReach = value;
                Changed?.Invoke(FeatureEditChangeKind.Geometry);
            }
        }

        /// <summary>Wells placed in the current add operation, not yet saved.</summary>
        public IReadOnlyList<WellDraft> DraftWells => _DraftWells;

        /// <summary>Reference points placed in the current add operation, not yet saved.</summary>
        public IReadOnlyList<ReferencePointDraft> DraftReferencePoints => _DraftReferencePoints;

        /// <summary>Vertices of the road, well, or exclusion currently being drawn or dragged.</summary>
        public IReadOnlyList<DraftVertex> EditableVertices => _EditableVertices;

        /// <summary>Name of the road being drawn or edited.</summary>
        public string RoadName => _RoadName;

        /// <summary>Name of the exclusion being drawn or edited.</summary>
        public string ExclusionName => _ExclusionName;

        /// <summary>Road bed width of the road being drawn or edited, in metres.</summary>
        public double RoadBedWidthM => _RoadBedWidthM;

        /// <summary>Embankment height of the road being drawn or edited, in metres.</summary>
        public double RoadHeightM => _RoadHeightM;

        /// <summary>Side slope of the road being drawn or edited, as horizontal run per one vertical.</summary>
        public double RoadSideSlope => _RoadSideSlope;

        /// <summary>Name that the next reference-point click will use.</summary>
        public string ReferenceName => _NewReferenceName;

        /// <summary>Name of the reference point being edited.</summary>
        public string EditingReferenceName => _EditingReferenceName;

        /// <summary>True when the map should draw an unsaved well, reference point, or centreline.</summary>
        public bool HasDraftGeometry =>
            (_DraftWells.Count > 0) || (_DraftReferencePoints.Count > 0) || (_EditableVertices.Count > 0) || (_EdgeRoadClicks.Count > 0);

        /// <summary>
        /// Starts placing new wells. Each map click adds one pad centre.
        /// </summary>
        /// <param name="PadDiameterM">Diameter applied to each new well, in metres.</param>
        public void BeginAddWells
            (
            double PadDiameterM
            )
        {
            ResetDraft(FeatureEditMode.AddWells);
            _NewWellPadDiameterM = PadDiameterM > 0.0 ? PadDiameterM : FieldFeatureSet.DefaultPadDiameterM;
            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Starts placing one road. Each map click appends a centreline vertex.
        /// </summary>
        /// <param name="BedWidthM">Road bed width applied when the road is saved, in metres.</param>
        /// <param name="HeightM">Embankment height applied when the road is saved, in metres.</param>
        /// <param name="SideSlope">Side slope applied when the road is saved, as horizontal run per one vertical.</param>
        /// <param name="Name">Name the road starts with. Blank leaves it to be numbered when it is saved.</param>
        public void BeginAddRoad
            (
            double BedWidthM,
            double HeightM,
            double SideSlope,
            string Name = ""
            )
        {
            ResetDraft(FeatureEditMode.AddRoad);
            _RoadName = Name.Trim();
            AssignRoadSection(BedWidthM, HeightM, SideSlope);
            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Starts laying one road just inside the field edge. Each map click picks a place along the edge,
        /// and the road follows the edge from the first click to the last.
        /// </summary>
        /// <param name="BedWidthM">Road bed width applied when the road is saved, in metres.</param>
        /// <param name="HeightM">Embankment height applied when the road is saved, in metres.</param>
        /// <param name="SideSlope">Side slope applied when the road is saved, as horizontal run per one vertical.</param>
        /// <param name="Name">Name the road starts with. Blank leaves it to be numbered when it is saved.</param>
        public void BeginAddEdgeRoad
            (
            double BedWidthM,
            double HeightM,
            double SideSlope,
            string Name = ""
            )
        {
            ResetDraft(FeatureEditMode.AddEdgeRoad);
            _RoadName = Name.Trim();
            AssignRoadSection(BedWidthM, HeightM, SideSlope);
            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Sets what lays roads along the field edge. It takes a moment to get ready after a project opens,
        /// so clicks made before then are kept and laid now.
        /// </summary>
        /// <param name="Planner">Takes the clicks, bed width, height, and side slope. Null when there is no field.</param>
        public void SetEdgeRoadPlanner
            (
            Func<IReadOnlyList<FeatureVertex>, double, double, double, List<FeatureVertex>>? Planner
            )
        {
            _EdgeRoadPlanner = Planner;
            if (Mode == FeatureEditMode.AddEdgeRoad)
                LayEdgeRoad();
        }

        /// <summary>
        /// Adds one place along the field edge and lays the road again.
        /// </summary>
        /// <param name="Latitude">Click latitude in decimal degrees.</param>
        /// <param name="Longitude">Click longitude in decimal degrees.</param>
        public void AddEdgeRoadClick
            (
            double Latitude,
            double Longitude
            )
        {
            if (Mode != FeatureEditMode.AddEdgeRoad)
                return;

            _EdgeRoadClicks.Add(new FeatureVertex(Latitude, Longitude));
            LayEdgeRoad();
        }

        /// <summary>
        /// Gives the edge road as it would be with one more click. Nothing is stored.
        /// </summary>
        /// <param name="Latitude">Pointer latitude in decimal degrees.</param>
        /// <param name="Longitude">Pointer longitude in decimal degrees.</param>
        /// <returns>Centreline vertices. Empty until there is a road.</returns>
        public List<FeatureVertex> PreviewEdgeRoad
            (
            double Latitude,
            double Longitude
            )
        {
            if ((Mode != FeatureEditMode.AddEdgeRoad) || (_EdgeRoadPlanner == null) || (_EdgeRoadClicks.Count == 0))
                return new List<FeatureVertex>();

            List<FeatureVertex> Clicks = new List<FeatureVertex>(_EdgeRoadClicks) { new FeatureVertex(Latitude, Longitude) };
            return _EdgeRoadPlanner(Clicks, _RoadBedWidthM, _RoadHeightM, _RoadSideSlope);
        }

        /// <summary>
        /// Lays the edge road through the clicks and tells listeners.
        /// </summary>
        private void LayEdgeRoad
            (
            )
        {
            bool HadRoad = _EditableVertices.Count > 0;
            _EditableVertices.Clear();
            if (_EdgeRoadPlanner != null)
            {
                foreach (FeatureVertex Vertex in _EdgeRoadPlanner(_EdgeRoadClicks, _RoadBedWidthM, _RoadHeightM, _RoadSideSlope))
                    _EditableVertices.Add(new DraftVertex(Vertex.Latitude, Vertex.Longitude));
            }

            // The draft row comes and goes with the road. Otherwise only its labels change.
            Changed?.Invoke(HadRoad == (_EditableVertices.Count > 0) ? FeatureEditChangeKind.Geometry : FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Starts placing reference points. Each map click adds one named point.
        /// The first name is "Reference Point" plus <paramref name="NextNumber"/>, and it advances after each click until the user types a name.
        /// </summary>
        /// <param name="NextNumber">Number used in the first generated name.</param>
        public void BeginAddReferencePoints
            (
            int NextNumber
            )
        {
            ResetDraft(FeatureEditMode.AddReferencePoints);
            _NextReferenceNameNumber = NextNumber > 0 ? NextNumber : 1;
            _ReferenceNameFollowsDefault = true;
            _NewReferenceName = ReferencePointFeature.DefaultName(_NextReferenceNameNumber);
            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Copies one well into the editor so its pad centre can be dragged.
        /// </summary>
        /// <param name="Well">Committed well to edit.</param>
        public void BeginEditWell
            (
            WellFeature Well
            )
        {
            ResetDraft(FeatureEditMode.EditWell);
            EditingFeatureId = Well.Id;
            _NewWellPadDiameterM = Well.PadDiameterM;
            _EditableVertices.Add(new DraftVertex(Well.Latitude, Well.Longitude));
            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Copies one road into the editor so its centreline vertices can be dragged.
        /// </summary>
        /// <param name="Road">Committed road to edit.</param>
        public void BeginEditRoad
            (
            RoadFeature Road
            )
        {
            ResetDraft(FeatureEditMode.EditRoad);
            EditingFeatureId = Road.Id;
            _RoadName = Road.Name;
            AssignRoadSection(Road.BedWidthM, Road.HeightM, Road.SideSlope);
            for (int Index = 0; Index < Road.Vertices.Count; Index++)
            {
                FeatureVertex Vertex = Road.Vertices[Index];
                _EditableVertices.Add(new DraftVertex(Vertex.Latitude, Vertex.Longitude));
            }

            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Copies one reference point into the editor so its location and name can be changed.
        /// </summary>
        /// <param name="Point">Committed reference point to edit.</param>
        public void BeginEditReferencePoint
            (
            ReferencePointFeature Point
            )
        {
            ResetDraft(FeatureEditMode.EditReferencePoint);
            EditingFeatureId = Point.Id;
            _EditingReferenceName = Point.Name;
            _EditableVertices.Add(new DraftVertex(Point.Latitude, Point.Longitude));
            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Starts drawing one exclusion. Each map click appends a corner.
        /// </summary>
        /// <param name="Name">Name the exclusion starts with. Blank leaves it to be numbered when it is saved.</param>
        public void BeginAddExclusion
            (
            string Name = ""
            )
        {
            ResetDraft(FeatureEditMode.AddExclusion);
            _ExclusionName = Name.Trim();
            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Copies one exclusion into the editor so its corners can be dragged and its name changed.
        /// </summary>
        /// <param name="Exclusion">Committed exclusion to edit.</param>
        public void BeginEditExclusion
            (
            ExclusionFeature Exclusion
            )
        {
            ResetDraft(FeatureEditMode.EditExclusion);
            EditingFeatureId = Exclusion.Id;
            _ExclusionName = Exclusion.Name;
            foreach (FeatureVertex Vertex in Exclusion.Vertices)
                _EditableVertices.Add(new DraftVertex(Vertex.Latitude, Vertex.Longitude));

            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Appends one corner to the exclusion being drawn.
        /// </summary>
        /// <param name="Latitude">Click latitude in decimal degrees.</param>
        /// <param name="Longitude">Click longitude in decimal degrees.</param>
        public void AppendExclusionVertex
            (
            double Latitude,
            double Longitude
            )
        {
            if (Mode != FeatureEditMode.AddExclusion)
                return;

            _EditableVertices.Add(new DraftVertex(Latitude, Longitude));
            // The first corner adds the draft row. Later ones only change its label.
            Changed?.Invoke(_EditableVertices.Count == 1 ? FeatureEditChangeKind.Structure : FeatureEditChangeKind.Geometry);
        }

        /// <summary>
        /// Sets the name that will be saved for the exclusion being drawn or edited.
        /// The map label and the list row update without rebuilding the list.
        /// </summary>
        /// <param name="Name">Name typed by the user. A blank name is ignored, so the last good one is kept.</param>
        public void SetExclusionName
            (
            string Name
            )
        {
            if (!IsDrawingExclusion)
                return;

            string Trimmed = Name.Trim();
            if ((Trimmed.Length == 0) || (Trimmed == _ExclusionName))
                return;

            _ExclusionName = Trimmed;
            Changed?.Invoke(FeatureEditChangeKind.Geometry);
        }

        /// <summary>
        /// Starts marking one field exit. One click marks an opening. More clicks mark the edge between them.
        /// A final exit is one pipe, so another click moves it.
        /// </summary>
        /// <param name="Edge">Field edge the clicks are put on.</param>
        /// <param name="Name">Name the exit starts with.</param>
        /// <param name="IsFinal">True for a pipe of the finished field.</param>
        public void BeginAddExit
            (
            FieldEdgeLine Edge,
            string Name = "",
            bool IsFinal = false
            )
        {
            ResetDraft(FeatureEditMode.AddExit);
            IsFinalExit = IsFinal;
            _FieldEdge = Edge;
            ExitName = Name.Trim();
            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Copies one field exit into the editor so it can be moved along the edge and renamed.
        /// </summary>
        /// <param name="Edge">Field edge the places are put on.</param>
        /// <param name="Exit">Committed exit to edit.</param>
        public void BeginEditExit
            (
            FieldEdgeLine Edge,
            FieldExitFeature Exit
            )
        {
            ResetDraft(FeatureEditMode.EditExit);
            _FieldEdge = Edge;
            EditingFeatureId = Exit.Id;
            IsFinalExit = Exit.IsFinal;
            ExitName = Exit.Name;
            ExitDepthM = Exit.DepthM;
            foreach (FeatureVertex Click in Exit.Clicks)
                _EditableVertices.Add(new DraftVertex(Click.Latitude, Click.Longitude));

            _ExitPath = Edge.Along(CopyVertices());
            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Adds one place to the field exit being marked, on the field edge nearest to the click.
        /// </summary>
        /// <param name="Latitude">Click latitude in decimal degrees.</param>
        /// <param name="Longitude">Click longitude in decimal degrees.</param>
        public void AddExitClick
            (
            double Latitude,
            double Longitude
            )
        {
            if ((Mode != FeatureEditMode.AddExit) || (_FieldEdge == null))
                return;

            FeatureVertex On = _FieldEdge.Snap(Latitude, Longitude);
            if (IsFinalExit)
                _EditableVertices.Clear();
            _EditableVertices.Add(new DraftVertex(On.Latitude, On.Longitude));
            _ExitPath = _FieldEdge.Along(CopyVertices());
            Changed?.Invoke(_EditableVertices.Count == 1 ? FeatureEditChangeKind.Structure : FeatureEditChangeKind.Geometry);
        }

        /// <summary>
        /// Gives the field exit as it would be with one more click. Nothing is stored.
        /// </summary>
        /// <param name="Latitude">Pointer latitude in decimal degrees.</param>
        /// <param name="Longitude">Pointer longitude in decimal degrees.</param>
        /// <returns>The field edge from the first click to the pointer.</returns>
        public List<FeatureVertex> PreviewExit
            (
            double Latitude,
            double Longitude
            )
        {
            if (_FieldEdge == null)
                return new List<FeatureVertex>();

            List<FeatureVertex> Clicks = IsFinalExit ? new List<FeatureVertex>() : CopyVertices();
            Clicks.Add(new FeatureVertex(Latitude, Longitude));
            return _FieldEdge.Along(Clicks);
        }

        /// <summary>
        /// Sets the name that will be saved for the field exit. A blank name is ignored, so the last good one is kept.
        /// </summary>
        /// <param name="Name">Name typed by the user.</param>
        public void SetExitName
            (
            string Name
            )
        {
            string Trimmed = Name.Trim();
            if (!IsMarkingExit || (Trimmed.Length == 0) || (Trimmed == ExitName))
                return;

            ExitName = Trimmed;
            Changed?.Invoke(FeatureEditChangeKind.Geometry);
        }

        /// <summary>
        /// Sets how far the ditch or pipe is below the field edge.
        /// </summary>
        /// <param name="DepthM">Depth in metres.</param>
        public void SetExitDepth
            (
            double DepthM
            )
        {
            if (!IsMarkingExit || !(DepthM > 0.0) || (DepthM == ExitDepthM))
                return;

            ExitDepthM = DepthM;
            Changed?.Invoke(FeatureEditChangeKind.Geometry);
        }

        /// <summary>
        /// Starts placing the center pivot, with an arm as long as fits in the field.
        /// </summary>
        /// <param name="Edge">Field edge the arm is fitted to.</param>
        public void BeginAddPivot
            (
            FieldEdgeLine Edge
            )
        {
            ResetDraft(FeatureEditMode.AddPivot);
            _FieldEdge = Edge;
            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Copies the center pivot into the editor so it can be moved and its arm changed.
        /// </summary>
        /// <param name="Edge">Field edge the arm is fitted to.</param>
        /// <param name="Saved">Committed pivot.</param>
        public void BeginEditPivot
            (
            FieldEdgeLine Edge,
            PivotFeature Saved
            )
        {
            ResetDraft(FeatureEditMode.EditPivot);
            _FieldEdge = Edge;
            _Pivot = Saved.Clone();
            EditingFeatureId = PivotFeature.ID;
            _EditableVertices.Add(new DraftVertex(Saved.Latitude, Saved.Longitude));
            _Pivot.Fit(Edge);
            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Puts the center pivot at a place, or moves it there.
        /// </summary>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        public void PlacePivotAt
            (
            double Latitude,
            double Longitude
            )
        {
            if (!IsPlacingPivot)
                return;

            if (_EditableVertices.Count == 1)
            {
                TryMoveEditableVertex(0, Latitude, Longitude);
                return;
            }

            _EditableVertices.Add(new DraftVertex(Latitude, Longitude));
            FitPivot();
            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Gives the center pivot as it would be at another place. Nothing is stored.
        /// </summary>
        /// <param name="Latitude">Pointer latitude in decimal degrees.</param>
        /// <param name="Longitude">Pointer longitude in decimal degrees.</param>
        /// <returns>The pivot.</returns>
        public PivotFeature PreviewPivot
            (
            double Latitude,
            double Longitude
            )
        {
            PivotFeature Moved = _Pivot.Clone();
            Moved.Latitude = Latitude;
            Moved.Longitude = Longitude;
            Moved.Fit(_FieldEdge);
            return Moved;
        }

        /// <summary>
        /// Changes the arm of the center pivot being placed or edited.
        /// </summary>
        /// <param name="LengthM">Arm length in metres. It is not used while the arm is fitted to the field.</param>
        /// <param name="IsFitted">True to keep the arm as long as fits in the field.</param>
        /// <param name="WidthM">Arm width in metres.</param>
        /// <param name="AngleDeg">Compass direction the arm points, in degrees.</param>
        public void SetPivotArm
            (
            double LengthM,
            bool IsFitted,
            double WidthM,
            double AngleDeg
            )
        {
            if (!IsPlacingPivot || !(LengthM >= 0.0) || !(WidthM > 0.0) || !double.IsFinite(LengthM + WidthM + AngleDeg))
                return;

            _Pivot.ArmLengthM = LengthM;
            _Pivot.IsFitted = IsFitted;
            _Pivot.ArmWidthM = WidthM;
            _Pivot.AngleDeg = AngleDeg;
            FitPivot();
            Changed?.Invoke(FeatureEditChangeKind.Geometry);
        }

        /// <summary>
        /// Brings the center pivot up to date with its vertex.
        /// </summary>
        private void FitPivot
            (
            )
        {
            if (!IsPivotPlaced)
                return;

            _Pivot.Latitude = _EditableVertices[0].Latitude;
            _Pivot.Longitude = _EditableVertices[0].Longitude;
            _Pivot.Fit(_FieldEdge);
        }

        /// <summary>
        /// Drops the unsaved draft and leaves edit mode.
        /// </summary>
        public void Cancel
            (
            )
        {
            if (!IsActive && !HasDraftGeometry)
                return;

            ResetDraft(FeatureEditMode.None);
            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Adds one well centre. Same gesture as the point tool: one click, one point.
        /// </summary>
        /// <param name="Latitude">Click latitude in decimal degrees.</param>
        /// <param name="Longitude">Click longitude in decimal degrees.</param>
        public void AddWellAt
            (
            double Latitude,
            double Longitude
            )
        {
            if (Mode != FeatureEditMode.AddWells)
                return;

            _DraftWells.Add(new WellDraft(Latitude, Longitude, _NewWellPadDiameterM));
            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Adds one reference point. Same gesture as a well: one click, one point, with no pad.
        /// </summary>
        /// <param name="Latitude">Click latitude in decimal degrees.</param>
        /// <param name="Longitude">Click longitude in decimal degrees.</param>
        public void AddReferenceAt
            (
            double Latitude,
            double Longitude
            )
        {
            if (Mode != FeatureEditMode.AddReferencePoints)
                return;

            string Name = string.IsNullOrWhiteSpace(_NewReferenceName)
                ? ReferencePointFeature.DefaultName(_NextReferenceNameNumber)
                : _NewReferenceName;
            _DraftReferencePoints.Add(new ReferencePointDraft(Latitude, Longitude, Name));
            // A generated name advances so the next click is not given the same label. A typed name stays.
            if (_ReferenceNameFollowsDefault)
            {
                _NextReferenceNameNumber++;
                _NewReferenceName = ReferencePointFeature.DefaultName(_NextReferenceNameNumber);
            }

            Changed?.Invoke(FeatureEditChangeKind.Structure);
        }

        /// <summary>
        /// Sets the name that the next reference-point click will use.
        /// Already placed points keep the name they were given.
        /// </summary>
        /// <param name="Name">Name typed in the add header.</param>
        public void SetAddingReferenceName
            (
            string Name
            )
        {
            if (Mode != FeatureEditMode.AddReferencePoints)
                return;

            string Trimmed = Name.Trim();
            if ((Trimmed.Length == 0) || (Trimmed == _NewReferenceName))
                return;

            _NewReferenceName = Trimmed;
            _ReferenceNameFollowsDefault = false;
        }

        /// <summary>
        /// Sets the name that will be saved for the reference point being edited.
        /// The map label updates without rebuilding the list.
        /// </summary>
        /// <param name="Name">Name typed on the row.</param>
        public void SetEditingReferenceName
            (
            string Name
            )
        {
            if (Mode != FeatureEditMode.EditReferencePoint)
                return;

            string Trimmed = Name.Trim();
            if ((Trimmed.Length == 0) || (Trimmed == _EditingReferenceName))
                return;

            _EditingReferenceName = Trimmed;
            Changed?.Invoke(FeatureEditChangeKind.Geometry);
        }

        /// <summary>
        /// Sets the pad diameter for wells placed in the current add, including wells already clicked.
        /// The pad circles redraw without rebuilding the well list.
        /// </summary>
        /// <param name="PadDiameterM">Pad diameter in metres.</param>
        public void SetAddingWellPadDiameter
            (
            double PadDiameterM
            )
        {
            if ((Mode != FeatureEditMode.AddWells) || (PadDiameterM <= 0.0))
                return;

            bool ChangedDiameter = _NewWellPadDiameterM != PadDiameterM;
            _NewWellPadDiameterM = PadDiameterM;
            for (int Index = 0; Index < _DraftWells.Count; Index++)
            {
                if (_DraftWells[Index].PadDiameterM == PadDiameterM)
                    continue;

                _DraftWells[Index].PadDiameterM = PadDiameterM;
                ChangedDiameter = true;
            }

            if (ChangedDiameter)
                Changed?.Invoke(FeatureEditChangeKind.Geometry);
        }

        /// <summary>
        /// Appends one centreline vertex. Same gesture as the polyline tool: one click, one vertex.
        /// </summary>
        /// <param name="Latitude">Click latitude in decimal degrees.</param>
        /// <param name="Longitude">Click longitude in decimal degrees.</param>
        public void AppendRoadVertex
            (
            double Latitude,
            double Longitude
            )
        {
            if (Mode != FeatureEditMode.AddRoad)
                return;

            _EditableVertices.Add(new DraftVertex(Latitude, Longitude));
            // The first vertex adds the draft row. Later vertices only move the end label, so the list must not be rebuilt.
            FeatureEditChangeKind Kind = _EditableVertices.Count == 1
                ? FeatureEditChangeKind.Structure
                : FeatureEditChangeKind.Geometry;
            Changed?.Invoke(Kind);
        }

        /// <summary>
        /// Moves one vertex of the road, well, or exclusion currently being edited, or one still being drawn.
        /// </summary>
        /// <param name="Index">Vertex index. A well has only index 0.</param>
        /// <param name="Latitude">New latitude in decimal degrees.</param>
        /// <param name="Longitude">New longitude in decimal degrees.</param>
        /// <returns>True when the vertex was moved.</returns>
        public bool TryMoveEditableVertex
            (
            int Index,
            double Latitude,
            double Longitude
            )
        {
            // Add-road vertices live in the same list as an edited centreline, so a drag can fix a point before Save.
            if ((Mode != FeatureEditMode.EditWell) &&
                (Mode != FeatureEditMode.EditRoad) &&
                (Mode != FeatureEditMode.EditReferencePoint) &&
                (Mode != FeatureEditMode.AddRoad) &&
                !IsMarkingExit &&
                !IsPlacingPivot &&
                !IsDrawingExclusion)
                return false;

            if ((Index < 0) || (Index >= _EditableVertices.Count))
                return false;

            // A field exit never leaves the field edge.
            if (IsMarkingExit && (_FieldEdge != null))
            {
                FeatureVertex On = _FieldEdge.Snap(Latitude, Longitude);
                Latitude = On.Latitude;
                Longitude = On.Longitude;
            }

            DraftVertex Vertex = _EditableVertices[Index];
            if ((Vertex.Latitude == Latitude) && (Vertex.Longitude == Longitude))
                return true;

            Vertex.Latitude = Latitude;
            Vertex.Longitude = Longitude;
            if (IsMarkingExit && (_FieldEdge != null))
                _ExitPath = _FieldEdge.Along(CopyVertices());
            FitPivot();
            Changed?.Invoke(FeatureEditChangeKind.Geometry);
            return true;
        }

        /// <summary>
        /// Moves one well that was clicked during add, before it is saved.
        /// </summary>
        /// <param name="Index">Index in <see cref="DraftWells"/>.</param>
        /// <param name="Latitude">New latitude in decimal degrees.</param>
        /// <param name="Longitude">New longitude in decimal degrees.</param>
        /// <returns>True when the well was moved.</returns>
        public bool TryMoveDraftWell
            (
            int Index,
            double Latitude,
            double Longitude
            )
        {
            if (Mode != FeatureEditMode.AddWells)
                return false;

            if ((Index < 0) || (Index >= _DraftWells.Count))
                return false;

            WellDraft Well = _DraftWells[Index];
            if ((Well.Latitude == Latitude) && (Well.Longitude == Longitude))
                return true;

            Well.Latitude = Latitude;
            Well.Longitude = Longitude;
            Changed?.Invoke(FeatureEditChangeKind.Geometry);
            return true;
        }

        /// <summary>
        /// Moves one reference point that was clicked during add, before it is saved.
        /// </summary>
        /// <param name="Index">Index in <see cref="DraftReferencePoints"/>.</param>
        /// <param name="Latitude">New latitude in decimal degrees.</param>
        /// <param name="Longitude">New longitude in decimal degrees.</param>
        /// <returns>True when the point was moved.</returns>
        public bool TryMoveDraftReference
            (
            int Index,
            double Latitude,
            double Longitude
            )
        {
            if (Mode != FeatureEditMode.AddReferencePoints)
                return false;

            if ((Index < 0) || (Index >= _DraftReferencePoints.Count))
                return false;

            ReferencePointDraft Point = _DraftReferencePoints[Index];
            if ((Point.Latitude == Latitude) && (Point.Longitude == Longitude))
                return true;

            Point.Latitude = Latitude;
            Point.Longitude = Longitude;
            Changed?.Invoke(FeatureEditChangeKind.Geometry);
            return true;
        }

        /// <summary>
        /// Updates the pad diameter of one unsaved well.
        /// </summary>
        /// <param name="Index">Index in <see cref="DraftWells"/>.</param>
        /// <param name="PadDiameterM">Pad diameter in metres.</param>
        public void SetDraftWellPadDiameter
            (
            int Index,
            double PadDiameterM
            )
        {
            if ((Index < 0) || (Index >= _DraftWells.Count) || (PadDiameterM <= 0.0))
                return;

            if (_DraftWells[Index].PadDiameterM == PadDiameterM)
                return;

            _DraftWells[Index].PadDiameterM = PadDiameterM;
            Changed?.Invoke(FeatureEditChangeKind.Geometry);
        }

        /// <summary>
        /// Updates the pad diameter that will be saved for the well being edited.
        /// The pad circle redraws from this value without rebuilding the well list.
        /// </summary>
        /// <param name="PadDiameterM">Pad diameter in metres.</param>
        public void SetEditingWellPadDiameter
            (
            double PadDiameterM
            )
        {
            if ((Mode != FeatureEditMode.EditWell) || (PadDiameterM <= 0.0))
                return;

            if (_NewWellPadDiameterM == PadDiameterM)
                return;

            _NewWellPadDiameterM = PadDiameterM;
            Changed?.Invoke(FeatureEditChangeKind.Geometry);
        }

        /// <summary>
        /// Sets the name that will be saved for the road being drawn or edited.
        /// The map label and the list row update without rebuilding the road list.
        /// </summary>
        /// <param name="Name">Name typed by the user. A blank name is ignored, so the last good one is kept.</param>
        public void SetRoadName
            (
            string Name
            )
        {
            if (!IsAddingRoad && (Mode != FeatureEditMode.EditRoad))
                return;

            string Trimmed = Name.Trim();
            if ((Trimmed.Length == 0) || (Trimmed == _RoadName))
                return;

            _RoadName = Trimmed;
            Changed?.Invoke(FeatureEditChangeKind.Geometry);
        }

        /// <summary>
        /// Updates the bed, height, and side slope that will be saved for the road being drawn or edited.
        /// A change redraws the toe and blade-width lines without rebuilding the road list.
        /// </summary>
        /// <param name="BedWidthM">Full road bed width in metres.</param>
        /// <param name="HeightM">Embankment height in metres.</param>
        /// <param name="SideSlope">Horizontal run per one vertical.</param>
        public void SetRoadSection
            (
            double BedWidthM,
            double HeightM,
            double SideSlope
            )
        {
            if (!IsAddingRoad && (Mode != FeatureEditMode.EditRoad))
                return;

            bool ChangedSection = false;
            if ((BedWidthM > 0.0) && (BedWidthM != _RoadBedWidthM))
            {
                _RoadBedWidthM = BedWidthM;
                ChangedSection = true;
            }

            if ((HeightM > 0.0) && (HeightM != _RoadHeightM))
            {
                _RoadHeightM = HeightM;
                ChangedSection = true;
            }

            if ((SideSlope >= 0.0) && !double.IsNaN(SideSlope) && !double.IsInfinity(SideSlope) && (SideSlope != _RoadSideSlope))
            {
                _RoadSideSlope = SideSlope;
                ChangedSection = true;
            }

            if (!ChangedSection)
                return;

            // A wider road has to keep further from the edge.
            if (Mode == FeatureEditMode.AddEdgeRoad)
                LayEdgeRoad();
            else
                Changed?.Invoke(FeatureEditChangeKind.Geometry);
        }

        /// <summary>
        /// Pad diameter currently stored for the well being edited, in metres.
        /// </summary>
        public double EditingWellPadDiameterM => _NewWellPadDiameterM;

        /// <summary>
        /// Writes the draft into the project and leaves edit mode.
        /// A road with one vertex is not a road, and an exclusion with two corners has no inside.
        /// Either is dropped and edit mode still ends.
        /// </summary>
        /// <param name="Features">Project feature set that receives committed wells and roads.</param>
        /// <returns>True when at least one feature was written.</returns>
        public bool TryCommit
            (
            FieldFeatureSet Features
            )
        {
            if (Mode == FeatureEditMode.AddWells)
            {
                bool Wrote = false;
                for (int Index = 0; Index < _DraftWells.Count; Index++)
                {
                    WellDraft Draft = _DraftWells[Index];
                    if (Draft.PadDiameterM <= 0.0)
                        continue;

                    Features.AddWell(Draft.Latitude, Draft.Longitude, Draft.PadDiameterM);
                    Wrote = true;
                }

                ResetDraft(FeatureEditMode.None);
                Changed?.Invoke(FeatureEditChangeKind.Structure);
                return Wrote;
            }

            if (IsAddingRoad)
            {
                bool Wrote = false;
                if (_EditableVertices.Count >= FieldFeatureSet.MIN_ROAD_VERTICES)
                {
                    Features.AddRoad(CopyVertices(), _RoadBedWidthM, _RoadHeightM, _RoadSideSlope, _RoadName);
                    Wrote = true;
                }

                // One vertex has a start and no end. Drop it instead of leaving the edit open.
                ResetDraft(FeatureEditMode.None);
                Changed?.Invoke(FeatureEditChangeKind.Structure);
                return Wrote;
            }

            if (IsDrawingExclusion)
            {
                bool Wrote = false;
                if (_EditableVertices.Count >= FieldFeatureSet.MIN_EXCLUSION_VERTICES)
                {
                    if (Mode == FeatureEditMode.AddExclusion)
                    {
                        Features.AddExclusion(CopyVertices(), _ExclusionName);
                        Wrote = true;
                    }
                    else if ((EditingFeatureId != null) && (Features.FindExclusion(EditingFeatureId) is ExclusionFeature Exclusion))
                    {
                        Exclusion.ReplaceVertices(CopyVertices());
                        Exclusion.Name = _ExclusionName;
                        Wrote = true;
                    }
                }

                ResetDraft(FeatureEditMode.None);
                Changed?.Invoke(FeatureEditChangeKind.Structure);
                return Wrote;
            }

            if (IsMarkingExit)
            {
                bool Wrote = false;
                if (_ExitPath.Count > 0)
                {
                    if (Mode == FeatureEditMode.AddExit)
                    {
                        Features.AddExit(CopyVertices(), _ExitPath, ExitDepthM, ExitName, IsFinalExit);
                        Wrote = true;
                    }
                    else if ((EditingFeatureId != null) && (Features.FindExit(EditingFeatureId) is FieldExitFeature Exit))
                    {
                        Exit.Replace(CopyVertices(), _ExitPath);
                        Exit.Name = ExitName;
                        Exit.DepthM = ExitDepthM;
                        Wrote = true;
                    }
                }

                ResetDraft(FeatureEditMode.None);
                Changed?.Invoke(FeatureEditChangeKind.Structure);
                return Wrote;
            }

            if (IsPlacingPivot)
            {
                // Without a place, or with an arm that has no length, there is no pivot to save.
                bool Wrote = IsPivotPlaced && (_Pivot.ArmLengthM > 0.0);
                if (Wrote)
                    Features.Pivot = _Pivot.Clone();

                ResetDraft(FeatureEditMode.None);
                Changed?.Invoke(FeatureEditChangeKind.Structure);
                return Wrote;
            }

            if (Mode == FeatureEditMode.AddReferencePoints)
            {
                bool Wrote = false;
                for (int Index = 0; Index < _DraftReferencePoints.Count; Index++)
                {
                    ReferencePointDraft Draft = _DraftReferencePoints[Index];
                    if (string.IsNullOrWhiteSpace(Draft.Name))
                        continue;

                    Features.AddReferencePoint(Draft.Latitude, Draft.Longitude, Draft.Name);
                    Wrote = true;
                }

                ResetDraft(FeatureEditMode.None);
                Changed?.Invoke(FeatureEditChangeKind.Structure);
                return Wrote;
            }

            if (Mode == FeatureEditMode.EditWell)
            {
                WellFeature? Well = EditingFeatureId == null ? null : Features.FindWell(EditingFeatureId);
                bool Wrote = false;
                if ((Well != null) && (_EditableVertices.Count == 1) && (_NewWellPadDiameterM > 0.0))
                {
                    Well.Latitude = _EditableVertices[0].Latitude;
                    Well.Longitude = _EditableVertices[0].Longitude;
                    Well.PadDiameterM = _NewWellPadDiameterM;
                    Wrote = true;
                }

                ResetDraft(FeatureEditMode.None);
                Changed?.Invoke(FeatureEditChangeKind.Structure);
                return Wrote;
            }

            if (Mode == FeatureEditMode.EditRoad)
            {
                RoadFeature? Road = EditingFeatureId == null ? null : Features.FindRoad(EditingFeatureId);
                bool Wrote = false;
                if ((Road != null) &&
                    (_EditableVertices.Count >= FieldFeatureSet.MIN_ROAD_VERTICES) &&
                    (_RoadBedWidthM > 0.0) &&
                    (_RoadHeightM > 0.0) &&
                    (_RoadSideSlope >= 0.0))
                {
                    Road.ReplaceVertices(CopyVertices());
                    Road.Name = _RoadName;
                    Road.BedWidthM = _RoadBedWidthM;
                    Road.HeightM = _RoadHeightM;
                    Road.SideSlope = _RoadSideSlope;
                    Wrote = true;
                }

                ResetDraft(FeatureEditMode.None);
                Changed?.Invoke(FeatureEditChangeKind.Structure);
                return Wrote;
            }

            if (Mode == FeatureEditMode.EditReferencePoint)
            {
                ReferencePointFeature? Point = EditingFeatureId == null ? null : Features.FindReferencePoint(EditingFeatureId);
                bool Wrote = false;
                if ((Point != null) && (_EditableVertices.Count == 1) && !string.IsNullOrWhiteSpace(_EditingReferenceName))
                {
                    Point.Latitude = _EditableVertices[0].Latitude;
                    Point.Longitude = _EditableVertices[0].Longitude;
                    Point.Name = _EditingReferenceName;
                    Wrote = true;
                }

                ResetDraft(FeatureEditMode.None);
                Changed?.Invoke(FeatureEditChangeKind.Structure);
                return Wrote;
            }

            return false;
        }

        /// <summary>
        /// Clears the draft and sets the mode without notifying listeners.
        /// </summary>
        /// <param name="Mode">Mode to enter.</param>
        private void ResetDraft
            (
            FeatureEditMode Mode
            )
        {
            _DraftWells.Clear();
            _DraftReferencePoints.Clear();
            _EditableVertices.Clear();
            _EdgeRoadClicks.Clear();
            EditingFeatureId = null;
            _RoadName = "";
            _ExclusionName = "";
            _FieldEdge = null;
            _Pivot = new PivotFeature();
            _ExitPath = new List<FeatureVertex>();
            ExitName = "";
            IsFinalExit = false;
            ExitDepthM = FieldExitFeature.DEFAULT_DEPTH_M;
            _NewReferenceName = "";
            _EditingReferenceName = "";
            _ReferenceNameFollowsDefault = false;
            this.Mode = Mode;
        }

        /// <summary>
        /// Copies editable vertices into immutable centreline positions.
        /// </summary>
        /// <returns>Centreline suitable for a committed road.</returns>
        private List<FeatureVertex> CopyVertices
            (
            )
        {
            List<FeatureVertex> Vertices = new List<FeatureVertex>(_EditableVertices.Count);
            for (int Index = 0; Index < _EditableVertices.Count; Index++)
            {
                DraftVertex Vertex = _EditableVertices[Index];
                Vertices.Add(new FeatureVertex(Vertex.Latitude, Vertex.Longitude));
            }

            return Vertices;
        }

        /// <summary>
        /// Stores a road cross-section, substituting the defaults when a value is not usable.
        /// </summary>
        /// <param name="BedWidthM">Full road bed width in metres.</param>
        /// <param name="HeightM">Embankment height in metres.</param>
        /// <param name="SideSlope">Horizontal run per one vertical.</param>
        private void AssignRoadSection
            (
            double BedWidthM,
            double HeightM,
            double SideSlope
            )
        {
            _RoadBedWidthM = BedWidthM > 0.0
                ? BedWidthM
                : RoadCrossSection.DefaultBedWidthM(0.0, RoadCrossSection.DEFAULT_SIDE_SLOPE);
            _RoadHeightM = HeightM > 0.0 ? HeightM : RoadCrossSection.DefaultHeightM;
            _RoadSideSlope = (SideSlope >= 0.0) && !double.IsNaN(SideSlope) && !double.IsInfinity(SideSlope)
                ? SideSlope
                : RoadCrossSection.DEFAULT_SIDE_SLOPE;
        }
    }
}
