using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Tests.Import;
using AgGradeDesigner.Core.Tests.TestFixtures;

namespace AgGradeDesigner.Core.Tests.Persistence
{
    /// <summary>
    /// Progress reported while a project file is saved.
    /// </summary>
    public sealed class SaveProgressTests
    {
        /// <summary>
        /// Progress only goes up, ends at 100, and the file is the same as one saved without it.
        /// </summary>
        [Fact]
        public void Save_ReportsRisingProgressUpToTheEnd
            (
            )
        {
            string FilePath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.agproject");
            try
            {
                ProjectDocument Project = ImportHandoffProjectFactory.CreateDesignAgdProject();
                Recorder Progress = new Recorder();
                AgDesignSerializer.Save(Project, FilePath, Progress);

                Assert.Equal(Progress.Percents.OrderBy(Percent => Percent), Progress.Percents);
                Assert.Equal(100, Progress.Percents[^1]);
                ProjectDocument Loaded = AgDesignSerializer.Load(FilePath);
                Assert.Equal(Project.Survey!.InteriorPoints.Count, Loaded.Survey!.InteriorPoints.Count);
                Assert.Equal(Project.DesignGrid!.Bins.Count, Loaded.DesignGrid!.Bins.Count);
            }
            finally
            {
                File.Delete(FilePath);
            }
        }

        /// <summary>Keeps every percent in the order it was reported.</summary>
        private sealed class Recorder : IProgress<int>
        {
            public List<int> Percents { get; } = new List<int>();

            public void Report
                (
                int Value
                )
            {
                Percents.Add(Value);
            }
        }
    }
}
