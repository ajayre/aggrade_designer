using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Asks the haul engine which ground the scraper can work, before there is a design to haul.
    /// </summary>
    public static class HaulReach
    {
        /// <summary>
        /// Prepares the question for a project. Its obstructions, roads, wells and machine are read now, so the answer
        /// can be worked out on a background thread.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <returns>Tells for each place, in project metres, whether the scraper can work it.</returns>
        static public Func<IReadOnlyList<(double X, double Y)>, bool[]> For
            (
            ProjectDocument Project
            )
        {
            HaulBuilder.HaulBuilderOptions Options = HaulOptionsBuilder.BuildField(Project, Project.HaulSettings);
            return Places => new HaulBuilder.HaulBuilderEngine().FindReach(Options, Places);
        }
    }
}
