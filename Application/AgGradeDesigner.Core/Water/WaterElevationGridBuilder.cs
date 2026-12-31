using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;

namespace AgGradeDesigner.Core.Water
{
    /// <summary>
    /// Builds elevation grids from project basis surfaces for ponding analysis (WATER-SPEC §6.2, §8.1.13).
    /// </summary>
    public static class WaterElevationGridBuilder
    {
        /// <summary>Sentinel elevation for invalid DEM cells.</summary>
        public const float NO_DATA_VALUE = float.NaN;

        /// <summary>A road is built where the ground is this close to its final height, in metres, on most of the ground this near.</summary>
        private const double BUILT_M = 0.08;
        private const double BUILT_AROUND_M = 2.0;

        /// <summary>Sample grid resolution per axis when building survey-only elevation grids.</summary>
        private const int SURVEY_SAMPLER_RESOLUTION = 256;

        /// <summary>
        /// Describes a square elevation grid ready for ponding analysis.
        /// </summary>
        public sealed class ElevationGrid
        {
            /// <summary>Row-major elevation samples in metres.</summary>
            public float[,] Dem { get; init; } = new float[0, 0];

            /// <summary>
            /// Cells in ignored areas, by row and column, or null for none. They are outside the field even when field
            /// surrounds them, so water leaves at their edge. Other gaps inside the field are only missing data.
            /// </summary>
            public bool[,]? Ignored { get; init; }

            /// <summary>Where water can leave the field.</summary>
            public FieldExits Exits { get; init; } = FieldExits.None;

            /// <summary>West and north sides of the grid in project metres, or null when its cells are not square in metres.</summary>
            public (double West, double North)? CornerM { get; init; }

            /// <summary>Grid row count.</summary>
            public int Rows { get; init; }

            /// <summary>Grid column count.</summary>
            public int Cols { get; init; }

            /// <summary>Cell size in metres.</summary>
            public double CellSizeM { get; init; }

            /// <summary>Southern edge latitude in decimal degrees.</summary>
            public double MinLat { get; init; }

            /// <summary>Northern edge latitude in decimal degrees.</summary>
            public double MaxLat { get; init; }

            /// <summary>Western edge longitude in decimal degrees.</summary>
            public double MinLon { get; init; }

            /// <summary>Eastern edge longitude in decimal degrees.</summary>
            public double MaxLon { get; init; }

            /// <summary>
            /// Finds the cell a place is in. The middle of a cell is at whole numbers.
            /// </summary>
            /// <param name="X">Easting in project metres.</param>
            /// <param name="Y">Northing in project metres.</param>
            /// <returns>Row and column, with fractions.</returns>
            public (double Row, double Col) ToCell
                (
                double X,
                double Y
                )
            {
                if (CornerM is (double West, double North))
                    return (((North - Y) / CellSizeM) - 0.5, ((X - West) / CellSizeM) - 0.5);

                // The samples run from edge to edge in degrees. Within one field that is a straight stretch of the metres.
                UTM.UTMCoordinate SouthWest = UTM.FromLatLon(MinLat, MinLon);
                UTM.ToLatLon(SouthWest.Zone, SouthWest.IsNorthernHemisphere, X, Y, out double Latitude, out double Longitude);
                return ((MaxLat - Latitude) / (MaxLat - MinLat) * (Rows - 1), (Longitude - MinLon) / (MaxLon - MinLon) * (Cols - 1));
            }

            /// <summary>
            /// Finds where the middle of a cell is.
            /// </summary>
            /// <param name="Row">Row, from the north.</param>
            /// <param name="Col">Column, from the west.</param>
            /// <returns>Latitude and longitude in decimal degrees.</returns>
            public (double Latitude, double Longitude) ToLatLon
                (
                double Row,
                double Col
                )
            {
                UTM.UTMCoordinate SouthWest = UTM.FromLatLon(MinLat, MinLon);
                if (CornerM is (double West, double North))
                {
                    UTM.ToLatLon(
                        SouthWest.Zone,
                        SouthWest.IsNorthernHemisphere,
                        West + ((Col + 0.5) * CellSizeM),
                        North - ((Row + 0.5) * CellSizeM),
                        out double Latitude,
                        out double Longitude);
                    return (Latitude, Longitude);
                }

                return (MaxLat - ((MaxLat - MinLat) * Row / Math.Max(1, Rows - 1)), MinLon + ((MaxLon - MinLon) * Col / Math.Max(1, Cols - 1)));
            }
        }

