using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Survey;

namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// One stretch of a road centreline, and whether the machine has room to build it.
    /// </summary>
    /// <param name="From">Start of the stretch.</param>
    /// <param name="To">End of the stretch.</param>
    /// <param name="CanBuild">False when the machine cannot build the full width there.</param>
    public readonly record struct RoadBuildStretch(FeatureVertex From, FeatureVertex To, bool CanBuild);

    /// <summary>
    /// Whether the middle of a road can go in a place.
    /// </summary>
    public enum RoadReachKind : byte
    {
        /// <summary>Outside the field.</summary>
        OutsideField = 0,

        /// <summary>The machine can build a road there in any direction.</summary>
        AnyDirection = 1,

        /// <summary>The machine can build a road there in some directions only, such as alongside the field edge.</summary>
        SomeDirections = 2,

        /// <summary>The machine cannot build a road there in any direction.</summary>
        Nowhere = 3
    }

    /// <summary>
    /// Map of where the middle of a road can go. The first row of cells is the south one, and each runs west to east.
    /// </summary>
    /// <param name="Lanes">Blade widths across the road the map is for.</param>
    /// <param name="Width">Cells across.</param>
    /// <param name="Height">Cells up.</param>
    /// <param name="Cells">One entry per cell.</param>
    /// <param name="NorthWest">North-west corner of the map.</param>
    /// <param name="NorthEast">North-east corner of the map.</param>
    /// <param name="SouthWest">South-west corner of the map.</param>
    public sealed record RoadReachArea
        (
        int Lanes,
        int Width,
        int Height,
        RoadReachKind[] Cells,
        FeatureVertex NorthWest,
        FeatureVertex NorthEast,
        FeatureVertex SouthWest
        );

    /// <summary>
    /// What the check depends on. A new check is needed when any of it changes.
    /// </summary>
    public sealed record RoadBuildCheckKey
        (
        SurveyModel? Survey,
        DesignGrid? Grid,
        double BladeWidthMm,
        double EquipmentWidthFt,
        double EquipmentLengthFt,
        double TurningCircleFt,
        double LeaveFieldFt,
        ExclusionRings Exclusions
        );

    /// <summary>
    /// Tells where the machine can build a road, and lays roads along the field edge that it can build.
    /// The haul engine decides, by the same rules it plans hauls with.
    /// Making one takes about a second on a large field, so it belongs on a background thread. Using one is quick.
    /// </summary>
    public sealed class RoadBuildCheck
    {
        /// <summary>Size of a cell of the reach map in metres. Smaller cells take longer to work out.</summary>
        private const double REACH_CELL_M = 1.0;

        /// <summary>Extra room beside an ignored area, because the engine works on a grid.</summary>
        private const double KEEP_OUT_SPARE_M = 0.25;

        private const double HALF = 0.5;

        /// <summary>Haul engine's checker for this field and machine.</summary>
        private readonly HaulBuilder.RoadChecker _Checker;

        /// <summary>Field ring in project metres. Empty when the field has no ring.</summary>
        private readonly List<(double X, double Y)> _Ring = new List<(double X, double Y)>();

        /// <summary>Areas that count as outside the field, in project metres.</summary>
        private readonly IReadOnlyList<List<(double X, double Y)>> _Ignored;

        /// <summary>Blade width in metres.</summary>
        private readonly double _BladeWidthM;

        /// <summary>Width of the machine in metres.</summary>
        private readonly double _MachineWidthM;

        /// <summary>UTM zone of the field.</summary>
        private readonly int _Zone;

        /// <summary>True in the northern hemisphere.</summary>
        private readonly bool _IsNorthern;

        /// <summary>Planner for the road section last asked for.</summary>
        private (double BedWidthM, double HeightM, double SideSlope, EdgeRoadPlanner Planner)? _Edge;

        /// <summary>Guards <see cref="_Edge"/>.</summary>
        private readonly object _EdgeLock = new object();

        /// <summary>
        /// Reads the field into the engine's checker.
        /// </summary>
        /// <param name="Key">Field and machine to check for.</param>
        public RoadBuildCheck
            (
            RoadBuildCheckKey Key
            )
        {
            List<(double Lat, double Lon)>? Boundary = FieldBoundaryResolver.Resolve(Key.Survey, Key.Grid);
            if (Boundary != null)
                _Ring = BoundaryMask.BuildUtmRing(Boundary);

            List<HaulBuilder.AgdPoint> Points = FieldPoints(Key, _Ring, out _Zone, out _IsNorthern);
            HaulBuilder.HaulBuilderOptions Options = new HaulBuilder.HaulBuilderOptions
            {
                BladeWidthMm = Key.BladeWidthMm,
                EquipmentWidthFt = Key.EquipmentWidthFt,
                EquipmentLengthFt = Key.EquipmentLengthFt,
                MinimumTurningDiameterFt = Key.TurningCircleFt,
                LeaveFieldFt = Key.LeaveFieldFt
            };
            Options.KeepOut.AddRange(Key.Exclusions.Rings);
            _Ignored = Key.Exclusions.Ignored.Rings;
            _BladeWidthM = Key.BladeWidthMm / 1000.0;
            _MachineWidthM = Key.EquipmentWidthFt * FieldConstants.METERS_PER_FOOT;
            _Checker = new HaulBuilder.RoadChecker(
                Options,
                new HaulBuilder.AgdField(Points, new List<HaulBuilder.AgdPoint>(), _Zone, _IsNorthern, 0.0, 0.0, 0));

            if (_Ring.Count == 0)
                return;

            // Work the edge out now for the road a new edge road starts as, so the first click does not wait.
            EdgePlanner(
                RoadCrossSection.DefaultBedWidthM(Key.BladeWidthMm, RoadCrossSection.DEFAULT_SIDE_SLOPE),
                RoadCrossSection.DefaultHeightM,
                RoadCrossSection.DEFAULT_SIDE_SLOPE);
        }

        /// <summary>
        /// Gives what a check of this project depends on.
        /// </summary>
        /// <param name="Project">Open project.</param>
        /// <returns>The key, or null when there is no survey to check against.</returns>
        static public RoadBuildCheckKey? KeyFor
            (
            ProjectDocument Project
            )
        {
            if (!Project.HasSurvey)
                return null;

            HaulSettings Settings = Project.HaulSettings;
            return new RoadBuildCheckKey(
                Project.Survey,
                Project.DesignGrid,
                Settings.BladeWidthMm,
                Settings.EquipmentWidthFt,
                Settings.EquipmentLengthFt,
                Settings.TurningCircleFt,
                Settings.LeaveFieldFt,
                ExclusionRings.FromFeatures(Project.Features));
        }

        /// <summary>
        /// Finds which parts of a road can be built.
        /// </summary>
        /// <param name="Vertices">Centreline vertices.</param>
        /// <param name="BedWidthM">Full road bed width in metres.</param>
        /// <param name="HeightM">Embankment height in metres.</param>
        /// <param name="SideSlope">Horizontal run per one vertical.</param>
        /// <returns>Stretches from the start of the road to its end.</returns>
        public List<RoadBuildStretch> Check
            (
            IReadOnlyList<FeatureVertex> Vertices,
            double BedWidthM,
            double HeightM,
            double SideSlope
            )
        {
            List<RoadBuildStretch> Stretches = new List<RoadBuildStretch>();
            if (Vertices.Count < FieldFeatureSet.MIN_ROAD_VERTICES)
                return Stretches;

            List<(double X, double Y)> Centre = ToMetres(Vertices);
            foreach (HaulBuilder.RoadStretch Part in _Checker.Check(HaulOptionsBuilder.ToRoadCentreline(Centre, BedWidthM, HeightM, SideSlope)))
            {
                FeatureVertex A = Vertices[Part.Segment];
                FeatureVertex B = Vertices[Part.Segment + 1];
                double Dx = Centre[Part.Segment + 1].X - Centre[Part.Segment].X;
                double Dy = Centre[Part.Segment + 1].Y - Centre[Part.Segment].Y;
                double LengthM = Math.Sqrt((Dx * Dx) + (Dy * Dy));
                Stretches.Add(new RoadBuildStretch(
                    Between(A, B, Part.FromM / LengthM),
                    Between(A, B, Part.ToM / LengthM),
                    Part.CanBuild));
            }

            return Stretches;
        }

        /// <summary>
        /// Gives the blade widths across a road. Roads with the same number share a reach map.
        /// </summary>
        /// <param name="BedWidthM">Full road bed width in metres.</param>
        /// <param name="HeightM">Embankment height in metres.</param>
        /// <param name="SideSlope">Horizontal run per one vertical.</param>
        /// <returns>Blade widths.</returns>
        public int LanesAcross
            (
            double BedWidthM,
            double HeightM,
            double SideSlope
            )
        {
            return _Checker.LanesAcross(HaulOptionsBuilder.ToRoadCentreline(new[] { (0.0, 0.0), (1.0, 0.0) }, BedWidthM, HeightM, SideSlope));
        }

        /// <summary>
        /// Maps where the middle of a road can go. It takes about a second on a large field, so it belongs on a background thread.
        /// </summary>
        /// <param name="Lanes">Blade widths across the road.</param>
        /// <returns>The map.</returns>
        public RoadReachArea Reach
            (
            int Lanes
            )
        {
            HaulBuilder.RoadReachMap Map = _Checker.Reach(Lanes, REACH_CELL_M);
            FeatureVertex Corner
                (
                int Column,
                int Row
                )
            {
                UTM.ToLatLon(
                    _Zone,
                    _IsNorthern,
                    Map.WestM + (Column * Map.CellM),
                    Map.SouthM + (Row * Map.CellM),
                    out double Latitude,
                    out double Longitude);
                return new FeatureVertex(Latitude, Longitude);
            }

            return new RoadReachArea(
                Lanes,
                Map.Width,
                Map.Height,
                Map.Cells.Select(Cell => (RoadReachKind)Cell).ToArray(),
                Corner(0, Map.Height),
                Corner(Map.Width, Map.Height),
                Corner(0, 0));
        }

        /// <summary>
        /// Lays a road just inside the field edge from the first place clicked to the last.
        /// It comes in from the edge at a corner, as far as the machine needs to build the corner.
        /// </summary>
        /// <param name="Clicks">Places clicked, in order.</param>
        /// <param name="BedWidthM">Full road bed width in metres.</param>
        /// <param name="HeightM">Embankment height in metres.</param>
        /// <param name="SideSlope">Horizontal run per one vertical.</param>
        /// <returns>Centreline vertices. Empty until there is a road.</returns>
        public List<FeatureVertex> FollowEdge
            (
            IReadOnlyList<FeatureVertex> Clicks,
            double BedWidthM,
            double HeightM,
            double SideSlope
            )
        {
            List<FeatureVertex> Vertices = new List<FeatureVertex>();
            if ((_Ring.Count == 0) || (Clicks.Count < FieldFeatureSet.MIN_ROAD_VERTICES))
                return Vertices;

            foreach ((double X, double Y) in EdgePlanner(BedWidthM, HeightM, SideSlope).Follow(ToMetres(Clicks)))
            {
                UTM.ToLatLon(_Zone, _IsNorthern, X, Y, out double Latitude, out double Longitude);
                Vertices.Add(new FeatureVertex(Latitude, Longitude));
            }

            return Vertices;
        }

        /// <summary>
        /// Gives the edge planner for a road section. The whole edge is worked out once and kept.
        /// </summary>
        private EdgeRoadPlanner EdgePlanner
            (
            double BedWidthM,
            double HeightM,
            double SideSlope
            )
        {
            lock (_EdgeLock)
            {
                if ((_Edge != null) &&
                    (_Edge.Value.BedWidthM == BedWidthM) &&
                    (_Edge.Value.HeightM == HeightM) &&
                    (_Edge.Value.SideSlope == SideSlope))
                    return _Edge.Value.Planner;

                // The toe of the slope lies on the field edge.
                EdgeRoadPlanner Planner = new EdgeRoadPlanner(
                    _Ring,
                    RoadCrossSection.ToeOffsetM(BedWidthM, HeightM, SideSlope),
                    Centre => _Checker.Check(HaulOptionsBuilder.ToRoadCentreline(Centre, BedWidthM, HeightM, SideSlope))
                        .Where(Part => !Part.CanBuild)
                        .Sum(Part => Part.ToM - Part.FromM),
                    _Ignored,
                    ((LanesAcross(BedWidthM, HeightM, SideSlope) - 1) * _BladeWidthM * HALF) + (_MachineWidthM * HALF) + KEEP_OUT_SPARE_M);
                _Edge = (BedWidthM, HeightM, SideSlope, Planner);
                return Planner;
            }
        }

        /// <summary>
        /// Collects the ground the machine may drive on: the design bins when there is a design, else the ground inside
        /// the field edge. The survey points alone will not do, because the engine takes the space between survey passes
        /// to be outside the field. They are used only when the field has no edge.
        /// </summary>
        private static List<HaulBuilder.AgdPoint> FieldPoints
            (
            RoadBuildCheckKey Key,
            IReadOnlyList<(double X, double Y)> Ring,
            out int Zone,
            out bool IsNorthern
            )
        {
            List<HaulBuilder.AgdPoint> Points = new List<HaulBuilder.AgdPoint>();
            int FoundZone = 0;
            bool FoundNorthern = true;
            void Add
                (
                double Latitude,
                double Longitude
                )
            {
                UTM.UTMCoordinate Point = UTM.FromLatLon(Latitude, Longitude);
                FoundZone = Point.Zone;
                FoundNorthern = Point.IsNorthernHemisphere;
                Points.Add(new HaulBuilder.AgdPoint(Latitude, Longitude, 0.0, 0.0, false, Point.Easting, Point.Northing));
            }

            if (Key.Grid != null)
            {
                Key.Grid.EnsureCentroidsFromUtm();
                foreach (GridBinData Bin in Key.Grid.Bins)
                {
                    if (Bin.Valid && (Bin.ExistingM != FieldConstants.BIN_NO_DATA_SENTINEL))
                        Add(Bin.CentroidLat, Bin.CentroidLon);
                }
            }

            if ((Points.Count == 0) && (Key.Survey != null))
            {
                foreach (TopologyPoint Point in Key.Survey.UsedInteriorPoints)
                    Add(Point.Latitude, Point.Longitude);

                if ((Points.Count > 0) && (Ring.Count >= GeoConstants.MIN_POLYGON_VERTICES))
                    Points = GroundInside(Ring, FoundZone, FoundNorthern);
            }

            Zone = FoundZone;
            IsNorthern = FoundNorthern;
            return Points;
        }

        /// <summary>
        /// Covers the ground inside the field edge with points as far apart as design bins.
        /// </summary>
        /// <param name="Ring">Field edge in project metres.</param>
        /// <param name="Zone">UTM zone of the field.</param>
        /// <param name="IsNorthern">True in the northern hemisphere.</param>
        /// <returns>The points.</returns>
        private static List<HaulBuilder.AgdPoint> GroundInside
            (
            IReadOnlyList<(double X, double Y)> Ring,
            int Zone,
            bool IsNorthern
            )
        {
            List<HaulBuilder.AgdPoint> Points = new List<HaulBuilder.AgdPoint>();
            BoundaryRingLookup Edge = BoundaryRingLookup.FromMetres(Ring);
            double West = Ring.Min(Corner => Corner.X);
            double South = Ring.Min(Corner => Corner.Y);
            int Columns = (int)Math.Ceiling((Ring.Max(Corner => Corner.X) - West) / FieldConstants.BIN_SIZE_M);
            int Rows = (int)Math.Ceiling((Ring.Max(Corner => Corner.Y) - South) / FieldConstants.BIN_SIZE_M);
            for (int Row = 0; Row < Rows; Row++)
            {
                double Y = South + ((Row + FieldConstants.BIN_CENTER_OFFSET) * FieldConstants.BIN_SIZE_M);
                for (int Column = 0; Column < Columns; Column++)
                {
                    double X = West + ((Column + FieldConstants.BIN_CENTER_OFFSET) * FieldConstants.BIN_SIZE_M);
                    if (!Edge.IsInside(X, Y))
                        continue;

                    UTM.ToLatLon(Zone, IsNorthern, X, Y, out double Latitude, out double Longitude);
                    Points.Add(new HaulBuilder.AgdPoint(Latitude, Longitude, 0.0, 0.0, false, X, Y));
                }
            }

            return Points;
        }

        private static List<(double X, double Y)> ToMetres
            (
            IReadOnlyList<FeatureVertex> Vertices
            )
        {
            List<(double X, double Y)> Points = new List<(double X, double Y)>(Vertices.Count);
            for (int Index = 0; Index < Vertices.Count; Index++)
            {
                UTM.UTMCoordinate Point = UTM.FromLatLon(Vertices[Index].Latitude, Vertices[Index].Longitude);
                Points.Add((Point.Easting, Point.Northing));
            }

            return Points;
        }

        private static FeatureVertex Between
            (
            FeatureVertex A,
            FeatureVertex B,
            double Share
            )
        {
            return new FeatureVertex(
                A.Latitude + ((B.Latitude - A.Latitude) * Share),
                A.Longitude + ((B.Longitude - A.Longitude) * Share));
        }
    }
}
