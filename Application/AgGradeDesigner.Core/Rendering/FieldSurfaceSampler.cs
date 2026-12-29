using AgGradeDesigner.Core;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;

using AgGradeDesigner.Core.Models;

using AgGradeDesigner.Core.Survey;

using System.Threading;
using System.Threading.Tasks;

using SkiaSharp;



namespace AgGradeDesigner.Core.Rendering

{

    /// <summary>

    /// Builds a high-resolution scalar field for smooth viewer rendering (§2.4.13).

    /// </summary>

    public sealed class FieldSurfaceSampler

    {

        /// <summary>Default sample grid resolution per axis when none is specified.</summary>
        private const int DEFAULT_RESOLUTION = 256;

        /// <summary>Box-blur passes applied after the scalar field is built.</summary>
        private const int SMOOTH_PASSES = 2;

        /// <summary>Maximum bin delta treated as a flat design (use-existing-topology fast path).</summary>
        private const double ZERO_DELTA_TOLERANCE_M = 1e-9;

        /// <summary>Passes that pull sparse-expansion fringe elevations toward interior neighbours.</summary>
        private const int SPARSE_FRINGE_SMOOTH_PASSES = 6;



        /// <summary>Raster width in sample cells.</summary>

        public int SampleWidth { get; private set; }



        /// <summary>Raster height in sample cells.</summary>

        public int SampleHeight { get; private set; }



        /// <summary>Southern edge latitude of the sample extent.</summary>

        public double MinLat { get; private set; }



        /// <summary>Northern edge latitude of the sample extent.</summary>

        public double MaxLat { get; private set; }



        /// <summary>Western edge longitude of the sample extent.</summary>

        public double MinLon { get; private set; }



        /// <summary>Eastern edge longitude of the sample extent.</summary>

        public double MaxLon { get; private set; }



        /// <summary>Minimum existing elevation across valid samples.</summary>

        public double MinElevation { get; private set; }



        /// <summary>Maximum existing elevation across valid samples.</summary>

        public double MaxElevation { get; private set; }



        /// <summary>Flattened existing elevation samples indexed row-major.</summary>

        public double[] Existing { get; private set; } = Array.Empty<double>();



        /// <summary>Flattened proposed elevation samples indexed row-major.</summary>

        public double[] Proposed { get; private set; } = Array.Empty<double>();



        /// <summary>Validity mask parallel to <see cref="Existing"/> and <see cref="Proposed"/>.</summary>

        public bool[] Valid { get; private set; } = Array.Empty<bool>();



        /// <summary>Flattened haul-leveled elevation samples built once per pinned haul 3D frame.</summary>

        public double[] HaulLeveled { get; private set; } = Array.Empty<double>();

        /// <summary>
        /// Finished heights the haul works towards, roads and pads included, parallel to <see cref="HaulLeveled"/>.
        /// </summary>
        public double[] HaulTarget { get; private set; } = Array.Empty<double>();



        /// <summary>True when <see cref="HaulLeveled"/> has been populated for the pinned haul 3D frame.</summary>

        public bool HaulLeveledIsBuilt { get; private set; }



        /// <summary>Minimum haul-leveled elevation across valid samples.</summary>

        public double HaulLeveledMinElevation { get; private set; }



        /// <summary>Maximum haul-leveled elevation across valid samples.</summary>

        public double HaulLeveledMaxElevation { get; private set; }



        /// <summary>Field boundary vertices in geographic coordinates for contour clipping.</summary>

        public IReadOnlyList<(double Lat, double Lon)>? BoundaryLatLon { get; private set; }



        /// <summary>Inpaint passes applied while building the high-resolution contour grid.</summary>
        private const int CONTOUR_INPAINT_PASSES = 8;

        /// <summary>Smoothing passes applied to the fine contour sampling grid.</summary>
        private const int CONTOUR_FINE_SMOOTH_PASSES = 2;

        /// <summary>Progress value reported when a pipeline stage completes.</summary>
        private const int PROGRESS_COMPLETE_PERCENT = 100;

        /// <summary>Blur radius in cells for cached 3D mesh hillshade factors.</summary>
        private const int MESH_HILLSHADE_BLUR_RADIUS = 2;

        /// <summary>Vertical exaggeration fraction used when computing mesh hillshade.</summary>
        private const double HILLSHADE_Z_SCALE_FRACTION = 0.25;

        /// <summary>Minimum elevation span treated as non-degenerate for display scaling.</summary>
        private const double MIN_ELEVATION_RANGE_M = 1e-6;

        /// <summary>Fractional pad added around design-grid geographic extent.</summary>
        private const double GRID_EXTENT_PAD_FRACTION = 0.01;

        /// <summary>Fractional pad added around survey-only geographic extent.</summary>
        private const double SURVEY_EXTENT_PAD_FRACTION = 0.02;

        /// <summary>Minimum lat/lon pad in degrees when expanding sample extent.</summary>
        private const double MIN_EXTENT_PAD_DEGREES = 0.00001;

        /// <summary>Valid-cell ratio below which sparse expansion inpainting is enabled.</summary>
        private const double SPARSE_FILL_RATIO_THRESHOLD = 0.5;

        /// <summary>Off-plane bin count above which full warp resampling is used instead of plane-plus-stamp.</summary>
        private const int LOCALIZED_EDIT_BIN_THRESHOLD = 10000;

        /// <summary>Largest share of the design that may be off the plane and still count as an edit to it.</summary>
        private const double LOCALIZED_EDIT_MAX_SHARE = 0.5;

        /// <summary>Neighbour-expansion passes when blending localized bin edits into the plane overlay.</summary>
        private const int LOCALIZED_EDIT_EXPANSION_PASSES = 4;

        /// <summary>Design bin count above which survey points are rasterized instead of IDW-sampled.</summary>
        private const int LARGE_GRID_BIN_THRESHOLD = 1000;

        /// <summary>Neighbour-expansion passes for filling sparse survey rasters.</summary>
        private const int SPARSE_EXPANSION_PASSES = 12;

        /// <summary>Weight applied when averaging duplicate samples at the same raster cell.</summary>
        private const double DUPLICATE_SAMPLE_AVERAGE_FACTOR = 0.5;

        /// <summary>Closing morphology passes applied to the observed boundary mask.</summary>
        private const int MORPHOLOGY_CLOSE_PASSES = 2;

        /// <summary>Maximum propagation passes when expanding the observed boundary mask.</summary>
        private const int OBSERVED_MASK_PROPAGATION_MAX_PASSES = 256;

        /// <summary>Maximum inpaint passes when filling interior holes in the valid mask.</summary>
        private const int INTERIOR_HOLE_FILL_MAX_PASSES = 64;

        /// <summary>Minimum valid neighbours required before sparse expansion accepts a cell.</summary>
        private const int MIN_EXPAND_NEIGHBOUR_COUNT = 2;

        /// <summary>Minimum boundary vertex count required to build a clipping ring.</summary>
        private const int MIN_BOUNDARY_VERTEX_COUNT = 3;

        /// <summary>Minimum grid width and height required for quad validity tests.</summary>
        private const int MIN_VALID_QUAD_GRID_SIZE = 2;

        /// <summary>Number of neighbours considered in eight-connected morphology and expansion.</summary>
        private const int EIGHT_CONNECTED_NEIGHBOR_COUNT = 8;

        /// <summary>Divisor mapping completed work units to coarse progress percentages.</summary>
        private const int PROGRESS_REPORT_DIVISOR = 100;

        /// <summary>Divisor for progress updates during large survey rasterization.</summary>
        private const int SURVEY_RASTERIZE_REPORT_DIVISOR = 10;

        /// <summary>Progress percent reached when plan-view colour map generation finishes.</summary>
        private const int PROGRESS_COLORMAP_END_PERCENT = 40;

        /// <summary>Progress percent reached when contour extraction finishes.</summary>
        private const int PROGRESS_CONTOUR_END_PERCENT = 95;

        /// <summary>Progress percent at the start of parallel 3D mesh hillshade prewarm.</summary>
        private const int PROGRESS_THREE_D_HILLSHADE_START_PERCENT = 0;

        /// <summary>Progress percent at the end of parallel 3D mesh hillshade prewarm.</summary>
        private const int PROGRESS_THREE_D_HILLSHADE_END_PERCENT = 50;

        /// <summary>Progress percent at the start of parallel 3D contour prewarm.</summary>
        private const int PROGRESS_THREE_D_CONTOUR_START_PERCENT = 50;

        /// <summary>Progress percent at the end of parallel 3D contour prewarm.</summary>
        private const int PROGRESS_THREE_D_CONTOUR_END_PERCENT = 95;

        /// <summary>Progress percent reached when design-grid sampling finishes.</summary>
        private const int PROGRESS_GRID_SAMPLE_END_PERCENT = 90;

        /// <summary>Progress percent reached when survey IDW sampling finishes.</summary>
        private const int PROGRESS_SURVEY_SAMPLE_END_PERCENT = 85;

        /// <summary>Progress percent reached when survey rasterization finishes.</summary>
        private const int PROGRESS_SURVEY_RASTERIZE_END_PERCENT = 70;

        /// <summary>Progress percent reached when contour-grid inpainting finishes.</summary>
        private const int PROGRESS_CONTOUR_INPAINT_END_PERCENT = 60;

        /// <summary>Progress percent at which contour fine-grid smoothing begins.</summary>
        private const int PROGRESS_CONTOUR_SMOOTH_START_PERCENT = 80;

        /// <summary>Progress percent at which post-build scalar smoothing begins.</summary>
        private const int PROGRESS_SMOOTH_START_PERCENT = 90;

        /// <summary>Per-content-view plan-view and mesh hillshade caches.</summary>
        private readonly ViewDisplayCacheStore _ViewDisplayCaches = new ViewDisplayCacheStore();



        /// <summary>

        /// Returns the scalar value at a flattened sample index for the given content view.

        /// </summary>

        /// <param name="ContentView">Scalar channel to read.</param>

        /// <param name="Idx">Flattened row-major sample index.</param>

        /// <returns>Scalar value at the index.</returns>

        public double GetScalarAtIndex

            (

            FieldContentView ContentView,

            int Idx

            )

        {

            // Dispatch flattened index reads through the active scalar channel.
            return ContentView switch

            {

                FieldContentView.Proposed => Proposed[Idx],

                FieldContentView.CutFill => Existing[Idx] - Proposed[Idx],

                FieldContentView.Haul => HaulLeveledIsBuilt ? HaulLeveled[Idx] : double.NaN,

                _ => Existing[Idx]

            };

        }



        /// <summary>

        /// Returns a cached or freshly built plan-view colour map bitmap.

        /// </summary>

        /// <param name="ContentView">Scalar channel to colour.</param>

        /// <param name="VMin">Minimum value of the display range.</param>

        /// <param name="VMax">Maximum value of the display range.</param>

        /// <param name="ApplyHillshade">When true, applies hillshade modulation.</param>

        /// <param name="Progress">Optional progress reporter for colour-map generation.</param>

        /// <param name="SupersampleFactor">Supersample factor forwarded to <see cref="PlanViewColorMapBuilder"/>.</param>

        /// <returns>RGBA bitmap for the scalar field.</returns>

        public SKBitmap GetPlanViewColorMap

            (

            FieldContentView ContentView,

            double VMin,

            double VMax,

            bool ApplyHillshade,

            IProgress<int>? Progress = null,

            int SupersampleFactor = PlanViewColorMapBuilder.FullSupersampleFactor

            )

        {

            EnsurePlanViewBaseCache(ContentView, VMin, VMax, Progress, SupersampleFactor);

            ViewDisplayCache Cache = _ViewDisplayCaches.Get(ContentView);

            if (!ApplyHillshade)

                return Cache.ColorMapBase!;



            EnsurePlanViewHillshadeCache(ContentView);

            return Cache.ColorMapHillshadeCache!;

        }



        /// <summary>

        /// Returns a cached hillshade factor for a surface grid vertex (3D mesh shading).

        /// </summary>

        /// <param name="ContentView">Scalar channel used for slope calculation.</param>

        /// <param name="GridIndex">Flattened row-major index into the sample grid.</param>

        /// <returns>Shade factor in [0, 1], or NaN when invalid.</returns>

        public double GetMeshHillshadeFactor

            (

            FieldContentView ContentView,

            int GridIndex

            )

        {

            EnsureMeshHillshadeCache(ContentView);

            ViewDisplayCache Cache = _ViewDisplayCaches.Get(ContentView);
            if (Cache.MeshHillshadeCache == null || GridIndex < 0 || GridIndex >= Cache.MeshHillshadeCache.Length)
                return double.NaN;

            return Cache.MeshHillshadeCache[GridIndex];

        }



        /// <summary>

        /// Builds or returns the base (unshaded) plan-view colour map cache.

        /// </summary>

        private void EnsurePlanViewBaseCache

            (

            FieldContentView ContentView,

            double VMin,

            double VMax,

            IProgress<int>? Progress = null,

            int SupersampleFactor = PlanViewColorMapBuilder.FullSupersampleFactor

            )

        {

            ViewDisplayCache Cache = _ViewDisplayCaches.Get(ContentView);

            if (Cache.ColorMapBase != null

                && Cache.ColorMapVMin == VMin

                && Cache.ColorMapVMax == VMax

                && Cache.ColorMapSupersample >= SupersampleFactor)

            {

                Progress?.Report(PROGRESS_COMPLETE_PERCENT);

                return;

            }



            Cache.InvalidateColorMaps();

            Cache.ColorMapBase = PlanViewColorMapBuilder.Build(

                this, ContentView, VMin, VMax, ApplyHillshade: false, Progress, SupersampleFactor);

            Cache.ColorMapVMin = VMin;

            Cache.ColorMapVMax = VMax;

            Cache.ColorMapSupersample = SupersampleFactor;

        }



        /// <summary>

        /// Composes the hillshade-modulated colour map from cached base colours and shade grid.

        /// </summary>

        private void EnsurePlanViewHillshadeCache

            (

            FieldContentView ContentView

            )

        {

            ViewDisplayCache Cache = _ViewDisplayCaches.Get(ContentView);

            if (Cache.ColorMapHillshadeCache != null)

                return;



            if (Cache.PlanViewShadeGrid == null)

            {

                (Cache.PlanViewShadeGrid, _, _) = PlanViewColorMapBuilder.BuildShadeGrid(

                    this, ContentView, Cache.ColorMapSupersample);

            }



            Cache.ColorMapHillshadeCache?.Dispose();

            Cache.ColorMapHillshadeCache = PlanViewColorMapBuilder.ApplyHillshadeGrid(Cache.ColorMapBase!, Cache.PlanViewShadeGrid);

        }



        /// <summary>

        /// Precomputes per-vertex hillshade factors on the sample grid for 3D rendering.

        /// </summary>

        private void EnsureMeshHillshadeCache

            (

            FieldContentView ContentView

            )

        {

            ViewDisplayCache Cache = _ViewDisplayCaches.Get(ContentView);

            if (Cache.MeshHillshadeCache != null)

                return;



            int Count = SampleWidth * SampleHeight;

            Cache.MeshHillshadeCache = new double[Count];

            double CentreLat = (MinLat + MaxLat) * FieldConstants.EXTENT_MIDPOINT_FRACTION;

            double ZScale = ComputeHillshadeZScale();

            Parallel.For(0, SampleHeight, Sy =>
            {
                for (int Sx = 0; Sx < SampleWidth; Sx++)
                {
                    int Idx = Sy * SampleWidth + Sx;

                    if (!Valid[Idx])
                    {
                        Cache.MeshHillshadeCache[Idx] = double.NaN;
                        continue;
                    }

                    double Lon = MinLon + (MaxLon - MinLon) * Sx / Math.Max(1, SampleWidth - 1);
                    double Lat = MaxLat - (MaxLat - MinLat) * Sy / Math.Max(1, SampleHeight - 1);
                    Cache.MeshHillshadeCache[Idx] = HillshadeRenderer.ComputeFactorAtLocation(
                        this, ContentView, CentreLat, Lat, Lon, ZScale);
                }
            });

            HillshadeRenderer.BoxBlurShadeGrid(Cache.MeshHillshadeCache, SampleWidth, SampleHeight, Radius: MESH_HILLSHADE_BLUR_RADIUS);

        }



        /// <summary>

        /// Computes vertical exaggeration for 2D hillshade so sub-metre relief is visible.

        /// </summary>

        /// <returns>Z scale factor relating horizontal extent to elevation range.</returns>

        public double ComputeHillshadeZScale

            (

            )

        {

            double CentreLat = (MinLat + MaxLat) * FieldConstants.EXTENT_MIDPOINT_FRACTION;

            double SpanMetresLat = (MaxLat - MinLat) * FieldConstants.METRES_PER_DEGREE_LAT;

            double SpanMetresLon = (MaxLon - MinLon) * FieldConstants.METRES_PER_DEGREE_LAT * Math.Cos(CentreLat * Math.PI / FieldConstants.DEGREES_PER_RADIAN);

            double HorizontalExtentM = Math.Max(SpanMetresLat, SpanMetresLon);

            double ElevationRangeM = Math.Max(MaxElevation - MinElevation, MIN_ELEVATION_RANGE_M);

            // Scale Z relative to horizontal span so sub-metre relief is visible in hillshade.
            return HorizontalExtentM * HILLSHADE_Z_SCALE_FRACTION / ElevationRangeM;

        }