        /// <summary>
        /// Attempts to build an elevation grid for the requested basis surface.
        /// </summary>
        /// <param name="Project">Open project.</param>
        /// <param name="BasisSurface">Target basis surface.</param>
        /// <param name="RouteScrubIndex">Route scrub index for haul cut/fill surfaces.</param>
        /// <returns>Grid when the basis surface is available; otherwise null.</returns>
        public static ElevationGrid? TryBuild
            (
            ProjectDocument Project,
            WaterBasisSurfaceKind BasisSurface,
            int RouteScrubIndex
            )
        {
            if (BasisSurface == WaterBasisSurfaceKind.HaulCutFill)
                return TryBuildFromHaul(Project, RouteScrubIndex);

            if (!Project.HasDesign || Project.DesignGrid == null)
                return TryBuildFromSurveySampler(Project, BasisSurface);

            // The roads and berms hold the water on the finished field, so it is the ground with them built that counts.
            if ((BasisSurface == WaterBasisSurfaceKind.Proposed) && (Project.ShownFinishedGround is HaulGrid Built))
            {
                HaulGrid Finished = new HaulGrid(
                    Built.GridSizeM,
                    Built.Width,
                    Built.Height,
                    Built.MinX,
                    Built.MinY,
                    Built.Zone,
                    Built.IsNorthern,
                    Built.Target,
                    Built.Target,
                    Built.Valid);
                ExclusionRings Ignored = ExclusionRings.FromFeatures(Project.Features).Ignored;
                return TryBuildFromLeveledHaulGrid(Finished.Without(Ignored), Ignored, ExitsOn(Project, BasisSurface));
            }

            return TryBuildFromDesignGrid(Project.DesignGrid, BasisSurface, ExitsOn(Project, BasisSurface));
        }

        /// <summary>
        /// Finds where water can leave the ground before the work, or the finished field. A pipe is only there on the finished
        /// field, and water leaves that only through its final exits when it has any.
        /// </summary>
        private static FieldExits ExitsOn
            (
            ProjectDocument Project,
            WaterBasisSurfaceKind BasisSurface
            )
        {
            FieldExits Exits = FieldExits.FromFeatures(Project.Features);
            if (BasisSurface != WaterBasisSurfaceKind.Proposed)
                return Exits.WithBuiltPipes(_ => false);

            return Exits.Pipes.Count == 0 ? Exits : new FieldExits(Array.Empty<FieldExitLine>(), Exits.Pipes, Exits.Berms);
        }

        /// <summary>
        /// Tells whether the hauls have brought the ground at a place to its final height, so a pipe can be under it.
        /// </summary>
        private static bool IsBuilt
            (
            HaulGrid Ground,
            (double X, double Y) At
            )
        {
            double Reach = BUILT_AROUND_M / Ground.GridSizeM;
            double Col = ((At.X - Ground.MinX) / Ground.GridSizeM) - 0.5;
            double Row = ((At.Y - Ground.MinY) / Ground.GridSizeM) - 0.5;
            int Cells = 0;
            int Done = 0;
            for (int R = Math.Max(0, (int)Math.Ceiling(Row - Reach)); R <= Math.Min(Ground.Height - 1, Math.Floor(Row + Reach)); R++)
            {
                for (int C = Math.Max(0, (int)Math.Ceiling(Col - Reach)); C <= Math.Min(Ground.Width - 1, Math.Floor(Col + Reach)); C++)
                {
                    if (!Ground.Valid[R, C])
                        continue;

                    Cells++;
                    Done += Math.Abs(Ground.Existing[R, C] - Ground.Target[R, C]) <= BUILT_M ? 1 : 0;
                }
            }

            return Done * 2 > Cells;
        }

