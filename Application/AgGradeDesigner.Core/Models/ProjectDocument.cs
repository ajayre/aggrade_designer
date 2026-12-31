using AgGradeDesigner.Core.Ai.SurfaceTools;
using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Haul.Animation;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Water;

namespace AgGradeDesigner.Core.Models
{
    /// <summary>
    /// Root in-memory model for an AgGrade Designer project file (.agproject zip archive).
    /// </summary>
    public sealed class ProjectDocument
    {
        /// <summary>Application display name written into saved project metadata.</summary>
        public const string APPLICATION_NAME = "AgGrade Designer";

        /// <summary>Application version string written into saved project metadata.</summary>
        public const string APPLICATION_VERSION = "1.0.0";

        /// <summary>Project file extension including the leading dot.</summary>
        public const string FILE_EXTENSION = ".agproject";

        /// <summary>Default file name suggested for unsaved projects.</summary>
        public const string DEFAULT_FILE_NAME = "Untitled.agproject";

        /// <summary>Zip entry path containing the project XML payload.</summary>
        public const string ARCHIVE_DATA_ENTRY = "data.xml";

        /// <summary>XML namespace URI for AgDesign project documents.</summary>
        public const string SCHEMA_NAMESPACE = "https://aggrade.com/schemas/agdesign/1.0";

        /// <summary>Supported AgDesign schema version string.</summary>
        public const string SCHEMA_VERSION = "1.0";

        private SurveyModel? _Survey;
        private DesignGrid? _DesignGrid;
        private HaulData? _HaulData;
        private FieldFeatureSet _Features = new FieldFeatureSet();

        /// <summary>Exclusions that are ignored. The survey, the design and the haul plan all leave out the same ones.</summary>
        private ExclusionRings _Ignored = ExclusionRings.None;

        /// <summary>UTC timestamp when the project was first created.</summary>
        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

        /// <summary>UTC timestamp of the last modification.</summary>
        public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;

        /// <summary>Loaded survey points and benchmarks, or null when no survey is present.</summary>
        public SurveyModel? Survey
        {
            get => _Survey;
            set
            {
                _Survey = value;
                _Survey?.SetIgnored(_Ignored);
            }
        }

        /// <summary>Original format of the survey data embedded in or linked from the project.</summary>
        public SurveySourceFormat SurveySourceFormat { get; set; } = SurveySourceFormat.None;

        /// <summary>Design slope and earthwork parameters, or null before a design is computed.</summary>
        public DesignParameters? DesignParameters { get; set; }

        /// <summary>
        /// Settings and ridge in the Design panel that may not be calculated yet, or null when they are those of the design.
        /// </summary>
        public DesignParameters? DesignInputs { get; set; }

        /// <summary>Ridge to show on the map, or null without one. It is the one in the Design panel, calculated or not.</summary>
        public DesignRidge? ShownRidge => ShownDesign?.Ridge;

        /// <summary>Settings in the Design panel, calculated or not, or null when there are none.</summary>
        public DesignParameters? ShownDesign => DesignInputs ?? DesignParameters;

        /// <summary>Computed design grid, or null before a design is computed.</summary>
        public DesignGrid? DesignGrid
        {
            get => _DesignGrid;
            set
            {
                _DesignGrid = value;
                if (_DesignGrid != null && !_DesignGrid.Ignored.Equals(_Ignored))
                    _DesignGrid.MarkIgnored(_Ignored);
            }
        }

        /// <summary>The design with its roads and well pads built in, or null when it was not built. It is not saved.</summary>
        public FinishedGround? FinishedGround { get; set; }

        /// <summary>
        /// Heights to show for the proposed ground when the design has roads or pads, or null to show the design itself.
        /// </summary>
        public HaulGrid? ShownFinishedGround => FinishedGround is FinishedGround Built && Built.IsCurrent(this) ? Built.Grid : null;

        /// <summary>Haul-planning parameters owned by the open project.</summary>
        public HaulSettings HaulSettings { get; set; } = new HaulSettings();

        /// <summary>Haul animation settings, or null when no animation has been set up.</summary>
        public HaulAnimationSettings? HaulAnimation { get; set; }

        /// <summary>Computed haul-planning results, or null before haul is generated.</summary>
        public HaulData? HaulData
        {
            get => _HaulData;
            set
            {
                _HaulData = value;
                _HaulData?.SetIgnored(_Ignored);
            }
        }

        /// <summary>Water settings and persisted existing/proposed water layer caches.</summary>
        public WaterLayerState Water { get; set; } = new WaterLayerState();

        /// <summary>Wells and roads placed on the field.</summary>
        public FieldFeatureSet Features
        {
            get => _Features;
            set
            {
                _Features = value;
                ApplyIgnoredAreas();
            }
        }

        /// <summary>Slice lines for cross sections.</summary>
        public SliceSet Slices { get; set; } = new SliceSet();

        /// <summary>
        /// Landowner and USDA numbers printed on the cut sheet.
        /// </summary>
        public PropertyDetails Property { get; set; } = new PropertyDetails();

        /// <summary>Persisted viewer mode, overlays, and camera settings.</summary>
        public ViewerState ViewerState { get; set; } = new ViewerState();

        /// <summary>Tracks whether existing/proposed GPU mesh geometry needs rebuilding.</summary>
        public TopoGeometryDirtyState TopoGeometryDirty { get; } = new TopoGeometryDirtyState();

        /// <summary>Path to the on-disk project file, or null for unsaved projects.</summary>
        public string? FilePath { get; set; }

