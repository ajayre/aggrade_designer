namespace AgGradeDesigner.Core.Models
{
    /// <summary>
    /// Slope, cut-fill ratio, and earthwork import/export targets for field design.
    /// </summary>
    public sealed class DesignParameters
    {
        /// <summary>Default main slope direction in degrees clockwise from north.</summary>
        public const double DEFAULT_MAIN_SLOPE_DIRECTION_DEG = 0.0;

        /// <summary>Default main slope grade as percent (metres per metre times 100).</summary>
        public const double DEFAULT_MAIN_SLOPE_PERCENT = 0.1;

        /// <summary>Turn from the main slope to the way a positive cross slope falls, in degrees. It falls to the left of the main slope.</summary>
        public const double CROSS_TURN_DEG = -90.0;

        /// <summary>Main slope direction in degrees clockwise from north.</summary>
        public double MainSlopeDirectionDeg { get; set; } = DEFAULT_MAIN_SLOPE_DIRECTION_DEG;

        /// <summary>Main slope grade as percent (metres per metre times 100).</summary>
        public double MainSlopePercent { get; set; } = DEFAULT_MAIN_SLOPE_PERCENT;

        /// <summary>Cross slope grade as percent perpendicular to the main slope.</summary>
        public double CrossSlopePercent { get; set; }

        /// <summary>Target cut volume divided by fill volume.</summary>
        public double CutFillRatio { get; set; } = FieldConstants.CUT_FILL_RATIO;

        /// <summary>Material imported onto the field in cubic yards.</summary>
        public double ImportToFieldCy { get; set; }

        /// <summary>Material exported from the field in cubic yards.</summary>
        public double ExportFromFieldCy { get; set; }

        /// <summary>
        /// When true, proposed surface elevations match the interpolated existing surface.
        /// </summary>
        public bool UseExistingTopology { get; set; }

        /// <summary>
        /// Ridge that splits the field in two, or null without one. With a ridge, the slopes and volumes above are those of area A.
        /// </summary>
        public DesignRidge? Ridge { get; set; }

        /// <summary>Settings of area B on the other side of the ridge, or null without a ridge.</summary>
        public DesignArea? AreaB { get; set; }

        /// <summary>True when a ridge splits the field into area A and area B.</summary>
        public bool HasRidge => (Ridge != null) && (AreaB != null);

        /// <summary>
        /// Collects the settings of area A. Without a ridge it is the whole field.
        /// </summary>
        /// <returns>Settings of area A.</returns>
        public DesignArea ToAreaA
            (
            )
        {
            return new DesignArea(
                MainSlopeDirectionDeg,
                MainSlopePercent,
                CrossSlopePercent,
                CutFillRatio,
                ImportToFieldCy,
                ExportFromFieldCy);
        }

        /// <summary>
        /// Creates a shallow copy of all design parameter values.
        /// </summary>
        /// <returns>New instance with identical scalar settings.</returns>
        public DesignParameters Clone
            (
            )
        {
            // Duplicate scalar settings so UI edits do not mutate the saved project snapshot.
            return new DesignParameters
            {
                MainSlopeDirectionDeg = MainSlopeDirectionDeg,
                MainSlopePercent = MainSlopePercent,
                CrossSlopePercent = CrossSlopePercent,
                CutFillRatio = CutFillRatio,
                ImportToFieldCy = ImportToFieldCy,
                ExportFromFieldCy = ExportFromFieldCy,
                UseExistingTopology = UseExistingTopology,
                Ridge = Ridge,
                AreaB = AreaB
            };
        }
    }
}