        /// <summary>
        /// Builds an elevation grid from design grid bin elevations using AgGrade
        /// <c>Field.BuildElevationGrid</c> row/column orientation (north at row 0).
        /// </summary>
        /// <param name="Grid">Design grid.</param>
        /// <param name="BasisSurface">Existing or proposed basis surface.</param>
        /// <param name="Exits">Where water can leave the field.</param>
        /// <returns>Elevation grid aligned to design bins.</returns>
        private static ElevationGrid? TryBuildFromDesignGrid
            (
            DesignGrid Grid,
            WaterBasisSurfaceKind BasisSurface,
            FieldExits Exits
            )
        {
            if ((Grid.Width <= 0) || (Grid.Height <= 0) || (Grid.Bins.Count == 0))
                return null;

            int MinBinX = int.MaxValue;
            int MaxBinX = int.MinValue;
            int MinBinY = int.MaxValue;
            int MaxBinY = int.MinValue;
            bool HasValid = false;

            foreach (GridBinData Bin in Grid.Bins)
            {
                if (!Bin.Valid)
                    continue;

                MinBinX = Math.Min(MinBinX, Bin.X);
                MaxBinX = Math.Max(MaxBinX, Bin.X);
                MinBinY = Math.Min(MinBinY, Bin.Y);
                MaxBinY = Math.Max(MaxBinY, Bin.Y);
                HasValid = true;
            }

            if (!HasValid)
                return null;

            int Cols = MaxBinX - MinBinX + 1;
            int Rows = MaxBinY - MinBinY + 1;
            float[,] Dem = new float[Rows, Cols];
            for (Int32 Row = 0; Row < Rows; Row++)
            {
                for (Int32 Col = 0; Col < Cols; Col++)
                    Dem[Row, Col] = NO_DATA_VALUE;
            }

            bool[,]? Ignored = Grid.Ignored.Rings.Count > 0 ? new bool[Rows, Cols] : null;
            foreach (GridBinData Bin in Grid.Bins)
            {
                if (!Bin.Valid && !Bin.IsIgnored)
                    continue;

                // Match AgGrade Field.BuildElevationGrid: row 0 is the northern edge (max bin Y).
                int Row = MaxBinY - Bin.Y;
                int Col = Bin.X - MinBinX;
                if ((Row < 0) || (Row >= Rows) || (Col < 0) || (Col >= Cols))
                    continue;

                if (Bin.IsIgnored)
                {
                    Ignored![Row, Col] = true;
                    continue;
                }

                double Elevation = BasisSurface == WaterBasisSurfaceKind.Proposed ? Bin.ProposedM : Bin.ExistingM;
                Dem[Row, Col] = (float)Elevation;
            }

            ComputeGeographicBoundsFromBins(Grid, MinBinX, MinBinY, MaxBinX, MaxBinY, out double MinLat, out double MaxLat, out double MinLon, out double MaxLon);
            return new ElevationGrid
            {
                Dem = Dem,
                Ignored = Ignored,
                Exits = Exits,
                CornerM = (Grid.OriginEastingM + (MinBinX * Grid.BinSizeM), Grid.OriginNorthingM + ((MaxBinY + 1) * Grid.BinSizeM)),
                Rows = Rows,
                Cols = Cols,
                CellSizeM = Grid.BinSizeM,
                MinLat = MinLat,
                MaxLat = MaxLat,
                MinLon = MinLon,
                MaxLon = MaxLon,
            };
        }

