using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Tests.TestFixtures;

namespace AgGradeDesigner.Core.Tests.Features
{
    /// <summary>
    /// Checks marking field exits on the field edge, saving them, and roads that cross them.
    /// </summary>
    public sealed class FieldExitTests
    {
        private const double X0 = 500000.0;
        private const double Y0 = 4500000.0;

        /// <summary>
        /// Clicks go on the edge, and the stretch between two of them follows the edge the short way, round a corner too.
        /// </summary>
        [Fact]
        public void Clicks_GoOnTheEdge_AndFollowIt
            (
            )
        {
            FieldFeatureSet Features = new FieldFeatureSet();
            FeatureEditSession Session = new FeatureEditSession();
            Session.BeginAddExit(Square(), FieldExitFeature.DefaultName(Features.NextExitNumber));
            Click(Session, 12.0, 60.0);
            Assert.Equal((0, 60), Metres(Assert.Single(Session.ExitPath)));
            Click(Session, 50.0, -7.0);
            Assert.Equal(new[] { (0, 60), (0, 0), (50, 0) }, Session.ExitPath.Select(Metres));
            Assert.Equal(110.0, FieldExits.LengthM(Session.ExitPath), 0.01);
            Assert.True(Session.TryCommit(Features));
            Assert.Equal("Field exit 1", Features.Exits[0].Name);
            Assert.Equal(0.3048, Features.Exits[0].DepthM);

            // Dragging an end keeps it on the edge.
            Session.BeginEditExit(Square(), Features.Exits[0]);
            FeatureVertex To = Place(-20.0, 90.0);
            Assert.True(Session.TryMoveEditableVertex(0, To.Latitude, To.Longitude));
            Session.SetExitName("West ditch");
            Session.SetExitDepth(0.5);
            Assert.True(Session.TryCommit(Features));
            Assert.Equal(new[] { (0, 90), (0, 0), (50, 0) }, Features.Exits[0].Path.Select(Metres));
            Assert.Equal(("West ditch", 0.5), (Features.Exits[0].Name, Features.Exits[0].DepthM));

            // A final exit is one pipe, so the second click moves it.
            Session.BeginAddExit(Square(), "Pipe", IsFinal: true);
            Click(Session, 12.0, 60.0);
            Click(Session, 50.0, -7.0);
            Assert.True(Session.TryCommit(Features));
            Assert.True(Features.Exits[1].IsFinal);
            Assert.Equal((50, 0), Metres(Assert.Single(Features.Exits[1].Path)));

            Session.BeginAddExit(Square());
            Assert.False(Session.TryCommit(Features));
        }

        /// <summary>
        /// The project file keeps the exits, and a project without any has none.
        /// </summary>
        [Fact]
        public void Exits_AreSavedWithTheProject
            (
            )
        {
            ProjectDocument Project = new ProjectDocument();
            FieldEdgeLine Edge = Square();
            FeatureVertex[] Clicks = { Edge.Snap(Place(0.0, 20.0).Latitude, Place(0.0, 20.0).Longitude), Edge.Snap(Place(30.0, 0.0).Latitude, Place(30.0, 0.0).Longitude) };
            Project.Features.AddExit(Clicks, Edge.Along(Clicks), 0.4, "Ditch");
            Project.Features.AddExit([Clicks[0]], [Clicks[0]], 0.5, "Pipe", IsFinal: true);
            string Path = TempFile.Path(ProjectDocument.FILE_EXTENSION);
            try
            {
                AgDesignSerializer.Save(Project, Path);
                ProjectDocument Loaded = AgDesignSerializer.Load(Path);
                FieldExitFeature Read = Loaded.Features.Exits[0];
                Assert.Equal(("Ditch", 2, false), (Read.Name, Read.Clicks.Count, Read.IsFinal));
                Assert.Equal(("Pipe", true), (Loaded.Features.Exits[1].Name, Loaded.Features.Exits[1].IsFinal));
                Assert.Equal(FieldExits.FromFeatures(Project.Features), FieldExits.FromFeatures(Loaded.Features));
                Assert.Equal("exit_3", Loaded.Features.AddExit(Read.Clicks, Read.Path, 0.3).Id);
            }
            finally
            {
                TempFile.DeleteIfExists(Path);
            }

            Assert.False(FieldExits.FromFeatures(new ProjectDocument().Features).AreMarked);
        }

        /// <summary>
        /// A road along the edge blocks an opening. One that only touches a long ditch leaves it open.
        /// </summary>
        [Fact]
        public void RoadAcrossAnExit_IsFound
            (
            )
        {
            FieldFeatureSet Features = new FieldFeatureSet();
            FieldExitFeature Opening = Features.AddExit([Place(0.0, 50.0)], [Place(0.0, 50.0)], 0.3);
            FieldExitFeature Ditch = Features.AddExit([Place(0.0, 0.0), Place(0.0, 100.0)], [Place(0.0, 0.0), Place(0.0, 100.0)], 0.3);
            RoadFeature Along = Features.AddRoad([Place(4.0, 20.0), Place(4.0, 90.0)], 5.0, 0.3, 3.0);
            RoadFeature In = Features.AddRoad([Place(0.0, 50.0), Place(60.0, 50.0)], 5.0, 0.3, 3.0);
            Assert.Same(Along, ExitRoads.FindAcross(Opening, [Along]));

            // The toe is 3.4 m from the middle of the road, and the pipe starts past it, on the side away from the exit.
            FieldExitFeature Final = Features.AddExit([Place(0.0, 50.0)], [Place(0.0, 50.0)], 0.3, IsFinal: true);
            FinalExitPipe Pipe = ExitRoads.PipeOf(Final, [Along]);
            (double X, double Y) Mouth = Assert.Single(Pipe.Mouths);
            Assert.Equal((X0 + 4.0, Y0 + 50.0), (Math.Round(Pipe.Under.X, 1), Math.Round(Pipe.Under.Y, 1)));
            Assert.Equal((X0 + 8.9, Y0 + 50.0), (Math.Round(Mouth.X, 1), Math.Round(Mouth.Y, 1)));
            // The road into the field has the exit on its middle, so the pipe can start on either side.
            Assert.Equal(2, ExitRoads.PipeOf(Final, [In]).Mouths.Count);
            // Without a road it starts at the exit.
            Assert.Equal((X0, Y0 + 50.0), (Math.Round(ExitRoads.PipeOf(Final, []).Mouths[0].X, 1), Math.Round(ExitRoads.PipeOf(Final, []).Mouths[0].Y, 1)));
            Assert.NotNull(ExitRoads.FindAcross(Ditch, [Along]));
            Assert.Null(ExitRoads.FindAcross(Ditch, [In]));
            Assert.NotNull(ExitRoads.FindAcross(Opening, [In]));
        }

        private static FieldEdgeLine Square
            (
            )
        {
            FeatureVertex[] Corners = { Place(0.0, 0.0), Place(100.0, 0.0), Place(100.0, 100.0), Place(0.0, 100.0) };
            return new FieldEdgeLine(Corners.Select(Corner => (Corner.Latitude, Corner.Longitude)).ToList(), ExclusionRings.None);
        }

        private static void Click
            (
            FeatureEditSession Session,
            double X,
            double Y
            )
        {
            FeatureVertex At = Place(X, Y);
            Session.AddExitClick(At.Latitude, At.Longitude);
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
