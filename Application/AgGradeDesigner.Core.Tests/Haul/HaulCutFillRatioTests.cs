using System.Text.RegularExpressions;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Tests.Import;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.ViewModels;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Verifies that the haul settings take their cut-to-fill ratio from the design.
    /// </summary>
    public sealed class HaulCutFillRatioTests
    {
        /// <summary>
        /// The ratio of an imported design is its cut divided by its fill, within what soil can do.
        /// </summary>
        /// <param name="CutCy">Cut of the design.</param>
        /// <param name="FillCy">Fill of the design.</param>
        /// <param name="Expected">Ratio for the haul.</param>
        /// <param name="HasNote">Whether the user is told that the ratio is not the one of the design.</param>
        [Theory]
        [InlineData(1482.0, 1284.0, 1482.0 / 1284.0, false)]
        [InlineData(1400.0, 1000.0, 1.4, false)]
        [InlineData(998.0, 1000.0, 1.0, false)]
        [InlineData(800.0, 1000.0, 1.0, true)]
        [InlineData(0.0, 1000.0, 1.0, true)]
        [InlineData(3000.0, 1000.0, 1.2, true)]
        [InlineData(1000.0, 0.0, 1.2, true)]
        [InlineData(0.0, 0.0, 1.2, true)]
        public void Ratio_ComesFromTheTotals
            (
            double CutCy,
            double FillCy,
            double Expected,
            bool HasNote
            )
        {
            (double Ratio, string? Note) = DesignPlaneFitter.InferCutFillRatio(new DesignGrid { TotalCutCy = CutCy, TotalFillCy = FillCy });

            Assert.Equal(Expected, Ratio, 9);
            Assert.Equal(HasNote, Note != null);
        }

        /// <summary>
        /// The ratio of an imported file reaches the haul engine.
        /// </summary>
        [Fact]
        public void ImportedRatio_ReachesTheEngine
            (
            )
        {
            string FilePath = Path.Combine(TestDataPaths.TestDataDirectory, "Shop Test Area C.agd");
            AgdImportResult Import = AgdService.Import(FilePath);
            ProjectDocument Project = new ProjectDocument
            {
                Survey = Import.Survey,
                DesignParameters = Import.Parameters,
                DesignGrid = Import.Grid
            };

            Project.CopyCutFillRatioToHaul();

            Assert.Equal(Import.Grid.TotalCutCy / Import.Grid.TotalFillCy, Project.HaulSettings.CutFillRatio, 9);
            Assert.InRange(Project.HaulSettings.CutFillRatio, 1.16, 1.18);
            Assert.Null(Import.CutFillRatioNote);
            Assert.Equal(Project.HaulSettings.CutFillRatio, HaulOptionsBuilder.Build(Project, Project.HaulSettings, "field.agd").CutFillRatio, 9);
        }

        /// <summary>
        /// The ratio can be changed in the haul dialog. That does not change the design. A box that is not touched keeps the exact ratio.
        /// </summary>
        [Fact]
        public void Dialog_ChangesTheRatioOfTheHaulOnly
            (
            )
        {
            ProjectDocument Project = ImportHandoffProjectFactory.CreateDesignAgdProject();
            double DesignRatio = Project.DesignParameters!.CutFillRatio;
            Project.HaulSettings.CutFillRatio = 1482.0 / 1284.0;
            HaulDialogViewModel Dialog = new HaulDialogViewModel(Project.HaulSettings, DisplayUnitSystem.Imperial);

            Assert.Equal("1.154", Dialog.Row("CutFillRatio").Text);
            Assert.Null(Dialog.TryCommit());
            Assert.Equal(1482.0 / 1284.0, Dialog.ToHaulSettings().CutFillRatio);

            Dialog.Row("CutFillRatio").Text = "1.3";
            Assert.Null(Dialog.TryCommit());
            Project.HaulSettings.CopyFrom(Dialog.ToHaulSettings());
            Assert.Equal(1.3, HaulOptionsBuilder.Build(Project, Project.HaulSettings, "field.agd").CutFillRatio);
            Assert.Equal(DesignRatio, Project.DesignParameters.CutFillRatio);

            Dialog.Row("CutFillRatio").Text = "0";
            Assert.Equal("Cut to fill ratio must be more than zero.", Dialog.TryCommit());
        }

        /// <summary>
        /// A project keeps the ratio of its haul. One saved before the haul had a ratio takes the one of its design.
        /// </summary>
        [Fact]
        public void SavedProject_KeepsTheRatio
            (
            )
        {
            string ProjectPath = TempFile.Path(".agproject");
            try
            {
                ProjectDocument Project = ImportHandoffProjectFactory.CreateDesignAgdProject();
                Project.DesignParameters!.CutFillRatio = 1.35;
                Project.HaulSettings.CutFillRatio = 1.25;
                AgDesignSerializer.Save(Project, ProjectPath);
                Assert.Equal(1.25, AgDesignSerializer.Load(ProjectPath).HaulSettings.CutFillRatio);

                string Xml = AgProjectArchive.Read(ProjectPath);
                string Older = Regex.Replace(Xml, "(<Haul [^>]*?) cutFillRatio=\"[^\"]*\"", "$1");
                Assert.NotEqual(Xml, Older);
                AgProjectArchive.Write(ProjectPath, Older);
                Assert.Equal(1.35, AgDesignSerializer.Load(ProjectPath).HaulSettings.CutFillRatio);
            }
            finally
            {
                TempFile.DeleteIfExists(ProjectPath);
            }
        }
    }
}
