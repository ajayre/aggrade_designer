using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;

namespace AgGradeDesigner.Core.Tests.Features
{
    /// <summary>
    /// Tests for roads laid along the field edge.
    /// </summary>
    public sealed class EdgeRoadTests
    {
        /// <summary>Side of the square test field in metres.</summary>
        private const double SIDE_M = 200.0;

        /// <summary>Distance between survey points in metres.</summary>
        private const double SPACING_M = 0.8;

        /// <summary>Distance from the edge to the centre of the road in metres.</summary>
        private const double INSET_M = 3.048;

        /// <summary>Bed width in metres.</summary>
        private const double BED_M = 4.2672;

        /// <summary>Height in metres.</summary>
        private const double HEIGHT_M = 0.3048;

        /// <summary>Side slope.</summary>
        private const double SLOPE = 3.0;

        /// <summary>Haul engine's checker for the square field. Making it is the slow part, so the tests share it.</summary>
        private static readonly Lazy<HaulBuilder.RoadChecker> Checker = new Lazy<HaulBuilder.RoadChecker>(MakeChecker);

        /// <summary>
        /// A road round two corners of a field the machine may not leave can be built from end to end.
        /// </summary>
        [Fact]
        public void Follow_RoundsCornersSoTheMachineCanBuildThem
            (
            )
        {
            List<(double X, double Y)> Road = Planner().Follow(new[] { (2.0, 100.0), (100.0, 2.0), (198.0, 100.0) });

            Assert.Equal(0.0, Unbuildable(Road));
            Assert.All(Road, Point => Assert.True(FromEdge(Point) >= INSET_M - 1.0));

            // It keeps to the edge away from the corners, and has to come in from it at them.
            Assert.True(Road.Min(FromEdge) < INSET_M + 1.0);
            Assert.True(Road.Min(Point => Distance(Point, (0.0, 0.0))) > 15.0);
        }

        /// <summary>
        /// The same clicks the other way round give the same road the other way round.
        /// </summary>
        [Fact]
        public void Follow_IsTheSameRoadBackwards
            (
            )
        {
            EdgeRoadPlanner Planner = EdgeRoadTests.Planner();
            List<(double X, double Y)> There = Planner.Follow(new[] { (2.0, 100.0), (100.0, 2.0) });
            List<(double X, double Y)> Back = Planner.Follow(new[] { (100.0, 2.0), (2.0, 100.0) });
            Back.Reverse();

            Assert.Equal(There.Count, Back.Count);
            for (int Index = 0; Index < There.Count; Index++)
                Assert.True(Distance(There[Index], Back[Index]) < 0.01);
        }

        /// <summary>
        /// Two clicks take the short way round. A click in between makes it go the long way.
        /// </summary>
        [Fact]
        public void Follow_GoesTheWayTheClicksGo
            (
            )
        {
            EdgeRoadPlanner Planner = EdgeRoadTests.Planner();
            double Short = Length(Planner.Follow(new[] { (2.0, 100.0), (100.0, 2.0) }));
            double Long = Length(Planner.Follow(new[] { (2.0, 100.0), (100.0, 198.0), (198.0, 100.0), (100.0, 2.0) }));

            Assert.InRange(Short, 150.0, 200.0);
            Assert.InRange(Long, 450.0, 600.0);
        }

        /// <summary>
        /// A field too narrow for a road inside its edge gives no road.
        /// </summary>
        [Fact]
        public void Follow_GivesNothingWhenThereIsNoRoom
            (
            )
        {
            EdgeRoadPlanner Planner = new EdgeRoadPlanner(
                new[] { (0.0, 0.0), (100.0, 0.0), (100.0, 5.0), (0.0, 5.0) },
                INSET_M,
                Road => 0.0);

            Assert.False(Planner.HasLine);
            Assert.Empty(Planner.Follow(new[] { (0.0, 0.0), (100.0, 0.0) }));
        }

