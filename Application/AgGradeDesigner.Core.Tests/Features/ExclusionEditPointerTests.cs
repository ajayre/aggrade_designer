using System.Reflection;

using AgGradeDesigner.Controls;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Tests.Haul;
using AgGradeDesigner.Core.Tests.Integration;

using Avalonia;
using Avalonia.Controls;

using Xunit.Abstractions;

namespace AgGradeDesigner.Core.Tests.Features
{
    /// <summary>
    /// Checks that the corners of an exclusion can be dragged where they are drawn on the 2D map.
    /// </summary>
    public sealed class ExclusionEditPointerTests
    {
        /// <summary>How far from the pointer a dropped corner may be drawn, in pixels. Less than the grab radius.</summary>
        private const double DROP_TOLERANCE_PX = 6.0;

        /// <summary>Scale of the map. The field fills a good part of it.</summary>
        private const double METRES_PER_PIXEL = 0.4;

        /// <summary>Scale of the map zoomed in on one corner of the field.</summary>
        private const double CLOSE_METRES_PER_PIXEL = 0.09;

        /// <summary>How far from the pointer a corner may be drawn when zoomed in, in pixels.</summary>
        private const double CLOSE_TOLERANCE_PX = 1.5;

        /// <summary>Receives the distances.</summary>
        private readonly ITestOutputHelper _Output;

        /// <summary>
        /// Creates the tests.
        /// </summary>
        /// <param name="Output">Test output.</param>
        public ExclusionEditPointerTests
            (
            ITestOutputHelper Output
            )
        {
            _Output = Output;
        }

