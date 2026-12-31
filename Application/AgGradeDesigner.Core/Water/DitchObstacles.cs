using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Water
{
    /// <summary>
    /// Marks the ground no ditch may cross: finished stretches of road and well pad, wells, exclusions, and the pivot.
    /// A road that is still to be built is no obstacle. The ditch is filled again before it is.
    /// </summary>
    internal static class DitchObstacles
    {
        /// <summary>Room between the middle of a ditch and what it passes, in metres. The scraper is about 14 ft wide.</summary>
        private const double ROOM_M = 2.2;

        /// <summary>Side slope of a well pad past its flat top, in metres.</summary>
        private const double PAD_SLOPE_M = 1.0;

        /// <summary>Room round a well before its pad is built, in metres. Ten feet, like the haul keeps.</summary>
        private const double WELL_ROOM_M = 3.0;

        /// <summary>A road or pad is finished where the hauls have changed the ground and it is this close to its final height, in metres.</summary>
        private const double WORKED_M = 0.01;
        private const double FINISHED_M = 0.05;

        /// <summary>
        /// Finds the ground to stay off.
        /// </summary>
        /// <param name="Grid">Ground.</param>
        /// <param name="Project">Open project.</param>
        /// <param name="Haul">Haul the ditches are for, from 1. It says where the pivot arm is parked.</param>
        /// <returns>True for each cell no ditch may cross, row by row from the north.</returns>
        public static bool[] Find
            (
            WaterElevationGridBuilder.ElevationGrid Grid,
            ProjectDocument Project,
            int Haul
            )
        {
            bool[] Closed = new bool[Grid.Rows * Grid.Cols];
            bool[] Raised = FindRoads(Grid, Project);
            FieldFeatureSet Features = Project.Features;
            foreach (WellFeature Well in Features.Wells.ToArray())
            {
                List<(double X, double Y)> Place = FieldExits.Project([new FeatureVertex(Well.Latitude, Well.Longitude)]);
                Close(Grid, Closed, Place, WELL_ROOM_M + ROOM_M);
            }

            CloseFinished(Grid, Project.HaulData!.Grid, Raised, Closed);

            if (Project.HaulData?.Payload.Pivot is HaulPivotDto Pivot)
            {
                UTM.UTMCoordinate Hub = UTM.FromLatLon(Pivot.Latitude, Pivot.Longitude);
                Close(Grid, Closed, [(Hub.Easting, Hub.Northing)], Pivot.KeepAwayM + ROOM_M);
                int Stop = Pivot.StopOf(Haul);
                if (Stop >= 0)
                {
                    double Bearing = Pivot.Stops[Stop].BearingDeg * Math.PI / 180.0;
                    (double X, double Y) End = (Hub.Easting + (Pivot.ArmM * Math.Sin(Bearing)), Hub.Northing + (Pivot.ArmM * Math.Cos(Bearing)));
                    HaulSettings Settings = Project.HaulSettings;
                    double Room = (Settings.PivotClearanceFt + (Settings.PivotWheelbaseFt / 2.0)) * FieldConstants.METERS_PER_FOOT;
                    Close(Grid, Closed, [(Hub.Easting, Hub.Northing), End], Room);
                }
            }

            foreach (List<(double X, double Y)> Ring in ExclusionRings.FromFeatures(Features).Rings)
            {
                Close(Grid, Closed, Ring.Append(Ring[0]).ToList(), ROOM_M);
                (double Row, double Col)[] Corners = Ring.Select(Corner => Grid.ToCell(Corner.X, Corner.Y)).ToArray();
                ForEachCell(Grid, Corners, 0.0, (Row, Col) =>
                {
                    bool Inside = false;
                    for (int Index = 0; Index < Corners.Length; Index++)
                    {
                        (double Row, double Col) A = Corners[Index];
                        (double Row, double Col) B = Corners[(Index + 1) % Corners.Length];
                        if (((A.Row > Row) != (B.Row > Row)) && (Col < A.Col + ((B.Col - A.Col) * (Row - A.Row) / (B.Row - A.Row))))
                            Inside = !Inside;
                    }

                    Closed[(Row * Grid.Cols) + Col] |= Inside;
                });
            }

            return Closed;
        }

        /// <summary>
        /// Finds the ground the roads and pads take up, whether they are built yet or not.
        /// </summary>
        /// <param name="Grid">Ground.</param>
        /// <param name="Project">Open project.</param>
        /// <returns>True for each cell of a road or pad, row by row from the north.</returns>
        public static bool[] FindRoads
            (
            WaterElevationGridBuilder.ElevationGrid Grid,
            ProjectDocument Project
            )
        {
            bool[] Raised = new bool[Grid.Rows * Grid.Cols];
            foreach (RoadFeature Road in Project.Features.Roads.ToArray())
                Close(Grid, Raised, FieldExits.Project(Road.Vertices), RoadCrossSection.ToeOffsetM(Road.BedWidthM, Road.HeightM, Road.SideSlope));

            foreach (WellFeature Well in Project.Features.Wells.ToArray())
                Close(Grid, Raised, FieldExits.Project([new FeatureVertex(Well.Latitude, Well.Longitude)]), (Well.PadDiameterM / 2.0) + PAD_SLOPE_M);

            return Raised;
        }

        /// <summary>
        /// Closes the finished parts of the roads and pads, with room round them.
        /// </summary>
        /// <param name="Grid">Ground as it is now.</param>
        /// <param name="Start">Ground before the first haul, and the heights it is graded to. Its rows run the other way.</param>
        /// <param name="Raised">Cells of the roads and pads.</param>
        /// <param name="Closed">Receives the cells no ditch may cross.</param>
        private static void CloseFinished
            (
            WaterElevationGridBuilder.ElevationGrid Grid,
            HaulGrid Start,
            bool[] Raised,
            bool[] Closed
            )
        {
            int Reach = (int)Math.Ceiling(ROOM_M / Grid.CellSizeM);
            for (int Cell = 0; Cell < Raised.Length; Cell++)
            {
                int Row = Cell / Grid.Cols;
                int Col = Cell % Grid.Cols;
                if (!Raised[Cell] || !float.IsFinite(Grid.Dem[Row, Col]))
                    continue;

                double Now = Grid.Dem[Row, Col];
                int StartRow = Grid.Rows - 1 - Row;
                if ((Math.Abs(Now - Start.Existing[StartRow, Col]) < WORKED_M) || (Math.Abs(Now - Start.Target[StartRow, Col]) > FINISHED_M))
                    continue;

                for (int R = Math.Max(0, Row - Reach); R <= Math.Min(Grid.Rows - 1, Row + Reach); R++)
                {
                    for (int C = Math.Max(0, Col - Reach); C <= Math.Min(Grid.Cols - 1, Col + Reach); C++)
                        Closed[(R * Grid.Cols) + C] |= ((R - Row) * (R - Row)) + ((C - Col) * (C - Col)) <= Reach * Reach;
                }
            }
        }

        /// <summary>
        /// Closes the ground within a distance of a line.
        /// </summary>
        private static void Close
            (
            WaterElevationGridBuilder.ElevationGrid Grid,
            bool[] Closed,
            IReadOnlyList<(double X, double Y)> Line,
            double WithinM
            )
        {
            (double Row, double Col)[] Places = Line.Select(Place => Grid.ToCell(Place.X, Place.Y)).ToArray();
            // One place is a line that ends where it starts.
            if (Places.Length == 1)
                Places = [Places[0], Places[0]];

            double Within = WithinM / Grid.CellSizeM;
            for (int Index = 1; Index < Places.Length; Index++)
            {
                (double Row, double Col)[] Side = [Places[Index - 1], Places[Index]];
                ForEachCell(Grid, Side, Within, (Row, Col) =>
                {
                    if (ExitRoads.DistanceTo(Side, Row, Col) <= Within)
                        Closed[(Row * Grid.Cols) + Col] = true;
                });
            }
        }

        private static void ForEachCell
            (
            WaterElevationGridBuilder.ElevationGrid Grid,
            (double Row, double Col)[] Around,
            double Within,
            Action<int, int> Do
            )
        {
            int LastRow = (int)Math.Min(Grid.Rows - 1, Around.Max(Place => Place.Row) + Within);
            int LastCol = (int)Math.Min(Grid.Cols - 1, Around.Max(Place => Place.Col) + Within);
            for (int Row = (int)Math.Max(0, Around.Min(Place => Place.Row) - Within); Row <= LastRow; Row++)
            {
                for (int Col = (int)Math.Max(0, Around.Min(Place => Place.Col) - Within); Col <= LastCol; Col++)
                    Do(Row, Col);
            }
        }
    }
}
