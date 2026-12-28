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
