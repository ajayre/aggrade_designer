using System.IO.Compression;
using System.Reflection;
using System.Text;

using AgGradeDesigner.Controls;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Tests.Haul;
using AgGradeDesigner.Core.Tests.Integration;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.ViewModels;

using Avalonia;
using Avalonia.Controls;

namespace AgGradeDesigner.Core.Tests.Features
{
    /// <summary>
    /// Checks placing, editing, and saving the center pivot, and moving it out of the haul settings of older projects.
    /// </summary>
    public sealed class PivotFeatureTests
    {
        private const double X0 = 500000.0;
        private const double Y0 = 4500000.0;

        /// <summary>
        /// A fitted arm reaches the nearest edge less half its width, wherever the pivot is moved, and a typed length stays.
        /// </summary>
        [Fact]
        public void Session_FitsTheArm_UntilALengthIsTyped
            (
            )
        {
            FieldFeatureSet Features = new FieldFeatureSet();
            FeatureEditSession Session = new FeatureEditSession();
            Session.BeginAddPivot(Square());
            Assert.False(Session.TryCommit(Features));
            Assert.Null(Features.Pivot);

            Session.BeginAddPivot(Square());
            Session.SetPivotArm(0.0, IsFitted: true, 4.0, 450.0);
            Put(Session, 20.0, 50.0);
            Assert.Equal(18.0, Session.Pivot.ArmLengthM, 0.01);
            // A second click moves the same pivot.
            Put(Session, 50.0, 50.0);
            Assert.Single(Session.EditableVertices);
            Assert.True(Session.TryCommit(Features));
            Assert.Equal((48.0, 4.0, 90.0, true), (Math.Round(Features.Pivot!.ArmLengthM, 2), Features.Pivot.ArmWidthM, Features.Pivot.AngleDeg, Features.Pivot.IsFitted));

            Session.BeginEditPivot(Square(), Features.Pivot);
            Session.SetPivotArm(30.0, IsFitted: false, 5.0, -90.0);
            FeatureVertex To = Place(10.0, 50.0);
            Assert.True(Session.TryMoveEditableVertex(0, To.Latitude, To.Longitude));
            Assert.Equal(48.0, Features.Pivot.ArmLengthM, 0.01);
            Assert.True(Session.TryCommit(Features));
            Assert.Equal((30.0, 5.0, 270.0, false), (Features.Pivot.ArmLengthM, Features.Pivot.ArmWidthM, Features.Pivot.AngleDeg, Features.Pivot.IsFitted));
            Assert.Equal(To.Latitude, Features.Pivot.Latitude);

            Session.BeginEditPivot(Square(), Features.Pivot);
            Session.SetPivotArm(60.0, IsFitted: false, 6.0, 0.0);
            Session.Cancel();
            Assert.Equal(30.0, Features.Pivot.ArmLengthM);
        }

        /// <summary>
        /// The arm points along its compass angle, with its sides as far apart as it is wide.
        /// </summary>
        [Fact]
        public void ArmLine_FollowsTheAngle
            (
            )
        {
            FeatureVertex Middle = Place(50.0, 50.0);
            Assert.Equal((90, 48), Metres(PivotFeature.ArmLine(Middle.Latitude, Middle.Longitude, 40.0, 90.0, 2.0, 10)[^1]));
            Assert.Equal((48, 90), Metres(PivotFeature.ArmLine(Middle.Latitude, Middle.Longitude, 40.0, 0.0, -2.0, 10)[^1]));
            Assert.Equal(new[] { (50, 90), (90, 50), (50, 10), (10, 50) }, PivotFeature.Circle(Middle.Latitude, Middle.Longitude, 40.0, 4).Select(Metres));
        }