        /// <summary>Name of the last imported file, without its extension. It names the project until the project is saved.</summary>
        public string? ImportedName { get; private set; }

        /// <summary>True when in-memory changes have not been saved to disk.</summary>
        public bool IsModified { get; set; }

        /// <summary>True when the project contains at least one survey point.</summary>
        public bool HasSurvey => (Survey != null) &&
            ((Survey.InteriorPoints.Count > 0) || (Survey.BoundaryPoints.Count > 0));

        /// <summary>True when both design parameters and grid are present.</summary>
        public bool HasDesign => (DesignGrid != null) && (DesignParameters != null);

        /// <summary>True when haul data is present and valid for display.</summary>
        public bool HasHaulData => HaulData?.IsValid == true;

        /// <summary>Project name for UI display: the saved file, else the imported file, else "Untitled".</summary>
        public string DisplayName
        {
            get
            {
                // Projects that were never saved or imported show a fixed placeholder instead of an empty title.
                if (string.IsNullOrWhiteSpace(FilePath))
                    return string.IsNullOrWhiteSpace(ImportedName) ? "Untitled" : ImportedName;
                return System.IO.Path.GetFileNameWithoutExtension(FilePath);
            }
        }

        /// <summary>Display name with an asterisk suffix when the project is modified.</summary>
        public string TitleBarName => IsModified ? (DisplayName + "*") : DisplayName;

        /// <summary>File name to suggest when the project is saved.</summary>
        public string SuggestedFileName => DisplayName + FILE_EXTENSION;

        /// <summary>
        /// Names the project after an imported file. A project that is already saved keeps the name of its own file.
        /// </summary>
        /// <param name="ImportPath">Path of the imported file.</param>
        /// <param name="IsAdded">True when the file was added to the data already there. The project then keeps the name it has.</param>
        public void NameAfterImport
            (
            string ImportPath,
            bool IsAdded = false
            )
        {
            if (IsAdded && !string.IsNullOrWhiteSpace(ImportedName))
                return;

            ImportedName = System.IO.Path.GetFileNameWithoutExtension(ImportPath);
        }

        /// <summary>
        /// Leaves the ignored exclusions out of the survey, the design and the haul plan, and puts back the ones that are
        /// no longer ignored. Call it when an exclusion is added, moved, deleted, or its Ignore box is changed.
        /// The design becomes a new grid, so everything worked out from the old one is worked out again.
        /// </summary>
        /// <returns>True when the ground that counts has changed.</returns>
        public bool ApplyIgnoredAreas
            (
            )
        {
            ExclusionRings Now = ExclusionRings.FromFeatures(_Features).Ignored;
            if (Now.Equals(_Ignored))
                return false;

            _Ignored = Now;
            _Survey?.SetIgnored(Now);
            _HaulData?.SetIgnored(Now);
            if (_DesignGrid != null)
                DesignGrid = DesignGridCloner.Clone(_DesignGrid);

            return true;
        }

        /// <summary>
        /// Makes the pivot arm as long as fits in the field again, when that is what the user chose.
        /// Call it when the field edge may have changed.
        /// </summary>
        public void FitPivot
            (
            )
        {
            // Finding the edge can take a moment, so it is only done when there is an arm to fit.
            if (_Features.Pivot is PivotFeature Pivot && Pivot.IsFitted)
                Pivot.Fit(FieldEdgeLine.ForProject(this));
        }

        /// <summary>
        /// Marks the project as modified and updates <see cref="ModifiedUtc"/>.
        /// </summary>
        public void MarkModified
            (
            )
        {
            // Stamp modification time so save dialogs and sync logic see fresh metadata.
            IsModified = true;
            ModifiedUtc = DateTime.UtcNow;
        }

        /// <summary>
        /// Clears the modified flag after a successful save.
        /// </summary>
        public void MarkClean
            (
            )
        {
            // Clear dirty flag after a successful write without altering content.
            IsModified = false;
        }

        /// <summary>
        /// Gives the haul settings the cut-to-fill ratio of the design. Call it when the project gets a new design.
        /// </summary>
        public void CopyCutFillRatioToHaul
            (
            )
        {
            if (DesignParameters != null && DesignParameters.HasRidge && DesignGrid != null)
                HaulSettings.CutFillRatio = new RidgeSurface(DesignParameters).FieldCutFillRatio(DesignGrid);
            else if (DesignParameters != null && DesignParameters.CutFillRatio > 0.0)
                HaulSettings.CutFillRatio = DesignParameters.CutFillRatio;
        }

        /// <summary>
        /// Resets all project content to an empty unsaved state.
        /// </summary>
        public void ResetToEmpty
            (
            )
        {
            // Drop all loaded content and restore default viewer state for a new project.
            Survey = null;
            SurveySourceFormat = SurveySourceFormat.None;
            DesignParameters = null;
            DesignInputs = null;
            DesignGrid = null;
            FinishedGround = null;
            HaulSettings = new HaulSettings();
            HaulAnimation = null;
            HaulData = null;
            Water = new WaterLayerState();
            Features = new FieldFeatureSet();
            Slices = new SliceSet();
            Property = new PropertyDetails();
            FilePath = null;
            ImportedName = null;
            IsModified = false;
            CreatedUtc = DateTime.UtcNow;
            ModifiedUtc = DateTime.UtcNow;
            ViewerState = new ViewerState();
            TopoGeometryDirty.ResetForEmptyProject();
        }
    }
}
