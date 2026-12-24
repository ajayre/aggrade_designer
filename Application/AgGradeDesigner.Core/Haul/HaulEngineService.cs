using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Runs the haul engine for a project.
    /// </summary>
    public static class HaulEngineService
    {
        /// <summary>
        /// Plans the haul.
        /// </summary>
        /// <param name="Project">Project with a survey and a design.</param>
        /// <param name="Settings">Haul settings.</param>
        /// <param name="Progress">Receives the share of the dirt already planned, 0 to 1.</param>
        /// <param name="CancellationToken">Stops the planning.</param>
        /// <returns>The plan. It has no hauls when there was nothing worth hauling.</returns>
        public static HaulData Generate
            (
            ProjectDocument Project,
            HaulSettings Settings,
            IProgress<double>? Progress = null,
            CancellationToken CancellationToken = default
            )
        {
            if (!Project.HasSurvey || !Project.HasDesign || Project.Survey == null || Project.DesignGrid == null)
                throw new InvalidOperationException("Survey and design are required to generate haul data.");

            string TempAgd = Path.Combine(Path.GetTempPath(), $"aggrade-haul-{Guid.NewGuid():N}.agd");
            try
            {
                AgdService.Export(
                    TempAgd,
                    Project.Survey,
                    Project.DesignGrid,
                    Project.DesignParameters ?? new DesignParameters());
                HaulBuilder.HaulBuilderOptions Options = HaulOptionsBuilder.Build(Project, Settings, TempAgd);
                HaulBuilder.HaulBuilderResult Result = new HaulBuilder.HaulBuilderEngine().Run(
                    Options,
                    Progress,
                    CancellationToken);
                return HaulPlanConverter.Convert(Result, Project.DesignGrid);
            }
            finally
            {
                if (File.Exists(TempAgd))
                    File.Delete(TempAgd);
            }
        }
    }
}
