using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Builds leveled haul grid elevations and populates the dedicated haul 3D sampler channel.
    /// </summary>
    public static class HaulSurfaceBuilder
    {
        /// <summary>
        /// Half-cell offset when converting grid indices to UTM cell centres.
        /// </summary>
        private const double CELL_CENTER_OFFSET = 0.5;

        /// <summary>
        /// Cached source grid reference for leveled-grid reuse.
        /// </summary>
        private static HaulGrid? _CachedSourceGrid;

        /// <summary>
        /// Cached route scrub index paired with <see cref="_CachedLeveledGrid"/>.
        /// </summary>
        private static int _CachedRouteScrubIndex = -1;

        /// <summary>
        /// Cached leveled grid for the pinned haul 3D route scrub index.
        /// </summary>
        private static HaulGrid? _CachedLeveledGrid;

        /// <summary>
        /// Serializes access to the leveled-grid cache.
        /// </summary>
        private static readonly object LeveledGridCacheLock = new object();

        /// <summary>
        /// Clears cached leveled grids after haul regeneration or scrub discard.
        /// </summary>
        public static void InvalidateLeveledGridCache
            (
            )
        {
            lock (LeveledGridCacheLock)
            {
                _CachedSourceGrid = null;
                _CachedRouteScrubIndex = -1;
                _CachedLeveledGrid = null;
            }
        }

        /// <summary>
        /// Returns the haul processing grid after applying the pass prefix for a route scrub index.
        /// </summary>
        /// <param name="Data">Active haul data.</param>
        /// <param name="Project">Open project used to rebuild the grid when no live result is present.</param>
        /// <param name="RouteScrubIndex">Zero-based route scrub index.</param>
        /// <returns>Grid snapshot matching the haul 2D cut/fill base map at the supplied index.</returns>
        public static HaulGrid ResolveLeveledGrid
            (
            HaulData Data,
            ProjectDocument Project,
            int RouteScrubIndex
            )
        {
            HaulGrid Source = Data.Grid;
            lock (LeveledGridCacheLock)
            {
                if (_CachedLeveledGrid != null &&
                    _CachedRouteScrubIndex == RouteScrubIndex &&
                    ReferenceEquals(_CachedSourceGrid, Source))
                {
                    return _CachedLeveledGrid;
                }
            }

            IReadOnlyList<HaulPassDto> PassesAlreadyDriven = Data.PassesShownAtStep(RouteScrubIndex);
            HaulGrid LeveledGrid;
            if (PassesAlreadyDriven.Count == 0)
            {
                LeveledGrid = Source;
            }
            else
            {
                LeveledGrid = HaulGridLeveling.BuildAfterPasses(Source, PassesAlreadyDriven);
            }

            lock (LeveledGridCacheLock)
            {
                _CachedSourceGrid = Source;
                _CachedRouteScrubIndex = RouteScrubIndex;
                _CachedLeveledGrid = LeveledGrid;
            }

            return LeveledGrid;
        }

        /// <summary>
        /// Populates the dedicated haul-leveled channel from survey existing elevations and leveled haul grid values.
        /// Samples on a road or pad use the haul section at that point.
        /// </summary>
        /// <param name="Sampler">Viewer surface sampler built from the project survey.</param>
        /// <param name="LeveledGrid">Leveled haul grid for the pinned route scrub index.</param>
        /// <param name="DiagnosticsCollector">Optional overlay diagnostics collector.</param>
        internal static void PopulateHaulLeveledChannel
            (
            FieldSurfaceSampler Sampler,
            HaulGrid LeveledGrid,
            HaulThreeDOverlayDiagnosticsCollector? DiagnosticsCollector = null
            )
        {
            if (Sampler.SampleWidth <= 0 || Sampler.SampleHeight <= 0)
                return;

            // intent: haul 3D must never seed from survey Existing; unset samples stay NaN until resampled
            double[] HaulLeveled = new double[Sampler.Existing.Length];
            Array.Fill(HaulLeveled, double.NaN);
            double[] HaulTarget = new double[Sampler.Existing.Length];
            Array.Fill(HaulTarget, double.NaN);
            bool[] Valid = Sampler.Valid;
            double LatSpan = Sampler.MaxLat - Sampler.MinLat;
            double LonSpan = Sampler.MaxLon - Sampler.MinLon;
            if (LatSpan <= 0 || LonSpan <= 0 || LeveledGrid.GridSizeM <= 0)
                return;

            // intent: a cell without a survey point inside the field would leave a hole in the 3D mesh
            HaulGrid TargetGrid = FillInteriorGaps(WithTargetAsGround(LeveledGrid));
            LeveledGrid = FillInteriorGaps(LeveledGrid);

            int SampleWidthSpan = Math.Max(1, Sampler.SampleWidth - 1);
            int SampleHeightSpan = Math.Max(1, Sampler.SampleHeight - 1);
            double MaxEasting = LeveledGrid.MinX + LeveledGrid.Width * LeveledGrid.GridSizeM;
            double MaxNorthing = LeveledGrid.MinY + LeveledGrid.Height * LeveledGrid.GridSizeM;

            // Resample each survey vertex from the haul grid so the 3D mesh is continuous.
            for (int Sy = 0; Sy < Sampler.SampleHeight; Sy++)
            {
                double Lat = Sampler.MaxLat - (Sy / (double)SampleHeightSpan) * LatSpan;
                for (int Sx = 0; Sx < Sampler.SampleWidth; Sx++)
                {
                    int Idx = Sy * Sampler.SampleWidth + Sx;
                    if (!Valid[Idx])
                        continue;

                    double Lon = Sampler.MinLon + (Sx / (double)SampleWidthSpan) * LonSpan;
                    UTM.UTMCoordinate Utm = UTM.FromLatLon(Lat, Lon);
                    if (Utm.Zone != LeveledGrid.Zone || Utm.IsNorthernHemisphere != LeveledGrid.IsNorthern)
                    {
                        DiagnosticsCollector?.Record(
                            Idx,
                            HaulThreeDOverlayDiagnosticsCollector.SampleOutcome.WrongUtmZone,
                            double.NaN);
                        continue;
                    }

                    // intent: clamp perimeter samples to the haul grid so the mesh never falls back to survey Existing
                    if (TrySampleLeveledExistingClamped(
                            LeveledGrid,
                            Utm.Easting,
                            Utm.Northing,
                            MaxEasting,
                            MaxNorthing,
                            out double Elevation,
                            out bool UsedEdgeClamp))
                    {
                        HaulLeveled[Idx] = Elevation;
                        if (TrySampleLeveledExistingClamped(
                                TargetGrid,
                                Utm.Easting,
                                Utm.Northing,
                                MaxEasting,
                                MaxNorthing,
                                out double Finished,
                                out _))
                        {
                            HaulTarget[Idx] = Finished;
                        }

                        DiagnosticsCollector?.Record(
                            Idx,
                            UsedEdgeClamp
                                ? HaulThreeDOverlayDiagnosticsCollector.SampleOutcome.OutsideHaulUtmBox
                                : HaulThreeDOverlayDiagnosticsCollector.SampleOutcome.Updated,
                            Elevation);
                    }
                    else
                    {
                        DiagnosticsCollector?.Record(
                            Idx,
                            HaulThreeDOverlayDiagnosticsCollector.SampleOutcome.SampleFailed,
                            double.NaN);
                    }
                }
            }

            Sampler.SetHaulLeveledChannel(HaulLeveled, HaulTarget);
        }

        /// <summary>
        /// Puts the finished heights of a design with roads and pads in the proposed ground of a viewer surface.
        /// They are sampled the same way as for the comparison with a haul. Samples past the grid keep the design height.
        /// </summary>
        /// <param name="Sampler">Viewer surface sampler that already has the proposed ground of the design.</param>
        /// <param name="Finished">Finished heights.</param>
        internal static void OverlayFinishedGround
            (
            FieldSurfaceSampler Sampler,
            HaulGrid Finished
            )
        {
            HaulGrid Ground = FillInteriorGaps(WithTargetAsGround(Finished));
            double HalfCellM = Ground.GridSizeM * CELL_CENTER_OFFSET;
            double EastM = Ground.MinX + (Ground.Width * Ground.GridSizeM) - HalfCellM;
            double NorthM = Ground.MinY + (Ground.Height * Ground.GridSizeM) - HalfCellM;
            double LatSpan = Sampler.MaxLat - Sampler.MinLat;
            double LonSpan = Sampler.MaxLon - Sampler.MinLon;
            Parallel.For(0, Sampler.SampleHeight, Row =>
            {
                double Lat = Sampler.MaxLat - (LatSpan * Row / Math.Max(1, Sampler.SampleHeight - 1));
                for (int Col = 0; Col < Sampler.SampleWidth; Col++)
                {
                    int Index = (Row * Sampler.SampleWidth) + Col;
                    if (!Sampler.Valid[Index])
                        continue;

                    UTM.UTMCoordinate Place = UTM.FromLatLon(Lat, Sampler.MinLon + (LonSpan * Col / Math.Max(1, Sampler.SampleWidth - 1)));
                    if (Place.Zone != Ground.Zone || Place.IsNorthernHemisphere != Ground.IsNorthern)
                        continue;

                    // The outermost samples lie half a cell past the last cell centre. The road must reach them too.
                    if (TrySampleLeveledExistingBilinear(
                            Ground,
                            Math.Clamp(Place.Easting, Ground.MinX + HalfCellM, EastM),
                            Math.Clamp(Place.Northing, Ground.MinY + HalfCellM, NorthM),
                            out double Elevation))
                        Sampler.Proposed[Index] = Elevation;
                }
            });
        }

        /// <summary>
        /// Returns a grid whose ground is the finished field, so it is sampled exactly like the current ground.
        /// </summary>
        /// <param name="Grid">Haul grid. It is not changed.</param>
        /// <returns>Grid with the finished heights as its ground.</returns>
        private static HaulGrid WithTargetAsGround
            (
            HaulGrid Grid
            )
        {
            return new HaulGrid(
                Grid.GridSizeM,
                Grid.Width,
                Grid.Height,
                Grid.MinX,
                Grid.MinY,
                Grid.Zone,
                Grid.IsNorthern,
                Grid.Target,
                Grid.Target,
                Grid.Valid);
        }

        /// <summary>
        /// Gives cells without a survey point the average height of the cells around them, for drawing only.
        /// Cells that connect to the outside of the grid are beyond the field edge and stay empty.
        /// </summary>
        /// <param name="Grid">Leveled haul grid. It is not changed.</param>
        /// <returns>The same grid when it has no gaps, otherwise a filled copy.</returns>
        internal static HaulGrid FillInteriorGaps
            (
            HaulGrid Grid
            )
        {
            int Width = Grid.Width;
            int Height = Grid.Height;
            bool[,] Outside = new bool[Height, Width];
            Queue<(int Row, int Col)> Pending = new Queue<(int Row, int Col)>();

            void Visit(int Row, int Col)
            {
                if (Row < 0 || Row >= Height || Col < 0 || Col >= Width || Grid.Valid[Row, Col] || Outside[Row, Col])
                    return;

                Outside[Row, Col] = true;
                Pending.Enqueue((Row, Col));
            }

            for (int Row = 0; Row < Height; Row++)
            {
                Visit(Row, 0);
                Visit(Row, Width - 1);
            }

            for (int Col = 0; Col < Width; Col++)
            {
                Visit(0, Col);
                Visit(Height - 1, Col);
            }

            while (Pending.Count > 0)
            {
                (int Row, int Col) = Pending.Dequeue();
                Visit(Row - 1, Col);
                Visit(Row + 1, Col);
                Visit(Row, Col - 1);
                Visit(Row, Col + 1);
            }

            List<(int Row, int Col)> Gaps = new List<(int Row, int Col)>();
            for (int Row = 0; Row < Height; Row++)
            {
                for (int Col = 0; Col < Width; Col++)
                {
                    if (!Grid.Valid[Row, Col] && !Outside[Row, Col])
                        Gaps.Add((Row, Col));
                }
            }

            if (Gaps.Count == 0)
                return Grid;

            double[,] Existing = (double[,])Grid.Existing.Clone();
            bool[,] Valid = (bool[,])Grid.Valid.Clone();

            // Wider gaps fill from their rim inwards, one ring at a time.
            while (Gaps.Count > 0)
            {
                List<(int Row, int Col, double Elevation)> Ring = new List<(int Row, int Col, double Elevation)>();
                List<(int Row, int Col)> Left = new List<(int Row, int Col)>();
                foreach ((int Row, int Col) in Gaps)
                {
                    double Sum = 0.0;
                    int Count = 0;
                    for (int NearRow = Math.Max(0, Row - 1); NearRow <= Math.Min(Height - 1, Row + 1); NearRow++)
                    {
                        for (int NearCol = Math.Max(0, Col - 1); NearCol <= Math.Min(Width - 1, Col + 1); NearCol++)
                        {
                            if (!Valid[NearRow, NearCol])
                                continue;

                            Sum += Existing[NearRow, NearCol];
                            Count++;
                        }
                    }

                    if (Count > 0)
                        Ring.Add((Row, Col, Sum / Count));
                    else
                        Left.Add((Row, Col));
                }

                foreach ((int Row, int Col, double Elevation) in Ring)
                {
                    Existing[Row, Col] = Elevation;
                    Valid[Row, Col] = true;
                }

                Gaps = Left;
            }

            return new HaulGrid(
                Grid.GridSizeM,
                Width,
                Height,
                Grid.MinX,
                Grid.MinY,
                Grid.Zone,
                Grid.IsNorthern,
                Existing,
                Grid.Target,
                Valid);
        }

        /// <summary>
        /// Bilinearly samples the leveled haul grid, clamping perimeter coordinates to the grid extent.
        /// </summary>
        /// <param name="Grid">Leveled haul grid in the grid UTM frame.</param>
        /// <param name="Easting">Sample easting in metres.</param>
        /// <param name="Northing">Sample northing in metres.</param>
        /// <param name="MaxEasting">Eastern edge of the haul grid in metres.</param>
        /// <param name="MaxNorthing">Northern edge of the haul grid in metres.</param>
        /// <param name="Elevation">Sampled elevation in metres when successful.</param>
        /// <param name="UsedEdgeClamp">True when easting or northing were clamped to the haul grid edge.</param>
        /// <returns>True when a valid elevation was resolved.</returns>
        private static bool TrySampleLeveledExistingClamped
            (
            HaulGrid Grid,
            double Easting,
            double Northing,
            double MaxEasting,
            double MaxNorthing,
            out double Elevation,
            out bool UsedEdgeClamp
            )
        {
            UsedEdgeClamp = Easting < Grid.MinX || Easting > MaxEasting ||
                            Northing < Grid.MinY || Northing > MaxNorthing;
            double ClampedEasting = Math.Clamp(Easting, Grid.MinX, MaxEasting);
            double ClampedNorthing = Math.Clamp(Northing, Grid.MinY, MaxNorthing);
            return TrySampleLeveledExistingBilinear(Grid, ClampedEasting, ClampedNorthing, out Elevation);
        }

        /// <summary>
        /// Bilinearly samples leveled haul grid elevation at a UTM location inside the grid extent.
        /// </summary>
        /// <param name="Grid">Leveled haul grid in the grid UTM frame.</param>
        /// <param name="Easting">Sample easting in metres.</param>
        /// <param name="Northing">Sample northing in metres.</param>
        /// <param name="Elevation">Sampled elevation in metres when successful.</param>
        /// <returns>True when a valid elevation was resolved.</returns>
        private static bool TrySampleLeveledExistingBilinear
            (
            HaulGrid Grid,
            double Easting,
            double Northing,
            out double Elevation
            )
        {
            Elevation = 0;
            if (Grid.Width <= 0 || Grid.Height <= 0)
                return false;

            double ColFrac = (Easting - Grid.MinX) / Grid.GridSizeM - CELL_CENTER_OFFSET;
            double RowFrac = (Northing - Grid.MinY) / Grid.GridSizeM - CELL_CENTER_OFFSET;
            if (ColFrac < 0 || RowFrac < 0 || ColFrac > Grid.Width - 1 || RowFrac > Grid.Height - 1)
                return false;

            int Col0 = (int)Math.Floor(ColFrac);
            int Row0 = (int)Math.Floor(RowFrac);
            int Col1 = Math.Min(Col0 + 1, Grid.Width - 1);
            int Row1 = Math.Min(Row0 + 1, Grid.Height - 1);
            double Tx = ColFrac - Col0;
            double Ty = RowFrac - Row0;

            bool Valid00 = Grid.Valid[Row0, Col0];
            bool Valid10 = Grid.Valid[Row0, Col1];
            bool Valid01 = Grid.Valid[Row1, Col0];
            bool Valid11 = Grid.Valid[Row1, Col1];
            if (Valid00 && Valid10 && Valid01 && Valid11)
            {
                double E00 = Grid.Existing[Row0, Col0];
                double E10 = Grid.Existing[Row0, Col1];
                double E01 = Grid.Existing[Row1, Col0];
                double E11 = Grid.Existing[Row1, Col1];
                double Top = E00 + ((E10 - E00) * Tx);
                double Bottom = E01 + ((E11 - E01) * Tx);
                Elevation = Top + ((Bottom - Top) * Ty);
                return true;
            }

            return TrySampleNearestLeveledExisting(Grid, ColFrac, RowFrac, out Elevation);
        }

        /// <summary>
        /// Returns the nearest valid haul-grid cell elevation when bilinear corners are incomplete.
        /// </summary>
        /// <param name="Grid">Leveled haul grid in the grid UTM frame.</param>
        /// <param name="ColFrac">Fractional column index measured from the grid western edge.</param>
        /// <param name="RowFrac">Fractional row index measured from the grid southern edge.</param>
        /// <param name="Elevation">Sampled elevation in metres when successful.</param>
        /// <returns>True when a valid nearest cell was found.</returns>
        private static bool TrySampleNearestLeveledExisting
            (
            HaulGrid Grid,
            double ColFrac,
            double RowFrac,
            out double Elevation
            )
        {
            Elevation = 0;
            int Col = Math.Clamp((int)Math.Round(ColFrac), 0, Grid.Width - 1);
            int Row = Math.Clamp((int)Math.Round(RowFrac), 0, Grid.Height - 1);
            if (!Grid.Valid[Row, Col])
                return false;

            Elevation = Grid.Existing[Row, Col];
            return true;
        }

        /// <summary>
        /// Builds the dedicated haul-leveled channel for a route scrub index on a viewer surface sampler.
        /// </summary>
        /// <param name="Data">Active haul data.</param>
        /// <param name="Project">Open project used to rebuild the grid when no live result is present.</param>
        /// <param name="RouteScrubIndex">Zero-based route scrub index.</param>
        /// <param name="Sampler">Viewer surface sampler built from the project survey.</param>
        /// <param name="DiagnosticsCollector">Optional overlay diagnostics collector.</param>
        public static void BuildHaulLeveledChannelForScrubIndex
            (
            HaulData Data,
            ProjectDocument Project,
            int RouteScrubIndex,
            FieldSurfaceSampler Sampler,
            HaulThreeDOverlayDiagnosticsCollector? DiagnosticsCollector = null
            )
        {
            HaulGrid LeveledGrid = ResolveLeveledGrid(Data, Project, RouteScrubIndex);
            PopulateHaulLeveledChannel(
                Sampler,
                LeveledGrid,
                DiagnosticsCollector);
        }

        /// <summary>
        /// Returns the leveled haul grid for diagnostics without mutating viewer state.
        /// </summary>
        /// <param name="Data">Active haul data.</param>
        /// <param name="Project">Open project used to rebuild the grid when no live result is present.</param>
        /// <param name="RouteScrubIndex">Zero-based route scrub index.</param>
        /// <returns>Grid snapshot matching the haul 2D cut/fill base map at the supplied index.</returns>
        public static HaulGrid ResolveLeveledGridForDiagnostics
            (
            HaulData Data,
            ProjectDocument Project,
            int RouteScrubIndex
            )
        {
            return ResolveLeveledGrid(Data, Project, RouteScrubIndex);
        }
    }
}
