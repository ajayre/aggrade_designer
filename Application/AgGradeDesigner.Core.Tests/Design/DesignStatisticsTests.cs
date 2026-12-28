using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Export.CutSheet;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Units;

namespace AgGradeDesigner.Core.Tests.Design
{
    /// <summary>
    /// Verifies the design statistics panel.
    /// </summary>
    public sealed class DesignStatisticsTests
    {
        /// <summary>
        /// The panel and the cut sheet give the same totals, also for a file with widely spaced heights.
        /// </summary>
        /// <param name="FileName">Design in the test data.</param>
        [Theory]
        [InlineData("Shop Test Area C.agd")]
        [InlineData("From Pat/ch38.agd")]
        public void Totals_MatchTheCutSheet
            (
            string FileName
            )
        {
            ProjectDocument Project = Import(FileName);

            DesignStatistics Totals = DesignStatistics.Build(Project)!;
            CutSheetSummary Sheet = CutSheetSummary.Build(Project, new CutSheetUnits(DisplayUnitSystem.Imperial));

            Assert.True(Totals.AreaM2 > 0.0 && Totals.CutM3 > 0.0);
            Assert.Equal(Sheet.AreaM2, Totals.AreaM2, 0.01);
            Assert.Equal(Sheet.CutM3, Totals.CutM3, 0.01);
            Assert.Equal(Sheet.FillM3, Totals.FillM3, 0.01);
            Assert.Equal(Sheet.MaxCutM, Totals.MaxCutM, 9);
            Assert.Equal(Sheet.MaxFillM, Totals.MaxFillM, 9);
            Assert.Equal(Sheet.IsPlane, Totals.IsPlane);
        }

        /// <summary>
        /// A small design with known totals: 20 bins, half cut 0.2 m and half filled 0.1 m.
        /// </summary>
        [Fact]
        public void Rows_ShowKnownTotals
            (
            )
        {
            DesignGrid Grid = new DesignGrid { Width = 10, Height = 2, BinSizeM = 10.0, UtmZone = 15, UtmNorth = true, OriginEastingM = 700000.0, OriginNorthingM = 3900000.0, PlaneC = 30.0 };
            for (int Index = 0; Index < 20; Index++)
                Grid.Bins.Add(new GridBinData { X = Index % 10, Y = Index / 10, ExistingM = Index < 10 ? 30.2 : 29.9, ProposedM = 30.0, Valid = true });
            ProjectDocument Project = new ProjectDocument
            {
                DesignGrid = Grid,
                DesignParameters = new DesignParameters { MainSlopePercent = 0.1, MainSlopeDirectionDeg = 180.0, CrossSlopePercent = -0.05, ExportFromFieldCy = 100.0 }
            };

            Dictionary<string, string> Metric = DesignStatistics.Build(Project)!.ToRows(DisplayUnitSystem.Metric).ToDictionary(Row => Row.Name, Row => Row.Value);
            Assert.Equal("0.20 ha", Metric["Field area"]);
            Assert.Equal("200.0 m³", Metric["Total cut"]);
            Assert.Equal("100.0 m³", Metric["Total fill"]);
            Assert.Equal("2.00", Metric["Cut to fill"]);
            Assert.Equal("1,000 m³", Metric["Cut per hectare"]);
            Assert.Equal("0.20 m", Metric["Deepest cut"]);
            Assert.Equal("0.10 m", Metric["Highest fill"]);
            Assert.Equal("0.10% to 180° S", Metric["Main slope"]);
            Assert.Equal("0.05% to 270° W", Metric["Cross slope"]);
            Assert.False(Metric.ContainsKey("Import to field"));

            Dictionary<string, string> Imperial = DesignStatistics.Build(Project)!.ToRows(DisplayUnitSystem.Imperial).ToDictionary(Row => Row.Name, Row => Row.Value);
            Assert.Equal("0.49 acres", Imperial["Field area"]);
            Assert.Equal("261.6 CY", Imperial["Total cut"]);
            Assert.Equal("0.66 ft", Imperial["Deepest cut"]);
            Assert.Equal("100.0 CY", Imperial["Export from field"]);

            Project.DesignParameters.UseExistingTopology = true;
            Assert.DoesNotContain(DesignStatistics.Build(Project)!.ToRows(DisplayUnitSystem.Imperial), Row => Row.Name.Contains("slope"));
        }

        /// <summary>
        /// There is nothing to show without a design.
        /// </summary>
        [Fact]
        public void NoDesign_HasNoStatistics
            (
            )
        {
            Assert.Null(DesignStatistics.Build(new ProjectDocument()));
            Assert.Null(DesignStatistics.Build(new ProjectDocument { DesignGrid = new DesignGrid(), DesignParameters = new DesignParameters() }));
        }

        static private ProjectDocument Import
            (
            string FileName
            )
        {
            AgdImportResult Result = AgdService.Import(Path.Combine(TestDataPaths.TestDataDirectory, FileName));
            return new ProjectDocument { Survey = Result.Survey, DesignParameters = Result.Parameters, DesignGrid = Result.Grid };
        }
    }
}