        /// <summary>
        /// Clicks made before the planner is ready are laid when it is, and Save writes the road that was laid.
        /// </summary>
        [Fact]
        public void Session_LaysClicksOnceReadyAndSavesTheRoad
            (
            )
        {
            FieldFeatureSet Features = new FieldFeatureSet();
            FeatureEditSession Session = new FeatureEditSession();
            Session.BeginAddEdgeRoad(BED_M, HEIGHT_M, SLOPE);
            Session.AddEdgeRoadClick(40.1, -93.4);
            Session.AddEdgeRoadClick(40.2, -93.5);
            Assert.Empty(Session.EditableVertices);

            // The bed is wider in the second road, so a change of width has to lay it again.
            Session.SetEdgeRoadPlanner((Clicks, BedM, HeightM, Slope) =>
                new List<FeatureVertex> { Clicks[0], new FeatureVertex(40.0 + BedM, -93.0), Clicks[Clicks.Count - 1] });
            Assert.Equal(3, Session.EditableVertices.Count);
            Assert.Equal(40.0 + BED_M, Session.EditableVertices[1].Latitude);
            Session.SetRoadSection(BED_M * 2.0, HEIGHT_M, SLOPE);
            Assert.Equal(40.0 + (BED_M * 2.0), Session.EditableVertices[1].Latitude);

            Assert.True(Session.TryCommit(Features));
            Assert.False(Session.IsActive);
            Assert.Equal(3, Features.Roads[0].Vertices.Count);
            Assert.Equal(BED_M * 2.0, Features.Roads[0].BedWidthM);
            Assert.Empty(Session.EdgeRoadClicks);
        }

        /// <summary>
        /// A field with a corner left out for buildings gets a road that goes round the inside of the notch.
        /// The edge is found from the survey points, as it is for a field with no surveyed edge.
        /// </summary>
        [Fact]
        public void Follow_GoesRoundANotchInTheField
            (
            )
        {
            const double EAST_M = 703000.0;
            const double NORTH_M = 4035000.0;
            (double X, double Y)[] Shape = new[]
            {
                (0.0, 0.0), (400.0, 0.0), (400.0, 393.0), (86.0, 393.0), (67.0, 370.0), (58.0, 354.0), (58.0, 325.0), (49.0, 316.0), (2.0, 316.0)
            };
            List<(double Lat, double Lon)> Samples = new List<(double Lat, double Lon)>();
            List<HaulBuilder.AgdPoint> Points = new List<HaulBuilder.AgdPoint>();
            for (double Y = 0.3; Y < 393.0; Y += FieldConstants.BIN_SIZE_M)
            {
                for (double X = 0.3; X < 400.0; X += FieldConstants.BIN_SIZE_M)
                {
                    if (!BoundaryMask.IsInsideBoundary(X, Y, Shape))
                        continue;

                    UTM.ToLatLon(15, true, EAST_M + X, NORTH_M + Y, out double Latitude, out double Longitude);
                    Samples.Add((Latitude, Longitude));
                    Points.Add(new HaulBuilder.AgdPoint(Latitude, Longitude, 30.0, 30.0, false, EAST_M + X, NORTH_M + Y));
                }
            }

            List<(double Lat, double Lon)>? Edge = ObservedFieldBoundaryInferrer.TryInferFromPoints(Samples);
            Assert.NotNull(Edge);
            HaulBuilder.RoadChecker Room = new HaulBuilder.RoadChecker(
                new HaulBuilder.HaulBuilderOptions(),
                new HaulBuilder.AgdField(Points, new List<HaulBuilder.AgdPoint>(), 15, true, 36.0, -90.0, 0));
            double CannotBuild
                (
                IReadOnlyList<(double X, double Y)> Line
                )
            {
                return Room.Check(new HaulBuilder.RoadCentreline(Line) { MinLanes = 1 }).Where(Part => !Part.CanBuild).Sum(Part => Part.ToM - Part.FromM);
            }

            EdgeRoadPlanner Planner = new EdgeRoadPlanner(BoundaryMask.BuildUtmRing(Edge!), INSET_M, CannotBuild);
            List<(double X, double Y)> Road = Planner.Follow(new[]
            {
                (EAST_M + 5.0, NORTH_M + 150.0), (EAST_M + 30.0, NORTH_M + 313.0), (EAST_M + 220.0, NORTH_M + 390.0)
            });

            Assert.Equal(0.0, CannotBuild(Road));
            for (int Index = 1; Index < Road.Count - 1; Index++)
            {
                double Into = Math.Atan2(Road[Index].Y - Road[Index - 1].Y, Road[Index].X - Road[Index - 1].X);
                double Out = Math.Atan2(Road[Index + 1].Y - Road[Index].Y, Road[Index + 1].X - Road[Index].X);
                Assert.True(Math.Cos(Out - Into) > 0.5, $"The road doubles back at point {Index}.");
            }

            // It stays inside the field and keeps near the corner of the notch.
            Assert.All(Road, Point => Assert.True(BoundaryMask.IsInsideBoundary(Point.X - EAST_M, Point.Y - NORTH_M, Shape)));
            Assert.Contains(Road, Point => Distance(Point, (EAST_M + 58.0, NORTH_M + 316.0)) < 12.0);
        }