        /// <summary>

        /// Returns cached or freshly extracted contour polylines grouped by elevation level.

        /// </summary>

        /// <param name="ContentView">Scalar channel to contour.</param>

        /// <param name="VMin">Minimum value of the display range.</param>

        /// <param name="VMax">Maximum value of the display range.</param>

        /// <returns>Level and polyline pairs.</returns>

        public IReadOnlyList<(double Level, IReadOnlyList<(double Lat, double Lon)> Points)> GetContourPolylinesByLevel

            (

            FieldContentView ContentView,

            double VMin,

            double VMax,

            IProgress<int>? Progress = null

            )

        {

            ViewDisplayCache Cache = _ViewDisplayCaches.Get(ContentView);

            // intent: haul contours must never reuse survey Existing elevations when the leveled channel is absent
            if (ContentView == FieldContentView.Haul && !HaulLeveledIsBuilt)
            {
                Cache.InvalidateContours();
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                return Array.Empty<(double Level, IReadOnlyList<(double Lat, double Lon)> Points)>();
            }

            if (Cache.ContourCacheByLevel != null

                && Cache.ContourCacheVMin == VMin

                && Cache.ContourCacheVMax == VMax)

            {

                Progress?.Report(PROGRESS_COMPLETE_PERCENT);

                return Cache.ContourCacheByLevel;

            }



            // Contour extraction is expensive; cache by view and display range.
            Cache.ContourCacheByLevel = ContourRenderer.ExtractPolylinesByLevel(this, ContentView, VMin, VMax, Progress);

            Cache.ContourCacheVMin = VMin;

            Cache.ContourCacheVMax = VMax;

            return Cache.ContourCacheByLevel;

        }



        /// <summary>

        /// Returns contour polylines flattened across all elevation levels.

        /// </summary>

        /// <param name="ContentView">Scalar channel to contour.</param>

        /// <param name="VMin">Minimum value of the display range.</param>

        /// <param name="VMax">Maximum value of the display range.</param>

        /// <returns>Flat list of contour polylines.</returns>

        public IReadOnlyList<IReadOnlyList<(double Lat, double Lon)>> GetContourPolylines

            (

            FieldContentView ContentView,

            double VMin,

            double VMax

            )

        {

            List<IReadOnlyList<(double Lat, double Lon)>> Flat = new List<IReadOnlyList<(double Lat, double Lon)>>();

            // Flatten level-grouped polylines for callers that ignore elevation bands.
            foreach ((double _, IReadOnlyList<(double Lat, double Lon)> Points) in GetContourPolylinesByLevel(ContentView, VMin, VMax))

                Flat.Add(Points);

            return Flat;

        }



        /// <summary>

        /// Builds a supersampled, inpainted scalar height grid for contour extraction.

        /// </summary>

        /// <param name="ContentView">Scalar channel to contour.</param>

        /// <param name="ResolutionMultiplier">Upsample factor relative to the surface raster.</param>

        /// <param name="Heights">Output height grid indexed [row, column].</param>

        /// <param name="InsideField">Output mask of cells inside the field boundary.</param>

        public void BuildContourFineGrid

            (

            FieldContentView ContentView,

            int ResolutionMultiplier,

            double[,] Heights,

            bool[,] InsideField,

            IProgress<int>? Progress = null

            )

        {

            int FineHeight = Heights.GetLength(0);

            int FineWidth = Heights.GetLength(1);

            double[] Field = CopyScalarField(ContentView);

            List<(double X, double Y)>? UtmRing = BoundaryLatLon != null

                ? BoundaryMask.BuildUtmRing(BoundaryLatLon)

                : null;



            Parallel.For(0, FineHeight, Y =>
            {
                for (int X = 0; X < FineWidth; X++)
                {
                    double Lon = MinLon + (MaxLon - MinLon) * X / Math.Max(1, FineWidth - 1);
                    double Lat = MaxLat - (MaxLat - MinLat) * Y / Math.Max(1, FineHeight - 1);
                    bool Inside = IsContourCellInside(Lat, Lon, UtmRing);
                    InsideField[Y, X] = Inside;
                    Heights[Y, X] = Inside ? SampleScalarFieldBilinear(Field, Lat, Lon) : double.NaN;
                }

                ProgressMapper.ReportSegment(Progress, 0, PROGRESS_CONTOUR_INPAINT_END_PERCENT, (Y + 1) * PROGRESS_COMPLETE_PERCENT / FineHeight);
            });



            for (int Pass = 0; Pass < CONTOUR_INPAINT_PASSES; Pass++)

            {

                InpaintContourGridPass(Heights, InsideField, FineWidth, FineHeight);

                ProgressMapper.ReportSegment(Progress, PROGRESS_CONTOUR_INPAINT_END_PERCENT, PROGRESS_CONTOUR_SMOOTH_START_PERCENT, (Pass + 1) * PROGRESS_COMPLETE_PERCENT / CONTOUR_INPAINT_PASSES);

            }



            for (int Pass = 0; Pass < CONTOUR_FINE_SMOOTH_PASSES; Pass++)

            {

                SmoothContourGridPass(Heights, InsideField, FineWidth, FineHeight);

                ProgressMapper.ReportSegment(Progress, PROGRESS_CONTOUR_SMOOTH_START_PERCENT, PROGRESS_COMPLETE_PERCENT, (Pass + 1) * PROGRESS_COMPLETE_PERCENT / CONTOUR_FINE_SMOOTH_PASSES);

            }

            Progress?.Report(PROGRESS_COMPLETE_PERCENT);

        }



        /// <summary>

        /// Rebuilds the scalar field from a project document.

        /// </summary>

        /// <param name="Project">Project containing survey and optional design data.</param>

        /// <param name="Resolution">Sample grid resolution per axis.</param>

        /// <param name="Progress">Optional 0–100 progress reporter for surface construction.</param>

        public void BuildFromProject

            (

            ProjectDocument? Project,

            int Resolution = DEFAULT_RESOLUTION,

            IProgress<int>? Progress = null

            )

        {

            if (Project == null || !Project.HasSurvey)

            {

                Clear();

                Progress?.Report(PROGRESS_COMPLETE_PERCENT);

                return;

            }



            BoundaryLatLon = FieldBoundaryResolver.Resolve(Project.Survey, null);
            if (BoundaryLatLon == null && Project.HasDesign)
                BoundaryLatLon = FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid);

            _Ignored = Project.Features.Exclusions.ToArray()
                .Where(Exclusion => Exclusion.IsIgnored && Exclusion.Vertices.Count >= FieldFeatureSet.MIN_EXCLUSION_VERTICES)
                .Select(Exclusion => BoundaryRingLookup.FromLatLon(Exclusion.Vertices.Select(Corner => (Corner.Latitude, Corner.Longitude)).ToList()))
                .ToArray();
            SurveyModel Ground = ResolveGround(Project);
            BuildFromSurvey(Ground.WithoutIgnored(), Ground, Resolution, Progress);

            // intent: existing view stays tied to survey data; proposed uses a continuous design surface overlay (§2.4.14)
            if (Project.HasDesign && Project.DesignGrid != null)
                OverlayProposedFromDesignGrid(Project.DesignGrid, Progress);

            // It comes after the smoothing of the design, which would wear down the roads.
            if (Project.ShownFinishedGround is HaulGrid Finished)
                HaulSurfaceBuilder.OverlayFinishedGround(this, Finished);

            LeaveExclusionsAlone(ExclusionRings.FromFeatures(Project.Features));
            ApplyFinalBoundaryClip();
        }

        /// <summary>Areas that count as outside the field, in latitude and longitude.</summary>
        private BoundaryRingLookup[] _Ignored = Array.Empty<BoundaryRingLookup>();

        /// <summary>True when part of the field is ignored.</summary>
        public bool HasIgnored => _Ignored.Length > 0;

