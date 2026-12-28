using System.Reflection;

using AgGradeDesigner.Controls;
using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Tests.Integration;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.ViewModels;

using Avalonia;
using Avalonia.Controls;

namespace AgGradeDesigner.Core.Tests.Design
{
    /// <summary>
    /// Checks the arrow that is drawn on the map to choose the main slope direction.
    /// </summary>
    public sealed class SlopeDirectionTests
    {
        private const double WEST = 703810.0;
        private const double SOUTH = 4035817.0;
        private const double SIDE_M = 200.0;
        private const int ZONE = 15;

        /// <summary>
        /// The input gets the way the arrow points on the design grid, and nothing of the arrow is left.
        /// </summary>
        [Theory]
        [InlineData(0.0, 50.0, 0.0)]
        [InlineData(50.0, 0.0, 90.0)]
        [InlineData(0.0, -50.0, 180.0)]
        [InlineData(-30.0, 30.0, 315.0)]
        public void Arrow_SetsTheDirection
            (
            double East,
            double North,
            double Expected
            )
        {
            ProjectDocument Project = MakeProject();
            DesignPaletteViewModel Panel = OpenPanel(Project, out _);
            Panel.AreaA.MainSlopeDirectionDeg = 45.0;
            Panel.AreaA.ChooseDirectionCommand.Execute(null);
            Assert.True(Panel.AreaA.IsChoosingDirection);
            Assert.Contains("arrow", Panel.Hint);

            (double Latitude, double Longitude) Tail = PlaceAt(100.0, 100.0);
            (double Latitude, double Longitude) Tip = PlaceAt(100.0 + East, 100.0 + North);
            Assert.False(Panel.DirectionArrow.PickPoint(Tail.Latitude, Tail.Longitude));
            Assert.False(Panel.DirectionArrow.PickPoint(Tail.Latitude, Tail.Longitude));
            Panel.DirectionArrow.HoverPoint(Tip.Latitude, Tip.Longitude);
            Assert.NotNull(Panel.DirectionArrow.Arrow);
            Assert.Equal(45.0, Panel.AreaA.MainSlopeDirectionDeg);
            Assert.True(Panel.DirectionArrow.PickPoint(Tip.Latitude, Tip.Longitude));

            Assert.Equal(Expected, Panel.AreaA.MainSlopeDirectionDeg, 0.02);
            Assert.Equal(Panel.AreaA.MainSlopeDirectionDeg, Project.DesignInputs!.MainSlopeDirectionDeg);
            Assert.False(Panel.AreaA.IsChoosingDirection);
            Assert.False(Panel.DirectionArrow.IsDrawing);
            Assert.Null(Panel.DirectionArrow.Arrow);
            Assert.Null(Panel.DirectionArrow.Tail);
        }

        /// <summary>
        /// Each area has an arrow of its own, and anything else that takes the map drops the arrow and keeps the direction.
        /// </summary>
        [Fact]
        public void Arrow_IsDroppedByOtherTools
            (
            )
        {
            DesignPaletteViewModel Panel = OpenPanel(MakeProject(), out SliceEditSession Ridge);
            Panel.CreateRidgeCommand.Execute(null);
            Panel.AreaA.ChooseDirectionCommand.Execute(null);
            Assert.False(Ridge.IsDrawing);
            Assert.True(Panel.AreaA.IsChoosingDirection);

            Panel.CreateRidgeCommand.Execute(null);
            Assert.False(Panel.DirectionArrow.IsDrawing);
            (double Latitude, double Longitude) From = PlaceAt(0.0, 100.0);
            (double Latitude, double Longitude) To = PlaceAt(SIDE_M, 100.0);
            Ridge.PickPoint(From.Latitude, From.Longitude);
            Ridge.PickPoint(To.Latitude, To.Longitude);
            Assert.True(Panel.HasRidge);

            double DirectionA = Panel.AreaA.MainSlopeDirectionDeg;
            Panel.AreaA.ChooseDirectionCommand.Execute(null);
            Panel.AreaB.ChooseDirectionCommand.Execute(null);
            Assert.False(Panel.AreaA.IsChoosingDirection);
            Assert.True(Panel.AreaB.IsChoosingDirection);
            Panel.DirectionArrow.PickPoint(From.Latitude, From.Longitude);
            Panel.DirectionArrow.PickPoint(To.Latitude, To.Longitude);
            Assert.Equal(90.0, Panel.AreaB.MainSlopeDirectionDeg, 0.02);
            Assert.Equal(DirectionA, Panel.AreaA.MainSlopeDirectionDeg);

            Panel.AreaB.ChooseDirectionCommand.Execute(null);
            Panel.AreaB.ChooseDirectionCommand.Execute(null);
            Assert.False(Panel.DirectionArrow.IsDrawing);
            Panel.AreaB.ChooseDirectionCommand.Execute(null);
            Panel.SetOpen(false);
            Assert.False(Panel.AreaB.IsChoosingDirection);
            Assert.Equal(90.0, Panel.AreaB.MainSlopeDirectionDeg, 0.02);
        }

