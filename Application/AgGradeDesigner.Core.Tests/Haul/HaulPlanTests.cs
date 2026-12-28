using System.Globalization;
using System.Text.RegularExpressions;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Export;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Tests.Import;
using AgGradeDesigner.Core.Tests.TestFixtures;

using Microsoft.Data.Sqlite;

using Xunit.Abstractions;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Compares what Designer shows, saves and exports with the haul engine's own numbers.
    /// </summary>
    public sealed class HaulPlanTests
    {
        private const double SAME_HEIGHT_M = 0.0005;
        private const double SAME_YARDS = 0.5;

        private readonly ITestOutputHelper _Output;

        /// <summary>
        /// Creates the tests.
        /// </summary>
        /// <param name="Output">Receives the figures.</param>
        public HaulPlanTests
            (
            ITestOutputHelper Output
            )
        {
            _Output = Output;
        }

        /// <summary>
        /// The Shop 2, which is planned without leaving the field.
        /// </summary>
        [Fact]
        public void TheShop2_MatchesTheEngine
            (
            )
        {
            CompareWithEngine(ImportHandoffProjectFactory.CreateTheShop2Project(), new HaulSettings());
        }

        /// <summary>
        /// Area A with two roads at odd angles and a well pad.
        /// </summary>
        [Fact]
        public void AreaAWithRoadsAndPad_MatchesTheEngine
            (
            )
        {
            ProjectDocument Project = OpenAgd("Shop Test Area A.agd");
            AddRoad(Project, 36.447216087278015, -90.724154982134152, 36.446804378084998, -90.725410012569654);
            AddRoad(Project, 36.447151473249932, -90.724920180082464, 36.446849246901245, -90.724795955731139);
            Project.Features.AddWell(36.446785025870263, -90.724797781442405, 27.432);
            HaulBuilder.HaulBuilderResult Result = CompareWithEngine(Project, new HaulSettings { LeaveFieldFt = 100.0 });
            Assert.Equal(3, Result.RoadsAndPads.Count);
        }

        /// <summary>
        /// A survey with points 10 feet apart, where the engine fills in the ground between them.
        /// </summary>
        [Fact]
        public void CoarseSurvey_MatchesTheEngine
            (
            )
        {
            ProjectDocument Project = ImportHandoffProjectFactory.CreateFakeField01Project();
            // The import fills the ground between the points, so keep one bin in five each way, which is 10 feet.
            Project.DesignGrid!.Bins.RemoveAll(Bin => Bin.X % 5 != 0 || Bin.Y % 5 != 0);
            // The file only has cuts. Give it a cut on one side and a fill on the other.
            foreach (GridBinData Bin in Project.DesignGrid!.Bins)
                Bin.ProposedM = Bin.ExistingM + (Bin.X < Project.DesignGrid.Width / 2 ? 0.05 : -0.07);
            HaulBuilder.HaulBuilderResult Result = CompareWithEngine(Project, new HaulSettings { LeaveFieldFt = 100.0 });
            Assert.True(Result.Surface.Count > Project.DesignGrid.Bins.Count);
            Assert.True(Result.HaulCount > 0);
        }

        /// <summary>
        /// A project from the old haul engine opens. Its plan is dropped, and settings that are gone are ignored.
        /// </summary>
        [Fact]
        public void OldProject_OpensWithoutItsPlan
            (
            )
        {
            string ProjectPath = TempFile.Path(".agproject");
            try
            {
                ProjectDocument Project = ImportHandoffProjectFactory.CreateDesignAgdProject();
                Project.HaulSettings.ScraperCapacityLcy = 18.0;
                AgDesignSerializer.Save(Project, ProjectPath);
                string Xml = AgProjectArchive.Read(ProjectPath);
                Xml = Regex.Replace(Xml, " (stopBcyPerAcre|smallestLoadPct|maxStepMm|leaveFieldFt)=\"[^\"]*\"", string.Empty);
                Xml = Regex.Replace(
                    Xml,
                    "(<Haul [^>]*?) ?/>",
                    "$1 planProfile=\"Finish\" gridSizeFt=\"8.5\" maxDrawbarHp=\"176\" allowLeaveField=\"true\">"
                    + "<Optimization stopHaulingBcyPerAcre=\"0\"/><Ponding optimize=\"true\"/>"
                    + "<Payload>{\"version\":1,\"orderedPasses\":[{\"cutCells\":[{\"x\":1,\"y\":1,\"depth\":0.06}],\"stage\":0,\"loadBcy\":5}],\"driveOrder\":[0]}</Payload></Haul>");
                Assert.Contains("driveOrder", Xml, StringComparison.Ordinal);
                AgProjectArchive.Write(ProjectPath, Xml);

                ProjectDocument Reloaded = AgDesignSerializer.Load(ProjectPath);

                Assert.False(Reloaded.HasHaulData);
                Assert.Equal(18.0, Reloaded.HaulSettings.ScraperCapacityLcy);
                Assert.Equal(20.0, Reloaded.HaulSettings.StopBcyPerAcre);
                Assert.Equal(25.0, Reloaded.HaulSettings.SmallestLoadPct);
                Assert.Equal(304.8, Reloaded.HaulSettings.MaxStepMm);
                Assert.Equal(0.0, Reloaded.HaulSettings.LeaveFieldFt);
            }
            finally
            {
                TempFile.DeleteIfExists(ProjectPath);
            }
        }

        /// <summary>
        /// Every haul setting survives a project file and the user's settings file.
        /// </summary>
        [Fact]
        public void Settings_SurviveSaving
            (
            )
        {
            string ProjectPath = TempFile.Path(".agproject");
            string UserPath = TempFile.Path(".json");
            try
            {
                HaulSettings Changed = new HaulSettings();
                double Value = 1.5;
                foreach (System.Reflection.PropertyInfo Property in typeof(HaulSettings).GetProperties())
                    Property.SetValue(Changed, Property.PropertyType == typeof(bool) ? true : Value++);
                ProjectDocument Project = ImportHandoffProjectFactory.CreateDesignAgdProject();
                Project.HaulSettings.CopyFrom(Changed);
                AgDesignSerializer.Save(Project, ProjectPath);
                UserSettingsStore Store = new UserSettingsStore(UserPath);
                Store.SaveHaulSettings(Changed);
                HaulSettings FromProject = AgDesignSerializer.Load(ProjectPath).HaulSettings;
                HaulSettings FromUser = Store.LoadHaulSettings();
                foreach (System.Reflection.PropertyInfo Property in typeof(HaulSettings).GetProperties())
                {
                    Assert.Equal(Property.GetValue(Changed), Property.GetValue(FromProject));
                    Assert.Equal(Property.GetValue(Changed), Property.GetValue(FromUser));
                }
            }
            finally
            {
                TempFile.DeleteIfExists(ProjectPath);
                TempFile.DeleteIfExists(UserPath);
            }
        }

        /// <summary>
        /// Plans a project both ways and compares every output.
        /// </summary>
        /// <param name="Project">Project to plan.</param>
        /// <param name="Settings">Haul settings.</param>
        /// <returns>Engine result.</returns>
        private HaulBuilder.HaulBuilderResult CompareWithEngine
            (
            ProjectDocument Project,
            HaulSettings Settings
            )
        {
            string AgdPath = TempFile.Path(".agd");
            HaulBuilder.HaulBuilderResult Result;
            try
            {
                AgdService.Export(AgdPath, Project.Survey!, Project.DesignGrid!, Project.DesignParameters!);
                Result = new HaulBuilder.HaulBuilderEngine().Run(HaulOptionsBuilder.Build(Project, Settings, AgdPath));
            }
            finally
            {
                TempFile.DeleteIfExists(AgdPath);
            }

            HaulData Data = HaulPlanConverter.Convert(Result, Project.DesignGrid!);
            Project.HaulData = Data;
            Project.HaulSettings.CopyFrom(Settings);
            _Output.WriteLine(Result.Summary());
            Assert.True(Result.Check.Good);
            Assert.Equal(Result.HaulCount, Data.RouteStepCount);
            Assert.Equal(Result.ScheduledHours * 3600.0, Data.Payload.GuidanceTime!.TotalSeconds, 0.01 * Result.HaulCount);
            Assert.Equal(Result.DieselCost, Data.Payload.DieselCost!.Value, 6);

            CompareEveryStep(Result, Data);
            HaulGrid Finished = HaulSurfaceBuilder.ResolveLeveledGrid(Data, Project, Data.RouteStepCount - 1);
            CompareFinishedGround(Result, Finished);
            CompareSurfaceExports(Project, Finished);
            CompareAgControl(Project, Result);
            CompareSaved(Data, Finished);
            return Result;
        }

        /// <summary>
        /// The dirt gone from the ground after any number of hauls equals the loads carried.
        /// </summary>
        /// <param name="Result">Engine result.</param>
        /// <param name="Data">Converted plan.</param>
        private static void CompareEveryStep
            (
            HaulBuilder.HaulBuilderResult Result,
            HaulData Data
            )
        {
            double PointAreaM2 = Result.Acres * HaulBuilder.Constants.M2_PER_ACRE / Result.Surface.Count;
            for (int Haul = 0; Haul < Data.RouteStepCount; Haul++)
            {
                HaulPassDto Pass = Data.Payload.OrderedPasses[Haul];
                double CutBcy = -Pass.ChangeM.Where(Change => Change < 0.0f).Sum(Change => (double)Change) * PointAreaM2 * HaulBuilder.Constants.M3_TO_CY;
                Assert.Equal(Result.Loads[Haul], CutBcy, 0.05);
                IReadOnlyList<HaulGuidancePointDto> Route = Data.GuidanceAtStep(Haul);
                Assert.Contains(Route, Point => Point.Action == "CUT" && Point.Blade == "DOWN" && Point.DepthMm > 0.0);
                Assert.Contains(Route, Point => Point.Action == "FILL" && Point.Blade == "DOWN" && Point.DepthMm > 0.0);
                Assert.All(Route, Point => Assert.InRange(Point.DepthMm, 0.0, Result.Options.MaxDepthMm + 0.1));
            }
        }

        /// <summary>
        /// The ground at the last slider step is the engine's finished ground.
        /// </summary>
        /// <param name="Result">Engine result.</param>
        /// <param name="Finished">Ground at the last step.</param>
        private void CompareFinishedGround
            (
            HaulBuilder.HaulBuilderResult Result,
            HaulGrid Finished
            )
        {
            double WorstM = 0.0;
            int Within = 0;
            foreach (HaulBuilder.SurfacePoint Point in Result.Surface)
            {
                // A design bin sits up to half a cell from its survey point, so take the best of the cells around it.
                int Col = (int)Math.Floor((Point.X - Finished.MinX) / Finished.GridSizeM);
                int Row = (int)Math.Floor((Point.Y - Finished.MinY) / Finished.GridSizeM);
                double Best = double.MaxValue;
                for (int R = Math.Max(0, Row - 1); R <= Math.Min(Finished.Height - 1, Row + 1); R++)
                {
                    for (int C = Math.Max(0, Col - 1); C <= Math.Min(Finished.Width - 1, Col + 1); C++)
                    {
                        if (Finished.Valid[R, C])
                            Best = Math.Min(Best, Math.Abs(Finished.Existing[R, C] - Finished.Target[R, C] - Point.EndM));
                    }
                }

                WorstM = Math.Max(WorstM, Best);
            }

            int Cells = 0;
            for (int Row = 0; Row < Finished.Height; Row++)
            {
                for (int Col = 0; Col < Finished.Width; Col++)
                {
                    if (!Finished.Valid[Row, Col])
                        continue;
                    Cells++;
                    if (Math.Abs(Finished.Existing[Row, Col] - Finished.Target[Row, Col]) * 1000.0 <= Result.Options.ToleranceMm + 0.02)
                        Within++;
                }
            }

            _Output.WriteLine($"Grid {Finished.Width}x{Finished.Height} at {Finished.GridSizeM:F4} m, worst height off by {WorstM * 1000.0:F3} mm, {100.0 * Within / Cells:F1}% within tolerance");
            Assert.True(WorstM < SAME_HEIGHT_M);
            Assert.Equal(Result.Surface.Count, Cells);
            Assert.Equal(Result.FinishedShare, Within / (double)Cells, 0.003);
        }

        /// <summary>
        /// The OBJ and GeoTIFF files hold the ground on screen.
        /// </summary>
        /// <param name="Project">Project with the plan.</param>
        /// <param name="Finished">Ground at the last step.</param>
        private void CompareSurfaceExports
            (
            ProjectDocument Project,
            HaulGrid Finished
            )
        {
            string TiffPath = TempFile.Path(".tif");
            string ObjPath = TempFile.Path(".obj");
            try
            {
                int Last = Project.HaulData!.RouteStepCount - 1;
                HaulSurfaceGeoTiffExporter.Export(TiffPath, Project, Last);
                HaulSurfaceObjExporter.Export(ObjPath, Project, Last);
                byte[] Image = File.ReadAllBytes(TiffPath);
                float[] Pixels = new float[Finished.Width * Finished.Height];
                Buffer.BlockCopy(Image, Image.Length - (Pixels.Length * sizeof(float)), Pixels, 0, Pixels.Length * sizeof(float));
                Dictionary<(int Row, int Col), double> Vertices = new Dictionary<(int Row, int Col), double>();
                // The file gives its coordinates from a whole metre near the middle.
                double OriginX = Math.Floor(Finished.MinX + (Finished.Width * Finished.GridSizeM / 2.0));
                double OriginY = Math.Floor(Finished.MinY + (Finished.Height * Finished.GridSizeM / 2.0));
                foreach (string Line in File.ReadLines(ObjPath).Where(Line => Line.StartsWith("v ", StringComparison.Ordinal)))
                {
                    double[] Part = Line.Split(' ').Skip(1).Select(Text => double.Parse(Text, CultureInfo.InvariantCulture)).ToArray();
                    int Col = (int)Math.Floor((OriginX + Part[0] - Finished.MinX) / Finished.GridSizeM);
                    int Row = (int)Math.Floor((OriginY - Part[2] - Finished.MinY) / Finished.GridSizeM);
                    Vertices.Add((Row, Col), Part[1]);
                }

                double Lowest = double.MaxValue;
                foreach (double Height in Finished.Existing.Cast<double>().Zip(Finished.Valid.Cast<bool>()).Where(Cell => Cell.Second).Select(Cell => Cell.First))
                    Lowest = Math.Min(Lowest, Height);
                for (int Row = 0; Row < Finished.Height; Row++)
                {
                    for (int Col = 0; Col < Finished.Width; Col++)
                    {
                        float Pixel = Pixels[((Finished.Height - 1 - Row) * Finished.Width) + Col];
                        if (!Finished.Valid[Row, Col])
                        {
                            Assert.Equal(HaulSurfaceGeoTiffExporter.NODATA_VALUE, Pixel);
                            continue;
                        }

                        Assert.Equal(Finished.Existing[Row, Col], Pixel, SAME_HEIGHT_M);
                        // A cell with no neighbours makes no triangle, so the OBJ leaves it out.
                        if (Vertices.TryGetValue((Row, Col), out double Vertex))
                            Assert.Equal(Finished.Existing[Row, Col], Vertex + Math.Floor(Lowest), SAME_HEIGHT_M);
                    }
                }

                _Output.WriteLine($"GeoTIFF {Image.Length / 1024} KB, OBJ {Vertices.Count} vertices, {new FileInfo(ObjPath).Length / 1024} KB");
                Assert.True(Vertices.Count > 0.99 * Finished.Valid.Cast<bool>().Count(Valid => Valid));
            }
            finally
            {
                TempFile.DeleteIfExists(TiffPath);
                TempFile.DeleteIfExists(ObjPath);
            }
        }

        /// <summary>
        /// The AgGrade Control file holds every haul and its route.
        /// </summary>
        /// <param name="Project">Project with the plan.</param>
        /// <param name="Result">Engine result.</param>
        private void CompareAgControl
            (
            ProjectDocument Project,
            HaulBuilder.HaulBuilderResult Result
            )
        {
            string ControlPath = TempFile.Path(".agcontrol");
            try
            {
                AgControlExporter.Export(ControlPath, Project);
                using SqliteConnection Connection = new SqliteConnection(new SqliteConnectionStringBuilder
                {
                    DataSource = ControlPath,
                    Mode = SqliteOpenMode.ReadOnly,
                    Pooling = false
                }.ConnectionString);
                Connection.Open();
                double Query(string Sql)
                {
                    using SqliteCommand Command = Connection.CreateCommand();
                    Command.CommandText = Sql;
                    return Convert.ToDouble(Command.ExecuteScalar(), CultureInfo.InvariantCulture);
                }

                Assert.Equal(Result.HaulCount, Query("SELECT COUNT(*) FROM HaulRoutes"));
                Assert.Equal(Result.HaulCount, Query("SELECT COUNT(DISTINCT HaulPath) FROM HaulPaths"));
                Assert.Equal(Result.Loads.Sum(), Query("SELECT SUM(LoadBcy) FROM HaulRoutes"), SAME_YARDS);
                Assert.Equal(Result.ScheduledHours * 3600.0, Query("SELECT SUM(RouteTimeSeconds) FROM HaulRoutes"), 0.01 * Result.HaulCount);
                Assert.Equal(Project.HaulData!.Payload.GuidancePoints.Count, Query("SELECT COUNT(*) FROM HaulPaths"));
                Assert.Equal(0.0, Query("SELECT COUNT(*) FROM HaulRoutes WHERE BladeDepthMm <= 0"));
                Assert.True(Query("SELECT COUNT(*) FROM HaulArrows") > 0);
                _Output.WriteLine($"AgControl {Query("SELECT COUNT(*) FROM HaulPaths"):F0} waypoints, {Query("SELECT COUNT(*) FROM HaulArrows"):F0} arrows, {new FileInfo(ControlPath).Length / 1048576.0:F1} MB");
            }
            finally
            {
                TempFile.DeleteIfExists(ControlPath);
            }
        }

        /// <summary>
        /// A saved plan reads back the same.
        /// </summary>
        /// <param name="Data">Converted plan.</param>
        /// <param name="Finished">Ground at the last step.</param>
        private void CompareSaved
            (
            HaulData Data,
            HaulGrid Finished
            )
        {
            string Json = HaulDataSerializer.SerializePayload(Data.Payload);
            HaulData Read = HaulDataSerializer.FromPayload(HaulDataSerializer.DeserializePayload(Json))!;
            _Output.WriteLine($"Saved plan {Json.Length / 1048576.0:F1} MB");
            HaulGrid Again = HaulGridLeveling.BuildAfterPasses(Read.Grid, Read.PassesShownAtStep(Read.RouteStepCount - 1));
            for (int Row = 0; Row < Finished.Height; Row++)
            {
                for (int Col = 0; Col < Finished.Width; Col++)
                {
                    if (Finished.Valid[Row, Col])
                        Assert.Equal(Finished.Existing[Row, Col] - Finished.Target[Row, Col], Again.Existing[Row, Col] - Again.Target[Row, Col], 0.00005);
                }
            }

            Assert.Equal(Data.Payload.GuidancePoints.Count, Read.Payload.GuidancePoints.Count);
            for (int Index = 0; Index < Data.Payload.GuidancePoints.Count; Index++)
            {
                HaulGuidancePointDto Before = Data.Payload.GuidancePoints[Index];
                HaulGuidancePointDto After = Read.Payload.GuidancePoints[Index];
                Assert.Equal((Before.Seq, Before.PassNo, Before.Action, Before.Blade), (After.Seq, After.PassNo, After.Action, After.Blade));
                Assert.Equal(Before.X, After.X, 0.001);
                Assert.Equal(Before.Y, After.Y, 0.001);
                Assert.Equal(Before.Lat, After.Lat, 1e-8);
                Assert.Equal(Before.DepthMm, After.DepthMm, 0.06);
                Assert.Equal(Before.HeadingDeg, After.HeadingDeg, 0.006);
            }

            Assert.Equal(Data.Payload.CutFillPairs.Count, Read.Payload.CutFillPairs.Count);
            Assert.NotNull(Read.Payload.CutFillRatio);
            Assert.Equal(Data.Payload.CutFillRatio, Read.Payload.CutFillRatio);
            Assert.Equal(Data.Payload.Finish!.FinishedShare, Read.Payload.Finish!.FinishedShare);
            Assert.NotNull(Read.Payload.Finish.LeftToCutBcy);
            Assert.NotNull(Read.Payload.Finish.LeftToFillBcy);
            Assert.NotNull(Read.Payload.Finish.StopBcyPerAcre);
            Assert.NotEmpty(Read.Payload.Finish.StopReason);
            Assert.Equal(Data.Payload.Finish.LeftToFillBcy!.Value, Read.Payload.Finish.LeftToFillBcy.Value, 0.01);
            Assert.Equal(Data.Payload.Finish.StopReason, Read.Payload.Finish.StopReason);
            Assert.True(HaulFlowFieldResolver.HasFlowArrowData(Read));
        }

        /// <summary>
        /// Opens a test field.
        /// </summary>
        /// <param name="FileName">AGD file name.</param>
        /// <returns>Project with the field.</returns>
        internal static ProjectDocument OpenAgd
            (
            string FileName
            )
        {
            AgdImportResult Import = AgdService.Import(Path.Combine(TestDataPaths.TestDataDirectory, FileName));
            return new ProjectDocument
            {
                Survey = Import.Survey,
                DesignParameters = Import.Parameters,
                DesignGrid = Import.Grid
            };
        }

        /// <summary>
        /// Places a road with a 14 foot bed, one foot high.
        /// </summary>
        /// <param name="Project">Project that receives it.</param>
        /// <param name="FirstLat">Start latitude.</param>
        /// <param name="FirstLon">Start longitude.</param>
        /// <param name="LastLat">End latitude.</param>
        /// <param name="LastLon">End longitude.</param>
        internal static void AddRoad
            (
            ProjectDocument Project,
            double FirstLat,
            double FirstLon,
            double LastLat,
            double LastLon
            )
        {
            Project.Features.AddRoad(
                new[] { new FeatureVertex(FirstLat, FirstLon), new FeatureVertex(LastLat, LastLon) },
                4.2672,
                0.3048,
                3.0);
        }
    }
}
