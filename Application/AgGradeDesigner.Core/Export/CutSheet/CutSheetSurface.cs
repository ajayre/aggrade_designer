using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// The existing and proposed ground the cut sheet reports, on one square grid.
    /// </summary>
    public sealed class CutSheetSurface
    {
        /// <summary>Middle of a cell as a share of its size.</summary>
        private const double CELL_MIDDLE = 0.5;

        /// <summary>Field area for each known height, in cells, above which the gaps between heights are filled.</summary>
        private const double COARSE_RATIO = 1.5;

        /// <summary>How far to look for known heights when filling a gap, in spacings between them.</summary>
        private const double REACH_SPACINGS = 1.5;

        /// <summary>Largest height difference that still counts as the same ground, in metres.</summary>
        private const double SAME_HEIGHT_M = 0.03;

        /// <summary>Share of open field that must agree with the design before a haul plan is taken as current.</summary>
        private const double AGREEING_SHARE = 0.98;

        /// <summary>Ground beside a road or pad that its build can also change, in metres.</summary>
        private const double BUILD_MARGIN_M = 6.0;

        /// <summary>Share of its height a road must stand above the field to count as built into the haul plan.</summary>
        private const double RAISED_SHARE = 0.4;

        /// <summary>Distance between the places checked along a road, in metres.</summary>
        private const double ROAD_CHECK_STEP_M = 5.0;

        /// <summary>Share of the places checked that must be raised.</summary>
        private const double RAISED_PLACES_SHARE = 0.8;

        /// <summary>Widest hole in the field that is drawn over, in cells to each side.</summary>
        private const int HOLE_REACH = 2;

        /// <summary>Room between a road or pad and the contours in metres.</summary>
        private const double CONTOUR_MARGIN_M = 1.5;

        private CutSheetSurface
            (
            double CellM,
            double MinX,
            double MinY,
            int Zone,
            bool IsNorthern,
            double[,] Existing,
            double[,] Proposed,
            bool[,] Valid,
            bool IncludesFeatures,
            ExclusionRings Ignored
            )
        {
            this.CellM = CellM;
            this.MinX = MinX;
            this.MinY = MinY;
            this.Zone = Zone;
            this.IsNorthern = IsNorthern;
            this.Existing = Existing;
            this.Proposed = Proposed;
            this.Valid = Valid;
            this.IncludesFeatures = IncludesFeatures;
            Drawn = (bool[,])Valid.Clone();
            FillHoles(Ignored);
        }

        /// <summary>Cell size in metres.</summary>
        public double CellM { get; }

        /// <summary>UTM easting of the west edge in metres.</summary>
        public double MinX { get; }

        /// <summary>UTM northing of the south edge in metres.</summary>
        public double MinY { get; }

        /// <summary>UTM zone.</summary>
        public int Zone { get; }

        /// <summary>Whether the field is north of the equator.</summary>
        public bool IsNorthern { get; }

        /// <summary>Existing elevation in metres, by row from the south and column from the west.</summary>
        public double[,] Existing { get; }

        /// <summary>Proposed elevation in metres.</summary>
        public double[,] Proposed { get; }

        /// <summary>Cells that are in the field.</summary>
        public bool[,] Valid { get; }

        /// <summary>
        /// Cells to draw: the field and the pinholes in it. Rounding in survey files leaves single cells empty.
        /// Pinholes have heights, but areas and volumes leave them out, the same as everywhere else in the application.
        /// </summary>
        public bool[,] Drawn { get; }

        /// <summary>Whether the proposed ground has the roads and well pads built into it.</summary>
        public bool IncludesFeatures { get; }

        /// <summary>Areas the machine stays out of. The ground in them is proposed as it is.</summary>
        public ExclusionRings Exclusions { get; private set; } = new ExclusionRings(Array.Empty<List<(double X, double Y)>>());

        /// <summary>Rows in the grid.</summary>
        public int Rows => Valid.GetLength(0);

        /// <summary>Columns in the grid.</summary>
        public int Cols => Valid.GetLength(1);

        /// <summary>
        /// Picks the ground to report. Roads and pads are only built into the haul plan's ground, so that is used when
        /// the field has any and the plan still matches the design. Otherwise it is the design as drawn.
        /// </summary>
        /// <param name="Project">Project with a design.</param>
        /// <returns>Ground before and after.</returns>
        /// <exception cref="InvalidOperationException">There is no proposed surface.</exception>
        static public CutSheetSurface FromProject
            (
            ProjectDocument Project
            )
        {
            CutSheetSurface Design = WithoutFeatures(Project);
            ExclusionRings Rings = Design.Exclusions;
            if (!HasFeatures(Project) || !Project.HasHaulData || Project.HaulData!.Payload.Grid == null ||
                !Project.HaulData.Payload.PlannedExclusions().Equals(Rings))
                return Design;

            CutSheetSurface Built = WithFeatures(Project.HaulData.Grid, Rings);
            return IsCurrent(Built, Design, Project.Features, Rings) ? Built : Design;
        }

        /// <summary>
        /// Reports the design as drawn, without roads and pads.
        /// </summary>
        /// <param name="Project">Project with a design.</param>
        /// <returns>Ground before and after.</returns>
        /// <exception cref="InvalidOperationException">There is no proposed surface.</exception>
        static public CutSheetSurface WithoutFeatures
            (
            ProjectDocument Project
            )
        {
            DesignGrid Grid = Project.DesignGrid
                ?? throw new InvalidOperationException("Create a design before exporting a cut sheet.");
            return FromDesign(Grid, FieldBoundaryResolver.Resolve(Project.Survey, Grid)).LeaveAlone(ExclusionRings.FromFeatures(Project.Features));
        }

        /// <summary>
        /// Reports ground that the haul engine has built the roads and pads into.
        /// </summary>
        /// <param name="Ground">Ground from the haul engine.</param>
        /// <param name="Rings">Areas to leave alone.</param>
        /// <returns>Ground before and after.</returns>
        static public CutSheetSurface WithFeatures
            (
            HaulGrid Ground,
            ExclusionRings Rings
            )
        {
            Ground = Ground.Without(Rings.Ignored);
            return new CutSheetSurface(
                Ground.GridSizeM,
                Ground.MinX,
                Ground.MinY,
                Ground.Zone,
                Ground.IsNorthern,
                (double[,])Ground.Existing.Clone(),
                (double[,])Ground.Target.Clone(),
                Ground.Valid,
                true,
                Rings.Ignored).LeaveAlone(Rings);
        }

        /// <summary>
        /// Proposes the ground inside exclusions as it is, because nothing is cut or filled there.
        /// </summary>
        /// <param name="Rings">Areas to leave alone.</param>
        /// <returns>This surface.</returns>
        private CutSheetSurface LeaveAlone
            (
            ExclusionRings Rings
            )
        {
            Exclusions = Rings;
            for (int Row = 0; (Rings.Rings.Count > 0) && (Row < Rows); Row++)
            {
                for (int Col = 0; Col < Cols; Col++)
                {
                    if (Drawn[Row, Col] && IsObstructed(Col, Row))
                        Proposed[Row, Col] = Existing[Row, Col];
                }
            }

            return this;
        }

        /// <summary>
        /// Tells whether a place is inside an exclusion.
        /// </summary>
        /// <param name="ColAt">Column, where a whole number is the middle of a cell.</param>
        /// <param name="RowAt">Row, where a whole number is the middle of a cell.</param>
        /// <returns>True inside an exclusion.</returns>
        public bool IsObstructed
            (
            double ColAt,
            double RowAt
            )
        {
            return Exclusions.Contains(MinX + ((ColAt + CELL_MIDDLE) * CellM), MinY + ((RowAt + CELL_MIDDLE) * CellM));
        }

        /// <summary>
        /// Gives heights to empty cells that have field on opposite sides.
        /// </summary>
        /// <param name="Ignored">Areas that count as outside the field. They stay empty.</param>
        private void FillHoles
            (
            ExclusionRings Ignored
            )
        {
            for (int Row = 0; Row < Rows; Row++)
            {
                for (int Col = 0; Col < Cols; Col++)
                {
                    if (Valid[Row, Col] || Ignored.Contains(MinX + ((Col + CELL_MIDDLE) * CellM), MinY + ((Row + CELL_MIDDLE) * CellM)))
                        continue;

                    foreach ((int Up, int Across) in new[] { (0, 1), (1, 0) })
                    {
                        (int Row, int Col)? Before = Nearest(Row, Col, -Up, -Across);
                        (int Row, int Col)? After = Nearest(Row, Col, Up, Across);
                        if (Before == null || After == null)
                            continue;

                        Existing[Row, Col] = (Existing[Before.Value.Row, Before.Value.Col] + Existing[After.Value.Row, After.Value.Col]) * CELL_MIDDLE;
                        Proposed[Row, Col] = (Proposed[Before.Value.Row, Before.Value.Col] + Proposed[After.Value.Row, After.Value.Col]) * CELL_MIDDLE;
                        Drawn[Row, Col] = true;
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// Finds the field next to an empty cell.
        /// </summary>
        /// <param name="Row">Row.</param>
        /// <param name="Col">Column.</param>
        /// <param name="Up">Rows in each step.</param>
        /// <param name="Across">Columns in each step.</param>
        /// <returns>Cell, or null when it is too far away.</returns>
        private (int Row, int Col)? Nearest
            (
            int Row,
            int Col,
            int Up,
            int Across
            )
        {
            for (int Step = 1; Step <= HOLE_REACH; Step++)
            {
                int AtRow = Row + (Up * Step);
                int AtCol = Col + (Across * Step);
                if (AtRow >= 0 && AtCol >= 0 && AtRow < Rows && AtCol < Cols && Valid[AtRow, AtCol])
                    return (AtRow, AtCol);
            }

            return null;
        }

        /// <summary>
        /// Gets the cells to draw contours over. They stop at built roads and pads, and at exclusions, whose steep sides would only be a black smear.
        /// </summary>
        /// <param name="Features">Roads and wells.</param>
        /// <param name="IsProposed">Whether the contours are of the proposed ground.</param>
        /// <returns>Cells.</returns>
        public bool[,] ContourCells
            (
            FieldFeatureSet Features,
            bool IsProposed
            )
        {
            if (!IsProposed || (!IncludesFeatures && Exclusions.Rings.Count == 0))
                return Drawn;

            bool[,] Cells = IncludesFeatures ? MarkFeatures(this, Features, CONTOUR_MARGIN_M, out _) : new bool[Rows, Cols];
            for (int Row = 0; (Exclusions.Rings.Count > 0) && (Row < Rows); Row++)
            {
                for (int Col = 0; Col < Cols; Col++)
                {
                    // One cell more, because heights are read between a cell and its neighbours.
                    Cells[Row, Col] |= IsObstructed(Col, Row) ||
                        IsObstructed(Col - 1, Row) || IsObstructed(Col + 1, Row) ||
                        IsObstructed(Col, Row - 1) || IsObstructed(Col, Row + 1);
                }
            }

            for (int Row = 0; Row < Rows; Row++)
            {
                for (int Col = 0; Col < Cols; Col++)
                    Cells[Row, Col] = Drawn[Row, Col] && !Cells[Row, Col];
            }

            return Cells;
        }

        /// <summary>
        /// Checks for a road or well.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <returns>True when the field has at least one.</returns>
        static public bool HasFeatures
            (
            ProjectDocument Project
            )
        {
            return Project.Features.Wells.Count > 0 ||
                Project.Features.Roads.Any(Road => Road.Vertices.Count >= FieldFeatureSet.MIN_ROAD_VERTICES);
        }

        /// <summary>
        /// Lays the design out as a grid.
        /// </summary>
        /// <param name="Grid">Design.</param>
        /// <param name="Boundary">Field edge, or null when unknown.</param>
        /// <returns>Ground before and after.</returns>
        static internal CutSheetSurface FromDesign
            (
            DesignGrid Grid,
            IReadOnlyList<(double Lat, double Lon)>? Boundary
            )
        {
            int Rows = Math.Max(1, Grid.Height);
            int Cols = Math.Max(1, Grid.Width);
            double[,] Existing = new double[Rows, Cols];
            double[,] Proposed = new double[Rows, Cols];
            bool[,] Valid = new bool[Rows, Cols];
            int Known = 0;
            foreach (GridBinData Bin in Grid.Bins)
            {
                if (!Bin.Valid || Bin.ExistingM == FieldConstants.BIN_NO_DATA_SENTINEL ||
                    Bin.X < 0 || Bin.Y < 0 || Bin.X >= Cols || Bin.Y >= Rows)
                    continue;

                Known += Valid[Bin.Y, Bin.X] ? 0 : 1;
                Existing[Bin.Y, Bin.X] = Bin.ExistingM;
                Proposed[Bin.Y, Bin.X] = Bin.ProposedM;
                Valid[Bin.Y, Bin.X] = true;
            }

            if (Known == 0)
                throw new InvalidOperationException("The design has no ground to report.");

            if (Boundary != null)
            {
                List<(double X, double Y)> Ring = BoundaryMask.BuildUtmRing(Boundary);
                double Ratio = (PolygonArea.ComputeAreaSquareMetres(Ring) - Grid.Ignored.AreaWithinM2(Ring)) / (Known * Grid.BinSizeM * Grid.BinSizeM);
                if (Ratio > COARSE_RATIO)
                    Valid = FillGaps(Grid, Ring, (int)Math.Ceiling(REACH_SPACINGS * Math.Sqrt(Ratio)), Existing, Proposed, Valid);
            }

            return new CutSheetSurface(
                Grid.BinSizeM,
                Grid.OriginEastingM,
                Grid.OriginNorthingM,
                Grid.UtmZone,
                Grid.UtmNorth,
                Existing,
                Proposed,
                Valid,
                false,
                Grid.Ignored);
        }

        /// <summary>
        /// Fills the cells between widely spaced heights, so areas and volumes cover the whole field.
        /// </summary>
        /// <param name="Grid">Design.</param>
        /// <param name="Ring">Field edge in UTM metres.</param>
        /// <param name="Reach">Cells to look around in.</param>
        /// <param name="Existing">Existing heights. Filled in place.</param>
        /// <param name="Proposed">Proposed heights. Filled in place.</param>
        /// <param name="Known">Cells with heights of their own.</param>
        /// <returns>Cells that now have heights.</returns>
        static private bool[,] FillGaps
            (
            DesignGrid Grid,
            IReadOnlyList<(double X, double Y)> Ring,
            int Reach,
            double[,] Existing,
            double[,] Proposed,
            bool[,] Known
            )
        {
            int Rows = Known.GetLength(0);
            int Cols = Known.GetLength(1);
            bool[,] Filled = (bool[,])Known.Clone();
            Parallel.For(0, Rows, Row =>
            {
                for (int Col = 0; Col < Cols; Col++)
                {
                    double X = Grid.OriginEastingM + ((Col + CELL_MIDDLE) * Grid.BinSizeM);
                    double Y = Grid.OriginNorthingM + ((Row + CELL_MIDDLE) * Grid.BinSizeM);
                    if (Known[Row, Col] || !BoundaryMask.IsInsideBoundary(X, Y, Ring) || Grid.Ignored.Contains(X, Y))
                        continue;

                    double Weight = 0.0;
                    double ExistingSum = 0.0;
                    double ProposedSum = 0.0;
                    for (int NearRow = Math.Max(0, Row - Reach); NearRow <= Math.Min(Rows - 1, Row + Reach); NearRow++)
                    {
                        for (int NearCol = Math.Max(0, Col - Reach); NearCol <= Math.Min(Cols - 1, Col + Reach); NearCol++)
                        {
                            // Only heights that were there at the start are read, so filled cells never feed each other.
                            if (!Known[NearRow, NearCol])
                                continue;

                            int Across = NearCol - Col;
                            int Along = NearRow - Row;
                            double Share = 1.0 / ((Across * Across) + (Along * Along));
                            Weight += Share;
                            ExistingSum += Share * Existing[NearRow, NearCol];
                            ProposedSum += Share * Proposed[NearRow, NearCol];
                        }
                    }

                    if (Weight <= 0.0)
                        continue;

                    Existing[Row, Col] = ExistingSum / Weight;
                    Proposed[Row, Col] = ProposedSum / Weight;
                    Filled[Row, Col] = true;
                }
            });
            return Filled;
        }

        /// <summary>
        /// Checks that a haul plan was made from this design and these roads and wells. Editing them keeps the old plan.
        /// </summary>
        /// <param name="Built">Ground from the haul plan.</param>
        /// <param name="Design">Ground from the design.</param>
        /// <param name="Features">Roads and wells.</param>
        /// <param name="Exclusions">Areas the plan left as they were, whatever the design says.</param>
        /// <returns>True when the plan can be reported.</returns>
        static private bool IsCurrent
            (
            CutSheetSurface Built,
            CutSheetSurface Design,
            FieldFeatureSet Features,
            ExclusionRings Exclusions
            )
        {
            bool[,] NearFeature = MarkFeatures(Built, Features, BUILD_MARGIN_M, out List<(double X, double Y, double HeightM)> Tops);
            List<double> Change = new List<double>();
            for (int Row = 0; Row < Built.Rows; Row++)
            {
                for (int Col = 0; Col < Built.Cols; Col++)
                {
                    if (!Built.Valid[Row, Col] || NearFeature[Row, Col])
                        continue;

                    double X = Built.MinX + ((Col + CELL_MIDDLE) * Built.CellM);
                    double Y = Built.MinY + ((Row + CELL_MIDDLE) * Built.CellM);
                    if (!Exclusions.Contains(X, Y) && Design.TrySampleUtm(X, Y, out _, out double ProposedM))
                        Change.Add(Built.Proposed[Row, Col] - ProposedM);
                }
            }

            if (Change.Count == 0)
                return false;

            // The whole field is lowered by one amount to supply the roads and pads.
            Change.Sort();
            double FieldM = Change[Change.Count / 2];
            int Agreeing = Change.Count(ChangeM => Math.Abs(ChangeM - FieldM) <= SAME_HEIGHT_M);
            if (Agreeing < Change.Count * AGREEING_SHARE)
                return false;

            int Raised = 0;
            int Checked = 0;
            foreach ((double X, double Y, double HeightM) in Tops)
            {
                // No road is built inside an exclusion.
                if (Exclusions.Contains(X, Y) || !Built.TrySampleUtm(X, Y, out _, out double BuiltM) || !Design.TrySampleUtm(X, Y, out _, out double DesignM))
                    continue;

                Checked++;
                Raised += BuiltM - DesignM - FieldM >= HeightM * RAISED_SHARE ? 1 : 0;
            }

            return Raised >= Checked * RAISED_PLACES_SHARE;
        }

        /// <summary>
        /// Marks the ground that roads and pads can change.
        /// </summary>
        /// <param name="Ground">Grid to mark.</param>
        /// <param name="Features">Roads and wells.</param>
        /// <param name="MarginM">Ground to mark beyond the foot of each side slope, in metres.</param>
        /// <param name="Tops">Places that must be raised, in UTM metres, with the height built there.</param>
        /// <returns>Marked cells.</returns>
        static private bool[,] MarkFeatures
            (
            CutSheetSurface Ground,
            FieldFeatureSet Features,
            double MarginM,
            out List<(double X, double Y, double HeightM)> Tops
            )
        {
            bool[,] Marked = new bool[Ground.Rows, Ground.Cols];
            Tops = new List<(double X, double Y, double HeightM)>();
            foreach (WellFeature Well in Features.Wells)
            {
                // The haul engine gives a pad the default road height.
                UTM.UTMCoordinate At = UTM.FromLatLon(Well.Latitude, Well.Longitude);
                Tops.Add((At.Easting, At.Northing, RoadCrossSection.DefaultHeightM));
                double ToeM = RoadCrossSection.ToeOffsetM(Well.PadDiameterM, RoadCrossSection.DefaultHeightM, RoadCrossSection.DEFAULT_SIDE_SLOPE);
                Mark(Ground, Marked, At.Easting, At.Northing, ToeM + MarginM);
            }

            foreach (RoadFeature Road in Features.Roads)
            {
                double ReachM = RoadCrossSection.ToeOffsetM(Road.BedWidthM, Road.HeightM, Road.SideSlope) + MarginM;
                for (int Index = 0; Index + 1 < Road.Vertices.Count; Index++)
                {
                    UTM.UTMCoordinate From = UTM.FromLatLon(Road.Vertices[Index].Latitude, Road.Vertices[Index].Longitude);
                    UTM.UTMCoordinate To = UTM.FromLatLon(Road.Vertices[Index + 1].Latitude, Road.Vertices[Index + 1].Longitude);
                    double Dx = To.Easting - From.Easting;
                    double Dy = To.Northing - From.Northing;
                    int Steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((Dx * Dx) + (Dy * Dy)) / ROAD_CHECK_STEP_M));
                    for (int Step = 0; Step <= Steps; Step++)
                    {
                        double X = From.Easting + (Dx * Step / Steps);
                        double Y = From.Northing + (Dy * Step / Steps);
                        Tops.Add((X, Y, Road.HeightM));
                        Mark(Ground, Marked, X, Y, ReachM);
                    }
                }
            }

            return Marked;
        }

        /// <summary>
        /// Marks a circle of cells.
        /// </summary>
        /// <param name="Ground">Grid.</param>
        /// <param name="Marked">Cells to mark.</param>
        /// <param name="X">UTM easting of the middle.</param>
        /// <param name="Y">UTM northing of the middle.</param>
        /// <param name="RadiusM">Radius in metres.</param>
        static private void Mark
            (
            CutSheetSurface Ground,
            bool[,] Marked,
            double X,
            double Y,
            double RadiusM
            )
        {
            double ColAt = ((X - Ground.MinX) / Ground.CellM) - CELL_MIDDLE;
            double RowAt = ((Y - Ground.MinY) / Ground.CellM) - CELL_MIDDLE;
            double Reach = RadiusM / Ground.CellM;
            for (int Row = Math.Max(0, (int)(RowAt - Reach)); Row <= Math.Min(Ground.Rows - 1, RowAt + Reach); Row++)
            {
                for (int Col = Math.Max(0, (int)(ColAt - Reach)); Col <= Math.Min(Ground.Cols - 1, ColAt + Reach); Col++)
                    Marked[Row, Col] |= ((Row - RowAt) * (Row - RowAt)) + ((Col - ColAt) * (Col - ColAt)) <= Reach * Reach;
            }
        }

        /// <summary>
        /// Reads the ground at a UTM place.
        /// </summary>
        /// <param name="X">Easting in metres.</param>
        /// <param name="Y">Northing in metres.</param>
        /// <param name="ExistingM">Existing elevation in metres.</param>
        /// <param name="ProposedM">Proposed elevation in metres.</param>
        /// <returns>False outside the field.</returns>
        public bool TrySampleUtm
            (
            double X,
            double Y,
            out double ExistingM,
            out double ProposedM
            )
        {
            double ColAt = ((X - MinX) / CellM) - CELL_MIDDLE;
            double RowAt = ((Y - MinY) / CellM) - CELL_MIDDLE;
            return TrySampleCell(ColAt, RowAt, out ExistingM, out ProposedM);
        }

        /// <summary>
        /// Reads the ground between cell middles.
        /// </summary>
        /// <param name="ColAt">Column, where a whole number is the middle of a cell.</param>
        /// <param name="RowAt">Row, where a whole number is the middle of a cell.</param>
        /// <param name="ExistingM">Existing elevation in metres.</param>
        /// <param name="ProposedM">Proposed elevation in metres.</param>
        /// <returns>False outside the field.</returns>
        public bool TrySampleCell
            (
            double ColAt,
            double RowAt,
            out double ExistingM,
            out double ProposedM
            )
        {
            ExistingM = double.NaN;
            ProposedM = double.NaN;
            int Col = (int)Math.Floor(ColAt + CELL_MIDDLE);
            int Row = (int)Math.Floor(RowAt + CELL_MIDDLE);
            if (!IsDrawn(Row, Col))
                return false;

            int Col0 = (int)Math.Floor(ColAt);
            int Row0 = (int)Math.Floor(RowAt);
            if (!IsDrawn(Row0, Col0) || !IsDrawn(Row0, Col0 + 1) || !IsDrawn(Row0 + 1, Col0) || !IsDrawn(Row0 + 1, Col0 + 1))
            {
                ExistingM = Existing[Row, Col];
                ProposedM = Proposed[Row, Col];
                return true;
            }

            double Right = ColAt - Col0;
            double Up = RowAt - Row0;
            ExistingM = Blend(Existing, Row0, Col0, Right, Up);
            ProposedM = Blend(Proposed, Row0, Col0, Right, Up);
            return true;
        }

        /// <summary>
        /// Reads the cut or fill of the cell that a UTM place is in, without blending it with its neighbours.
        /// </summary>
        /// <param name="X">Easting in metres.</param>
        /// <param name="Y">Northing in metres.</param>
        /// <param name="DepthM">Proposed minus existing in metres.</param>
        /// <returns>False outside the field.</returns>
        public bool TryReadDepth
            (
            double X,
            double Y,
            out double DepthM
            )
        {
            int Col = (int)Math.Floor((X - MinX) / CellM);
            int Row = (int)Math.Floor((Y - MinY) / CellM);
            bool IsField = IsDrawn(Row, Col);
            DepthM = IsField ? Proposed[Row, Col] - Existing[Row, Col] : double.NaN;
            return IsField;
        }

        /// <summary>
        /// Checks for a cell in the field.
        /// </summary>
        /// <param name="Row">Row.</param>
        /// <param name="Col">Column.</param>
        /// <returns>False outside the grid or the field.</returns>
        private bool IsDrawn
            (
            int Row,
            int Col
            )
        {
            return Row >= 0 && Col >= 0 && Row < Rows && Col < Cols && Drawn[Row, Col];
        }

        /// <summary>
        /// Blends four neighbouring heights.
        /// </summary>
        /// <param name="HeightM">Heights in metres.</param>
        /// <param name="Row">South row.</param>
        /// <param name="Col">West column.</param>
        /// <param name="Right">Share of the way east.</param>
        /// <param name="Up">Share of the way north.</param>
        /// <returns>Height in metres.</returns>
        static private double Blend
            (
            double[,] HeightM,
            int Row,
            int Col,
            double Right,
            double Up
            )
        {
            double South = (HeightM[Row, Col] * (1.0 - Right)) + (HeightM[Row, Col + 1] * Right);
            double North = (HeightM[Row + 1, Col] * (1.0 - Right)) + (HeightM[Row + 1, Col + 1] * Right);
            return (South * (1.0 - Up)) + (North * Up);
        }
    }
}