        /// <summary>
        /// The project file keeps the pivot with the other features.
        /// </summary>
        [Fact]
        public void Pivot_IsSavedWithTheFeatures
            (
            )
        {
            ProjectDocument Project = new ProjectDocument();
            Project.Features.Pivot = new PivotFeature { Latitude = 36.5, Longitude = -90.5, ArmLengthM = 321.5, IsFitted = false, ArmWidthM = 5.5, AngleDeg = 123.25 };
            Project.HaulSettings.Pivot = true;
            Project.HaulSettings.PivotClearanceFt = 12.0;
            string Path = TempFile.Path(ProjectDocument.FILE_EXTENSION);
            try
            {
                AgDesignSerializer.Save(Project, Path);
                ProjectDocument Loaded = AgDesignSerializer.Load(Path);
                PivotFeature Read = Loaded.Features.Pivot!;
                Assert.Equal((36.5, -90.5, 321.5, false, 5.5, 123.25), (Read.Latitude, Read.Longitude, Read.ArmLengthM, Read.IsFitted, Read.ArmWidthM, Read.AngleDeg));
                Assert.Equal((true, 12.0), (Loaded.HaulSettings.Pivot, Loaded.HaulSettings.PivotClearanceFt));

                // A deleted pivot stays deleted, and the hauls still say that one is missing.
                Loaded.Features.Pivot = null;
                AgDesignSerializer.Save(Loaded, Path);
                Loaded = AgDesignSerializer.Load(Path);
                Assert.Null(Loaded.Features.Pivot);
                Assert.True(Loaded.HaulSettings.Pivot);
            }
            finally
            {
                TempFile.DeleteIfExists(Path);
            }
        }

        /// <summary>
        /// A project saved with the pivot in the haul settings gets it as a feature, unless it was off or had no place.
        /// </summary>
        /// <param name="Old">Pivot attributes of the old file.</param>
        /// <param name="IsOn">True when the hauls still work around it.</param>
        /// <param name="IsFeature">True when it becomes a feature.</param>
        [Theory]
        [InlineData("pivot=\"true\" pivotLatitudeDeg=\"36.5\" pivotLongitudeDeg=\"-90.5\" pivotArmLengthFt=\"1000\" pivotWheelbaseFt=\"20\"", true, true)]
        [InlineData("pivot=\"false\" pivotLatitudeDeg=\"36.5\" pivotLongitudeDeg=\"-90.5\" pivotArmLengthFt=\"0\" pivotWheelbaseFt=\"14\"", false, false)]
        [InlineData("pivot=\"true\" pivotLatitudeDeg=\"0\" pivotLongitudeDeg=\"0\" pivotArmLengthFt=\"0\" pivotWheelbaseFt=\"14\"", false, false)]
        public void OldHaulSetting_BecomesAFeature
            (
            string Old,
            bool IsOn,
            bool IsFeature
            )
        {
            string Path = TempFile.Path(ProjectDocument.FILE_EXTENSION);
            try
            {
                AgDesignSerializer.Save(new ProjectDocument(), Path);
                using (ZipArchive Zip = ZipFile.Open(Path, ZipArchiveMode.Update))
                {
                    ZipArchiveEntry Entry = Zip.GetEntry(ProjectDocument.ARCHIVE_DATA_ENTRY)!;
                    string Xml;
                    using (StreamReader Reader = new StreamReader(Entry.Open()))
                        Xml = Reader.ReadToEnd();
                    Assert.Contains(" pivot=\"false\" pivotClearanceFt", Xml);
                    Entry.Delete();
                    using StreamWriter Writer = new StreamWriter(Zip.CreateEntry(ProjectDocument.ARCHIVE_DATA_ENTRY).Open(), new UTF8Encoding(false));
                    Writer.Write(Xml.Replace(" pivot=\"false\" pivotClearanceFt", " " + Old + " pivotClearanceFt"));
                }

                ProjectDocument Loaded = AgDesignSerializer.Load(Path);
                Assert.Equal(IsOn, Loaded.HaulSettings.Pivot);
                Assert.Equal(IsFeature, Loaded.Features.Pivot != null);
                if (Loaded.Features.Pivot is PivotFeature Pivot)
                    Assert.Equal((36.5, -90.5, 304.8, false, 6.096), (Pivot.Latitude, Pivot.Longitude, Math.Round(Pivot.ArmLengthM, 6), Pivot.IsFitted, Math.Round(Pivot.ArmWidthM, 6)));
            }
            finally
            {
                TempFile.DeleteIfExists(Path);
            }
        }