        /// <summary>
        /// Builds an elevation grid from the viewer surface sampler when no design grid exists.
        /// </summary>
        /// <param name="Project">Open project with survey.</param>
        /// <param name="BasisSurface">Existing or proposed basis surface.</param>
        /// <returns>Elevation grid sampled from survey topology.</returns>
        private static ElevationGrid? TryBuildFromSurveySampler
            (
            ProjectDocument Project,
            WaterBasisSurfaceKind BasisSurface
            )
        {
            if (!Project.HasSurvey)
                return null;

            FieldSurfaceSampler Sampler = new FieldSurfaceSampler();
            Sampler.BuildFromProject(Project, SURVEY_SAMPLER_RESOLUTION, null);
            if (Sampler.SampleWidth <= 0)
                return null;

            int Rows = Sampler.SampleHeight;
            int Cols = Sampler.SampleWidth;
            float[,] Dem = new float[Rows, Cols];
            bool[,]? Ignored = Sampler.HasIgnored ? new bool[Rows, Cols] : null;
            bool HasValid = false;
            for (Int32 Row = 0; Row < Rows; Row++)
            {
                for (Int32 Col = 0; Col < Cols; Col++)
                {
                    int Index = (Row * Cols) + Col;
                    if (!Sampler.Valid[Index])
                    {
                        Dem[Row, Col] = NO_DATA_VALUE;
                        if (Ignored != null)
                        {
                            Ignored[Row, Col] = Sampler.IsIgnored(
                                Sampler.MaxLat - ((Sampler.MaxLat - Sampler.MinLat) * Row / Math.Max(1, Rows - 1)),
                                Sampler.MinLon + ((Sampler.MaxLon - Sampler.MinLon) * Col / Math.Max(1, Cols - 1)));
                        }

                        continue;
                    }

                    double Elevation = BasisSurface == WaterBasisSurfaceKind.Proposed
                        ? Sampler.Proposed[Index]
                        : Sampler.Existing[Index];
                    Dem[Row, Col] = (float)Elevation;
                    HasValid = true;
                }
            }

            if (!HasValid)
                return null;

            double LatSpan = Sampler.MaxLat - Sampler.MinLat;
            double LonSpan = Sampler.MaxLon - Sampler.MinLon;
            double CentreLat = (Sampler.MinLat + Sampler.MaxLat) * 0.5;
            double MetresPerLat = FieldConstants.METRES_PER_DEGREE_LAT;
            double MetresPerLon = MetresPerLat * Math.Cos(CentreLat * Math.PI / FieldConstants.DEGREES_PER_RADIAN);
            double CellSizeM = Math.Max(
                LatSpan > 0 ? (LatSpan * MetresPerLat) / Math.Max(1, Rows - 1) : FieldConstants.BIN_SIZE_M,
                LonSpan > 0 ? (LonSpan * MetresPerLon) / Math.Max(1, Cols - 1) : FieldConstants.BIN_SIZE_M);

            return new ElevationGrid
            {
                Dem = Dem,
                Ignored = Ignored,
                Exits = ExitsOn(Project, BasisSurface),
                Rows = Rows,
                Cols = Cols,
                CellSizeM = CellSizeM,
                MinLat = Sampler.MinLat,
                MaxLat = Sampler.MaxLat,
                MinLon = Sampler.MinLon,
                MaxLon = Sampler.MaxLon,
            };
        }

        /// <summary>
        /// Builds an elevation grid from a leveled haul cut/fill surface at a route scrub index.
        /// </summary>
        /// <param name="Project">Open project with haul data.</param>
        /// <param name="RouteScrubIndex">Active route scrub index.</param>
        /// <returns>Elevation grid when haul frame data is available.</returns>
        private static ElevationGrid? TryBuildFromHaul
            (
            ProjectDocument Project,
            int RouteScrubIndex
            )
        {
            if (!Project.HasHaulData || Project.HaulData == null)
                return null;

            HaulGrid LeveledGrid = HaulSurfaceBuilder.ResolveLeveledGrid(Project.HaulData, Project, RouteScrubIndex);
            return TryBuildFromLeveledHaulGrid(LeveledGrid, Project.HaulData.Ignored, FieldExits.FromFeatures(Project.Features));
        }