        /// <summary>
        /// One stroke on the map draws the arrow, and so do two clicks. The map does not take the pointer meanwhile, and does afterwards.
        /// </summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Map_TakesAStrokeOrTwoClicks
            (
            bool IsStroke
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                ProjectDocument Project = MakeProject();
                DesignPaletteViewModel Panel = OpenPanel(Project, out SliceEditSession Ridge);
                (double Latitude, double Longitude) Middle = PlaceAt(100.0, 100.0);
                FieldViewerControl Viewer = new FieldViewerControl
                {
                    Project = Project,
                    ViewMode = ViewMode.TwoD,
                    CentreLatitude = Middle.Latitude,
                    CentreLongitude = Middle.Longitude,
                    RidgeSession = Ridge,
                    DirectionArrow = Panel.DirectionArrow
                };
                Window Host = new Window { Width = 800, Height = 600, Content = Viewer };
                Host.Show();
                await Viewer.PrepareViewAsync(null, null);

                Point Tail = new Point(300.0, 300.0);
                Point Tip = new Point(500.0, 300.0);
                Assert.False(Call(Viewer, "TryBeginSlicePress", Tail));
                Panel.AreaA.ChooseDirectionCommand.Execute(null);
                Assert.True(Call(Viewer, "TryBeginSlicePress", Tail));
                if (!IsStroke)
                {
                    Assert.True(Call(Viewer, "TryCompleteSlicePointer", Tail));
                    Assert.True(Panel.DirectionArrow.IsDrawing);
                    Assert.True(Call(Viewer, "TryBeginSlicePress", Tip));
                }

                Assert.True(Call(Viewer, "TryMoveSlice", Tip, true));
                Assert.NotNull(Panel.DirectionArrow.Arrow);
                Assert.True(Call(Viewer, "TryCompleteSlicePointer", Tip));
                Assert.False(Panel.DirectionArrow.IsDrawing);
                // Right on the screen is true east, which is about a degree from east on the design grid here.
                Assert.InRange(Panel.AreaA.MainSlopeDirectionDeg, 87.5, 92.5);
                Assert.False(Call(Viewer, "TryBeginSlicePress", Tail));
                Host.Close();
                return true;
            });
        }

        /// <summary>
        /// Calls a pointer handler of the map.
        /// </summary>
        /// <param name="Viewer">Map.</param>
        /// <param name="Name">Handler.</param>
        /// <param name="Arguments">Arguments.</param>
        /// <returns>True when the handler took the pointer.</returns>
        static private bool Call
            (
            FieldViewerControl Viewer,
            string Name,
            params object[] Arguments
            )
        {
            return (bool)typeof(FieldViewerControl).GetMethod(Name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Viewer, Arguments)!;
        }

        /// <summary>
        /// Opens the Design panel on a project.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <param name="Ridge">Ridge line of the panel.</param>
        /// <returns>Panel.</returns>
        static private DesignPaletteViewModel OpenPanel
            (
            ProjectDocument Project,
            out SliceEditSession Ridge
            )
        {
            Ridge = new SliceEditSession();
            DesignPaletteViewModel Panel = new DesignPaletteViewModel(
                () => Project, Ridge, () => DisplayUnitSystem.Imperial, () => false, () => { }, _ => Task.CompletedTask);
            Panel.Reload();
            return Panel;
        }

        /// <summary>
        /// Finds a place in the field.
        /// </summary>
        /// <param name="East">Metres from the west edge.</param>
        /// <param name="North">Metres from the south edge.</param>
        /// <returns>Latitude and longitude in degrees.</returns>
        static private (double Latitude, double Longitude) PlaceAt
            (
            double East,
            double North
            )
        {
            UTM.ToLatLon(ZONE, true, WEST + East, SOUTH + North, out double Latitude, out double Longitude);
            return (Latitude, Longitude);
        }

        /// <summary>
        /// Makes a square field.
        /// </summary>
        /// <returns>Project with a survey.</returns>
        static private ProjectDocument MakeProject
            (
            )
        {
            const double STEP_M = 5.0;
            SurveyModel Survey = new SurveyModel();
            for (double North = 0.0; North <= SIDE_M; North += STEP_M)
            {
                for (double East = 0.0; East <= SIDE_M; East += STEP_M)
                {
                    (double Latitude, double Longitude) = PlaceAt(East, North);
                    Survey.InteriorPoints.Add(new TopologyPoint { Latitude = Latitude, Longitude = Longitude, ExistingElevation = 30.0 + (0.002 * East) });
                }
            }

            foreach ((double East, double North) in new[] { (0.0, 0.0), (SIDE_M, 0.0), (SIDE_M, SIDE_M), (0.0, SIDE_M) })
            {
                (double Latitude, double Longitude) = PlaceAt(East, North);
                Survey.BoundaryPoints.Add(new TopologyPoint { Latitude = Latitude, Longitude = Longitude, ExistingElevation = 30.0 });
            }

            return new ProjectDocument { Survey = Survey };
        }
    }
}
