namespace AgGradeDesigner.Core.Models
{
    /// <summary>
    /// User-controlled visibility toggles for map and 3D viewer overlays.
    /// </summary>
    public sealed class DisplaySettings
    {
        /// <summary>Minimum topo/cut-fill overlay opacity percentage.</summary>
        public const double OPACITY_PERCENT_MIN = 0.0;

        /// <summary>Maximum topo/cut-fill overlay opacity percentage.</summary>
        public const double OPACITY_PERCENT_MAX = 100.0;

        /// <summary>Opacity below which the surface counts as hidden.</summary>
        private const double OPACITY_HIDDEN_BELOW_PERCENT = 0.5;

        /// <summary>Default vertical exaggeration multiplier for 3D terrain display.</summary>
        public const double DEFAULT_VERTICAL_EXAGGERATION = 1.0;
        /// <summary>Draw survey point markers.</summary>
        public bool SurveyPoints { get; set; } = true;

        /// <summary>Draw elevation contour lines.</summary>
        public bool Contours { get; set; } = true;

        /// <summary>Draw hillshade relief under the colour map.</summary>
        public bool Hillshade { get; set; } = true;

        /// <summary>Draw benchmark markers and labels.</summary>
        public bool Benchmarks { get; set; } = true;

        /// <summary>Draw every saved feature: roads, well pads, exclusions, reference points and field exits.</summary>
        public bool Features { get; set; } = true;

        /// <summary>Draw the ridge line, the slope arrows and the names of the areas.</summary>
        public bool DesignMarks { get; set; } = true;

        /// <summary>Draw haul transport flow arrows over the field viewer.</summary>
        public bool HaulFlow { get; set; }

        /// <summary>Draw the surface water layer decoration over the active field content view.</summary>
        public bool Water { get; set; }

        /// <summary>Draw the proposed surface over the current ground. Only the haul 3D view uses it.</summary>
        public bool DesignOverlay { get; set; }

        /// <summary>Draw the center pivot in the haul 2D view. The other views always show it.</summary>
        public bool Pivot { get; set; } = true;

        /// <summary>Draw the ditches to cut before rain in the haul view.</summary>
        public bool Ditches { get; set; } = true;

        /// <summary>Draw satellite imagery basemap.</summary>
        public bool Satellite { get; set; }

        /// <summary>Vertical exaggeration multiplier for 3D terrain display.</summary>
        public double VerticalExaggeration { get; set; } = DEFAULT_VERTICAL_EXAGGERATION;

        /// <summary>Opacity percentage (0–100) for the active topo or cut/fill colour surface.</summary>
        public double TopoCutFillOpacityPercent { get; set; } = OPACITY_PERCENT_MAX;

        /// <summary>True when the colour surface is faded out completely, which is where its label reads 0%.</summary>
        public bool IsSurfaceHidden => TopoCutFillOpacityPercent < OPACITY_HIDDEN_BELOW_PERCENT;

        /// <summary>How much of what is under the surface shows, from 0 with a solid surface to 1 with a hidden one.</summary>
        public double BelowSurfaceShare => IsSurfaceHidden
            ? 1.0
            : Math.Clamp(1.0 - (TopoCutFillOpacityPercent / OPACITY_PERCENT_MAX), 0.0, 1.0);
    }
}
