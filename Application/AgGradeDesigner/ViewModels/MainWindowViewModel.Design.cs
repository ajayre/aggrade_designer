using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Diagnostics;
using AgGradeDesigner.Services;

using CommunityToolkit.Mvvm.ComponentModel;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// Design statistics panel of the main window.
    /// </summary>
    public sealed partial class MainWindowViewModel
    {
        /// <summary>Design that the statistics are of, or null when they have to be worked out again.</summary>
        private DesignGrid? _DesignStatisticsGrid;

        /// <summary>Totals of the design, or null while there are none.</summary>
        private DesignStatistics? _DesignStatistics;

        /// <summary>Lines in the design statistics panel.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowDesignStatistics))]
        private IReadOnlyList<DesignStatisticsRow> _DesignStatisticsRows = Array.Empty<DesignStatisticsRow>();

        /// <summary>Whether to show the design statistics panel. The haul view has a panel of its own.</summary>
        public bool ShowDesignStatistics => (IsProposedActive || IsCutFillActive) && DesignStatisticsRows.Count > 0;

        /// <summary>
        /// Works out the statistics when the project has another design than the one shown.
        /// </summary>
        private async Task RefreshDesignStatisticsAsync
            (
            )
        {
            ProjectDocument Project = _Project;
            DesignGrid? Grid = Project.HasDesign ? Project.DesignGrid : null;
            if (Grid != null && ReferenceEquals(Grid, _DesignStatisticsGrid))
                return;

            _DesignStatisticsGrid = Grid;
            _DesignStatistics = null;
            ShowDesignStatisticsRows();
            if (Grid == null)
                return;

            DesignStatistics? Totals = null;
            try
            {
                Totals = await Task.Run(() => DesignStatistics.Build(Project)).ConfigureAwait(true);
            }
            catch (Exception Ex)
            {
                // intent: the panel is only information, so a design it cannot add up must not stop the user
                ImportDiagnosticsLog.WriteException("RefreshDesignStatisticsAsync", Ex);
            }

            // The design can be replaced while this one is added up.
            if (!ReferenceEquals(Grid, _DesignStatisticsGrid))
                return;

            _DesignStatistics = Totals;
            ShowDesignStatisticsRows();
        }

        /// <summary>
        /// Writes the statistics in the units of the user's settings.
        /// </summary>
        private void ShowDesignStatisticsRows
            (
            )
        {
            DesignStatisticsRows = _DesignStatistics?.ToRows(UserSettingsService.Instance.ActiveDisplayUnitsSettings.System)
                ?? Array.Empty<DesignStatisticsRow>();
            Design.ShortageText = _DesignStatistics?.Shortage?.Describe(UserSettingsService.Instance.ActiveDisplayUnitsSettings.System) ?? string.Empty;
        }
    }
}