        /// <summary>
        /// The tab takes typed numbers, keeps what is being typed, and allows only one pivot.
        /// </summary>
        [Fact]
        public async Task Tab_PlacesThePivotFromTypedNumbers
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(() =>
            {
                ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
                UTM.ToLatLon(15, true, 704105.1, 4035948.8, out double Latitude, out double Longitude);
                FeatureEditSession Session = new FeatureEditSession();
                FeaturesPaletteViewModel Tab = new FeaturesPaletteViewModel(
                    () => Project,
                    Session,
                    () => DisplayUnitSystem.Imperial,
                    () => { },
                    () => { },
                    () => { },
                    () => { },
                    () => false);
                Tab.Reload();
                Assert.False(Tab.HasPivot);
                Tab.AddPivotCommand.Execute(null);
                Assert.Equal((true, "14", "0", ""), (Tab.ShowPivotSave, Tab.PivotArmWidthText, Tab.PivotAngleText, Tab.PivotLatitudeText));

                Tab.PivotLatitudeText = Latitude.ToString("F5");
                Assert.False(Session.IsPivotPlaced);
                Tab.PivotLongitudeText = Longitude.ToString("F5");
                Assert.True(Session.IsPivotPlaced);
                // What was typed is left as it is, and the length that fits is filled in.
                Assert.Equal(Latitude.ToString("F5"), Tab.PivotLatitudeText);
                double FittedFt = double.Parse(Tab.PivotArmLengthText);
                Assert.True(FittedFt > 100.0, Tab.PivotArmLengthText);

                Tab.PivotAngleText = "120";
                Tab.PivotArmWidthText = "34";
                Assert.Equal(FittedFt - 10.0, double.Parse(Tab.PivotArmLengthText), 0.11);
                Tab.IsPivotFitted = false;
                Tab.PivotArmLengthText = "250.";
                Assert.Equal("250.", Tab.PivotArmLengthText);
                // A box that is empty for a moment changes nothing.
                Tab.PivotAngleText = "";
                Tab.SaveCommand.Execute(null);

                PivotFeature Saved = Project.Features.Pivot!;
                Assert.Equal((250.0, 34.0, 120.0, false), (Math.Round(Saved.ArmLengthM / 0.3048, 6), Math.Round(Saved.ArmWidthM / 0.3048, 6), Saved.AngleDeg, Saved.IsFitted));
                Assert.Equal("Arm 250 ft long, 34 ft wide, pointing 120° SE", Tab.PivotSizeText);
                Assert.True(Tab.HasPivot);
                Assert.False(Tab.AddPivotCommand.CanExecute(null));

                // Leaving the tab drops the edit.
                Tab.EditPivotCommand.Execute(null);
                Tab.PivotArmLengthText = "300";
                Tab.SelectedTabIndex = 0;
                Assert.False(Session.IsActive);
                Assert.Equal(250.0, Project.Features.Pivot!.ArmLengthM / 0.3048, 6);

                Tab.RemovePivot();
                Assert.False(Tab.HasPivot);
                Assert.True(Tab.AddPivotCommand.CanExecute(null));
                return Task.FromResult(true);
            });
        }