        /// <summary>
        /// Tells whether a place is in an area that counts as outside the field.
        /// </summary>
        /// <param name="Lat">Latitude in decimal degrees.</param>
        /// <param name="Lon">Longitude in decimal degrees.</param>
        /// <returns>True inside an ignored exclusion.</returns>
        public bool IsIgnored
            (
            double Lat,
            double Lon
            )
        {
            foreach (BoundaryRingLookup Area in _Ignored)
            {
                if (Area.IsInside(Lon, Lat))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Clears the samples in ignored areas. It comes last, because smoothing and filling reach into them.
        /// </summary>
        private void ClipIgnored
            (
            )
        {
            if (!HasIgnored)
                return;

            Parallel.For(0, SampleHeight, Sy =>
            {
                double Lat = MaxLat - ((MaxLat - MinLat) * Sy / Math.Max(1, SampleHeight - 1));
                for (int Sx = 0; Sx < SampleWidth; Sx++)
                {
                    int Idx = (Sy * SampleWidth) + Sx;
                    if (Valid[Idx] && IsIgnored(Lat, MinLon + ((MaxLon - MinLon) * Sx / Math.Max(1, SampleWidth - 1))))
                        Valid[Idx] = false;
                }
            });
        }

        /// <summary>
        /// Proposes the ground inside exclusions as it is, because nothing is cut or filled there.
        /// It comes after all smoothing, so the design does not blend into that ground.
        /// </summary>
        /// <param name="Rings">Areas to leave alone.</param>
        private void LeaveExclusionsAlone
            (
            ExclusionRings Rings
            )
        {
            if (Rings.Rings.Count == 0)
                return;

            Parallel.For(0, SampleHeight, Sy =>
            {
                double Lat = MaxLat - ((MaxLat - MinLat) * Sy / Math.Max(1, SampleHeight - 1));
                for (int Sx = 0; Sx < SampleWidth; Sx++)
                {
                    int Idx = (Sy * SampleWidth) + Sx;
                    if (!Valid[Idx])
                        continue;

                    UTM.UTMCoordinate Utm = UTM.FromLatLon(Lat, MinLon + ((MaxLon - MinLon) * Sx / Math.Max(1, SampleWidth - 1)));
                    if (Rings.Contains(Utm.Easting, Utm.Northing))
                        Proposed[Idx] = Existing[Idx];
                }
            });
        }



        /// <summary>
        /// Chooses the points that give the existing ground.
        /// The points of an imported AGD file can be far apart. Then the import has filled the ground between them in the
        /// design grid, and the view shows that ground, so that it agrees with the design.
        /// </summary>
        /// <param name="Project">Project with a survey.</param>
        /// <returns>The survey, or one point for each bin of the design.</returns>
        static private SurveyModel ResolveGround
            (
            ProjectDocument Project
            )
        {
            SurveyModel Survey = Project.Survey!;
            if (Project.SurveySourceFormat != SurveySourceFormat.Agd || !Project.HasDesign || Project.DesignGrid == null)
                return Survey;

            List<GridBinData> Bins = Project.DesignGrid.Bins
                .Where(Bin => Bin.Valid && Bin.ExistingM != FieldConstants.BIN_NO_DATA_SENTINEL)
                .ToList();
            if (Bins.Count < Survey.UsedInteriorPoints.Count * FILLED_GRID_FACTOR)
                return Survey;

            Project.DesignGrid.EnsureCentroidsFromUtm();
            SurveyModel Ground = new SurveyModel();
            Ground.InteriorPoints.Capacity = Bins.Count;
            foreach (GridBinData Bin in Bins)
            {
                Ground.InteriorPoints.Add(new TopologyPoint
                {
                    Latitude = Bin.CentroidLat,
                    Longitude = Bin.CentroidLon,
                    ExistingElevation = Bin.ExistingM
                });
            }

            return Ground;
        }

        /// <summary>

        /// Clears all samples, caches, and extent metadata.

        /// </summary>

        public void Clear

            (

            )

        {

            SampleWidth = 0;

            SampleHeight = 0;

            Existing = Array.Empty<double>();

            Proposed = Array.Empty<double>();

            Valid = Array.Empty<bool>();

            ClearHaulLeveledChannel();

            BoundaryLatLon = null;

            InvalidateContourCache();

            InvalidateColorMapCache();

        }

        /// <summary>
        /// Updates the cached existing elevation range after in-place scalar edits.
        /// </summary>
        /// <param name="MinElev">Minimum existing elevation in metres.</param>
        /// <param name="MaxElev">Maximum existing elevation in metres.</param>
        public void ApplyExistingElevationRange
            (
            double MinElev,
            double MaxElev
            )
        {
            if (MinElev <= MaxElev)
            {
                MinElevation = MinElev;
                MaxElevation = MaxElev;
            }
        }

        /// <summary>
        /// Clears the dedicated haul-leveled channel after haul 3D discard or surface invalidation.
        /// </summary>
        public void ClearHaulLeveledChannel
            (
            )
        {
            HaulLeveled = Array.Empty<double>();
            HaulTarget = Array.Empty<double>();
            HaulLeveledIsBuilt = false;
            HaulLeveledMinElevation = 0;
            HaulLeveledMaxElevation = 0;
            _ViewDisplayCaches.Get(FieldContentView.Haul).InvalidateAll();
        }

        /// <summary>
        /// Publishes a completed haul-leveled elevation channel for haul 3D rendering.
        /// </summary>
        /// <param name="HaulLeveledSamples">Flattened haul-leveled elevations indexed like <see cref="Existing"/>.</param>
        /// <param name="HaulTargetSamples">Finished heights the haul works towards, indexed the same way.</param>
        public void SetHaulLeveledChannel
            (
            double[] HaulLeveledSamples,
            double[]? HaulTargetSamples = null
            )
        {
            HaulLeveled = HaulLeveledSamples;
            HaulTarget = HaulTargetSamples ?? Array.Empty<double>();
            HaulLeveledIsBuilt = HaulLeveledSamples.Length > 0;
            if (HaulLeveledIsBuilt)
                RecomputeHaulLeveledElevationExtentsFromValid();

            InvalidateScalarDerivedCaches();
        }

        /// <summary>
        /// Recomputes haul-leveled elevation min/max from all valid samples after channel population.
        /// </summary>
        public void RecomputeHaulLeveledElevationExtentsFromValid
            (
            )
        {
            double MinElev = double.MaxValue;
            double MaxElev = double.MinValue;
            for (int I = 0; I < HaulLeveled.Length; I++)
            {
                if (!Valid[I])
                    continue;

                double Value = HaulLeveled[I];
                if (double.IsNaN(Value))
                    continue;

                MinElev = Math.Min(MinElev, Value);
                MaxElev = Math.Max(MaxElev, Value);
            }

            if (MinElev <= MaxElev)
            {
                HaulLeveledMinElevation = MinElev;
                HaulLeveledMaxElevation = MaxElev;
            }
        }

        /// <summary>
        /// Recomputes existing elevation min/max from all valid samples after partial overlays.
        /// </summary>
        public void RecomputeExistingElevationExtentsFromValid
            (
            )
        {
            RecomputeElevationExtentsFromValid();
        }

        /// <summary>
        /// Invalidates contour, colour-map, and hillshade caches after scalar edits.
        /// </summary>
        public void InvalidateScalarDerivedCaches
            (
            )
        {
            InvalidateContourCache();
            InvalidateColorMapCache();
        }

        /// <summary>
        /// Discards cached contour polylines for one scalar content view.
        /// </summary>
        /// <param name="ContentView">Scalar channel whose contour cache should be cleared.</param>
        public void InvalidateContourCacheForView
            (
            FieldContentView ContentView
            )
        {
            _ViewDisplayCaches.Get(ContentView).InvalidateContours();
        }

        /// <summary>
        /// Copies elevation samples and extent from another sampler without display caches.
        /// </summary>
        public void CopyScalarsFrom
            (
            FieldSurfaceSampler Source
            )
        {
            if (Source.SampleWidth <= 0)
            {
                Clear();
                return;
            }

            SampleWidth = Source.SampleWidth;
            SampleHeight = Source.SampleHeight;
            MinLat = Source.MinLat;
            MaxLat = Source.MaxLat;
            MinLon = Source.MinLon;
            MaxLon = Source.MaxLon;
            MinElevation = Source.MinElevation;
            MaxElevation = Source.MaxElevation;
            Existing = (double[])Source.Existing.Clone();
            Proposed = (double[])Source.Proposed.Clone();
            Valid = (bool[])Source.Valid.Clone();
            HaulLeveled = Source.HaulLeveled.Length > 0
                ? (double[])Source.HaulLeveled.Clone()
                : Array.Empty<double>();
            HaulTarget = (double[])Source.HaulTarget.Clone();
            HaulLeveledIsBuilt = Source.HaulLeveledIsBuilt;
            HaulLeveledMinElevation = Source.HaulLeveledMinElevation;
            HaulLeveledMaxElevation = Source.HaulLeveledMaxElevation;
            BoundaryLatLon = Source.BoundaryLatLon;
            _Ignored = Source._Ignored;
            _RingLookup = Source._RingLookup;
        }

        /// <summary>
        /// Takes display caches, and the haul ground when it was built, from a sampler of the same survey and design.
        /// The caches of every other view are kept, so going back to a view does not work them out again.
        /// </summary>
        /// <param name="Source">Sampler of the same ground. It is empty afterwards.</param>
        /// <param name="TakeHaul">True when the source holds newly built haul ground.</param>
        public void AdoptFrom
            (
            FieldSurfaceSampler Source,
            bool TakeHaul
            )
        {
            if (TakeHaul)
            {
                _ViewDisplayCaches.Get(FieldContentView.Haul).InvalidateAll();
                HaulLeveled = Source.HaulLeveled;
                HaulTarget = Source.HaulTarget;
                HaulLeveledIsBuilt = Source.HaulLeveledIsBuilt;
                HaulLeveledMinElevation = Source.HaulLeveledMinElevation;
                HaulLeveledMaxElevation = Source.HaulLeveledMaxElevation;
            }

            _ViewDisplayCaches.AdoptFrom(Source._ViewDisplayCaches);
            Source.Clear();
        }

        /// <summary>
        /// Replaces this sampler with scalar and display-cache state from <paramref name="Source"/>.
        /// </summary>
        public void ReplaceFrom
            (
            FieldSurfaceSampler Source
            )
        {
            _ViewDisplayCaches.InvalidateAll();
            CopyScalarsFrom(Source);
            _ViewDisplayCaches.TransferAllFrom(Source._ViewDisplayCaches);
            Source.Clear();
        }

        /// <summary>
        /// Shares warmed display-cache buckets from another sampler (read-only during frame builds).
        /// </summary>
        public void CopyDisplayCachesFrom
            (
            FieldSurfaceSampler Source
            )
        {
            _ViewDisplayCaches.CopyReferencesFrom(Source._ViewDisplayCaches);
        }



        /// <summary>

        /// Discards cached contour polylines.

        /// </summary>

        private void InvalidateContourCache

            (

            )

        {

            _ViewDisplayCaches.InvalidateAllContours();

        }

        /// <summary>
        /// Precomputes colour maps, contour polylines, and mesh hillshade before frame rendering.
        /// </summary>
        /// <param name="ContentView">Active scalar field view.</param>
        /// <param name="Display">Display toggles controlling which caches to warm.</param>
        /// <param name="Progress">Optional 0–100 progress reporter.</param>
        /// <param name="Project">Project used to suppress contours on near-flat proposed designs.</param>
        public void PrewarmDisplayCaches
            (
            FieldContentView ContentView,
            DisplaySettings Display,
            IProgress<int>? Progress = null,
            int SupersampleFactor = PlanViewColorMapBuilder.FullSupersampleFactor,
            bool IncludeContours = true,
            ProjectDocument? Project = null
            )
        {
            Progress?.Report(0);
            if (SampleWidth <= 0)
            {
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                return;
            }

            if (AreDisplayCachesWarm(ContentView, Display, SupersampleFactor, Project))
            {
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                return;
            }

            ComputeScalarRange(ContentView, out double VMin, out double VMax);
            bool ApplyHillshade = Display.Hillshade && ContentView != FieldContentView.CutFill;
            GetPlanViewColorMap(
                ContentView,
                VMin,
                VMax,
                ApplyHillshade,
                ProgressMapper.Subrange(Progress, 0, PROGRESS_COLORMAP_END_PERCENT),
                SupersampleFactor);

            if (IncludeContours
                && ContourVisibility.ShouldDrawContours(Display, Project, ContentView)
                && ContentView != FieldContentView.CutFill)
            {
                GetContourPolylinesByLevel(ContentView, VMin, VMax, ProgressMapper.Subrange(Progress, PROGRESS_COLORMAP_END_PERCENT, PROGRESS_CONTOUR_END_PERCENT));
            }

            if (ApplyHillshade)
                EnsureMeshHillshadeCache(ContentView);

            Progress?.Report(PROGRESS_COMPLETE_PERCENT);
        }

        /// <summary>
        /// Precomputes 3D mesh hillshade factors without plan-view colour-map or contour work.
        /// </summary>
        /// <param name="ContentView">Scalar channel used for slope calculation.</param>
        /// <param name="Progress">Optional 0–100 progress reporter.</param>
        public void PrewarmMeshHillshadeCache
            (
            FieldContentView ContentView,
            IProgress<int>? Progress = null
            )
        {
            Progress?.Report(0);
            if (SampleWidth <= 0 || ContentView == FieldContentView.CutFill)
            {
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                return;
            }

            EnsureMeshHillshadeCache(ContentView);
            Progress?.Report(PROGRESS_COMPLETE_PERCENT);
        }

        /// <summary>
        /// Returns true when mesh hillshade and contour caches are warm for monolithic 3D rendering.
        /// </summary>
        /// <param name="ContentView">Active scalar field view.</param>
        /// <param name="Display">Display toggles controlling which caches are required.</param>
        /// <param name="Project">Project used to suppress contours on near-flat proposed designs.</param>
        /// <returns>True when required 3D decoration caches are ready.</returns>
        public bool AreThreeDMonolithicDisplayCachesWarm
            (
            FieldContentView ContentView,
            DisplaySettings Display,
            ProjectDocument? Project = null
            )
        {
            if (SampleWidth <= 0)
                return false;

            ComputeScalarRange(ContentView, out double VMin, out double VMax);
            ViewDisplayCache Cache = _ViewDisplayCaches.Get(ContentView);
            bool ApplyHillshade = Display.Hillshade && ContentView != FieldContentView.CutFill;
            if (ApplyHillshade && Cache.MeshHillshadeCache == null)
                return false;

            if (ContourVisibility.ShouldDrawContours(Display, Project, ContentView)
                && ContentView != FieldContentView.CutFill)
            {
                if (Cache.ContourCacheByLevel == null
                    || Cache.ContourCacheVMin != VMin
                    || Cache.ContourCacheVMax != VMax)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Precomputes mesh hillshade and contour polylines for monolithic 3D without plan-view colour maps.
        /// </summary>
        /// <param name="ContentView">Active scalar field view.</param>
        /// <param name="Display">Display toggles controlling which caches to warm.</param>
        /// <param name="Progress">Optional 0–100 progress reporter.</param>
        /// <param name="Project">Project used to suppress contours on near-flat proposed designs.</param>
        public void PrewarmThreeDMonolithicDisplayCaches
            (
            FieldContentView ContentView,
            DisplaySettings Display,
            IProgress<int>? Progress = null,
            ProjectDocument? Project = null
            )
        {
            Progress?.Report(PROGRESS_THREE_D_HILLSHADE_START_PERCENT);
            if (SampleWidth <= 0)
            {
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                return;
            }

            if (AreThreeDMonolithicDisplayCachesWarm(ContentView, Display, Project))
            {
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                return;
            }

            ComputeScalarRange(ContentView, out double VMin, out double VMax);
            bool ApplyHillshade = Display.Hillshade && ContentView != FieldContentView.CutFill;
            bool IncludeContours = ContourVisibility.ShouldDrawContours(Display, Project, ContentView)
                && ContentView != FieldContentView.CutFill;

            // intent: 3D mesh shading and contour extraction write separate caches; overlap when both are needed
            if (ApplyHillshade && IncludeContours)
            {
                Parallel.Invoke(
                    () => PrewarmMeshHillshadeCache(
                        ContentView,
                        ProgressMapper.Subrange(Progress, PROGRESS_THREE_D_HILLSHADE_START_PERCENT, PROGRESS_THREE_D_HILLSHADE_END_PERCENT)),
                    () => GetContourPolylinesByLevel(
                        ContentView,
                        VMin,
                        VMax,
                        ProgressMapper.Subrange(Progress, PROGRESS_THREE_D_CONTOUR_START_PERCENT, PROGRESS_THREE_D_CONTOUR_END_PERCENT)));
            }
            else if (ApplyHillshade)
            {
                PrewarmMeshHillshadeCache(ContentView, Progress);
            }
            else if (IncludeContours)
            {
                GetContourPolylinesByLevel(ContentView, VMin, VMax, Progress);
            }

            Progress?.Report(PROGRESS_COMPLETE_PERCENT);
        }

        /// <summary>
        /// Returns true when colour maps, contours, and hillshade caches are ready for the view.
        /// </summary>
        public bool AreDisplayCachesWarm
            (
            FieldContentView ContentView,
            DisplaySettings Display,
            int SupersampleFactor = PlanViewColorMapBuilder.FullSupersampleFactor,
            ProjectDocument? Project = null
            )
        {
            if (SampleWidth <= 0)
                return false;

            ViewDisplayCache Cache = _ViewDisplayCaches.Get(ContentView);
            if (Cache.ColorMapBase == null || Cache.ColorMapSupersample < SupersampleFactor)
                return false;

            ComputeScalarRange(ContentView, out double VMin, out double VMax);
            if (Cache.ColorMapVMin != VMin || Cache.ColorMapVMax != VMax)
                return false;

            bool ApplyHillshade = Display.Hillshade && ContentView != FieldContentView.CutFill;
            if (ApplyHillshade && Cache.ColorMapHillshadeCache == null)
                return false;

            if (ContourVisibility.ShouldDrawContours(Display, Project, ContentView)
                && ContentView != FieldContentView.CutFill)
            {
                if (Cache.ContourCacheByLevel == null
                    || Cache.ContourCacheVMin != VMin
                    || Cache.ContourCacheVMax != VMax)
                {
                    return false;
                }
            }

            if (ApplyHillshade && Cache.MeshHillshadeCache == null)
                return false;

            return true;
        }

        /// <summary>
        /// Rebuilds display caches at full quality when a preview-quality cache is already warm.
        /// </summary>
        public void UpgradeDisplayCacheQuality
            (
            FieldContentView ContentView,
            DisplaySettings Display,
            IProgress<int>? Progress = null,
            ProjectDocument? Project = null
            )
        {
            ViewDisplayCache Cache = _ViewDisplayCaches.Get(ContentView);
            if (Cache.ColorMapSupersample >= PlanViewColorMapBuilder.FullSupersampleFactor)
            {
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                return;
            }

            PrewarmDisplayCaches(
                ContentView,
                Display,
                Progress,
                PlanViewColorMapBuilder.FullSupersampleFactor,
                IncludeContours: true,
                Project: Project);
        }

        /// <summary>
        /// Precomputes display caches for existing, proposed, and cut/fill views.
        /// </summary>
        /// <param name="Display">Display toggles controlling which caches to warm.</param>
        /// <param name="HasDesign">When false, proposed and cut/fill caches are skipped.</param>
        /// <param name="Progress">Optional 0–100 progress reporter.</param>
        public void PrewarmAllFieldContentViews
            (
            DisplaySettings Display,
            bool HasDesign,
            IProgress<int>? Progress = null,
            ProjectDocument? Project = null
            )
        {
            if (SampleWidth <= 0)
            {
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                return;
            }

            FieldContentView[] Views = HasDesign
                ? new[] { FieldContentView.Existing, FieldContentView.Proposed, FieldContentView.CutFill }
                : new[] { FieldContentView.Existing };

            for (int I = 0; I < Views.Length; I++)
            {
                int Start = (I * PROGRESS_COMPLETE_PERCENT) / Views.Length;
                int End = ((I + 1) * PROGRESS_COMPLETE_PERCENT) / Views.Length;
                PrewarmDisplayCaches(Views[I], Display, ProgressMapper.Subrange(Progress, Start, End), Project: Project);
            }

            Progress?.Report(PROGRESS_COMPLETE_PERCENT);
        }

        /// <summary>

        /// Disposes and clears the cached colour map bitmap.

        /// </summary>

        private void InvalidateColorMapCache

            (

            )

        {

            _ViewDisplayCaches.InvalidateAll();

        }



        /// <summary>

        /// Bilinearly samples existing elevation at a geographic location.

        /// </summary>

        /// <param name="Lat">Sample latitude in decimal degrees.</param>

        /// <param name="Lon">Sample longitude in decimal degrees.</param>

        /// <returns>Existing elevation in metres, or NaN when invalid.</returns>

        public double SampleExisting

            (

            double Lat,

            double Lon

            )

        {

            // Delegate to shared bilinear field sampling for existing elevations.
            return SampleField(Existing, Lat, Lon);

        }



        /// <summary>

        /// Bilinearly samples haul-leveled elevation at a geographic location.

        /// </summary>

        /// <param name="Lat">Sample latitude in decimal degrees.</param>

        /// <param name="Lon">Sample longitude in decimal degrees.</param>

        /// <returns>Haul-leveled elevation in metres, or NaN when invalid.</returns>

        public double SampleHaulLeveled

            (

            double Lat,

            double Lon

            )

        {

            // intent: haul view elevations come only from the dedicated leveled channel
            return HaulLeveledIsBuilt ? SampleField(HaulLeveled, Lat, Lon) : double.NaN;

        }



        /// <summary>

        /// Returns the minimum elevation for the active content-view scalar channel.

        /// </summary>

        /// <param name="ContentView">Scalar channel being rendered.</param>

        /// <returns>Minimum elevation in metres for relief anchoring.</returns>

        public double ResolveMinElevation

            (

            FieldContentView ContentView

            )

        {

            return ContentView == FieldContentView.Haul && HaulLeveledIsBuilt

                ? HaulLeveledMinElevation

                : MinElevation;

        }



        /// <summary>

        /// Bilinearly samples proposed elevation at a geographic location.

        /// </summary>

        /// <param name="Lat">Sample latitude in decimal degrees.</param>

        /// <param name="Lon">Sample longitude in decimal degrees.</param>

        /// <returns>Proposed elevation in metres, or NaN when invalid.</returns>

        public double SampleProposed

            (

            double Lat,

            double Lon

            )

        {

            // Delegate to shared bilinear field sampling for proposed elevations.
            return SampleField(Proposed, Lat, Lon);

        }



        /// <summary>

        /// Returns existing minus proposed elevation at a geographic location.

        /// </summary>

        /// <param name="Lat">Sample latitude in decimal degrees.</param>

        /// <param name="Lon">Sample longitude in decimal degrees.</param>

        /// <returns>Cut/fill depth in metres, or NaN when either sample is invalid.</returns>

        public double SampleCutFill

            (

            double Lat,

            double Lon

            )

        {

            double E = SampleExisting(Lat, Lon);

            double P = SampleProposed(Lat, Lon);

            if (double.IsNaN(E) || double.IsNaN(P))

                return double.NaN;

            // Cut/fill depth is existing minus proposed at the sample location.
            return E - P;

        }



        /// <summary>

        /// Samples the scalar field for the requested content view at a geographic location.

        /// </summary>

        /// <param name="View">Scalar channel to sample.</param>

        /// <param name="Lat">Sample latitude in decimal degrees.</param>

        /// <param name="Lon">Sample longitude in decimal degrees.</param>

        /// <returns>Scalar value in metres, or NaN when invalid.</returns>

        public double SampleScalar

            (

            FieldContentView View,

            double Lat,

            double Lon

            )

        {

            // Route geographic samples through the requested content view channel.
            return View switch

            {

                FieldContentView.Proposed => SampleProposed(Lat, Lon),

                FieldContentView.CutFill => SampleCutFill(Lat, Lon),

                FieldContentView.Haul => SampleHaulLeveled(Lat, Lon),

                _ => SampleExisting(Lat, Lon)

            };

        }



        /// <summary>

        /// Bilinearly interpolates one elevation field at a geographic location.

        /// </summary>

        /// <param name="Field">Flattened elevation samples.</param>

        /// <param name="Lat">Sample latitude in decimal degrees.</param>

        /// <param name="Lon">Sample longitude in decimal degrees.</param>

        /// <returns>Interpolated elevation, or NaN when outside or invalid.</returns>

        private double SampleField

            (

            double[] Field,

            double Lat,

            double Lon

            )

        {

            if (Field.Length == 0 || SampleWidth == 0 || SampleHeight == 0)

                return double.NaN;



            // Reject samples outside the raster geographic envelope.
            if ((Lat < MinLat) || (Lat > MaxLat) || (Lon < MinLon) || (Lon > MaxLon))

                return double.NaN;



            double U = (Lon - MinLon) / (MaxLon - MinLon);

            double V = (MaxLat - Lat) / (MaxLat - MinLat);

            double Fx = U * (SampleWidth - 1);

            double Fy = V * (SampleHeight - 1);

            int X0 = (int)Math.Floor(Fx);

            int Y0 = (int)Math.Floor(Fy);

            int X1 = Math.Min(X0 + 1, SampleWidth - 1);

            int Y1 = Math.Min(Y0 + 1, SampleHeight - 1);

            double Tx = Fx - X0;

            double Ty = Fy - Y0;



            int Idx00 = Y0 * SampleWidth + X0;

            int Idx10 = Y0 * SampleWidth + X1;

            int Idx01 = Y1 * SampleWidth + X0;

            int Idx11 = Y1 * SampleWidth + X1;



            if (!Valid[Idx00] && !Valid[Idx10] && !Valid[Idx01] && !Valid[Idx11])

                return double.NaN;



            double V00 = Valid[Idx00] ? Field[Idx00] : double.NaN;

            double V10 = Valid[Idx10] ? Field[Idx10] : double.NaN;

            double V01 = Valid[Idx01] ? Field[Idx01] : double.NaN;

            double V11 = Valid[Idx11] ? Field[Idx11] : double.NaN;



            return BilinearWithFallback(V00, V10, V01, V11, Tx, Ty);

        }



        /// <summary>
        /// Samples the ground at a place, and carries the height of the nearest field edge out to a place past it.
        /// </summary>
        /// <param name="View">Scalar channel to sample.</param>
        /// <param name="Lat">Sample latitude in decimal degrees.</param>
        /// <param name="Lon">Sample longitude in decimal degrees.</param>
        /// <returns>Value in metres, or NaN when the field has no samples.</returns>
        public double SampleScalarPastEdge
            (
            FieldContentView View,
            double Lat,
            double Lon
            )
        {
            double Value = SampleScalar(View, Lat, Lon);
            if (double.IsFinite(Value) || (SampleWidth < 2) || (SampleHeight < 2))
                return Value;

            // Every build makes a new mask, so the edge found for this one stays right.
            (bool[] Mask, int[] Samples) Edge = _FieldEdge;
            if (!ReferenceEquals(Edge.Mask, Valid))
            {
                Edge = (Valid, FindEdgeSamples());
                _FieldEdge = Edge;
            }

            double LatStep = (MaxLat - MinLat) / (SampleHeight - 1);
            // A degree of longitude is shorter than a degree of latitude.
            double Narrowing = Math.Cos(Lat * Math.PI / 180.0);
            double LonStep = (MaxLon - MinLon) / (SampleWidth - 1);
            int Nearest = -1;
            double BestSq = double.MaxValue;
            foreach (int Idx in Edge.Samples)
            {
                double North = MaxLat - ((Idx / SampleWidth) * LatStep) - Lat;
                double East = (MinLon + ((Idx % SampleWidth) * LonStep) - Lon) * Narrowing;
                double Sq = (North * North) + (East * East);
                if (Sq >= BestSq)
                    continue;

                BestSq = Sq;
                Nearest = Idx;
            }

            return Nearest < 0 ? double.NaN : GetScalarAtIndex(View, Nearest);
        }

        /// <summary>The samples along the field edge, and the mask they were found in.</summary>
        private (bool[] Mask, int[] Samples) _FieldEdge = (Array.Empty<bool>(), Array.Empty<int>());

        /// <summary>
        /// Lists the samples in the field that have a neighbour outside it.
        /// </summary>
        /// <returns>Sample indexes.</returns>
        private int[] FindEdgeSamples
            (
            )
        {
            List<int> Found = new List<int>();
            for (int Idx = 0; Idx < Valid.Length; Idx++)
            {
                if (!Valid[Idx])
                    continue;

                int Sx = Idx % SampleWidth;
                int Sy = Idx / SampleWidth;
                bool Surrounded = (Sx > 0) && (Sx < SampleWidth - 1) && (Sy > 0) && (Sy < SampleHeight - 1) &&
                    Valid[Idx - 1] && Valid[Idx + 1] && Valid[Idx - SampleWidth] && Valid[Idx + SampleWidth];
                if (!Surrounded)
                    Found.Add(Idx);
            }

            return Found.ToArray();
        }

        /// <summary>

        /// Performs bilinear interpolation with nearest-neighbour fallback for partial corners.

        /// </summary>

        /// <param name="V00">Bottom-left corner value.</param>

        /// <param name="V10">Bottom-right corner value.</param>

        /// <param name="V01">Top-left corner value.</param>

        /// <param name="V11">Top-right corner value.</param>

        /// <param name="Tx">Horizontal interpolation parameter.</param>

        /// <param name="Ty">Vertical interpolation parameter.</param>

        /// <returns>Interpolated value, or NaN when no valid corners exist.</returns>

        static private double BilinearWithFallback

            (

            double V00,

            double V10,

            double V01,

            double V11,

            double Tx,

            double Ty

            )

        {

            if (!double.IsNaN(V00) && !double.IsNaN(V10) && !double.IsNaN(V01) && !double.IsNaN(V11))

            {

                double Top = V00 + (V10 - V00) * Tx;

                double Bottom = V01 + (V11 - V01) * Tx;

                return Top + (Bottom - Top) * Ty;

            }



            // Average whichever corners are valid when the cell straddles a data boundary.

            double Sum = 0;

            int Count = 0;

            foreach (double V in new[] { V00, V10, V01, V11 })

            {

                if (!double.IsNaN(V))

                {

                    Sum += V;

                    Count++;

                }

            }



            return Count > 0 ? Sum / Count : double.NaN;

        }



        /// <summary>

        /// Builds the scalar field from a design grid with optional survey boundary masking.

        /// </summary>

        /// <param name="Grid">Design grid with bin elevations.</param>

        /// <param name="Survey">Optional survey for boundary clipping.</param>

        /// <param name="Resolution">Sample grid resolution per axis.</param>

        private void BuildFromGrid

            (

            DesignGrid Grid,

            SurveyModel? Survey,

            int Resolution,

            IProgress<int>? Progress = null

            )

        {

            InvalidateContourCache();

            InvalidateColorMapCache();

            SampleWidth = Resolution;

            SampleHeight = Resolution;

            Existing = new double[SampleWidth * SampleHeight];

            Proposed = new double[SampleWidth * SampleHeight];

            Valid = new bool[SampleWidth * SampleHeight];

            MinElevation = double.MaxValue;

            MaxElevation = double.MinValue;



            BoundaryLatLon = FieldBoundaryResolver.Resolve(Survey, Grid);

            // Design grids define their own footprint; perimeter codes from AGD imports may not enclose all bins.

            ComputeExtent(null, Grid, null, out double ExtMinLat, out double ExtMaxLat, out double ExtMinLon, out double ExtMaxLon);

            MinLat = ExtMinLat;

            MaxLat = ExtMaxLat;

            MinLon = ExtMinLon;

            MaxLon = ExtMaxLon;



            if (MinLat >= MaxLat)

            {

                Clear();

                return;

            }



            // Pad extent slightly so edge samples are not clipped at the boundary.

            double LatPad = (MaxLat - MinLat) * GRID_EXTENT_PAD_FRACTION;

            double LonPad = (MaxLon - MinLon) * GRID_EXTENT_PAD_FRACTION;

            MinLat -= LatPad;

            MaxLat += LatPad;

            MinLon -= LonPad;

            MaxLon += LonPad;



            int ValidBinCount = Grid.Bins.Count(B => B.Valid);

            double FillRatio = ValidBinCount / (double)Math.Max(1, Grid.Width * Grid.Height);

            // Large AGD grids and sparse footprints both rasterize faster than per-pixel bin scans.
            bool UsedSparseExpansion = (FillRatio < SPARSE_FILL_RATIO_THRESHOLD) || (ValidBinCount >= LARGE_GRID_BIN_THRESHOLD);
            if (UsedSparseExpansion)
            {
                RasterizeGridBinCentroids(Grid, Progress);

                if (BoundaryLatLon != null)
                {
                    // Explicit boundary supplied (2PER points): expand freely then clip to it.
                    ExpandValidSurface(Passes: SPARSE_EXPANSION_PASSES);
                }
                else
                {
                    // No explicit boundary: derive the valid region tightly from the data
                    // distribution using the row/col-fill + morphological close algorithm
                    // (mirrors AgGrade's BuildValidMaskFromObservedPoints).
                    ApplyObservedBoundaryMask();
                }
            }
            else
                SampleDesignGridInBinSpace(Grid, Progress);

            if (BoundaryLatLon != null)
                ClipValidToBoundaryLatLon();

            // After clipping, sparse expansion may leave interior holes (gaps > 12 cells from any
            // survey point).  Fill them so the colormap has no transparent holes inside the field.
            if (UsedSparseExpansion)
                FillInteriorHoles();

            // Sparse inpainting can leave extrapolated fringe elevations at the boundary.
            if (UsedSparseExpansion && ValidBinCount >= LARGE_GRID_BIN_THRESHOLD)
                SmoothSparseExpansionFringe(SPARSE_FRINGE_SMOOTH_PASSES);



            for (int Pass = 0; Pass < SMOOTH_PASSES; Pass++)

            {

                SmoothPass(Existing);

                SmoothPass(Proposed);

                ProgressMapper.ReportSegment(Progress, PROGRESS_SMOOTH_START_PERCENT, PROGRESS_COMPLETE_PERCENT, (Pass + 1) * PROGRESS_COMPLETE_PERCENT / SMOOTH_PASSES);

            }

            Progress?.Report(PROGRESS_COMPLETE_PERCENT);

            RecomputeElevationExtentsFromValid();

        }



        /// <summary>
        /// Overlays a continuous proposed surface from the design grid onto the survey raster.
        /// </summary>
        /// <param name="Grid">Design grid with proposed bin elevations.</param>
        /// <param name="Progress">Optional 0–100 progress reporter.</param>
        private void OverlayProposedFromDesignGrid
            (
            DesignGrid Grid,
            IProgress<int>? Progress = null
            )
        {
            if (SampleWidth <= 0 || SampleHeight <= 0)
                return;

            InvalidateContourCache();
            InvalidateColorMapCache();
            Grid.EnsureCentroidsFromUtm();

            if (MaxLat <= MinLat || MaxLon <= MinLon)
                return;

            if (TryCopyExistingToProposedWhenFlatDesign(Grid))
            {
                Progress?.Report(PROGRESS_COMPLETE_PERCENT);
                return;
            }

            // intent: constant-slope designs are a single plane; sample it everywhere inside the field boundary
            if (DesignGridProposedSurfaceBuilder.IsUniformPlaneDesign(Grid))
            {
                OverlayProposedFromDesignPlane(Grid, Progress);
                return;
            }

            int OffPlaneBinCount = DesignGridProposedSurfaceBuilder.CountOffPlaneBins(Grid);
            int ValidBinCount = Grid.Bins.Count(B => B.Valid);
            // intent: a small design can be shaped all over and still have few bins, so most must be on the plane
            if (OffPlaneBinCount > 0 &&
                OffPlaneBinCount <= LOCALIZED_EDIT_BIN_THRESHOLD &&
                OffPlaneBinCount < ValidBinCount * LOCALIZED_EDIT_MAX_SHARE)
            {
                OverlayProposedPlaneWithLocalizedBinEdits(Grid, Progress);
                return;
            }

            double FillRatio = ValidBinCount / (double)Math.Max(1, Grid.Width * Grid.Height);

            // intent: sparse AGD grids rasterize directly; dense design grids use warp-smoothed bin space (§2.4.14)
            if (FillRatio < SPARSE_FILL_RATIO_THRESHOLD)
            {
                OverlayProposedSparseRasterize(Grid, Progress);
                return;
            }

            ProgressMapper.ReportSegment(Progress, 0, PROGRESS_GRID_SAMPLE_END_PERCENT, 0);

            (double[] ContinuousProposed, bool[] GridValidMask) =
                DesignGridProposedSurfaceBuilder.BuildContinuousProposedField(Grid);

            SampleContinuousProposedOntoViewer(ContinuousProposed, GridValidMask, Grid, Progress);

            for (int Pass = 0; Pass < SMOOTH_PASSES; Pass++)
            {
                SmoothPass(Proposed, KeepEdgeSlope: true);
                ProgressMapper.ReportSegment(
                    Progress,
                    PROGRESS_SMOOTH_START_PERCENT,
                    PROGRESS_COMPLETE_PERCENT,
                    (Pass + 1) * PROGRESS_COMPLETE_PERCENT / SMOOTH_PASSES);
            }

            Progress?.Report(PROGRESS_COMPLETE_PERCENT);
        }

        /// <summary>
        /// Sets proposed elevations from the solved design plane at every valid viewer cell.
        /// </summary>
        /// <param name="Grid">Design grid with plane coefficients.</param>
        /// <param name="Progress">Optional progress reporter.</param>
        private void OverlayProposedFromDesignPlane
            (
            DesignGrid Grid,
            IProgress<int>? Progress = null
            )
        {
            int Width = SampleWidth;
            int Height = SampleHeight;
            int ReportStep = Math.Max(1, Height / PROPOSED_OVERLAY_ROW_REPORT_DIVISOR);
            int CompletedRows = 0;

            // intent: each row writes disjoint viewer cells; plane evaluation is independent per sample
            Parallel.For(0, Height, Sy =>
            {
                double Lat = MaxLat - (MaxLat - MinLat) * Sy / Math.Max(1, Height - 1);
                for (int Sx = 0; Sx < Width; Sx++)
                {
                    int Idx = Sy * Width + Sx;
                    if (!Valid[Idx])
                        continue;

                    double Lon = MinLon + (MaxLon - MinLon) * Sx / Math.Max(1, Width - 1);
                    if (BoundaryLatLon != null &&
                        !IsInsideRing(Lat, Lon, BoundaryLatLon))
                        continue;

                    UTM.UTMCoordinate Utm = UTM.FromLatLon(Lat, Lon);
                    Proposed[Idx] = DesignGridProposedSurfaceBuilder.EvaluateProposedPlaneAtUtm(
                        Grid,
                        Utm.Easting,
                        Utm.Northing);
                }

                int Done = Interlocked.Increment(ref CompletedRows);
                if ((Done % ReportStep) == 0 || Done == Height)
                {
                    ProgressMapper.ReportSegment(
                        Progress,
                        0,
                        PROGRESS_COMPLETE_PERCENT,
                        Done * PROGRESS_COMPLETE_PERCENT / Height);
                }
            });

            Progress?.Report(PROGRESS_COMPLETE_PERCENT);
        }

        /// <summary>
        /// Overlays the design plane, then stamps off-plane bins for localized edits such as roads.
        /// </summary>
        /// <param name="Grid">Design grid with proposed bin elevations.</param>
        /// <param name="Progress">Optional progress reporter.</param>
        private void OverlayProposedPlaneWithLocalizedBinEdits
            (
            DesignGrid Grid,
            IProgress<int>? Progress
            )
        {
            OverlayProposedFromDesignPlane(Grid, Progress);
            if (SampleWidth <= 0 || SampleHeight <= 0)
                return;

            double LatSpan = MaxLat - MinLat;
            double LonSpan = MaxLon - MinLon;
            if (LatSpan <= 0 || LonSpan <= 0)
                return;

            bool[] ProposedSeeded = new bool[Valid.Length];
            foreach (GridBinData Bin in Grid.Bins)
            {
                if (!Bin.Valid)
                    continue;

                UTM.UTMCoordinate Utm = UTM.FromLatLon(Bin.CentroidLat, Bin.CentroidLon);
                double PlaneM = DesignGridProposedSurfaceBuilder.EvaluateProposedPlaneAtUtm(
                    Grid,
                    Utm.Easting,
                    Utm.Northing);
                if (Math.Abs(Bin.ProposedM - PlaneM) <= 0.001)
                    continue;

                int Sx = (int)Math.Round((Bin.CentroidLon - MinLon) / LonSpan * (SampleWidth - 1));
                int Sy = (int)Math.Round((MaxLat - Bin.CentroidLat) / LatSpan * (SampleHeight - 1));
                Sx = Math.Clamp(Sx, 0, SampleWidth - 1);
                Sy = Math.Clamp(Sy, 0, SampleHeight - 1);
                int Idx = Sy * SampleWidth + Sx;
                if (!Valid[Idx])
                    continue;

                MergeProposedSampleCell(Idx, Bin.ProposedM, ProposedSeeded);
            }

            ExpandProposedWithinSurveyValid(LOCALIZED_EDIT_EXPANSION_PASSES, ProposedSeeded);

            for (int Pass = 0; Pass < SMOOTH_PASSES; Pass++)
                SmoothPass(Proposed);

            Progress?.Report(PROGRESS_COMPLETE_PERCENT);
        }

        /// <summary>
        /// Rasterizes sparse design bins onto the survey viewer raster and inpaints proposed elevations.
        /// </summary>
        /// <param name="Grid">Design grid with proposed bin elevations.</param>
        /// <param name="Progress">Optional progress reporter.</param>
        private void OverlayProposedSparseRasterize
            (
            DesignGrid Grid,
            IProgress<int>? Progress
            )
        {
            double LatSpan = MaxLat - MinLat;
            double LonSpan = MaxLon - MinLon;
            if (LatSpan <= 0 || LonSpan <= 0)
                return;

            bool[] ProposedSeeded = new bool[Valid.Length];
            int ReportStep = Math.Max(1, Grid.Bins.Count / PROGRESS_REPORT_DIVISOR);
            ProgressMapper.ReportSegment(Progress, 0, PROGRESS_GRID_SAMPLE_END_PERCENT, 0);

            for (int BinIndex = 0; BinIndex < Grid.Bins.Count; BinIndex++)
            {
                GridBinData Bin = Grid.Bins[BinIndex];
                if (!Bin.Valid)
                    continue;

                int Sx = (int)Math.Round((Bin.CentroidLon - MinLon) / LonSpan * (SampleWidth - 1));
                int Sy = (int)Math.Round((MaxLat - Bin.CentroidLat) / LatSpan * (SampleHeight - 1));
                Sx = Math.Clamp(Sx, 0, SampleWidth - 1);
                Sy = Math.Clamp(Sy, 0, SampleHeight - 1);
                int Idx = Sy * SampleWidth + Sx;
                if (!Valid[Idx])
                    continue;

                MergeProposedSampleCell(Idx, Bin.ProposedM, ProposedSeeded);

                if ((BinIndex % ReportStep) == 0)
                {
                    ProgressMapper.ReportSegment(
                        Progress,
                        0,
                        PROGRESS_GRID_SAMPLE_END_PERCENT,
                        (BinIndex + 1) * PROGRESS_COMPLETE_PERCENT / Grid.Bins.Count);
                }
            }

            ExpandProposedWithinSurveyValid(SPARSE_EXPANSION_PASSES, ProposedSeeded);
            // intent: where the design has no bins, proposed stays at existing. The fitted plane is not the design.

            for (int Pass = 0; Pass < SMOOTH_PASSES; Pass++)
            {
                SmoothPass(Proposed);
                ProgressMapper.ReportSegment(
                    Progress,
                    PROGRESS_SMOOTH_START_PERCENT,
                    PROGRESS_COMPLETE_PERCENT,
                    (Pass + 1) * PROGRESS_COMPLETE_PERCENT / SMOOTH_PASSES);
            }

            Progress?.Report(PROGRESS_COMPLETE_PERCENT);
        }

        /// <summary>
        /// Merges one proposed elevation sample into a viewer cell.
        /// </summary>
        /// <param name="Idx">Flat raster index.</param>
        /// <param name="ProposedM">Proposed elevation in metres.</param>
        /// <param name="Seeded">Mask updated when the cell receives a direct sample.</param>
        private void MergeProposedSampleCell
            (
            int Idx,
            double ProposedM,
            bool[] Seeded
            )
        {
            if (Seeded[Idx])
                Proposed[Idx] = (Proposed[Idx] + ProposedM) * DUPLICATE_SAMPLE_AVERAGE_FACTOR;
            else
                Proposed[Idx] = ProposedM;

            Seeded[Idx] = true;
        }

        /// <summary>
        /// Grows proposed samples outward across the survey valid mask.
        /// </summary>
        /// <param name="Passes">Number of expansion iterations.</param>
        /// <param name="Seeded">Mask of cells that already hold proposed samples.</param>
        private void ExpandProposedWithinSurveyValid
            (
            int Passes,
            bool[] Seeded
            )
        {
            for (int Pass = 0; Pass < Passes; Pass++)
            {
                bool[] Expanded = (bool[])Seeded.Clone();
                for (int Y = 0; Y < SampleHeight; Y++)
                {
                    for (int X = 0; X < SampleWidth; X++)
                    {
                        int Idx = Y * SampleWidth + X;
                        if (!Valid[Idx] || Seeded[Idx])
                            continue;

                        double Sum = 0.0;
                        int Count = 0;
                        for (int Dy = -1; Dy <= 1; Dy++)
                        {
                            for (int Dx = -1; Dx <= 1; Dx++)
                            {
                                if (Dx == 0 && Dy == 0)
                                    continue;

                                int NeighbourIdx = (Y + Dy) * SampleWidth + (X + Dx);
                                if (NeighbourIdx < 0 || NeighbourIdx >= Seeded.Length)
                                    continue;
                                if (!Seeded[NeighbourIdx])
                                    continue;

                                Sum += Proposed[NeighbourIdx];
                                Count++;
                            }
                        }

                        if (Count < MIN_EXPAND_NEIGHBOUR_COUNT)
                            continue;

                        Expanded[Idx] = true;
                        Proposed[Idx] = Sum / Count;
                    }
                }

                Array.Copy(Expanded, Seeded, Seeded.Length);
            }
        }

        /// <summary>
        /// Copies survey existing elevations into proposed when the design makes no elevation change.
        /// </summary>
        /// <param name="Grid">Design grid with bin elevations.</param>
        /// <returns>True when proposed was set from existing and overlay can stop.</returns>
        private bool TryCopyExistingToProposedWhenFlatDesign
            (
            DesignGrid Grid
            )
        {
            bool HasValidBin = false;
            foreach (GridBinData Bin in Grid.Bins)
            {
                if (!Bin.Valid)
                    continue;

                HasValidBin = true;
                if (Math.Abs(Bin.ProposedM - Bin.ExistingM) > ZERO_DELTA_TOLERANCE_M)
                    return false;
            }

            if (!HasValidBin)
            {
                for (int Idx = 0; Idx < Valid.Length; Idx++)
                {
                    if (Valid[Idx])
                        Proposed[Idx] = Existing[Idx];
                }

                return true;
            }

            for (int Idx = 0; Idx < Valid.Length; Idx++)
            {
                if (Valid[Idx])
                    Proposed[Idx] = Existing[Idx];
            }

            return true;
        }

        /// <summary>
        /// Resamples a continuous design-grid proposed field onto the geographic viewer raster.
        /// </summary>
        /// <param name="ContinuousProposed">Warp-smoothed proposed elevations on the design grid.</param>
        /// <param name="GridValidMask">Valid cells in the continuous proposed field.</param>
        /// <param name="Grid">Design grid defining UTM origin and bin spacing.</param>
        /// <param name="Progress">Optional progress reporter.</param>
        private void SampleContinuousProposedOntoViewer
            (
            double[] ContinuousProposed,
            bool[] GridValidMask,
            DesignGrid Grid,
            IProgress<int>? Progress
            )
        {
            int Width = SampleWidth;
            int Height = SampleHeight;
            double LatSpan = MaxLat - MinLat;
            double LonSpan = MaxLon - MinLon;
            int ReportStep = Math.Max(1, Height / PROPOSED_OVERLAY_ROW_REPORT_DIVISOR);
            int CompletedRows = 0;

            // intent: each row writes disjoint Proposed cells; continuous-field lookup is read-only
            Parallel.For(0, Height, Sy =>
            {
                double Lat = MaxLat - LatSpan * Sy / Math.Max(1, Height - 1);
                for (int Sx = 0; Sx < Width; Sx++)
                {
                    int Idx = Sy * Width + Sx;
                    if (!Valid[Idx])
                        continue;

                    double Lon = MinLon + LonSpan * Sx / Math.Max(1, Width - 1);
                    if (BoundaryLatLon != null &&
                        !IsInsideRing(Lat, Lon, BoundaryLatLon))
                        continue;

                    UTM.UTMCoordinate Utm = UTM.FromLatLon(Lat, Lon);
                    double Ex = (Utm.Easting - Grid.OriginEastingM) / Grid.BinSizeM - FieldConstants.BIN_CENTER_OFFSET;
                    double Ey = (Utm.Northing - Grid.OriginNorthingM) / Grid.BinSizeM - FieldConstants.BIN_CENTER_OFFSET;

                    if (DesignGridProposedSurfaceBuilder.TrySampleContinuousField(
                            ContinuousProposed,
                            GridValidMask,
                            Grid.Width,
                            Grid.Height,
                            Ex,
                            Ey,
                            out double ProposedM))
                    {
                        Proposed[Idx] = ProposedM;
                    }

                    // intent: far outside the bins there is no design, so proposed stays at existing
                }

                int Done = Interlocked.Increment(ref CompletedRows);
                if ((Done % ReportStep) == 0 || Done == Height)
                {
                    ProgressMapper.ReportSegment(
                        Progress,
                        0,
                        PROGRESS_GRID_SAMPLE_END_PERCENT,
                        Done * PROGRESS_COMPLETE_PERCENT / Height);
                }
            });
        }

        /// <summary>

        /// Merges one bin elevation into a sample cell, averaging when multiple bins map to the same pixel.

        /// </summary>

        private void MergeSampleCell

            (

            int Idx,

            double ExistingM,

            double ProposedM

            )

        {

            if (Valid[Idx])

            {

                Existing[Idx] = (Existing[Idx] + ExistingM) * DUPLICATE_SAMPLE_AVERAGE_FACTOR;

                Proposed[Idx] = (Proposed[Idx] + ProposedM) * DUPLICATE_SAMPLE_AVERAGE_FACTOR;

                return;

            }



            Existing[Idx] = ExistingM;

            Proposed[Idx] = ProposedM;

            Valid[Idx] = true;

        }



        /// <summary>

        /// Recomputes <see cref="MinElevation"/> and <see cref="MaxElevation"/> from valid existing samples.

        /// </summary>

        private void RecomputeElevationExtentsFromValid

            (

            )

        {

            MinElevation = double.MaxValue;

            MaxElevation = double.MinValue;

            for (int Idx = 0; Idx < Valid.Length; Idx++)

            {

                if (!Valid[Idx])

                    continue;

                MinElevation = Math.Min(MinElevation, Existing[Idx]);

                MaxElevation = Math.Max(MaxElevation, Existing[Idx]);

            }



            if (MinElevation > MaxElevation)

            {

                MinElevation = 0;

                MaxElevation = 0;

            }

        }



        /// <summary>
        /// Clears surface samples outside the resolved field boundary and refreshes derived caches.
        /// </summary>
        private void ApplyFinalBoundaryClip
            (
            )
        {
            ClipValidToBoundaryLatLon();
            ClipIgnored();
            RecomputeElevationExtentsFromValid();
            InvalidateContourCache();
            InvalidateColorMapCache();
        }

        /// <summary>

        /// Clears surface samples outside the survey boundary polygon.

        /// </summary>

        private void ClipValidToBoundaryLatLon

            (

            )

        {

            if ((BoundaryLatLon == null) || (BoundaryLatLon.Count < MIN_BOUNDARY_VERTEX_COUNT))

                return;



            double LatSpan = MaxLat - MinLat;

            double LonSpan = MaxLon - MinLon;

            if ((LatSpan <= 0) || (LonSpan <= 0))

                return;



            int InsideCount = 0;

            for (int Sy = 0; Sy < SampleHeight; Sy++)

            {

                double Lat = MaxLat - LatSpan * Sy / Math.Max(1, SampleHeight - 1);

                for (int Sx = 0; Sx < SampleWidth; Sx++)

                {

                    int Idx = Sy * SampleWidth + Sx;

                    if (!Valid[Idx])

                        continue;



                    double Lon = MinLon + LonSpan * Sx / Math.Max(1, SampleWidth - 1);

                    if (IsInsideRing(Lat, Lon, BoundaryLatLon))

                        InsideCount++;

                }

            }



            if (InsideCount == 0)

                return;



            for (int Sy = 0; Sy < SampleHeight; Sy++)

            {

                double Lat = MaxLat - LatSpan * Sy / Math.Max(1, SampleHeight - 1);

                for (int Sx = 0; Sx < SampleWidth; Sx++)

                {

                    int Idx = Sy * SampleWidth + Sx;

                    if (!Valid[Idx])

                        continue;



                    double Lon = MinLon + LonSpan * Sx / Math.Max(1, SampleWidth - 1);

                    if (!IsInsideRing(Lat, Lon, BoundaryLatLon))

                        Valid[Idx] = false;

                }

            }

        }



        /// <summary>

        /// Samples a dense design grid by interpolating across UTM bin index space.

        /// </summary>

        private void SampleDesignGridInBinSpace

            (

            DesignGrid Grid,

            IProgress<int>? Progress

            )

        {

            double MaxBinX = Math.Max(1, Grid.Width - 1);

            double MaxBinY = Math.Max(1, Grid.Height - 1);



            for (int Sy = 0; Sy < SampleHeight; Sy++)

            {

                double Ey = (SampleHeight - 1 - Sy) * MaxBinY / (SampleHeight - 1);

                for (int Sx = 0; Sx < SampleWidth; Sx++)

                {

                    double Ex = Sx * MaxBinX / (SampleWidth - 1);



                    if (!TrySampleGridBilinear(Grid, Ex, Ey, out double ExistingM, out double ProposedM) &&

                        !TrySampleGridNearest(Grid, Ex, Ey, out ExistingM, out ProposedM))

                        continue;



                    int Idx = Sy * SampleWidth + Sx;

                    Existing[Idx] = ExistingM;

                    Proposed[Idx] = ProposedM;

                    Valid[Idx] = true;

                    MinElevation = Math.Min(MinElevation, ExistingM);

                    MaxElevation = Math.Max(MaxElevation, ExistingM);

                }

                ProgressMapper.ReportSegment(Progress, 0, PROGRESS_GRID_SAMPLE_END_PERCENT, (Sy + 1) * PROGRESS_COMPLETE_PERCENT / SampleHeight);

            }

        }



        /// <summary>

        /// Rasterizes sparse design grids by placing each valid bin on the nearest sample cell.

        /// </summary>

        private void RasterizeGridBinCentroids

            (

            DesignGrid Grid,

            IProgress<int>? Progress

            )

        {

            double LatSpan = MaxLat - MinLat;

            double LonSpan = MaxLon - MinLon;

            if ((LatSpan <= 0) || (LonSpan <= 0))

                return;



            int ReportStep = Math.Max(1, Grid.Bins.Count / PROGRESS_REPORT_DIVISOR);

            ProgressMapper.ReportSegment(Progress, 0, PROGRESS_GRID_SAMPLE_END_PERCENT, 0);

            for (int BinIndex = 0; BinIndex < Grid.Bins.Count; BinIndex++)

            {

                GridBinData Bin = Grid.Bins[BinIndex];

                if (!Bin.Valid)

                    continue;



                int Sx = (int)Math.Round((Bin.CentroidLon - MinLon) / LonSpan * (SampleWidth - 1));

                int Sy = (int)Math.Round((MaxLat - Bin.CentroidLat) / LatSpan * (SampleHeight - 1));

                Sx = Math.Clamp(Sx, 0, SampleWidth - 1);

                Sy = Math.Clamp(Sy, 0, SampleHeight - 1);

                int Idx = Sy * SampleWidth + Sx;

                MergeSampleCell(Idx, Bin.ExistingM, Bin.ProposedM);

                MinElevation = Math.Min(MinElevation, Bin.ExistingM);

                MaxElevation = Math.Max(MaxElevation, Bin.ExistingM);



                if ((BinIndex % ReportStep) == 0)

                    ProgressMapper.ReportSegment(Progress, 0, PROGRESS_GRID_SAMPLE_END_PERCENT, (BinIndex + 1) * PROGRESS_COMPLETE_PERCENT / Grid.Bins.Count);

            }

            ProgressMapper.ReportSegment(Progress, 0, PROGRESS_GRID_SAMPLE_END_PERCENT, PROGRESS_COMPLETE_PERCENT);

        }



        /// <summary>
        /// Computes a valid-cell mask from observed (rasterized) cells using morphological closing,
        /// hole filling, and largest-component selection.
        /// Row/column envelope fill is omitted because it creates straight artificial edges.
        /// </summary>
        private bool[] ComputeObservedBoundaryMask()
        {
            int W = SampleWidth;
            int H = SampleHeight;
            int N = W * H;

            // Morphological close on observed cells only; row/col envelope fill is intentionally omitted
            // because it creates straight artificial edges along the whole raster perimeter.
            bool[] Observed = (bool[])Valid.Clone();
            bool[] Closed = MorphErode(
                MorphDilate(Observed, W, H, MORPHOLOGY_CLOSE_PASSES),
                W,
                H,
                MORPHOLOGY_CLOSE_PASSES);

            // Fill holes: flood-fill from border tags exterior; remaining interior invalid cells become valid.
            bool[] Filled = MorphFillHoles(Closed, W, H);

            // Keep largest connected component only (removes stray isolated blobs).
            bool[] Main = MorphLargestComponent(Filled, W, H);

            // Always include all originally observed cells (union with data).
            for (int I = 0; I < N; I++)
                Main[I] = Main[I] || Observed[I];

            return Main;
        }

        /// <summary>
        /// Applies the computed boundary mask: fills elevation values for newly-valid cells by
        /// propagating from observed neighbours (constrained to the mask), then clips cells
        /// outside the mask back to invalid.
        /// </summary>
        private void ApplyObservedBoundaryMask()
        {
            bool[] Mask = ComputeObservedBoundaryMask();

            // Propagate elevations into mask cells that don't yet have data.
            // Constrained to the mask so we never expand beyond the data boundary.
            for (int Pass = 0; Pass < OBSERVED_MASK_PROPAGATION_MAX_PASSES; Pass++)
            {
                bool AnyFilled = false;
                bool[] Expanded = (bool[])Valid.Clone();

                for (int Y = 0; Y < SampleHeight; Y++)
                {
                    for (int X = 0; X < SampleWidth; X++)
                    {
                        int Idx = Y * SampleWidth + X;
                        if (Valid[Idx] || !Mask[Idx]) continue;

                        double SumE = 0, SumP = 0;
                        int Count = 0;
                        for (int Dy = -1; Dy <= 1; Dy++)
                        {
                            for (int Dx = -1; Dx <= 1; Dx++)
                            {
                                if (Dx == 0 && Dy == 0) continue;
                                int NX = X + Dx, NY = Y + Dy;
                                if (NX < 0 || NX >= SampleWidth || NY < 0 || NY >= SampleHeight) continue;
                                int NIdx = NY * SampleWidth + NX;
                                if (!Valid[NIdx]) continue;
                                SumE += Existing[NIdx];
                                SumP += Proposed[NIdx];
                                Count++;
                            }
                        }
                        if (Count < 1) continue;

                        Expanded[Idx] = true;
                        Existing[Idx] = SumE / Count;
                        Proposed[Idx] = SumP / Count;
                        AnyFilled = true;
                    }
                }

                Valid = Expanded;
                if (!AnyFilled) break;
            }

            // Clip: any cell outside the computed mask must not remain valid.
            for (int I = 0; I < Valid.Length; I++)
                if (!Mask[I]) Valid[I] = false;
        }

        /// <summary>
        /// Expands true cells in a boolean mask using eight-connected dilation.
        /// </summary>
        /// <param name="Mask">Source validity mask.</param>
        /// <param name="W">Grid width in cells.</param>
        /// <param name="H">Grid height in cells.</param>
        /// <param name="Passes">Number of dilation iterations to apply.</param>
        /// <returns>Dilated mask copy.</returns>
        private static bool[] MorphDilate(bool[] Mask, int W, int H, int Passes)
        {
            bool[] Out = (bool[])Mask.Clone();
            for (int P = 0; P < Passes; P++)
            {
                bool[] Next = new bool[Out.Length];
                for (int Y = 0; Y < H; Y++)
                {
                    for (int X = 0; X < W; X++)
                    {
                        bool Any = false;
                        for (int Dy = -1; Dy <= 1 && !Any; Dy++)
                        {
                            int YY = Y + Dy;
                            if (YY < 0 || YY >= H) continue;
                            for (int Dx = -1; Dx <= 1; Dx++)
                            {
                                int XX = X + Dx;
                                if (XX < 0 || XX >= W) continue;
                                if (Out[YY * W + XX]) { Any = true; break; }
                            }
                        }
                        Next[Y * W + X] = Any;
                    }
                }
                Out = Next;
            }
            return Out;
        }

        /// <summary>
        /// Shrinks true cells in a boolean mask using eight-connected erosion.
        /// </summary>
        /// <param name="Mask">Source validity mask.</param>
        /// <param name="W">Grid width in cells.</param>
        /// <param name="H">Grid height in cells.</param>
        /// <param name="Passes">Number of erosion iterations to apply.</param>
        /// <returns>Eroded mask copy.</returns>
        private static bool[] MorphErode(bool[] Mask, int W, int H, int Passes)
        {
            bool[] Out = (bool[])Mask.Clone();
            for (int P = 0; P < Passes; P++)
            {
                bool[] Next = new bool[Out.Length];
                for (int Y = 0; Y < H; Y++)
                {
                    for (int X = 0; X < W; X++)
                    {
                        bool All = true;
                        for (int Dy = -1; Dy <= 1 && All; Dy++)
                        {
                            int YY = Y + Dy;
                            if (YY < 0 || YY >= H) { All = false; break; }
                            for (int Dx = -1; Dx <= 1; Dx++)
                            {
                                int XX = X + Dx;
                                if (XX < 0 || XX >= W || !Out[YY * W + XX]) { All = false; break; }
                            }
                        }
                        Next[Y * W + X] = All;
                    }
                }
                Out = Next;
            }
            return Out;
        }

        /// <summary>
        /// Fills enclosed false regions in a boolean mask by flood-filling from the grid border.
        /// </summary>
        /// <param name="Mask">Source validity mask.</param>
        /// <param name="W">Grid width in cells.</param>
        /// <param name="H">Grid height in cells.</param>
        /// <returns>Mask with interior holes filled to true.</returns>
        private static bool[] MorphFillHoles(bool[] Mask, int W, int H)
        {
            bool[] Inv = new bool[Mask.Length];
            for (int I = 0; I < Mask.Length; I++) Inv[I] = !Mask[I];

            bool[] Outside = new bool[Mask.Length];
            Queue<int> Q = new Queue<int>();
            void TryEnqueue(int X, int Y)
            {
                if (X < 0 || X >= W || Y < 0 || Y >= H) return;
                int I = Y * W + X;
                if (!Inv[I] || Outside[I]) return;
                Outside[I] = true;
                Q.Enqueue(I);
            }
            for (int X = 0; X < W; X++) { TryEnqueue(X, 0); TryEnqueue(X, H - 1); }
            for (int Y = 0; Y < H; Y++) { TryEnqueue(0, Y); TryEnqueue(W - 1, Y); }
            while (Q.Count > 0)
            {
                int Cur = Q.Dequeue();
                int CY = Cur / W, CX = Cur % W;
                TryEnqueue(CX - 1, CY); TryEnqueue(CX + 1, CY);
                TryEnqueue(CX, CY - 1); TryEnqueue(CX, CY + 1);
            }

            bool[] Out = new bool[Mask.Length];
            for (int I = 0; I < Mask.Length; I++)
                Out[I] = Mask[I] || (Inv[I] && !Outside[I]);
            return Out;
        }

        /// <summary>
        /// Retains only the largest eight-connected true component in a boolean mask.
        /// </summary>
        /// <param name="Mask">Source validity mask.</param>
        /// <param name="W">Grid width in cells.</param>
        /// <param name="H">Grid height in cells.</param>
        /// <returns>Mask containing only the largest connected component.</returns>
        private static bool[] MorphLargestComponent(bool[] Mask, int W, int H)
        {
            bool[] Seen = new bool[Mask.Length];
            List<int> Best = new List<int>();
            int[] NbX = { -1, 0, 1, -1, 1, -1, 0, 1 };
            int[] NbY = { -1, -1, -1, 0, 0, 1, 1, 1 };

            for (int Y0 = 0; Y0 < H; Y0++)
            {
                for (int X0 = 0; X0 < W; X0++)
                {
                    int I0 = Y0 * W + X0;
                    if (Seen[I0] || !Mask[I0]) continue;
                    var Comp = new List<int>();
                    var St = new Stack<(int X, int Y)>();
                    Seen[I0] = true;
                    St.Push((X0, Y0));
                    while (St.Count > 0)
                    {
                        (int X, int Y) = St.Pop();
                        Comp.Add(Y * W + X);
                        for (int K = 0; K < EIGHT_CONNECTED_NEIGHBOR_COUNT; K++)
                        {
                            int XX = X + NbX[K], YY = Y + NbY[K];
                            if (XX < 0 || XX >= W || YY < 0 || YY >= H) continue;
                            int II = YY * W + XX;
                            if (Seen[II] || !Mask[II]) continue;
                            Seen[II] = true;
                            St.Push((XX, YY));
                        }
                    }
                    if (Comp.Count > Best.Count) Best = Comp;
                }
            }

            bool[] Out = new bool[Mask.Length];
            foreach (int I in Best) Out[I] = true;
            return Out;
        }

        /// <summary>

        /// Grows the valid sample mask outward so sparse bin footprints tessellate without gaps.

        /// </summary>

        private void ExpandValidSurface

            (

            int Passes

            )

        {

            for (int Pass = 0; Pass < Passes; Pass++)

            {

                bool[] Expanded = (bool[])Valid.Clone();

                for (int Y = 0; Y < SampleHeight; Y++)

                {

                    for (int X = 0; X < SampleWidth; X++)

                    {

                        int Idx = Y * SampleWidth + X;

                        if (Valid[Idx])

                            continue;



                        double SumExisting = 0;

                        double SumProposed = 0;

                        int Count = 0;

                        for (int Dy = -1; Dy <= 1; Dy++)

                        {

                            for (int Dx = -1; Dx <= 1; Dx++)

                            {

                                if ((Dx == 0) && (Dy == 0))

                                    continue;

                                int NeighbourIdx = (Y + Dy) * SampleWidth + (X + Dx);

                                if ((NeighbourIdx < 0) || (NeighbourIdx >= Valid.Length) || !Valid[NeighbourIdx])

                                    continue;

                                SumExisting += Existing[NeighbourIdx];

                                SumProposed += Proposed[NeighbourIdx];

                                Count++;

                            }

                        }



                        if (Count < MIN_EXPAND_NEIGHBOUR_COUNT)

                            continue;

                        Expanded[Idx] = true;

                        Existing[Idx] = SumExisting / Count;

                        Proposed[Idx] = SumProposed / Count;

                    }

                }

                Valid = Expanded;

            }

        }



        /// <summary>
        /// Blends boundary-adjacent fringe elevations toward valid neighbours without clearing samples.
        /// </summary>
        private void SmoothSparseExpansionFringe
            (
            int Passes
            )
        {
            for (int Pass = 0; Pass < Passes; Pass++)
            {
                double[] ExistingCopy = (double[])Existing.Clone();
                double[] ProposedCopy = (double[])Proposed.Clone();

                for (int Y = 0; Y < SampleHeight; Y++)
                {
                    for (int X = 0; X < SampleWidth; X++)
                    {
                        int Idx = (Y * SampleWidth) + X;
                        if (!Valid[Idx] || !IsFringeSampleCell(X, Y))
                            continue;

                        double SumExisting = 0;
                        double SumProposed = 0;
                        int Count = 0;
                        for (int Dy = -1; Dy <= 1; Dy++)
                        {
                            for (int Dx = -1; Dx <= 1; Dx++)
                            {
                                if ((Dx == 0) && (Dy == 0))
                                    continue;

                                int Ny = Y + Dy;
                                int Nx = X + Dx;
                                if ((Ny < 0) || (Ny >= SampleHeight) || (Nx < 0) || (Nx >= SampleWidth))
                                    continue;

                                int NeighbourIdx = (Ny * SampleWidth) + Nx;
                                if (!Valid[NeighbourIdx])
                                    continue;

                                SumExisting += ExistingCopy[NeighbourIdx];
                                SumProposed += ProposedCopy[NeighbourIdx];
                                Count++;
                            }
                        }

                        if (Count == 0)
                            continue;

                        Existing[Idx] = SumExisting / Count;
                        Proposed[Idx] = SumProposed / Count;
                    }
                }
            }
        }

        /// <summary>
        /// Fills any invalid cells that are enclosed by valid cells (interior holes).
        /// Uses a border-seeded flood fill to identify exterior invalid cells, then
        /// iteratively fills the remaining interior holes from valid neighbours.
        /// </summary>
        private void FillInteriorHoles()
        {
            // Step 1: flood-fill from the raster border to tag all exterior invalid cells.
            bool[] Exterior = new bool[Valid.Length];
            Queue<int> FloodQ = new Queue<int>();

            for (int Y = 0; Y < SampleHeight; Y++)
            {
                for (int X = 0; X < SampleWidth; X++)
                {
                    bool IsBorder = (X == 0) || (X == SampleWidth - 1) || (Y == 0) || (Y == SampleHeight - 1);
                    int Idx = Y * SampleWidth + X;
                    if (IsBorder && !Valid[Idx] && !Exterior[Idx])
                    {
                        Exterior[Idx] = true;
                        FloodQ.Enqueue(Idx);
                    }
                }
            }

            int[] FDx = { -1, 0, 1, -1, 1, -1, 0, 1 };
            int[] FDy = { -1, -1, -1, 0, 0, 1, 1, 1 };
            while (FloodQ.Count > 0)
            {
                int Cur = FloodQ.Dequeue();
                int CY = Cur / SampleWidth;
                int CX = Cur % SampleWidth;
                for (int D = 0; D < EIGHT_CONNECTED_NEIGHBOR_COUNT; D++)
                {
                    int NX = CX + FDx[D];
                    int NY = CY + FDy[D];
                    if ((NX < 0) || (NX >= SampleWidth) || (NY < 0) || (NY >= SampleHeight))
                        continue;
                    int NIdx = NY * SampleWidth + NX;
                    if (!Valid[NIdx] && !Exterior[NIdx])
                    {
                        Exterior[NIdx] = true;
                        FloodQ.Enqueue(NIdx);
                    }
                }
            }

            // Step 2: iteratively fill interior holes (not exterior, not already valid)
            // using averages of valid neighbours.  Repeat until stable.
            for (int Pass = 0; Pass < INTERIOR_HOLE_FILL_MAX_PASSES; Pass++)
            {
                bool AnyFilled = false;
                for (int Y = 0; Y < SampleHeight; Y++)
                {
                    for (int X = 0; X < SampleWidth; X++)
                    {
                        int Idx = Y * SampleWidth + X;
                        if (Valid[Idx] || Exterior[Idx])
                            continue;

                        double SumE = 0, SumP = 0;
                        int Count = 0;
                        for (int Dy = -1; Dy <= 1; Dy++)
                        {
                            for (int Dx = -1; Dx <= 1; Dx++)
                            {
                                if ((Dx == 0) && (Dy == 0))
                                    continue;
                                int NX = X + Dx;
                                int NY = Y + Dy;
                                if ((NX < 0) || (NX >= SampleWidth) || (NY < 0) || (NY >= SampleHeight))
                                    continue;
                                int NIdx = NY * SampleWidth + NX;
                                if (!Valid[NIdx])
                                    continue;
                                SumE += Existing[NIdx];
                                SumP += Proposed[NIdx];
                                Count++;
                            }
                        }
                        if (Count == 0)
                            continue;

                        Valid[Idx] = true;
                        Existing[Idx] = SumE / Count;
                        Proposed[Idx] = SumP / Count;
                        AnyFilled = true;
                    }
                }
                if (!AnyFilled)
                    break;
            }
        }

        /// <summary>
        /// True when a valid sample lies on the edge of the valid region or the raster.
        /// </summary>
        private bool IsFringeSampleCell
            (
            int X,
            int Y
            )
        {
            for (int Dy = -1; Dy <= 1; Dy++)
            {
                for (int Dx = -1; Dx <= 1; Dx++)
                {
                    if ((Dx == 0) && (Dy == 0))
                        continue;

                    int Ny = Y + Dy;
                    int Nx = X + Dx;
                    if ((Ny < 0) || (Ny >= SampleHeight) || (Nx < 0) || (Nx >= SampleWidth))
                        return true;

                    if (!Valid[(Ny * SampleWidth) + Nx])
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Bilinearly samples existing and proposed elevations from design grid bin coordinates.

        /// </summary>

        /// <param name="Grid">Design grid with bin data.</param>

        /// <param name="Ex">Fractional bin easting coordinate.</param>

        /// <param name="Ey">Fractional bin northing coordinate.</param>

        /// <param name="ExistingM">Output existing elevation in metres.</param>

        /// <param name="ProposedM">Output proposed elevation in metres.</param>

        /// <returns>True when all four corner bins are present and valid.</returns>

        static private bool TrySampleGridBilinear

            (

            DesignGrid Grid,

            double Ex,

            double Ey,

            out double ExistingM,

            out double ProposedM

            )

        {

            ExistingM = double.NaN;

            ProposedM = double.NaN;

            int X0 = (int)Math.Floor(Ex);

            int Y0 = (int)Math.Floor(Ey);

            int X1 = X0 + 1;

            int Y1 = Y0 + 1;

            double Tx = Ex - X0;

            double Ty = Ey - Y0;



            // Require all four corner bins so bilinear interpolation stays well defined.
            if (!TryGetBin(Grid, X0, Y0, out GridBinData B00) ||

                !TryGetBin(Grid, X1, Y0, out GridBinData B10) ||

                !TryGetBin(Grid, X0, Y1, out GridBinData B01) ||

                !TryGetBin(Grid, X1, Y1, out GridBinData B11))

                return false;



            ExistingM = Bilinear(B00.ExistingM, B10.ExistingM, B01.ExistingM, B11.ExistingM, Tx, Ty);

            ProposedM = Bilinear(B00.ProposedM, B10.ProposedM, B01.ProposedM, B11.ProposedM, Tx, Ty);

            return true;

        }



        /// <summary>

        /// Looks up one valid design grid bin by integer coordinates.

        /// </summary>

        /// <param name="Grid">Design grid with bin data.</param>

        /// <param name="X">Bin column index.</param>

        /// <param name="Y">Bin row index.</param>

        /// <param name="Bin">Output bin data when found.</param>

        /// <returns>True when a valid bin exists at the coordinates.</returns>

        static private bool TryGetBin

            (

            DesignGrid Grid,

            int X,

            int Y,

            out GridBinData Bin

            )

        {

            return Grid.TryGetValidBin(X, Y, out Bin);

        }



        /// <summary>

        /// Standard bilinear interpolation across four corner values.

        /// </summary>

        /// <param name="V00">Bottom-left corner value.</param>

        /// <param name="V10">Bottom-right corner value.</param>

        /// <param name="V01">Top-left corner value.</param>

        /// <param name="V11">Top-right corner value.</param>

        /// <param name="Tx">Horizontal interpolation parameter.</param>

        /// <param name="Ty">Vertical interpolation parameter.</param>

        /// <returns>Interpolated value.</returns>

        static private double Bilinear

            (

            double V00,

            double V10,

            double V01,

            double V11,

            double Tx,

            double Ty

            )

        {

            double Top = V00 + (V10 - V00) * Tx;

            double Bottom = V01 + (V11 - V01) * Tx;

            // Standard bilinear blend along X then Y.
            return Top + (Bottom - Top) * Ty;

        }



        /// <summary>
        /// Minimum survey point count before switching from IDW to direct rasterization.
        /// </summary>
        private const int SURVEY_RASTERIZE_THRESHOLD = 500;

        /// <summary>A design grid with this many times more bins than the survey has points was filled between them.</summary>
        private const double FILLED_GRID_FACTOR = 1.5;

        /// <summary>
        /// Survey points further apart than this many samples leave gaps when each fills only its own sample.
        /// </summary>
        private const double SPARSE_SURVEY_SPACING_SAMPLES = 2.0;

        /// <summary>
        /// Inpaint passes applied after rasterizing large survey point clouds.
        /// </summary>
        private const int SURVEY_RASTERIZE_EXPAND_PASSES = 8;

        /// <summary>
        /// Row divisor used to throttle progress reporting during parallel proposed overlay sampling.
        /// </summary>
        private const int PROPOSED_OVERLAY_ROW_REPORT_DIVISOR = 10;

        /// <summary>

        /// Builds the scalar field from survey points using regular-grid or IDW interpolation.

        /// </summary>

        /// <param name="Survey">Survey model with topology points.</param>

        /// <param name="WholeSurvey">The same points with the ones in ignored areas. They set the extent of the raster.</param>

        /// <param name="Resolution">Sample grid resolution per axis.</param>

        private void BuildFromSurvey

            (

            SurveyModel Survey,

            SurveyModel WholeSurvey,

            int Resolution,

            IProgress<int>? Progress = null

            )

        {

            if (Survey.InteriorPoints.Count + Survey.BoundaryPoints.Count == 0)

            {

                Clear();

                return;

            }



            InvalidateContourCache();

            InvalidateColorMapCache();

            BoundaryLatLon ??= BuildBoundaryLatLon(Survey);
            BoundaryLatLon ??= FieldBoundaryResolver.Resolve(Survey, null);

            List<(double X, double Y)>? BoundaryRing = BuildBoundaryRing(Survey);

            ComputeExtent(BoundaryRing, null, WholeSurvey, out double ExtMinLat, out double ExtMaxLat, out double ExtMinLon, out double ExtMaxLon);

            MinLat = ExtMinLat;

            MaxLat = ExtMaxLat;

            MinLon = ExtMinLon;

            MaxLon = ExtMaxLon;



            double LatPad = Math.Max(MIN_EXTENT_PAD_DEGREES, (MaxLat - MinLat) * SURVEY_EXTENT_PAD_FRACTION);

            double LonPad = Math.Max(MIN_EXTENT_PAD_DEGREES, (MaxLon - MinLon) * SURVEY_EXTENT_PAD_FRACTION);

            MinLat -= LatPad;

            MaxLat += LatPad;

            MinLon -= LonPad;

            MaxLon += LonPad;



            SampleWidth = Resolution;

            SampleHeight = Resolution;

            Existing = new double[SampleWidth * SampleHeight];

            Proposed = new double[SampleWidth * SampleHeight];

            Valid = new bool[SampleWidth * SampleHeight];

            MinElevation = double.MaxValue;

            MaxElevation = double.MinValue;



            if (RegularSurveyGrid.TryBuild(Survey, out RegularSurveyGrid? RegularGrid))

            {

                SampleRegularSurveyGrid(RegularGrid, BoundaryLatLon, Progress);

                return;

            }



            int PointCount = Survey.InteriorPoints.Count + Survey.BoundaryPoints.Count;

            if (PointCount >= SURVEY_RASTERIZE_THRESHOLD)

            {

                RasterizeSurveyPoints(Survey, BoundaryLatLon, Progress);

                return;

            }



            List<(double E, double N, double Z)> Points = new List<(double E, double N, double Z)>(PointCount);

            foreach (TopologyPoint Pt in Survey.InteriorPoints)

            {

                UTM.UTMCoordinate Utm = UTM.FromLatLon(Pt.Latitude, Pt.Longitude);

                Points.Add((Utm.Easting, Utm.Northing, Pt.ExistingElevation));

            }



            foreach (TopologyPoint Pt in Survey.BoundaryPoints)

            {

                UTM.UTMCoordinate Utm = UTM.FromLatLon(Pt.Latitude, Pt.Longitude);

                Points.Add((Utm.Easting, Utm.Northing, Pt.ExistingElevation));

            }



            SurveySpatialInterpolator Interpolator = new SurveySpatialInterpolator(Points);

            SampleSurveyWithInterpolator(Interpolator, BoundaryLatLon, Progress);

        }



        /// <summary>

        /// Samples a detected regular survey grid into the surface raster.

        /// </summary>

        private void SampleRegularSurveyGrid

            (

            RegularSurveyGrid RegularGrid,

            IReadOnlyList<(double Lat, double Lon)>? BoundaryLatLonRing,

            IProgress<int>? Progress

            )

        {

            for (int Sy = 0; Sy < SampleHeight; Sy++)

            {

                double Lat = MaxLat - (MaxLat - MinLat) * Sy / (SampleHeight - 1);

                for (int Sx = 0; Sx < SampleWidth; Sx++)

                {

                    double Lon = MinLon + (MaxLon - MinLon) * Sx / (SampleWidth - 1);



                    if (BoundaryLatLonRing != null &&

                        !IsInsideRing(Lat, Lon, BoundaryLatLonRing))

                        continue;



                    double Elev = RegularGrid.Sample(Lat, Lon);

                    if (double.IsNaN(Elev))

                        continue;



                    int Idx = Sy * SampleWidth + Sx;

                    Existing[Idx] = Elev;

                    Proposed[Idx] = Elev;

                    Valid[Idx] = true;

                    MinElevation = Math.Min(MinElevation, Elev);

                    MaxElevation = Math.Max(MaxElevation, Elev);

                }

                ProgressMapper.ReportSegment(Progress, 0, PROGRESS_SURVEY_SAMPLE_END_PERCENT, (Sy + 1) * PROGRESS_COMPLETE_PERCENT / SampleHeight);

            }



            FinishSurveySurfaceSmoothing(Progress, PROGRESS_SURVEY_SAMPLE_END_PERCENT);

        }



        /// <summary>

        /// Interpolates a small survey point cloud onto the surface raster.

        /// </summary>

        private void SampleSurveyWithInterpolator

            (

            SurveySpatialInterpolator Interpolator,

            IReadOnlyList<(double Lat, double Lon)>? BoundaryLatLonRing,

            IProgress<int>? Progress

            )

        {

            for (int Sy = 0; Sy < SampleHeight; Sy++)

            {

                double Lat = MaxLat - (MaxLat - MinLat) * Sy / (SampleHeight - 1);

                for (int Sx = 0; Sx < SampleWidth; Sx++)

                {

                    double Lon = MinLon + (MaxLon - MinLon) * Sx / (SampleWidth - 1);



                    if (BoundaryLatLonRing != null &&

                        !IsInsideRing(Lat, Lon, BoundaryLatLonRing))

                        continue;



                    UTM.UTMCoordinate Utm = UTM.FromLatLon(Lat, Lon);

                    double Elev = Interpolator.Interpolate(Utm.Easting, Utm.Northing);

                    if (double.IsNaN(Elev))

                        continue;



                    int Idx = Sy * SampleWidth + Sx;

                    Existing[Idx] = Elev;

                    Proposed[Idx] = Elev;

                    Valid[Idx] = true;

                    MinElevation = Math.Min(MinElevation, Elev);

                    MaxElevation = Math.Max(MaxElevation, Elev);

                }

                ProgressMapper.ReportSegment(Progress, 0, PROGRESS_SURVEY_SAMPLE_END_PERCENT, (Sy + 1) * PROGRESS_COMPLETE_PERCENT / SampleHeight);

            }



            FinishSurveySurfaceSmoothing(Progress, PROGRESS_SURVEY_SAMPLE_END_PERCENT);

        }



        /// <summary>

        /// Rasterizes large survey point clouds directly onto the sample grid.

        /// </summary>

        private void RasterizeSurveyPoints

            (

            SurveyModel Survey,

            IReadOnlyList<(double Lat, double Lon)>? BoundaryLatLonRing,

            IProgress<int>? Progress

            )

        {

            double LatSpan = MaxLat - MinLat;

            double LonSpan = MaxLon - MinLon;

            if ((LatSpan <= 0) || (LonSpan <= 0))

                return;



            int TotalPoints = Survey.InteriorPoints.Count + Survey.BoundaryPoints.Count;

            int ReportStep = Math.Max(1, TotalPoints / SURVEY_RASTERIZE_REPORT_DIVISOR);

            int ProcessedCount = 0;

            int Width = SampleWidth;

            int Height = SampleHeight;

            void PlacePoint
                (
                TopologyPoint Pt
                )
            {
                double Lat = Pt.Latitude;
                double Lon = Pt.Longitude;
                double Elev = Pt.ExistingElevation;
                ProcessedCount++;
                if ((ProcessedCount % ReportStep) == 0)
                {
                    ProgressMapper.ReportSegment(
                        Progress,
                        0,
                        PROGRESS_SURVEY_RASTERIZE_END_PERCENT,
                        ProcessedCount * PROGRESS_COMPLETE_PERCENT / TotalPoints);
                }

                if (BoundaryLatLonRing != null &&
                    !IsInsideRing(Lat, Lon, BoundaryLatLonRing))
                    return;

                int Sx = Math.Clamp((int)Math.Round((Lon - MinLon) / LonSpan * (Width - 1)), 0, Width - 1);
                int Sy = Math.Clamp((int)Math.Round((MaxLat - Lat) / LatSpan * (Height - 1)), 0, Height - 1);
                int Idx = Sy * Width + Sx;
                if (Valid[Idx])
                {
                    Existing[Idx] = (Existing[Idx] + Elev) * DUPLICATE_SAMPLE_AVERAGE_FACTOR;
                    Proposed[Idx] = (Proposed[Idx] + Elev) * DUPLICATE_SAMPLE_AVERAGE_FACTOR;
                }
                else
                {
                    Existing[Idx] = Elev;
                    Proposed[Idx] = Elev;
                    Valid[Idx] = true;
                }
            }

            // Points that share a cell are averaged as they come, so they are placed in survey order.
            // In parallel the order changed from run to run, and the ground with it.
            foreach (TopologyPoint Pt in Survey.InteriorPoints)
                PlacePoint(Pt);

            foreach (TopologyPoint Pt in Survey.BoundaryPoints)
                PlacePoint(Pt);



            ProgressMapper.ReportSegment(Progress, PROGRESS_SURVEY_RASTERIZE_END_PERCENT, PROGRESS_SURVEY_SAMPLE_END_PERCENT, PROGRESS_COMPLETE_PERCENT);

            FillBetweenSparseSurveyPoints(Survey, BoundaryLatLonRing);
            ExpandValidSurface(Passes: SURVEY_RASTERIZE_EXPAND_PASSES);

            ClipValidToBoundaryLatLon();

            FinishSurveySurfaceSmoothing(Progress, PROGRESS_SURVEY_SAMPLE_END_PERCENT);

        }



        /// <summary>
        /// Fills the samples between survey points that are far apart, such as a survey of a small field
        /// or one driven in spaced passes. The elevations come from the triangles between the points.
        /// </summary>
        /// <param name="Survey">Survey that has been placed on the raster.</param>
        /// <param name="BoundaryLatLonRing">Field boundary.</param>
        private void FillBetweenSparseSurveyPoints
            (
            SurveyModel Survey,
            IReadOnlyList<(double Lat, double Lon)>? BoundaryLatLonRing
            )
        {
            // Without a boundary, nothing would cut off triangles that lie outside the field.
            if (BoundaryLatLonRing == null || BoundaryLatLonRing.Count < GeoConstants.MIN_POLYGON_VERTICES)
                return;

            List<TopologyPoint> Points = Survey.InteriorPoints.Concat(Survey.BoundaryPoints).ToList();
            double SampleHeightM = (MaxLat - MinLat) / (SampleHeight - 1) * FieldConstants.METRES_PER_DEGREE_LAT;
            double SampleWidthM = (MaxLon - MinLon) / (SampleWidth - 1) * FieldConstants.METRES_PER_DEGREE_LAT *
                Math.Cos((MinLat + MaxLat) * 0.5 * Math.PI / 180.0);
            double AreaM2 = PolygonArea.ComputeAreaSquareMetres(BoundaryMask.BuildUtmRing(BoundaryLatLonRing));
            if (Math.Sqrt(AreaM2 / Points.Count) <= Math.Min(SampleWidthM, SampleHeightM) * SPARSE_SURVEY_SPACING_SAMPLES)
                return;

            // Samples lie on the edges of the extent, so the first one is half a cell in from the grid origin.
            List<(double X, double Y)> Positions = Points
                .Select(Point => (
                    ((Point.Longitude - MinLon) / (MaxLon - MinLon) * (SampleWidth - 1)) + FieldConstants.BIN_CENTER_OFFSET,
                    ((MaxLat - Point.Latitude) / (MaxLat - MinLat) * (SampleHeight - 1)) + FieldConstants.BIN_CENTER_OFFSET))
                .ToList();
            PointTriangles.VisitCells(Positions, SampleHeightM / SampleWidthM, SampleWidth, SampleHeight, Hit =>
            {
                int Idx = (Hit.Row * SampleWidth) + Hit.Column;
                if (Valid[Idx])
                    return;

                double Elev = (Hit.WeightA * Points[Hit.A].ExistingElevation) +
                    (Hit.WeightB * Points[Hit.B].ExistingElevation) +
                    (Hit.WeightC * Points[Hit.C].ExistingElevation);
                Existing[Idx] = Elev;
                Proposed[Idx] = Elev;
                Valid[Idx] = true;
            });
        }

        /// <summary>

        /// Applies final smoothing passes to a survey-built surface raster.

        /// </summary>

        private void FinishSurveySurfaceSmoothing

            (

            IProgress<int>? Progress,

            int SmoothStartPercent

            )

        {

            for (int Pass = 0; Pass < SMOOTH_PASSES; Pass++)

            {

                SmoothPass(Existing);

                ProgressMapper.ReportSegment(Progress, SmoothStartPercent, PROGRESS_COMPLETE_PERCENT, (Pass + 1) * PROGRESS_COMPLETE_PERCENT / SMOOTH_PASSES);

            }

            Progress?.Report(PROGRESS_COMPLETE_PERCENT);

            RecomputeElevationExtentsFromValid();

        }

        /// <summary>
        /// Copies the active scalar channel into a parallel array with NaN outside the valid mask.
        /// </summary>

        /// <param name="ContentView">Scalar channel to copy.</param>

        /// <returns>Scalar samples parallel to the surface raster.</returns>

        private double[] CopyScalarField

            (

            FieldContentView ContentView

            )

        {

            double[] Field = new double[Existing.Length];

            for (int Idx = 0; Idx < Existing.Length; Idx++)

                Field[Idx] = Valid[Idx] ? GetScalarAtIndex(ContentView, Idx) : double.NaN;

            return Field;

        }



        /// <summary>

        /// Bilinearly upsamples a scalar field at a geographic location.

        /// </summary>

        /// <param name="Field">Flattened scalar samples.</param>

        /// <param name="Lat">Sample latitude in decimal degrees.</param>

        /// <param name="Lon">Sample longitude in decimal degrees.</param>

        /// <returns>Interpolated scalar, or NaN when outside the raster.</returns>

        private double SampleScalarFieldBilinear

            (

            double[] Field,

            double Lat,

            double Lon

            )

        {

            return SampleField(Field, Lat, Lon);

        }



        /// <summary>Lookup of the ring tested last, with that ring.</summary>
        private (IReadOnlyList<(double Lat, double Lon)> Ring, BoundaryRingLookup Lookup)? _RingLookup;

        /// <summary>Guards <see cref="_RingLookup"/>. Rows are sampled in parallel.</summary>
        private readonly object _RingLookupLock = new object();

        /// <summary>
        /// Tests a place against a field ring. The ring is prepared once, because every sample and pixel is tested.
        /// </summary>
        /// <param name="Lat">Latitude in decimal degrees.</param>
        /// <param name="Lon">Longitude in decimal degrees.</param>
        /// <param name="Ring">Closed field ring.</param>
        /// <returns>True when inside.</returns>
        private bool IsInsideRing
            (
            double Lat,
            double Lon,
            IReadOnlyList<(double Lat, double Lon)> Ring
            )
        {
            BoundaryRingLookup Lookup;
            lock (_RingLookupLock)
            {
                if ((_RingLookup == null) || !ReferenceEquals(_RingLookup.Value.Ring, Ring))
                    _RingLookup = (Ring, BoundaryRingLookup.FromLatLon(Ring));

                Lookup = _RingLookup.Value.Lookup;
            }

            return Lookup.IsInside(Lon, Lat);
        }

        /// <summary>
        /// Returns true when a geographic point lies inside the rendered topo region.
        /// Uses the survey boundary ring when available, otherwise the valid mesh quads.
        /// </summary>
        public bool IsInsideValidRegion(double Lat, double Lon)
        {
            if (Lat < MinLat || Lat > MaxLat || Lon < MinLon || Lon > MaxLon)
                return false;

            if (IsIgnored(Lat, Lon))
                return false;

            if (BoundaryLatLon != null && BoundaryLatLon.Count >= MIN_BOUNDARY_VERTEX_COUNT)
                return IsInsideRing(Lat, Lon, BoundaryLatLon);

            int W = SampleWidth;
            int H = SampleHeight;
            if (W < MIN_VALID_QUAD_GRID_SIZE || H < MIN_VALID_QUAD_GRID_SIZE)
                return false;

            double LonSpan = MaxLon - MinLon;
            double LatSpan = MaxLat - MinLat;
            if (LonSpan <= 0 || LatSpan <= 0)
                return false;

            double Fx = (Lon - MinLon) / LonSpan * (W - 1);
            double Fy = (MaxLat - Lat) / LatSpan * (H - 1);
            int Sx = (int)Math.Floor(Fx);
            int Sy = (int)Math.Floor(Fy);
            if (Sx < 0 || Sy < 0 || Sx >= W - 1 || Sy >= H - 1)
                return false;

            if (!IsAllValidQuad(Sx, Sy))
                return false;

            double Lon0 = MinLon + LonSpan * Sx / (W - 1);
            double Lon1 = MinLon + LonSpan * (Sx + 1) / (W - 1);
            double LatNorth = MaxLat - LatSpan * Sy / (H - 1);
            double LatSouth = MaxLat - LatSpan * (Sy + 1) / (H - 1);
            return Lat <= LatNorth && Lat >= LatSouth && Lon >= Lon0 && Lon <= Lon1;
        }

        /// <summary>
        /// Returns true when all four corners of a sample grid quad are marked valid.
        /// </summary>
        /// <param name="Sx">Lower-left column index of the quad.</param>
        /// <param name="Sy">Lower-left row index of the quad.</param>
        /// <returns>True when every corner cell in the quad is valid.</returns>
        private bool IsAllValidQuad(int Sx, int Sy)
        {
            int W = SampleWidth;
            int Idx00 = Sy * W + Sx;
            int Idx10 = Sy * W + Sx + 1;
            int Idx11 = (Sy + 1) * W + Sx + 1;
            int Idx01 = (Sy + 1) * W + Sx;
            return Valid[Idx00] && Valid[Idx10] && Valid[Idx11] && Valid[Idx01];
        }



        /// <summary>

        /// Returns whether a geographic point lies inside the field for contour extraction.

        /// </summary>

        /// <param name="Lat">Point latitude in decimal degrees.</param>

        /// <param name="Lon">Point longitude in decimal degrees.</param>

        /// <param name="UtmRing">Optional UTM boundary ring.</param>

        /// <returns>True when the point is inside the field boundary or no boundary exists.</returns>

        private bool IsContourCellInside

            (

            double Lat,

            double Lon,

            List<(double X, double Y)>? UtmRing

            )

        {

            if ((Lat < MinLat) || (Lat > MaxLat) || (Lon < MinLon) || (Lon > MaxLon))

                return false;



            return IsInsideValidRegion(Lat, Lon);

        }



        /// <summary>

        /// Fills missing height samples from valid neighbours inside the field mask.

        /// </summary>

        static private void InpaintContourGridPass

            (

            double[,] Heights,

            bool[,] InsideField,

            int Width,

            int Height

            )

        {

            double[,] Copy = (double[,])Heights.Clone();

            for (int Y = 0; Y < Height; Y++)

            {

                for (int X = 0; X < Width; X++)

                {

                    if (!InsideField[Y, X] || double.IsFinite(Copy[Y, X]))

                        continue;



                    double Sum = 0;

                    int Count = 0;

                    for (int Dy = -1; Dy <= 1; Dy++)

                    {

                        for (int Dx = -1; Dx <= 1; Dx++)

                        {

                            if ((Dx == 0) && (Dy == 0))

                                continue;



                            int Nx = X + Dx;

                            int Ny = Y + Dy;

                            if ((Nx < 0) || (Ny < 0) || (Nx >= Width) || (Ny >= Height))

                                continue;



                            if (!InsideField[Ny, Nx] || !double.IsFinite(Copy[Ny, Nx]))

                                continue;



                            Sum += Copy[Ny, Nx];

                            Count++;

                        }

                    }



                    if (Count > 0)

                        Heights[Y, X] = Sum / Count;

                }

            }

        }



        /// <summary>

        /// Applies one box-smooth pass to a filled contour height grid.

        /// </summary>

        static private void SmoothContourGridPass

            (

            double[,] Heights,

            bool[,] InsideField,

            int Width,

            int Height

            )

        {

            double[,] Copy = (double[,])Heights.Clone();

            for (int Y = 0; Y < Height; Y++)

            {

                for (int X = 0; X < Width; X++)

                {

                    if (!InsideField[Y, X] || !double.IsFinite(Copy[Y, X]))

                        continue;



                    double Sum = 0;

                    int Count = 0;

                    for (int Dy = -1; Dy <= 1; Dy++)

                    {

                        for (int Dx = -1; Dx <= 1; Dx++)

                        {

                            int Nx = X + Dx;

                            int Ny = Y + Dy;

                            if ((Nx < 0) || (Ny < 0) || (Nx >= Width) || (Ny >= Height))

                                continue;



                            if (!InsideField[Ny, Nx] || !double.IsFinite(Copy[Ny, Nx]))

                                continue;



                            Sum += Copy[Ny, Nx];

                            Count++;

                        }

                    }



                    if (Count > 0)

                        Heights[Y, X] = Sum / Count;

                }

            }

        }



        /// <summary>

        /// Converts survey boundary points to a lat/lon ring for contour clipping.

        /// </summary>

        /// <param name="Survey">Survey model with boundary points.</param>

        /// <returns>Geographic ring, or null when fewer than three boundary points exist.</returns>

        static private List<(double Lat, double Lon)>? BuildBoundaryLatLon

            (

            SurveyModel? Survey

            )

        {

            if (Survey == null || Survey.BoundaryPoints.Count < MIN_BOUNDARY_VERTEX_COUNT)

                return null;



            List<(double Lat, double Lon)> Ring = new List<(double Lat, double Lon)>();

            foreach (TopologyPoint Pt in Survey.BoundaryPoints)

                Ring.Add((Pt.Latitude, Pt.Longitude));

            return BoundaryMask.OrderBoundaryLatLon(Ring);

        }



        /// <summary>

        /// Converts survey boundary points to a UTM polygon ring for clipping.

        /// </summary>

        /// <param name="Survey">Survey model with boundary points.</param>

        /// <returns>UTM ring, or null when fewer than three boundary points exist.</returns>

        static private List<(double X, double Y)>? BuildBoundaryRing

            (

            SurveyModel? Survey

            )

        {

            if (Survey == null || Survey.BoundaryPoints.Count < MIN_BOUNDARY_VERTEX_COUNT)

                return null;



            List<(double Lat, double Lon)> LatLon = new List<(double Lat, double Lon)>();

            foreach (TopologyPoint Pt in Survey.BoundaryPoints)

                LatLon.Add((Pt.Latitude, Pt.Longitude));

            // Convert geographic boundary vertices to a UTM ring for clipping tests.
            return BoundaryMask.BuildUtmRing(BoundaryMask.OrderBoundaryLatLon(LatLon));

        }



        /// <summary>

        /// Computes geographic extent from boundary, grid, or interior survey points.

        /// </summary>

        /// <param name="BoundaryRing">Optional UTM boundary ring (unused for extent).</param>

        /// <param name="Grid">Optional design grid.</param>

        /// <param name="Survey">Optional survey model.</param>

        /// <param name="MinLat">Output minimum latitude.</param>

        /// <param name="MaxLat">Output maximum latitude.</param>

        /// <param name="MinLon">Output minimum longitude.</param>

        /// <param name="MaxLon">Output maximum longitude.</param>

        static private void ComputeExtent

            (

            List<(double X, double Y)>? BoundaryRing,

            DesignGrid? Grid,

            SurveyModel? Survey,

            out double MinLat,

            out double MaxLat,

            out double MinLon,

            out double MaxLon

            )

        {

            MinLat = double.MaxValue;

            MaxLat = double.MinValue;

            MinLon = double.MaxValue;

            MaxLon = double.MinValue;



            // Union extent from boundary, design bins, and interior survey points.
            if (Survey != null && Survey.BoundaryPoints.Count >= MIN_BOUNDARY_VERTEX_COUNT)

            {

                foreach (TopologyPoint Pt in Survey.BoundaryPoints)

                {

                    MinLat = Math.Min(MinLat, Pt.Latitude);

                    MaxLat = Math.Max(MaxLat, Pt.Latitude);

                    MinLon = Math.Min(MinLon, Pt.Longitude);

                    MaxLon = Math.Max(MaxLon, Pt.Longitude);

                }

            }



            if (Grid != null)

            {

                foreach (GridBinData Bin in Grid.Bins)

                {

                    if (!Bin.Valid)

                        continue;

                    MinLat = Math.Min(MinLat, Bin.CentroidLat);

                    MaxLat = Math.Max(MaxLat, Bin.CentroidLat);

                    MinLon = Math.Min(MinLon, Bin.CentroidLon);

                    MaxLon = Math.Max(MaxLon, Bin.CentroidLon);

                }

            }



            if (Survey != null)

            {

                foreach (TopologyPoint Pt in Survey.InteriorPoints)

                {

                    MinLat = Math.Min(MinLat, Pt.Latitude);

                    MaxLat = Math.Max(MaxLat, Pt.Latitude);

                    MinLon = Math.Min(MinLon, Pt.Longitude);

                    MaxLon = Math.Max(MaxLon, Pt.Longitude);

                }

            }

        }



        /// <summary>

        /// Samples the nearest valid bin when bilinear interpolation is undefined.

        /// </summary>

        static private bool TrySampleGridNearest

            (

            DesignGrid Grid,

            double Ex,

            double Ey,

            out double ExistingM,

            out double ProposedM

            )

        {

            ExistingM = double.NaN;

            ProposedM = double.NaN;

            int Nx = (int)Math.Round(Ex);

            int Ny = (int)Math.Round(Ey);

            if (!TryGetBin(Grid, Nx, Ny, out GridBinData Bin))

                return false;

            ExistingM = Bin.ExistingM;

            ProposedM = Bin.ProposedM;

            return true;

        }



        /// <summary>

        /// Applies one 3×3 box smooth pass to a scalar field, respecting validity.

        /// </summary>

        /// <param name="Field">Flattened scalar samples to smooth in place.</param>
        /// <param name="KeepEdgeSlope">True to leave an even slope as it is up to the edge.</param>

        private void SmoothPass

            (

            double[] Field,
            bool KeepEdgeSlope = false

            )

        {

            double[] Copy = (double[])Field.Clone();

            // Box-smooth interior valid cells while preserving invalid boundary samples.
            for (int Y = 1; Y < SampleHeight - 1; Y++)

            {

                for (int X = 1; X < SampleWidth - 1; X++)

                {

                    int Idx = Y * SampleWidth + X;

                    if (!Valid[Idx] || double.IsNaN(Copy[Idx]))

                        continue;



                    double Sum = 0;

                    int Count = 0;

                    for (int Dy = -1; Dy <= 1; Dy++)

                    {

                        for (int Dx = -1; Dx <= 1; Dx++)

                        {

                            int NeighbourIdx = (Y + Dy) * SampleWidth + (X + Dx);

                            if (!Valid[NeighbourIdx] || double.IsNaN(Copy[NeighbourIdx]))

                                continue;

                            // A neighbour without its opposite would pull the edge of the field up or down its own slope.
                            int OppositeIdx = ((Y - Dy) * SampleWidth) + (X - Dx);
                            if (KeepEdgeSlope && (!Valid[OppositeIdx] || double.IsNaN(Copy[OppositeIdx])))
                                continue;


                            Sum += Copy[NeighbourIdx];

                            Count++;

                        }

                    }



                    if (Count > 0)

                        Field[Idx] = Sum / Count;

                }

            }

        }



        /// <summary>

        /// Computes min and max scalar values across valid samples for a content view.

        /// </summary>

        /// <param name="View">Scalar channel to measure.</param>

        /// <param name="VMin">Output minimum value.</param>

        /// <param name="VMax">Output maximum value.</param>

        public void ComputeScalarRange

            (

            FieldContentView View,

            out double VMin,

            out double VMax

            )

        {

            VMin = double.MaxValue;

            VMax = double.MinValue;



            // Scan flattened samples for the active scalar channel range.
            for (int I = 0; I < Existing.Length; I++)

            {

                if (!Valid[I])

                    continue;



                double Value = View switch

                {

                    FieldContentView.Proposed => Proposed[I],

                    FieldContentView.CutFill => Existing[I] - Proposed[I],

                    FieldContentView.Haul => HaulLeveledIsBuilt ? HaulLeveled[I] : double.NaN,

                    _ => Existing[I]

                };



                if (double.IsNaN(Value))

                    continue;



                VMin = Math.Min(VMin, Value);

                VMax = Math.Max(VMax, Value);

            }



            if (VMin > VMax)

            {

                VMin = 0;

                VMax = 0;

            }

        }



        /// <summary>

        /// Computes display range directly from project data without building the full raster.

        /// </summary>

        /// <param name="Project">Project containing survey or design data.</param>

        /// <param name="View">Scalar channel to measure.</param>

        /// <param name="VMin">Output minimum value.</param>

        /// <param name="VMax">Output maximum value.</param>

        static public void ComputeScalarRangeFromProject

            (

            ProjectDocument? Project,

            FieldContentView View,

            out double VMin,

            out double VMax

            )

        {

            VMin = double.MaxValue;

            VMax = double.MinValue;



            if (Project == null || !Project.HasSurvey)

            {

                VMin = 0;

                VMax = 0;

                return;

            }



            if ((View == FieldContentView.Proposed || View == FieldContentView.CutFill) && Project.ShownFinishedGround is HaulGrid Finished)
            {
                IncludeFinishedGround(Finished, ExclusionRings.FromFeatures(Project.Features), View, ref VMin, ref VMax);
                if (VMin <= VMax)
                    return;
            }

            // Use bin aggregates for design views; fall back to raw survey elevations otherwise.
            if (Project.HasDesign && Project.DesignGrid != null &&

                (View == FieldContentView.Proposed || View == FieldContentView.CutFill))

            {

                ExclusionRings Rings = ExclusionRings.FromFeatures(Project.Features);

                foreach (GridBinData Bin in Project.DesignGrid.Bins)

                {

                    if (!Bin.Valid)

                        continue;



                    double ProposedM = Rings.ContainsBin(Project.DesignGrid, Bin) ? Bin.ExistingM : Bin.ProposedM;



                    double Value = View switch

                    {

                        FieldContentView.Proposed => ProposedM,

                        FieldContentView.CutFill => Bin.ExistingM - ProposedM,

                        _ => Bin.ExistingM

                    };



                    if (double.IsNaN(Value))

                        continue;



                    VMin = Math.Min(VMin, Value);

                    VMax = Math.Max(VMax, Value);

                }

            }

            else

            {

                foreach (TopologyPoint Pt in Project.Survey!.UsedInteriorPoints)

                    IncludeElevation(Pt.ExistingElevation, ref VMin, ref VMax);

                foreach (TopologyPoint Pt in Project.Survey.UsedBoundaryPoints)

                    IncludeElevation(Pt.ExistingElevation, ref VMin, ref VMax);

            }



            if (VMin > VMax)

            {

                VMin = 0;

                VMax = 0;

            }

        }



        /// <summary>
        /// Expands a scalar range to include a design with its roads and pads built in.
        /// </summary>
        /// <param name="Finished">Existing and finished heights.</param>
        /// <param name="Rings">Areas where the ground stays as it is.</param>
        /// <param name="View">Proposed or cut/fill.</param>
        /// <param name="VMin">Current minimum, updated in place.</param>
        /// <param name="VMax">Current maximum, updated in place.</param>
        static private void IncludeFinishedGround
            (
            HaulGrid Finished,
            ExclusionRings Rings,
            FieldContentView View,
            ref double VMin,
            ref double VMax
            )
        {
            for (int Row = 0; Row < Finished.Height; Row++)
            {
                for (int Col = 0; Col < Finished.Width; Col++)
                {
                    if (!Finished.Valid[Row, Col])
                        continue;

                    (double X, double Y) = Finished.CellCenterXy(Col, Row);
                    double ExistingM = Finished.Existing[Row, Col];
                    double ProposedM = Rings.Contains(X, Y) ? ExistingM : Finished.Target[Row, Col];
                    IncludeElevation(View == FieldContentView.Proposed ? ProposedM : ExistingM - ProposedM, ref VMin, ref VMax);
                }
            }
        }

        /// <summary>

        /// Expands a scalar range to include one elevation sample when finite.

        /// </summary>

        /// <param name="Value">Elevation sample in metres.</param>

        /// <param name="VMin">Current minimum, updated in place.</param>

        /// <param name="VMax">Current maximum, updated in place.</param>

        static private void IncludeElevation

            (

            double Value,

            ref double VMin,

            ref double VMax

            )

        {

            if (double.IsNaN(Value))

                return;



            // Expand running min/max only for finite elevation samples.
            VMin = Math.Min(VMin, Value);

            VMax = Math.Max(VMax, Value);

        }

    }

}