        /// <summary>
        /// A press on each drawn corner takes it instead of the map, before and after the map is panned.
        /// </summary>
        /// <param name="View">What the map shows.</param>
        [Theory]
        [InlineData(FieldContentView.Existing)]
        [InlineData(FieldContentView.Proposed)]
        [InlineData(FieldContentView.CutFill)]
        public async Task Press_TakesTheDrawnCorner
            (
            FieldContentView View
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
                IReadOnlyList<(double Lat, double Lon)> Edge = SliceGeometry.BoundaryOf(Project)!;
                double Latitude = (Edge.Min(Place => Place.Lat) + Edge.Max(Place => Place.Lat)) / 2.0;
                double Longitude = (Edge.Min(Place => Place.Lon) + Edge.Max(Place => Place.Lon)) / 2.0;
                const double HALF_DEG = 0.0002;
                Project.Features.AddExclusion(new[]
                {
                    new FeatureVertex(Latitude - HALF_DEG, Longitude - HALF_DEG),
                    new FeatureVertex(Latitude - HALF_DEG, Longitude + HALF_DEG),
                    new FeatureVertex(Latitude + HALF_DEG, Longitude + HALF_DEG),
                    new FeatureVertex(Latitude + HALF_DEG, Longitude - HALF_DEG)
                });

                FeatureEditSession Session = new FeatureEditSession();
                FieldViewerControl Viewer = new FieldViewerControl
                {
                    Project = Project,
                    ViewMode = ViewMode.TwoD,
                    ContentView = View,
                    CentreLatitude = Latitude,
                    CentreLongitude = Longitude,
                    ZoomFactor = SatelliteMapLayout.EstimateMetresPerPixel(Latitude, 1.0) / METRES_PER_PIXEL,
                    FeatureEditSession = Session
                };
                Window Host = new Window { Width = 800, Height = 600, Content = Viewer };
                Host.Show();
                await Viewer.PrepareViewAsync(null, null);
                Session.BeginEditExclusion(Project.Features.Exclusions[0]);

                for (int Pass = 0; Pass < 2; Pass++)
                {
                    for (int Index = 0; Index < Session.EditableVertices.Count; Index++)
                    {
                        Point Drawn = DrawnAt(Viewer, Session, Index);
                        Assert.True((bool)Call(Viewer, "TryBeginFieldFeaturePress", Drawn)!, $"pass {Pass} corner {Index} drawn at {Drawn}");

                        Point Drop = Drawn + new Point(25.0, 15.0);
                        Assert.True((bool)Call(Viewer, "TryCompleteFieldFeaturePointer", Drop, false)!);
                        Point Landed = DrawnAt(Viewer, Session, Index);
                        double OffPx = Point.Distance(Landed, Drop);
                        _Output.WriteLine($"{View} pass {Pass} corner {Index}: {OffPx:F2} px from the pointer");
                        Assert.True(OffPx < DROP_TOLERANCE_PX, $"{OffPx:F1} px");
                    }

                    Call(Viewer, "Pan2D", 60.0, -40.0);
                    await Viewer.PrepareViewAsync(null, null);
                }

                Host.Close();
                return true;
            });
        }

        /// <summary>
        /// Zoomed in close, a corner lands under the pointer when it is placed and when it is dropped, and can be taken again there.
        /// The map is seen from almost straight above, so high ground is drawn a little off its place.
        /// </summary>
        /// <param name="View">What the map shows.</param>
        /// <param name="Mode">Outline being drawn.</param>
        [Theory]
        [InlineData(FieldContentView.Existing, FeatureEditMode.AddExclusion)]
        [InlineData(FieldContentView.Existing, FeatureEditMode.AddRoad)]
        [InlineData(FieldContentView.Proposed, FeatureEditMode.AddExclusion)]
        [InlineData(FieldContentView.CutFill, FeatureEditMode.AddRoad)]
        public async Task CloseUp_CornersStayUnderThePointer
            (
            FieldContentView View,
            FeatureEditMode Mode
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
                // The highest ground is drawn furthest from its place.
                TopologyPoint High = Project.Survey!.InteriorPoints.MaxBy(Place => Place.ExistingElevation)!;
                FeatureEditSession Session = new FeatureEditSession();
                FieldViewerControl Viewer = new FieldViewerControl
                {
                    Project = Project,
                    ViewMode = ViewMode.TwoD,
                    ContentView = View,
                    CentreLatitude = High.Latitude,
                    CentreLongitude = High.Longitude,
                    ZoomFactor = SatelliteMapLayout.EstimateMetresPerPixel(High.Latitude, 1.0) / CLOSE_METRES_PER_PIXEL,
                    FeatureEditSession = Session
                };
                Window Host = new Window { Width = 800, Height = 600, Content = Viewer };
                Host.Show();
                await Viewer.PrepareViewAsync(null, null);
                if (Mode == FeatureEditMode.AddRoad)
                    Session.BeginAddRoad(4.3, 0.3, 3.0);
                else
                    Session.BeginAddExclusion("Pond");

                double WorstPx = 0.0;
                Point[] Clicks = { new Point(300.0, 200.0), new Point(500.0, 210.0), new Point(480.0, 400.0) };
                foreach (Point At in Clicks)
                {
                    Call(Viewer, "UpdateRoadPointerPreview", At, false);
                    Point Preview = DrawnAt(Viewer, (double)Field(Viewer, "_RoadPreviewLatitude"), (double)Field(Viewer, "_RoadPreviewLongitude"));
                    Call(Viewer, "TryBeginFieldFeaturePress", At);
                    Assert.True((bool)Call(Viewer, "TryCompleteFieldFeaturePointer", At, false)!);
                    DraftVertex Placed = Session.EditableVertices[^1];
                    Point Drawn = DrawnAt(Viewer, Placed.Latitude, Placed.Longitude);
                    _Output.WriteLine($"{View} {Mode}: placed {Point.Distance(Drawn, At):F2} px off, preview {Point.Distance(Preview, At):F2} px off");
                    WorstPx = Math.Max(WorstPx, Math.Max(Point.Distance(Drawn, At), Point.Distance(Preview, At)));
                }

                Assert.True(WorstPx < CLOSE_TOLERANCE_PX, $"{WorstPx:F1} px");
                for (int Index = 0; Index < Clicks.Length; Index++)
                {
                    Assert.True((bool)Call(Viewer, "TryBeginFieldFeaturePress", Clicks[Index])!);
                    Point Drop = Clicks[Index] + new Point(30.0, -20.0);
                    Call(Viewer, "TryCompleteFieldFeaturePointer", Drop, false);
                    DraftVertex Moved = Session.EditableVertices[Index];
                    Assert.True(Point.Distance(DrawnAt(Viewer, Moved.Latitude, Moved.Longitude), Drop) < CLOSE_TOLERANCE_PX);
                }

                Host.Close();
                return true;
            });
        }

        /// <summary>
        /// Reads a private field of the map.
        /// </summary>
        /// <param name="Viewer">Map.</param>
        /// <param name="Name">Field.</param>
        /// <returns>Its value.</returns>
        private static object Field
            (
            FieldViewerControl Viewer,
            string Name
            )
        {
            return typeof(FieldViewerControl).GetField(Name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Viewer)!;
        }

        /// <summary>
        /// Finds where the map draws a corner that is being edited.
        /// </summary>
        /// <param name="Viewer">Map.</param>
        /// <param name="Session">Open edit.</param>
        /// <param name="Index">Corner.</param>
        /// <returns>Position in control pixels.</returns>
        private static Point DrawnAt
            (
            FieldViewerControl Viewer,
            FeatureEditSession Session,
            int Index
            )
        {
            DraftVertex Corner = Session.EditableVertices[Index];
            return DrawnAt(Viewer, Corner.Latitude, Corner.Longitude);
        }

        /// <summary>
        /// Finds where the map draws a place.
        /// </summary>
        /// <param name="Viewer">Map.</param>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <returns>Position in control pixels.</returns>
        private static Point DrawnAt
            (
            FieldViewerControl Viewer,
            double Latitude,
            double Longitude
            )
        {
            object?[] Arguments = { Latitude, Longitude, null };
            Assert.True((bool)Method("TryProjectFeature").Invoke(Viewer, Arguments)!);
            return (Point)Arguments[2]!;
        }

        /// <summary>
        /// Calls a private method of the map.
        /// </summary>
        /// <param name="Viewer">Map.</param>
        /// <param name="Name">Method.</param>
        /// <param name="Arguments">Arguments.</param>
        /// <returns>What it returned.</returns>
        private static object? Call
            (
            FieldViewerControl Viewer,
            string Name,
            params object[] Arguments
            )
        {
            return Method(Name).Invoke(Viewer, Arguments);
        }

        /// <summary>
        /// Finds a private method of the map.
        /// </summary>
        /// <param name="Name">Method.</param>
        /// <returns>The method.</returns>
        private static MethodInfo Method
            (
            string Name
            )
        {
            return typeof(FieldViewerControl).GetMethod(Name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        }
    }
}
