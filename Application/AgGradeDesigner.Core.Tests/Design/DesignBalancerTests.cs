using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Tests.Haul;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Units;

using Xunit.Abstractions;

namespace AgGradeDesigner.Core.Tests.Design
{
    /// <summary>
    /// Tests for balancing a design without the dirt the scraper cannot get at.
    /// </summary>
    public sealed class DesignBalancerTests
    {
        private const double RATIO = 1.2;

        private readonly ITestOutputHelper _Output;

        /// <summary>
        /// Creates the tests.
        /// </summary>
        /// <param name="Output">Test output.</param>
        public DesignBalancerTests
            (
            ITestOutputHelper Output
            )
        {
            _Output = Output;
        }

        /// <summary>
        /// The dirt in an obstruction and out of reach is not counted, the slope stays the same, and the haul has enough dirt.
        /// </summary>
        [Fact]
        public void Balance_LeavesOutWhatTheScraperCannotReach
            (
            )
        {
            ProjectDocument Project = Calculated();
            DesignGrid Before = Project.DesignGrid!;
            ObstructionRings Rings = BlockTheCut(Project);
            (double CutM3, double FillM3) = Reachable(Before, HaulReach.For(Project));
            Assert.True(CutM3 / FillM3 < RATIO * 0.97, $"{CutM3 / FillM3}");

            DesignGrid After = DesignBalancer.Balance(Before, Project.DesignParameters!, HaulReach.For(Project));
            (CutM3, FillM3) = Reachable(After, HaulReach.For(Project));
            Assert.Equal(RATIO, CutM3 / FillM3, 4);
            Assert.All(After.Bins.Where(Bin => Bin.Valid && Rings.ContainsBin(After, Bin)), Bin => Assert.True(Bin.IsUnworked));
            double ShiftM = After.PlaneC - Before.PlaneC;
            Assert.True(ShiftM < 0.0);
            for (int Index = 0; Index < After.Bins.Count; Index++)
            {
                if (After.Bins[Index].Valid)
                    Assert.Equal(Before.Bins[Index].ProposedM + ShiftM, After.Bins[Index].ProposedM, 6);
            }

            HaulData Short = HaulEngineService.Generate(Project, Project.HaulSettings);
            Project.DesignGrid = After;
            HaulData Enough = HaulEngineService.Generate(Project, Project.HaulSettings);
            _Output.WriteLine(Short.Payload.Messages[0]);
            _Output.WriteLine(Enough.Payload.Messages[0]);
            Assert.True(Short.Payload.Finish!.ShortBcy > 0.0);
            Assert.StartsWith("Short ", HaulPlanStatistics.FormatShortage(Short.Payload.Finish, DisplayUnitSystem.Imperial));
            Assert.Equal(0.0, Enough.Payload.Finish!.ShortBcy);
            Assert.Empty(HaulPlanStatistics.FormatShortage(Enough.Payload.Finish, DisplayUnitSystem.Imperial));

            HaulPersistedPayload Read = HaulDataSerializer.DeserializePayload(HaulDataSerializer.SerializePayload(Short.Payload))!;
            Assert.Equal(Short.Payload.Finish.ShortBcy, Read.Finish!.ShortBcy, 3);
            Assert.Equal(Short.Payload.Finish.LeftLowMm, Read.Finish.LeftLowMm, 3);

            Dictionary<string, string> Rows = DesignStatistics.Build(Project)!.ToRows(DisplayUnitSystem.Imperial).ToDictionary(Row => Row.Name, Row => Row.Value);
            Assert.Equal("1.20", Rows["Cut to fill"]);
            Assert.Contains("Cut out of reach", Rows.Keys);
        }

        /// <summary>
        /// Imported dirt is counted.
        /// </summary>
        [Fact]
        public void Balance_CountsImport
            (
            )
        {
            ProjectDocument Project = Calculated();
            DesignParameters Design = Project.DesignParameters!.Clone();
            Design.ImportToFieldCy = 1000.0;
            DesignGrid After = DesignBalancer.Balance(Project.DesignGrid!, Design, HaulReach.For(Project));
            (double CutM3, double FillM3) = Reachable(After, HaulReach.For(Project));
            Assert.Equal(1000.0, ((RATIO * FillM3) - CutM3) * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER, 1);
        }

