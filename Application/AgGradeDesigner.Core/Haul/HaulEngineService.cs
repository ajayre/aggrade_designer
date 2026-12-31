using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Runs the haul engine for a project.
    /// </summary>
    public static class HaulEngineService
    {
        /// <summary>Share of the work done when the engine starts, and when it ends.</summary>
        private const double ENGINE_FROM = 0.01;
        private const double ENGINE_TO = 0.96;

        /// <summary>Yards per acre still to cut that no field reaches, so the engine stops before the first haul.</summary>
        private const double STOP_AT_ONCE_BCY_PER_ACRE = 1.0e9;

        /// <summary>Accuracy in millimetres at which all ground counts as finished, so the engine does not haul for the roads either.</summary>
        private const double ALL_FINISHED_MM = 1.0e5;

        /// <summary>
        /// Plans the haul.
        /// </summary>
        /// <param name="Project">Project with a survey and a design.</param>
        /// <param name="Settings">Haul settings.</param>
        /// <param name="Progress">Receives how much is done, 0 to 1, and what is being worked on.</param>
        /// <param name="CancellationToken">Stops the planning.</param>
        /// <returns>The plan. It has no hauls when there was nothing worth hauling.</returns>
        public static HaulData Generate
            (
            ProjectDocument Project,
            HaulSettings Settings,
            IProgress<HaulBuilder.HaulProgress>? Progress = null,
            CancellationToken CancellationToken = default
            )
        {
            if (!Project.HasSurvey || !Project.HasDesign || Project.Survey == null || Project.DesignGrid == null)
                throw new InvalidOperationException("Survey and design are required to generate haul data.");
            // Leaving the pivot out without a word would plan hauls straight through it.
            if (Settings.Pivot && Project.Features.Pivot == null)
                throw new InvalidOperationException(HaulSettings.NO_PIVOT_PROBLEM);

            Progress?.Report(new HaulBuilder.HaulProgress(0.0, "Handing the survey and design to the haul engine"));
            string TempAgd = Path.Combine(Path.GetTempPath(), $"aggrade-haul-{Guid.NewGuid():N}.agd");
            try
            {
                AgdService.Export(
                    TempAgd,
                    Project.Survey,
                    Project.DesignGrid,
                    Project.DesignParameters ?? new DesignParameters());
                HaulBuilder.HaulBuilderOptions Options = HaulOptionsBuilder.Build(Project, Settings, TempAgd);
                CancellationToken.ThrowIfCancellationRequested();
                HaulBuilder.HaulBuilderResult Result = new HaulBuilder.HaulBuilderEngine().Run(
                    Options,
                    Progress == null ? null : new Part(Progress, ENGINE_FROM, ENGINE_TO),
                    CancellationToken);
                CancellationToken.ThrowIfCancellationRequested();
                return HaulPlanConverter.Convert(
                    Result,
                    Project.DesignGrid,
                    Progress == null ? null : new Part(Progress, ENGINE_TO, 1.0));
            }
            finally
            {
                if (File.Exists(TempAgd))
                    File.Delete(TempAgd);
            }
        }

        /// <summary>
        /// Builds the roads and well pads into the design, without planning any hauls. The engine raises them above the
        /// field and lowers the rest of the field to supply the dirt, the same as for a haul plan.
        /// </summary>
        /// <param name="Project">Project with a survey, a design, and roads or wells.</param>
        /// <returns>Existing ground, and the finished ground with the roads and pads.</returns>
        public static HaulGrid BuildGround
            (
            ProjectDocument Project
            )
        {
            if (!Project.HasSurvey || !Project.HasDesign || Project.Survey == null || Project.DesignGrid == null)
                throw new InvalidOperationException("Survey and design are required to build the roads and well pads.");

            string TempAgd = Path.Combine(Path.GetTempPath(), $"aggrade-ground-{Guid.NewGuid():N}.agd");
            try
            {
                AgdService.Export(
                    TempAgd,
                    Project.Survey,
                    Project.DesignGrid,
                    Project.DesignParameters ?? new DesignParameters());
                HaulBuilder.HaulBuilderOptions Options = HaulOptionsBuilder.Build(Project, Project.HaulSettings, TempAgd);
                Options.StopBcyPerAcre = STOP_AT_ONCE_BCY_PER_ACRE;
                Options.ToleranceMm = ALL_FINISHED_MM;
                Options.Pivot = null;
                Options.DebugTracePath = string.Empty;
                return HaulPlanConverter.ToGround(new HaulBuilder.HaulBuilderEngine().Run(Options), Project.DesignGrid);
            }
            finally
            {
                if (File.Exists(TempAgd))
                    File.Delete(TempAgd);
            }
        }

        /// <summary>
        /// Passes progress on as one part of a longer job.
        /// </summary>
        private sealed class Part : IProgress<HaulBuilder.HaulProgress>
        {
            private readonly IProgress<HaulBuilder.HaulProgress> _Whole;
            private readonly double _From;
            private readonly double _To;

            public Part
                (
                IProgress<HaulBuilder.HaulProgress> Whole,
                double From,
                double To
                )
            {
                _Whole = Whole;
                _From = From;
                _To = To;
            }

            public void Report
                (
                HaulBuilder.HaulProgress Value
                )
            {
                _Whole.Report(Value with { Share = _From + ((_To - _From) * Value.Share) });
            }
        }
    }
}
