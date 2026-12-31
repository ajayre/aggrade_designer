using AgGradeDesigner.Core.Export;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.ViewModels;

using Microsoft.Data.Sqlite;

using Xunit.Abstractions;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Planning a haul around a center pivot.
    /// </summary>
    public sealed class HaulPivotTests
    {
        private const double PIVOT_EAST = 704105.1;
        private const double PIVOT_NORTH = 4035948.8;

        /// <summary>The engine measures to the edge on its own grid of the survey points, so it can differ this much, in metres.</summary>
        private const double FIT_TOLERANCE_M = 2.0;

        private readonly ITestOutputHelper _Output;

        /// <summary>
        /// Creates the tests.
        /// </summary>
        /// <param name="Output">Test output.</param>
        public HaulPivotTests
            (
            ITestOutputHelper Output
            )
        {
            _Output = Output;
        }

        [Fact]
        public void AreaC_StaysClearOfTheArm_AndSurvivesSavingAndExport
            (
            )
        {
            ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
            UTM.ToLatLon(15, true, PIVOT_EAST, PIVOT_NORTH, out double Latitude, out double Longitude);
            HaulSettings Settings = Project.HaulSettings;
            Settings.Pivot = true;
            // Without the pivot the hauls would go straight through it, so nothing is planned.
            Assert.Equal(HaulSettings.NO_PIVOT_PROBLEM, Assert.Throws<InvalidOperationException>(() => HaulEngineService.Generate(Project, Settings)).Message);
            PivotFeature Feature = new PivotFeature { Latitude = Latitude, Longitude = Longitude, AngleDeg = 45.0 };
            Project.Features.Pivot = Feature;
            Project.FitPivot();
            HaulData Data = HaulEngineService.Generate(Project, Settings);
            _Output.WriteLine(Data.Payload.Messages[0]);
            HaulPivotDto Pivot = Data.Payload.Pivot!;
            Assert.Equal(Latitude, Pivot.Latitude, 7);
            Assert.Equal(Longitude, Pivot.Longitude, 7);
            Assert.InRange(Pivot.Stops.Count, 1, 3);

            // The circle on the map is as big as the one the engine works with.
            _Output.WriteLine($"arm {Feature.ArmLengthM:F1} m on the map, {Pivot.ArmM:F1} m in the plan");
            Assert.InRange(Feature.ArmLengthM - Pivot.ArmM, -FIT_TOLERANCE_M, FIT_TOLERANCE_M);
            Assert.True(Pivot.IsPlannedAround(Feature));
            foreach (Action<PivotFeature> Change in new Action<PivotFeature>[] { Now => Now.ArmWidthM += 1.0, Now => Now.IsFitted = false, Now => Now.Latitude += 0.0001 })
            {
                PivotFeature Changed = Feature.Clone();
                Change(Changed);
                Assert.False(Pivot.IsPlannedAround(Changed));
            }

            // The plan says where to park the arm, so its angle on the map does not change the plan.
            PivotFeature Turned = Feature.Clone();
            Turned.AngleDeg = 200.0;
            Assert.True(Pivot.IsPlannedAround(Turned));
            Assert.Equal(1, Pivot.Stops[0].FirstHaul);
            Assert.Equal(Data.Payload.OrderedPasses.Count, Pivot.Stops[^1].LastHaul);

            // Every saved waypoint, measured against the arm where it is parked for that haul.
            double KeepM = (7.0 + 25.0 + 7.0) * 0.3048;
            double KeepFromPointM = (10.0 + 7.0) * 0.3048;
            double NearestM = double.MaxValue;
            double NearestPointM = double.MaxValue;
            foreach (HaulGuidancePointDto Point in Data.Payload.GuidancePoints)
            {
                (double Sin, double Cos) = Math.SinCos(Pivot.Stops[Pivot.StopOf(Point.PassNo)].BearingDeg * Math.PI / 180.0);
                double Dx = Point.X - PIVOT_EAST;
                double Dy = Point.Y - PIVOT_NORTH;
                NearestPointM = Math.Min(NearestPointM, Math.Sqrt((Dx * Dx) + (Dy * Dy)));
                double Along = (Dx * Sin) + (Dy * Cos);
                if (Along < 0.0)
                    continue;

                Along = Math.Min(Along, Pivot.ArmM);
                NearestM = Math.Min(NearestM, Math.Sqrt(Math.Pow(Dx - (Along * Sin), 2.0) + Math.Pow(Dy - (Along * Cos), 2.0)));
            }

            _Output.WriteLine($"nearest {NearestM:F2} m of {KeepM:F2} m");
            Assert.True(NearestM > KeepM - 0.75, NearestM.ToString());
            Assert.True(NearestPointM > KeepFromPointM - 0.75, NearestPointM.ToString());

            LandplaneResult Plane = LandplaneService.Simulate(Project, Data, Settings)!;
            Assert.DoesNotContain(Plane.Passes.SelectMany(Pass => Pass.Change.Cells), Cell =>
            {
                (double X, double Y) = Data.Grid.CellCenterXy(Cell % Data.Grid.Width, Cell / Data.Grid.Width);
                return Math.Pow(X - PIVOT_EAST, 2.0) + Math.Pow(Y - PIVOT_NORTH, 2.0) < Math.Pow(3.0, 2.0);
            });

            Project.HaulData = Data;
            string ProjectPath = TempFile.Path(".agproject");
            string ControlPath = TempFile.Write(AgControlConstants.FILE_EXTENSION, string.Empty);
            try
            {
                AgDesignSerializer.Save(Project, ProjectPath);
                ProjectDocument Reloaded = AgDesignSerializer.Load(ProjectPath);
                Assert.True(Reloaded.HaulSettings.Pivot);
                HaulPivotDto Again = Reloaded.HaulData!.Payload.Pivot!;
                Assert.Equal(Pivot.ArmM, Again.ArmM);
                Assert.Equal(Pivot.Stops.Select(Stop => (Stop.FirstHaul, Stop.LastHaul, Stop.BearingDeg, Stop.TurnDeg)), Again.Stops.Select(Stop => (Stop.FirstHaul, Stop.LastHaul, Stop.BearingDeg, Stop.TurnDeg)));

                AgControlExporter.Export(ControlPath, Project);
                using SqliteConnection Connection = new SqliteConnection($"Data Source={ControlPath};Mode=ReadOnly;Pooling=False");
                Connection.Open();
                long Count(string Sql)
                {
                    using SqliteCommand Command = Connection.CreateCommand();
                    Command.CommandText = Sql;
                    return Convert.ToInt64(Command.ExecuteScalar());
                }

                Assert.Equal(1, Count("SELECT COUNT(*) FROM PivotConfig"));
                Assert.Equal(Pivot.Stops.Count, Count("SELECT COUNT(*) FROM PivotMoves"));
                Assert.Equal(Data.Payload.OrderedPasses.Count, Count("SELECT COUNT(*) FROM PivotPassBearings"));
                Assert.Equal(0, Count("SELECT COUNT(*) FROM PivotMoves WHERE MoveDeg < 0"));
            }
            finally
            {
                TempFile.DeleteIfExists(ProjectPath);
                TempFile.DeleteIfExists(ControlPath);
            }
        }

        [Fact]
        public void PivotOutsideTheField_IsRefused
            (
            )
        {
            ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
            Project.Features.Pivot = new PivotFeature { Latitude = 36.0, Longitude = -90.7 };
            HaulSettings Settings = new HaulSettings { Pivot = true };
            Exception Problem = Assert.ThrowsAny<Exception>(() => HaulEngineService.Generate(Project, Settings));
            Assert.Equal("The pivot point is outside the field.", Problem.Message);
        }

        [Fact]
        public void Dialog_OnlySwitchesThePivotOnAndSetsTheClearance
            (
            )
        {
            HaulDialogViewModel Without = new HaulDialogViewModel(new HaulSettings(), DisplayUnitSystem.Metric);
            Without.Row("Pivot").IsOn = true;
            Assert.Equal(HaulSettings.NO_PIVOT_PROBLEM, Without.TryCommit());

            HaulDialogViewModel Dialog = new HaulDialogViewModel(new HaulSettings(), DisplayUnitSystem.Metric, HasPivot: true);
            Assert.Equal(new[] { "Pivot", "PivotClearanceFt" }, Dialog.Groups.Single(Group => Group.Title == "Pivot").Rows.Select(Row => Row.CatalogueName));
            Assert.True(Dialog.Row("Pivot").IsSwitch);
            Dialog.Row("Pivot").IsOn = true;
            Dialog.Row("PivotClearanceFt").Text = "3.048";
            Assert.Null(Dialog.TryCommit());
            HaulSettings Settings = Dialog.ToHaulSettings();
            Assert.True(Settings.Pivot);
            Assert.Equal(10.0, Settings.PivotClearanceFt, 6);
        }

        [Theory]
        [InlineData(0.0, "0° N")]
        [InlineData(359.7, "0° N")]
        [InlineData(280.0, "280° W")]
        [InlineData(140.0, "140° SE")]
        public void Bearing_IsShownWithACompassPoint
            (
            double BearingDeg,
            string Shown
            )
        {
            Assert.Equal(Shown, HaulPlanStatistics.FormatBearing(BearingDeg));
        }
    }
}