        /// <summary>
        /// Only a design that is still as calculated may be balanced again by itself.
        /// </summary>
        [Fact]
        public void IsAsCalculated_SparesImportedAndEditedDesigns
            (
            )
        {
            ProjectDocument Project = Calculated();
            DesignParameters Design = Project.DesignParameters!;
            Assert.True(DesignBalancer.IsAsCalculated(Project.DesignGrid!, Design));
            DesignGrid Balanced = DesignBalancer.Balance(Project.DesignGrid!, Design, HaulReach.For(Project));
            Assert.True(DesignBalancer.IsAsCalculated(Balanced, Design));

            Balanced.Bins.First(Bin => Bin.Valid).ProposedM += 0.05;
            Assert.False(DesignBalancer.IsAsCalculated(Balanced, Design));

            ProjectDocument Imported = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
            Assert.False(DesignBalancer.IsAsCalculated(Imported.DesignGrid!, Imported.DesignParameters!));
        }

        /// <summary>
        /// The project file remembers which ground was left out.
        /// </summary>
        [Fact]
        public void UnworkedBins_AreSaved
            (
            )
        {
            ProjectDocument Project = Calculated();
            BlockTheCut(Project);
            Project.DesignGrid = DesignBalancer.Balance(Project.DesignGrid!, Project.DesignParameters!, HaulReach.For(Project));
            string Path = TempFile.Path(ProjectDocument.FILE_EXTENSION);
            try
            {
                AgDesignSerializer.Save(Project, Path);
                DesignGrid Read = AgDesignSerializer.Load(Path).DesignGrid!;
                Assert.Equal(Project.DesignGrid.Bins.Select(Bin => Bin.IsUnworked), Read.Bins.Select(Bin => Bin.IsUnworked));
                Assert.Contains(Read.Bins, Bin => Bin.IsUnworked);
            }
            finally
            {
                TempFile.DeleteIfExists(Path);
            }
        }

        /// <summary>
        /// Calculates a level design on a real survey.
        /// </summary>
        /// <returns>Project with the design.</returns>
        static internal ProjectDocument Calculated
            (
            )
        {
            ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
            Project.DesignParameters = new DesignParameters { MainSlopeDirectionDeg = 270.0, MainSlopePercent = 0.1, CutFillRatio = RATIO };
            Project.HaulSettings.CutFillRatio = RATIO;
            (Project.DesignGrid, _) = new FieldCreator().CreateDesign(Project.Survey!, Project.DesignParameters);
            return Project;
        }

        /// <summary>
        /// Puts an obstruction 40 m wide on the deepest cut that is well inside the field.
        /// </summary>
        /// <param name="Project">Project with a design.</param>
        /// <returns>The outline.</returns>
        static internal ObstructionRings BlockTheCut
            (
            ProjectDocument Project
            )
        {
            DesignGrid Grid = Project.DesignGrid!;
            GridBinData Deepest = Grid.Bins
                .Where(Bin => Bin.Valid && Bin.X > Grid.Width * 0.3 && Bin.X < Grid.Width * 0.7 && Bin.Y > Grid.Height * 0.3 && Bin.Y < Grid.Height * 0.7)
                .MaxBy(Bin => Bin.ExistingM - Bin.ProposedM)!;
            double X = Grid.OriginEastingM + (Deepest.X * Grid.BinSizeM);
            double Y = Grid.OriginNorthingM + (Deepest.Y * Grid.BinSizeM);
            Project.Features.AddObstruction(new[] { (-20.0, -20.0), (20.0, -20.0), (20.0, 20.0), (-20.0, 20.0) }.Select(Corner =>
            {
                UTM.ToLatLon(Grid.UtmZone, Grid.UtmNorth, X + Corner.Item1, Y + Corner.Item2, out double Latitude, out double Longitude);
                return new FeatureVertex(Latitude, Longitude);
            }).ToList());
            return ObstructionRings.FromFeatures(Project.Features);
        }

        /// <summary>
        /// Adds up the cut and fill the scraper can reach.
        /// </summary>
        /// <param name="Grid">Design.</param>
        /// <param name="FindReach">Tells where the scraper can work.</param>
        /// <returns>Cubic metres.</returns>
        static private (double CutM3, double FillM3) Reachable
            (
            DesignGrid Grid,
            Func<IReadOnlyList<(double X, double Y)>, bool[]> FindReach
            )
        {
            List<GridBinData> Bins = Grid.Bins.Where(Bin => Bin.Valid).ToList();
            bool[] Reach = FindReach(Bins.Select(Bin => (
                Grid.OriginEastingM + ((Bin.X + 0.5) * Grid.BinSizeM),
                Grid.OriginNorthingM + ((Bin.Y + 0.5) * Grid.BinSizeM))).ToList());
            double[] CutM = Bins.Where((_, Index) => Reach[Index]).Select(Bin => Bin.ExistingM - Bin.ProposedM).ToArray();
            double AreaM2 = Grid.BinSizeM * Grid.BinSizeM;
            return (CutM.Sum(Depth => Math.Max(0.0, Depth)) * AreaM2, CutM.Sum(Depth => Math.Max(0.0, -Depth)) * AreaM2);
        }
    }
}