        /// <summary>
        /// Builds an elevation grid from a leveled haul grid for tests and haul water analysis.
        /// </summary>
        /// <param name="LeveledGrid">Leveled haul grid in haul-builder row order (south at row 0).</param>
        /// <param name="Areas">Areas that count as outside the field, or null for none.</param>
        /// <param name="Exits">Where water can leave the field, or null when no exits are marked.</param>
        /// <returns>Elevation grid with north at row 0, or null when no valid cells exist.</returns>
        internal static ElevationGrid? TryBuildFromLeveledHaulGrid
            (
            HaulGrid LeveledGrid,
            ExclusionRings? Areas = null,
            FieldExits? Exits = null
            )
        {
            if ((LeveledGrid.Width <= 0) || (LeveledGrid.Height <= 0))
                return null;

            float[,] Dem = new float[LeveledGrid.Height, LeveledGrid.Width];
            bool[,]? Ignored = Areas != null && Areas.Rings.Count > 0 ? new bool[LeveledGrid.Height, LeveledGrid.Width] : null;
            bool HasValid = false;
            for (Int32 Row = 0; Row < LeveledGrid.Height; Row++)
            {
                // HaulBuilder grids grow from south (MinY) upward; water DEM row 0 is the northern edge.
                int SourceRow = LeveledGrid.Height - 1 - Row;
                for (Int32 Col = 0; Col < LeveledGrid.Width; Col++)
                {
                    if (!LeveledGrid.Valid[SourceRow, Col])
                    {
                        Dem[Row, Col] = NO_DATA_VALUE;
                        if (Ignored != null)
                        {
                            (double X, double Y) = LeveledGrid.CellCenterXy(Col, SourceRow);
                            Ignored[Row, Col] = Areas!.Contains(X, Y);
                        }

                        continue;
                    }

                    Dem[Row, Col] = (float)LeveledGrid.Existing[SourceRow, Col];
                    HasValid = true;
                }
            }

            if (!HasValid)
                return null;

            FieldBounds Bounds = HaulScrubFrameBuilder.ComputeGridBounds(LeveledGrid);
            return new ElevationGrid
            {
                Dem = Dem,
                Ignored = Ignored,
                Exits = (Exits ?? FieldExits.None).WithBuiltPipes(Under => IsBuilt(LeveledGrid, Under)),
                CornerM = (LeveledGrid.MinX, LeveledGrid.MinY + (LeveledGrid.Height * LeveledGrid.GridSizeM)),
                Rows = LeveledGrid.Height,
                Cols = LeveledGrid.Width,
                CellSizeM = LeveledGrid.GridSizeM,
                MinLat = Bounds.MinLat,
                MaxLat = Bounds.MaxLat,
                MinLon = Bounds.MinLon,
                MaxLon = Bounds.MaxLon,
            };
        }

        /// <summary>
        /// Computes WGS-84 bounds for a populated bin index range using UTM grid origin (AgGrade SW/NE corners).
        /// </summary>
        /// <param name="Grid">Design grid carrying origin and zone metadata.</param>
        /// <param name="MinBinX">Minimum populated bin column index.</param>
        /// <param name="MinBinY">Minimum populated bin row index.</param>
        /// <param name="MaxBinX">Maximum populated bin column index.</param>
        /// <param name="MaxBinY">Maximum populated bin row index.</param>
        /// <param name="MinLat">Southern bound in decimal degrees.</param>
        /// <param name="MaxLat">Northern bound in decimal degrees.</param>
        /// <param name="MinLon">Western bound in decimal degrees.</param>
        /// <param name="MaxLon">Eastern bound in decimal degrees.</param>
        private static void ComputeGeographicBoundsFromBins
            (
            DesignGrid Grid,
            int MinBinX,
            int MinBinY,
            int MaxBinX,
            int MaxBinY,
            out double MinLat,
            out double MaxLat,
            out double MinLon,
            out double MaxLon
            )
        {
            double SwEastingM = Grid.OriginEastingM + (MinBinX * Grid.BinSizeM);
            double SwNorthingM = Grid.OriginNorthingM + (MinBinY * Grid.BinSizeM);
            double NeEastingM = Grid.OriginEastingM + ((MaxBinX + 1) * Grid.BinSizeM);
            double NeNorthingM = Grid.OriginNorthingM + ((MaxBinY + 1) * Grid.BinSizeM);
            UTM.ToLatLon(Grid.UtmZone, Grid.UtmNorth, SwEastingM, SwNorthingM, out MinLat, out MinLon);
            UTM.ToLatLon(Grid.UtmZone, Grid.UtmNorth, NeEastingM, NeNorthingM, out MaxLat, out MaxLon);
        }
    }
}