        /// <summary>
        /// A road is numbered until it is named. The name can be changed later, and clearing the box keeps the last one.
        /// </summary>
        [Fact]
        public void Session_NamesRoads
            (
            )
        {
            FeatureVertex[] Line = new[] { new FeatureVertex(40.1, -93.4), new FeatureVertex(40.2, -93.5) };
            FieldFeatureSet Features = new FieldFeatureSet();
            Features.AddRoad(Line, BED_M, HEIGHT_M, SLOPE);
            Assert.Equal("Road 1", Features.Roads[0].Name);

            // Projects saved before roads had names carry the id only.
            Assert.Equal("Road 8", new RoadFeature("road_8", Line, BED_M, HEIGHT_M, SLOPE).Name);

            FeatureEditSession Session = new FeatureEditSession();
            Session.BeginAddRoad(BED_M, HEIGHT_M, SLOPE, RoadFeature.DefaultName(Features.NextRoadNumber));
            Assert.Equal("Road 2", Session.RoadName);
            Session.SetRoadName(" South ");
            Session.AppendRoadVertex(40.1, -93.4);
            Session.AppendRoadVertex(40.2, -93.5);
            Assert.True(Session.TryCommit(Features));
            Assert.Equal("South", Features.Roads[1].Name);

            Session.BeginEditRoad(Features.Roads[1]);
            Session.SetRoadName("South berm");
            Session.SetRoadName("");
            Assert.Equal("South", Features.Roads[1].Name);
            Assert.True(Session.TryCommit(Features));
            Assert.Equal("South berm", Features.Roads[1].Name);
        }

        private static EdgeRoadPlanner Planner
            (
            )
        {
            return new EdgeRoadPlanner(
                new[] { (0.0, 0.0), (SIDE_M, 0.0), (SIDE_M, SIDE_M), (0.0, SIDE_M) },
                INSET_M,
                Unbuildable);
        }

        private static double Unbuildable
            (
            IReadOnlyList<(double X, double Y)> Road
            )
        {
            HaulBuilder.RoadCentreline Line = new HaulBuilder.RoadCentreline(Road) { MinLanes = 1 };
            return Checker.Value.Check(Line).Where(Part => !Part.CanBuild).Sum(Part => Part.ToM - Part.FromM);
        }

        private static HaulBuilder.RoadChecker MakeChecker
            (
            )
        {
            List<HaulBuilder.AgdPoint> Points = new List<HaulBuilder.AgdPoint>();
            for (double Y = 0.0; Y <= SIDE_M; Y += SPACING_M)
            {
                for (double X = 0.0; X <= SIDE_M; X += SPACING_M)
                    Points.Add(new HaulBuilder.AgdPoint(36.0, -90.0, 30.0, 30.0, false, X, Y));
            }

            return new HaulBuilder.RoadChecker(
                new HaulBuilder.HaulBuilderOptions(),
                new HaulBuilder.AgdField(Points, new List<HaulBuilder.AgdPoint>(), 15, true, 36.0, -90.0, 0));
        }

        private static double FromEdge
            (
            (double X, double Y) Point
            )
        {
            return Math.Min(Math.Min(Point.X, SIDE_M - Point.X), Math.Min(Point.Y, SIDE_M - Point.Y));
        }

        private static double Length
            (
            IReadOnlyList<(double X, double Y)> Road
            )
        {
            return Enumerable.Range(1, Road.Count - 1).Sum(Index => Distance(Road[Index - 1], Road[Index]));
        }

        private static double Distance
            (
            (double X, double Y) A,
            (double X, double Y) B
            )
        {
            return Math.Sqrt(((A.X - B.X) * (A.X - B.X)) + ((A.Y - B.Y) * (A.Y - B.Y)));
        }
    }
}
