using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Plans each test field once with the default settings, and shares the plan between tests.
    /// </summary>
    internal static class SharedHaulPlans
    {
        private static readonly Dictionary<int, HaulData> Plans = new Dictionary<int, HaulData>();

        /// <summary>
        /// Returns the default plan of a test project.
        /// </summary>
        /// <param name="Project">Project read from an unchanged test file.</param>
        /// <param name="Settings">Default settings.</param>
        /// <returns>Shared plan. Tests must not change it.</returns>
        public static HaulData Get
            (
            ProjectDocument Project,
            HaulSettings Settings
            )
        {
            int Key = Project.DesignGrid!.Bins.Count;
            lock (Plans)
            {
                if (!Plans.TryGetValue(Key, out HaulData? Plan))
                {
                    Plan = HaulEngineService.Generate(Project, Settings);
                    Plans.Add(Key, Plan);
                }

                return Plan;
            }
        }
    }
}