        /// <summary>
        /// A click on the map places the pivot under the pointer, a second click moves it, and it can be dragged.
        /// </summary>
        [Fact]
        public async Task Map_PlacesAndDragsThePivotUnderThePointer
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
                UTM.ToLatLon(15, true, 704105.1, 4035948.8, out double Latitude, out double Longitude);
                FeatureEditSession Session = new FeatureEditSession();
                FieldViewerControl Viewer = new FieldViewerControl
                {
                    Project = Project,
                    ViewMode = ViewMode.TwoD,
                    ContentView = FieldContentView.Existing,
                    CentreLatitude = Latitude,
                    CentreLongitude = Longitude,
                    ZoomFactor = SatelliteMapLayout.EstimateMetresPerPixel(Latitude, 1.0) / 0.4,
                    FeatureEditSession = Session
                };
                Window Host = new Window { Width = 800, Height = 600, Content = Viewer };
                Host.Show();
                await Viewer.PrepareViewAsync(null, null);
                object? Call(string Name, params object?[] Values) =>
                    typeof(FieldViewerControl).GetMethod(Name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Viewer, Values);
                void IsUnder(Point Pointer)
                {
                    object?[] Values = { Session.Pivot.Latitude, Session.Pivot.Longitude, null };
                    Assert.True((bool)Call("TryProjectFeature", Values)!);
                    Assert.True(Point.Distance((Point)Values[2]!, Pointer) < 6.0, $"drawn at {Values[2]}, pointer at {Pointer}");
                }

                Session.BeginAddPivot(FieldEdgeLine.ForProject(Project)!);
                foreach (Point Click in new[] { new Point(400.0, 300.0), new Point(430.0, 320.0) })
                {
                    Assert.False((bool)Call("TryBeginFieldFeaturePress", Click)!);
                    Assert.True((bool)Call("TryCompleteFieldFeaturePointer", Click, false)!);
                    Assert.True(Session.IsPivotPlaced);
                    IsUnder(Click);
                }

                double Before = Session.Pivot.ArmLengthM;
                Assert.True((bool)Call("TryBeginFieldFeaturePress", new Point(430.0, 320.0))!);
                Assert.True((bool)Call("TryCompleteFieldFeaturePointer", new Point(385.0, 290.0), false)!);
                IsUnder(new Point(385.0, 290.0));
                Assert.NotEqual(Before, Session.Pivot.ArmLengthM);
                Assert.True(Session.TryCommit(Project.Features));

                // A saved pivot is dragged the same way.
                Session.BeginEditPivot(FieldEdgeLine.ForProject(Project)!, Project.Features.Pivot!);
                Assert.True((bool)Call("TryBeginFieldFeaturePress", new Point(385.0, 290.0))!);
                Assert.True((bool)Call("TryCompleteFieldFeaturePointer", new Point(410.0, 300.0), false)!);
                IsUnder(new Point(410.0, 300.0));
                Host.Close();
                return true;
            });
        }

        private static void Put
            (
            FeatureEditSession Session,
            double X,
            double Y
            )
        {
            FeatureVertex At = Place(X, Y);
            Session.PlacePivotAt(At.Latitude, At.Longitude);
        }

        private static FieldEdgeLine Square
            (
            )
        {
            return new FieldEdgeLine(
                new[] { Place(0.0, 0.0), Place(100.0, 0.0), Place(100.0, 100.0), Place(0.0, 100.0) }.Select(Corner => (Corner.Latitude, Corner.Longitude)).ToList(),
                ExclusionRings.None);
        }

        private static FeatureVertex Place
            (
            double X,
            double Y
            )
        {
            UTM.ToLatLon(15, true, X0 + X, Y0 + Y, out double Latitude, out double Longitude);
            return new FeatureVertex(Latitude, Longitude);
        }

        private static (int X, int Y) Metres
            (
            FeatureVertex At
            )
        {
            UTM.UTMCoordinate Point = UTM.FromLatLon(At.Latitude, At.Longitude);
            return ((int)Math.Round(Point.Easting - X0), (int)Math.Round(Point.Northing - Y0));
        }
    }
}
