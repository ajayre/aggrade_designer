using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;

using HaulBuilder;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Turns the haul engine's result into what Designer draws, saves and exports.
    /// The engine reports the route and how much each blade-down run moves. This drives that route over the
    /// same survey points to find the ground after every haul, and checks the end against the engine's own.
    /// </summary>
    internal static class HaulPlanConverter
    {
        /// <summary>Blade text with the blade in the ground.</summary>
        public const string BLADE_DOWN = "DOWN";

        /// <summary>Blade text with the blade raised.</summary>
        public const string BLADE_UP = "UP";

        // The engine works along its lanes in stretches this long, and eases the blade up over the last one.
        private const double STRETCH_M = 0.6;

        private const double WORST_DISAGREEMENT_M = 0.0005;
        private const double CHANGE_STEPS_PER_M = 100000.0;
        private const double SMALLEST_CHANGE_M = 0.5 / CHANGE_STEPS_PER_M;

        private const double WORKING_POINT_EVERY_M = 2.5;
        private const double TURNING_POINT_EVERY_M = 2.0;
        private const double STRAIGHT_POINT_EVERY_M = 20.0;

        private const int LONGEST_PICTURE_EDGE_PX = 4096;
        private const int MOST_PIXELS_PER_BIN = 24;

        private const int HAULS_PER_REPORT = 20;

        private const int ARROW_CELL_BINS = 4;
        private const double WEAKEST_ARROW_SHARE = 0.02;

        /// <summary>
        /// Converts an engine result.
        /// </summary>
        /// <param name="Result">Engine result.</param>
        /// <param name="Design">Design grid the engine's survey points came from.</param>
        /// <param name="Progress">Receives how much is done, 0 to 1, and what is being worked on.</param>
        /// <returns>Haul data for the views and exports.</returns>
        public static HaulData Convert
            (
            HaulBuilderResult Result,
            DesignGrid Design,
            IProgress<HaulProgress>? Progress = null
            )
        {
            HaulData Data = new HaulData();
            HaulPersistedPayload Payload = Data.Payload;
            Payload.Messages.Add(Result.Summary());
            if (Result.HaulCount == 0)
                return Data;

            Progress?.Report(new HaulProgress(0.0, "Laying out the haul grid"));
            Field Field = LayOut(Result, Design);
            HaulGrid Grid = Field.Grid;
            Payload.Grid = Grid;
            Payload.PixelsPerBin = Math.Clamp(
                LONGEST_PICTURE_EDGE_PX / Math.Max(Grid.Width, Grid.Height),
                1,
                MOST_PIXELS_PER_BIN);
            Payload.BladeWidthM = Result.Options.BladeWidthMm / 1000.0;
            for (int Haul = 0; Haul < Result.HaulCount; Haul++)
                Payload.OrderedPasses.Add(new HaulPassDto { LoadBcy = Result.Loads[Haul] });

            Dictionary<int, double[]> DepthByRun = MoveDirt(Result, Field, Payload.OrderedPasses, Progress);
            Progress?.Report(new HaulProgress(0.8, $"Placing the waypoints of {Result.HaulCount:N0} hauls"));
            AddRoute(Result, Grid, DepthByRun, Payload);
            Progress?.Report(new HaulProgress(0.9, "Drawing the haul arrows"));
            HaulFlowField Flow = BuildFlow(Grid, Payload.OrderedPasses, out HaulGrid ArrowGrid);
            Payload.FlowField = HaulFlowFieldCodec.Encode(ArrowGrid, Flow);
            Payload.DieselCost = Result.DieselCost;
            Payload.CutFillRatio = Result.Options.CutFillRatio;
            Payload.KeepOut = Result.Options.KeepOut
                .Select(Ring => new HaulKeepOutDto
                {
                    X = Ring.Select(Corner => Corner.X).ToList(),
                    Y = Ring.Select(Corner => Corner.Y).ToList(),
                    IsIgnored = Design.Ignored.HasRing(Ring)
                })
                .ToList();
            Payload.WaterExits = Result.Options.FieldExits
                .Select(Exit => new HaulKeepOutDto
                {
                    X = Exit.Select(Place => Place.X).ToList(),
                    Y = Exit.Select(Place => Place.Y).ToList()
                })
                .ToList();
            if (Result.Options.Pivot is CenterPivot Pivot)
            {
                UTM.ToLatLon(Grid.Zone, Grid.IsNorthern, Pivot.X, Pivot.Y, out double Latitude, out double Longitude);
                Payload.Pivot = new HaulPivotDto
                {
                    Latitude = Latitude,
                    Longitude = Longitude,
                    ArmM = Result.PivotArmM,
                    ArmWidthM = Pivot.ArmWidthFt * FieldConstants.METERS_PER_FOOT,
                    AskedArmM = Pivot.ArmLengthFt * FieldConstants.METERS_PER_FOOT,
                    KeepAwayM = Pivot.PointClearanceFt * FieldConstants.METERS_PER_FOOT,
                    Stops = Result.PivotStops
                        .Select(Stop => new HaulPivotStopDto
                        {
                            FirstHaul = Stop.FirstHaul,
                            LastHaul = Stop.LastHaul,
                            BearingDeg = Stop.BearingDeg,
                            TurnDeg = Stop.TurnDeg
                        })
                        .ToList()
                };
            }

            Payload.Finish = new HaulFinishDto
            {
                ToleranceMm = Result.Options.ToleranceMm,
                FinishedShare = Result.FinishedShare,
                LeftPerAcreBcy = Result.LeftPerAcre,
                OutOfReachBcy = Result.CutOutOfReachBcy,
                LeftToCutBcy = Result.CutLeftBcy - Result.CutOutOfReachBcy,
                LeftToFillBcy = Result.FillLeftBcy,
                ShortBcy = Result.LeftLowM > 0.0 ? -Result.SurplusBcy : 0.0,
                LeftLowMm = Result.LeftLowM * 1000.0,
                StopBcyPerAcre = Result.Options.StopBcyPerAcre,
                StopReason = Result.StopReason
            };
            return Data;
        }

        /// <summary>
        /// Lays out the ground before the first haul, without the hauls.
        /// </summary>
        /// <param name="Result">Engine result.</param>
        /// <param name="Design">Design grid the engine's survey points came from.</param>
        /// <returns>Existing ground, and the finished ground with the roads and pads built.</returns>
        public static HaulGrid ToGround
            (
            HaulBuilderResult Result,
            DesignGrid Design
            )
        {
            return LayOut(Result, Design).Grid;
        }

        /// <summary>The survey points, and the grid cell each one is drawn in.</summary>
        private sealed class Field
        {
            /// <summary>Ground before the first haul.</summary>
            public required HaulGrid Grid { get; init; }

            /// <summary>Cell of each survey point, as row times width plus column.</summary>
            public required int[] CellOfPoint { get; init; }

            /// <summary>Survey point of each cell, or -1.</summary>
            public required int[] PointOfCell { get; init; }

            /// <summary>
            /// Height of each point above where the plan means to leave it, in metres. Changes as dirt is moved.
            /// That is the design, or lower when the field is short of dirt.
            /// </summary>
            public required double[] AboveM { get; init; }

            /// <summary>Area one survey point stands for, in square metres.</summary>
            public required double PointAreaM2 { get; init; }
        }

        /// <summary>
        /// Puts every survey point in a grid cell of its own.
        /// </summary>
        /// <param name="Result">Engine result.</param>
        /// <param name="Design">Design grid the points came from.</param>
        /// <returns>Points and grid.</returns>
        private static Field LayOut
            (
            HaulBuilderResult Result,
            DesignGrid Design
            )
        {
            IReadOnlyList<SurfacePoint> Points = Result.Surface;
            // The same bins in the same order as the AGD file the engine read.
            List<GridBinData> Bins = Design.Bins
                .Where(Bin => Bin.Valid && Bin.ExistingM != FieldConstants.BIN_NO_DATA_SENTINEL)
                .OrderBy(Bin => (Bin.Y * Design.Width) + Bin.X)
                .ToList();
            double PointAreaM2 = Result.Acres * HaulBuilder.Constants.M2_PER_ACRE / Points.Count;
            int[] Cols = new int[Points.Count];
            int[] Rows = new int[Points.Count];
            double[] ExistingM = new double[Points.Count];
            double SizeM;
            double OriginX;
            double OriginY;
            if (Bins.Count == Points.Count)
            {
                SizeM = Design.BinSizeM;
                OriginX = Design.OriginEastingM;
                OriginY = Design.OriginNorthingM;
                for (int Index = 0; Index < Points.Count; Index++)
                {
                    Cols[Index] = Bins[Index].X;
                    Rows[Index] = Bins[Index].Y;
                    ExistingM[Index] = Bins[Index].ExistingM;
                }
            }
            else
            {
                // The survey was coarse, so the engine filled in points between. They sit on a square grid of their own.
                SizeM = Math.Sqrt(PointAreaM2);
                OriginX = Points.Min(Point => Point.X) - (SizeM * 0.5);
                OriginY = Points.Min(Point => Point.Y) - (SizeM * 0.5);
                double ReachM = 1.5 * Math.Sqrt(Result.Acres * HaulBuilder.Constants.M2_PER_ACRE / Bins.Count);
                for (int Index = 0; Index < Points.Count; Index++)
                {
                    Cols[Index] = (int)Math.Floor((Points[Index].X - OriginX) / SizeM);
                    Rows[Index] = (int)Math.Floor((Points[Index].Y - OriginY) / SizeM);
                    ExistingM[Index] = GroundBetweenBins(Design, Points[Index].X, Points[Index].Y, ReachM);
                }
            }

            int FirstCol = Cols.Min();
            int FirstRow = Rows.Min();
            int Width = Cols.Max() - FirstCol + 1;
            int Height = Rows.Max() - FirstRow + 1;
            double[,] Existing = new double[Height, Width];
            double[,] Target = new double[Height, Width];
            bool[,] Valid = new bool[Height, Width];
            int[] CellOfPoint = new int[Points.Count];
            int[] PointOfCell = new int[Width * Height];
            Array.Fill(PointOfCell, -1);
            for (int Index = 0; Index < Points.Count; Index++)
            {
                int Col = Cols[Index] - FirstCol;
                int Row = Rows[Index] - FirstRow;
                int Cell = (Row * Width) + Col;
                if (PointOfCell[Cell] >= 0)
                    throw new InvalidOperationException("Two survey points share one grid cell, so the haul cannot be drawn.");

                CellOfPoint[Index] = Cell;
                PointOfCell[Cell] = Index;
                Existing[Row, Col] = ExistingM[Index];
                Target[Row, Col] = ExistingM[Index] - Points[Index].StartM;
                Valid[Row, Col] = true;
            }

            return new Field
            {
                Grid = new HaulGrid(
                    SizeM,
                    Width,
                    Height,
                    OriginX + (FirstCol * SizeM),
                    OriginY + (FirstRow * SizeM),
                    Design.UtmZone,
                    Design.UtmNorth,
                    Existing,
                    Target,
                    Valid),
                CellOfPoint = CellOfPoint,
                PointOfCell = PointOfCell,
                AboveM = Points.Select(Point => Point.StartM + Point.LeftLowM).ToArray(),
                PointAreaM2 = PointAreaM2
            };
        }

        /// <summary>
        /// Reads the ground between coarse design bins, weighted by nearness.
        /// </summary>
        /// <param name="Design">Design grid.</param>
        /// <param name="X">Easting in metres.</param>
        /// <param name="Y">Northing in metres.</param>
        /// <param name="ReachM">How far to look for bins, in metres.</param>
        /// <returns>Ground height in metres.</returns>
        private static double GroundBetweenBins
            (
            DesignGrid Design,
            double X,
            double Y,
            double ReachM
            )
        {
            int Cells = (int)Math.Ceiling(ReachM / Design.BinSizeM);
            int MiddleX = (int)Math.Floor((X - Design.OriginEastingM) / Design.BinSizeM);
            int MiddleY = (int)Math.Floor((Y - Design.OriginNorthingM) / Design.BinSizeM);
            // A point at the edge can be a little further than usual from its nearest bin.
            for (int Reach = Cells; Reach <= Cells * 4; Reach *= 2)
            {
                double Sum = 0.0;
                double Weight = 0.0;
                for (int By = MiddleY - Reach; By <= MiddleY + Reach; By++)
                {
                    for (int Bx = MiddleX - Reach; Bx <= MiddleX + Reach; Bx++)
                    {
                        if (!Design.TryGetValidBin(Bx, By, out GridBinData Bin) || Bin.ExistingM == FieldConstants.BIN_NO_DATA_SENTINEL)
                            continue;

                        double Dx = (Bx - MiddleX) * Design.BinSizeM;
                        double Dy = (By - MiddleY) * Design.BinSizeM;
                        double Near = 1.0 / ((Dx * Dx) + (Dy * Dy) + 0.001);
                        Sum += Near * Bin.ExistingM;
                        Weight += Near;
                    }
                }

                if (Weight > 0.0)
                    return Sum / Weight;
            }

            throw new InvalidOperationException("The haul plan covers ground the design does not have.");
        }

        /// <summary>
        /// Drives every blade-down run in order and records what it does to the ground.
        /// </summary>
        /// <param name="Result">Engine result.</param>
        /// <param name="Field">Points and grid. Its heights end up as the finished ground.</param>
        /// <param name="Passes">Hauls that receive their changed cells and end points.</param>
        /// <param name="Progress">Receives how much is done, 0 to 1, and what is being worked on.</param>
        /// <returns>Mean depth in metres of each stretch, for each run.</returns>
        private static Dictionary<int, double[]> MoveDirt
            (
            HaulBuilderResult Result,
            Field Field,
            List<HaulPassDto> Passes,
            IProgress<HaulProgress>? Progress
            )
        {
            IReadOnlyList<RoutePoint> Route = Result.Route;
            Dictionary<int, double[]> DepthByRun = new Dictionary<int, double[]>();
            List<int> Cells = new List<int>();
            List<float> Changes = new List<float>();
            bool[] HasCut = new bool[Passes.Count];
            bool[] HasFill = new bool[Passes.Count];
            int At = 0;
            for (int Index = 0; Index < Result.Runs.Count; Index++)
            {
                RouteRun Run = Result.Runs[Index];
                HaulPassDto Pass = Passes[Run.Haul - 1];
                while (Route[At].Run != Run.Run)
                    At++;
                // The run starts where the machine was when the blade went down.
                RoutePoint First = Route[At - 1];
                while (At + 1 < Route.Count && Route[At + 1].Run == Run.Run)
                    At++;
                RoutePoint Last = Route[At];

                if (Run.Phase != RoutePhase.Grade)
                {
                    DepthByRun[Run.Run] = Sweep(Result, Field, Run, First, Last, Cells, Changes);
                    if (Run.Phase == RoutePhase.Cut)
                    {
                        if (!HasCut[Run.Haul - 1])
                            (Pass.CutStartX, Pass.CutStartY) = (First.X, First.Y);
                        HasCut[Run.Haul - 1] = true;
                        (Pass.CutEndX, Pass.CutEndY) = (Last.X, Last.Y);
                    }
                    else
                    {
                        if (!HasFill[Run.Haul - 1])
                            (Pass.FillStartX, Pass.FillStartY) = (First.X, First.Y);
                        HasFill[Run.Haul - 1] = true;
                        (Pass.FillEndX, Pass.FillEndY) = (Last.X, Last.Y);
                    }
                }

                if (Index == Result.Runs.Count - 1 || Result.Runs[Index + 1].Haul != Run.Haul)
                {
                    Pass.Cells = Cells.ToArray();
                    Pass.ChangeM = Changes.ToArray();
                    if (Run.Haul % HAULS_PER_REPORT == 0)
                    {
                        Progress?.Report(new HaulProgress(
                            0.1 + (0.7 * Run.Haul / Passes.Count),
                            $"Working out the ground after haul {Run.Haul:N0} of {Passes.Count:N0}"));
                    }

                    Cells.Clear();
                    Changes.Clear();
                }
            }

            for (int Index = 0; Index < Field.AboveM.Length; Index++)
            {
                if (Math.Abs(Field.AboveM[Index] - Result.Surface[Index].EndM - Result.Surface[Index].LeftLowM) > WORST_DISAGREEMENT_M)
                    throw new InvalidOperationException("The haul drawn from the route does not end at the haul engine's finished ground.");
            }

            return DepthByRun;
        }

        /// <summary>
        /// Cuts or fills along one run, by the engine's own rules.
        /// </summary>
        /// <param name="Result">Engine result.</param>
        /// <param name="Field">Points and grid.</param>
        /// <param name="Run">Run to drive.</param>
        /// <param name="First">Where the blade goes down.</param>
        /// <param name="Last">Where the blade comes up.</param>
        /// <param name="Cells">Receives the changed cells.</param>
        /// <param name="Changes">Receives the height change of each cell in metres.</param>
        /// <returns>Mean depth of each stretch in metres.</returns>
        private static double[] Sweep
            (
            HaulBuilderResult Result,
            Field Field,
            RouteRun Run,
            RoutePoint First,
            RoutePoint Last,
            List<int> Cells,
            List<float> Changes
            )
        {
            HaulGrid Grid = Field.Grid;
            bool Cutting = Run.Phase == RoutePhase.Cut;
            double LiftM = Result.Options.MaxDepthMm / 1000.0;
            double LengthM = Math.Sqrt(((Last.X - First.X) * (Last.X - First.X)) + ((Last.Y - First.Y) * (Last.Y - First.Y)));
            double Ux = (Last.X - First.X) / LengthM;
            double Uy = (Last.Y - First.Y) / LengthM;
            double HalfM = Run.WidthM * 0.5;
            double YardsPerM = Field.PointAreaM2 * HaulBuilder.Constants.M3_TO_CY * (Cutting ? 1.0 : Result.Options.CutFillRatio);

            // One cell to spare on every side, because a point need not be at the middle of its cell.
            int FirstCol = Math.Max(0, (int)Math.Floor((Math.Min(First.X, Last.X) - HalfM - Grid.MinX) / Grid.GridSizeM) - 1);
            int LastCol = Math.Min(Grid.Width - 1, (int)Math.Floor((Math.Max(First.X, Last.X) + HalfM - Grid.MinX) / Grid.GridSizeM) + 1);
            int FirstRow = Math.Max(0, (int)Math.Floor((Math.Min(First.Y, Last.Y) - HalfM - Grid.MinY) / Grid.GridSizeM) - 1);
            int LastRow = Math.Min(Grid.Height - 1, (int)Math.Floor((Math.Max(First.Y, Last.Y) + HalfM - Grid.MinY) / Grid.GridSizeM) + 1);
            List<int>[] Stretches = new List<int>[(int)(LengthM / STRETCH_M) + 1];
            for (int Row = FirstRow; Row <= LastRow; Row++)
            {
                for (int Col = FirstCol; Col <= LastCol; Col++)
                {
                    int Point = Field.PointOfCell[(Row * Grid.Width) + Col];
                    if (Point < 0)
                        continue;

                    double Dx = Result.Surface[Point].X - First.X;
                    double Dy = Result.Surface[Point].Y - First.Y;
                    double Along = (Dx * Ux) + (Dy * Uy);
                    double Across = (Dy * Ux) - (Dx * Uy);
                    if (Along < 0.0 || Along >= LengthM || Math.Abs(Across) > HalfM)
                        continue;

                    int Stretch = (int)(Along / STRETCH_M);
                    Stretches[Stretch] ??= new List<int>();
                    Stretches[Stretch].Add(Point);
                }
            }

            double[] DepthM = new double[Stretches.Length];
            double Moved = 0.0;
            for (int Stretch = 0; Stretch < Stretches.Length; Stretch++)
            {
                List<int> Under = Stretches[Stretch];
                if (Under == null)
                    continue;

                // The blade follows whichever surface most of it is over.
                int Over = Under
                    .GroupBy(Point => Result.Surface[Point].Surface)
                    .OrderByDescending(Group => Group.Count())
                    .ThenBy(Group => Group.Key == Run.Surface ? 0 : 1)
                    .ThenBy(Group => Group.Key)
                    .First()
                    .Key;
                List<(int Point, double Depth)> Bite = new List<(int Point, double Depth)>();
                foreach (int Point in Under)
                {
                    double Need = Cutting ? Field.AboveM[Point] : -Field.AboveM[Point];
                    if (Result.Surface[Point].Surface == Over && Need > 0.0)
                        Bite.Add((Point, Math.Min(LiftM, Need)));
                }

                double Yards = Bite.Sum(Part => Part.Depth) * YardsPerM;
                if (Yards <= 0.0)
                    continue;

                double Share = Math.Min(1.0, (Run.Bcy - Moved) / Yards);
                foreach ((int Point, double Depth) in Bite)
                {
                    double Change = (Cutting ? -Depth : Depth) * Share;
                    Field.AboveM[Point] += Change;
                    if (Math.Abs(Change) < SMALLEST_CHANGE_M)
                        continue;

                    Cells.Add(Field.CellOfPoint[Point]);
                    Changes.Add((float)(Math.Round(Change * CHANGE_STEPS_PER_M) / CHANGE_STEPS_PER_M));
                }

                DepthM[Stretch] = Bite.Average(Part => Part.Depth) * Share;
                Moved += Yards * Share;
                if (Share < 1.0)
                    break;
            }

            return DepthM;
        }

        /// <summary>
        /// Adds the waypoints, and the distance and time of each haul.
        /// </summary>
        /// <param name="Result">Engine result.</param>
        /// <param name="Grid">Haul grid, for its UTM zone.</param>
        /// <param name="DepthByRun">Mean depth of each stretch of each run in metres.</param>
        /// <param name="Payload">Plan that receives them.</param>
        private static void AddRoute
            (
            HaulBuilderResult Result,
            HaulGrid Grid,
            Dictionary<int, double[]> DepthByRun,
            HaulPersistedPayload Payload
            )
        {
            IReadOnlyList<RoutePoint> Route = Result.Route;
            double[] SecondsByHaul = new double[Result.HaulCount];
            HaulGuidanceTimeDto Time = new HaulGuidanceTimeDto();
            double SinceKeptM = 0.0;
            double AlongRunM = 0.0;
            for (int Index = 0; Index < Route.Count; Index++)
            {
                RoutePoint Point = Route[Index];
                double StepM = 0.0;
                if (Index > 0)
                {
                    RoutePoint Before = Route[Index - 1];
                    StepM = Math.Sqrt(((Point.X - Before.X) * (Point.X - Before.X)) + ((Point.Y - Before.Y) * (Point.Y - Before.Y)));
                    double Seconds = StepM / (SpeedMph(Point, Result.Options) * HaulBuilder.Constants.MPH_TO_MPS) / Result.Options.FieldEfficiency;
                    SecondsByHaul[Point.Haul - 1] += Seconds;
                    AddTime(Time, Point, Seconds);
                    Time.TurnCount += Point.Turning && !Before.Turning ? 1 : 0;
                    AlongRunM = Point.BladeDown && Before.Run == Point.Run ? AlongRunM + StepM : StepM;
                }

                if (Point.Phase == RoutePhase.Haul)
                    Payload.OrderedPasses[Point.Haul - 1].HaulDistanceM += StepM;

                SinceKeptM += StepM;
                double EveryM = Point.BladeDown ? WORKING_POINT_EVERY_M : Point.Turning ? TURNING_POINT_EVERY_M : STRAIGHT_POINT_EVERY_M;
                bool Ends = Index == 0 || Index == Route.Count - 1 || !SameWork(Point, Route[Index + 1]) || !SameWork(Point, Route[Index - 1]);
                if (!Ends && SinceKeptM < EveryM)
                    continue;

                SinceKeptM = 0.0;
                double X = Math.Round(Point.X, 3);
                double Y = Math.Round(Point.Y, 3);
                UTM.ToLatLon(Grid.Zone, Grid.IsNorthern, X, Y, out double Lat, out double Lon);
                Payload.GuidancePoints.Add(new HaulGuidancePointDto
                {
                    Seq = Payload.GuidancePoints.Count + 1,
                    PassNo = Point.Haul,
                    Action = Index == 0 ? "START" : ActionText(Point),
                    Blade = Point.BladeDown ? BLADE_DOWN : BLADE_UP,
                    X = X,
                    Y = Y,
                    Lat = Lat,
                    Lon = Lon,
                    DepthMm = Math.Round(DepthAt(DepthByRun, Point.Run, AlongRunM) * 1000.0, 1),
                    HeadingDeg = Math.Round(Point.HeadingDeg, 2)
                });
            }

            double MovedBcy = 0.0;
            for (int Haul = 0; Haul < Result.HaulCount; Haul++)
            {
                HaulPassDto Pass = Payload.OrderedPasses[Haul];
                Payload.CutFillPairs.Add(new HaulCutFillPairDto
                {
                    Order = Haul + 1,
                    LoadBcy = Pass.LoadBcy,
                    HaulDistanceM = Pass.HaulDistanceM,
                    TotalCutBcyBefore = MovedBcy,
                    TotalFillBcyBefore = MovedBcy,
                    RouteTimeSeconds = SecondsByHaul[Haul]
                });
                MovedBcy += Pass.LoadBcy;
            }

            Time.TotalSeconds = SecondsByHaul.Sum();
            Payload.GuidanceTime = Time;
        }

        /// <summary>
        /// Tells whether two neighbouring route points belong to the same piece of work.
        /// </summary>
        /// <param name="A">One point.</param>
        /// <param name="B">The other point.</param>
        /// <returns>True when nothing changes between them.</returns>
        private static bool SameWork
            (
            RoutePoint A,
            RoutePoint B
            )
        {
            return A.Haul == B.Haul && A.Phase == B.Phase && A.Turning == B.Turning && A.Run == B.Run;
        }

        /// <summary>
        /// Reads the working depth at a distance along a run.
        /// </summary>
        /// <param name="DepthByRun">Mean depth of each stretch of each run in metres.</param>
        /// <param name="Run">Run number, or 0 with the blade up.</param>
        /// <param name="AlongM">Distance from where the blade went down, in metres.</param>
        /// <returns>Depth in metres. Zero with the blade up or while grading.</returns>
        private static double DepthAt
            (
            Dictionary<int, double[]> DepthByRun,
            int Run,
            double AlongM
            )
        {
            if (!DepthByRun.TryGetValue(Run, out double[]? DepthM))
                return 0.0;

            // The point ends the stretch that leads up to it.
            int Stretch = (int)Math.Ceiling((AlongM - 0.01) / STRETCH_M) - 1;
            return DepthM[Math.Clamp(Stretch, 0, DepthM.Length - 1)];
        }

        /// <summary>
        /// Names what the machine does on the way to a route point.
        /// </summary>
        /// <param name="Point">Route point.</param>
        /// <returns>Action text used by the views and AgGrade Field.</returns>
        private static string ActionText
            (
            RoutePoint Point
            )
        {
            return Point.Phase switch
            {
                RoutePhase.Return => "RETURN",
                RoutePhase.Haul => "HAUL",
                // The blade is lifted to cross a road in the middle of a run.
                _ when !Point.BladeDown => "MOVE",
                RoutePhase.Cut => "CUT",
                RoutePhase.Fill => "FILL",
                _ => "GRADE"
            };
        }

        /// <summary>
        /// Speed on the way to a route point.
        /// </summary>
        /// <param name="Point">Route point.</param>
        /// <param name="Options">Engine options.</param>
        /// <returns>Speed in miles per hour.</returns>
        private static double SpeedMph
            (
            RoutePoint Point,
            HaulBuilderOptions Options
            )
        {
            double Straight = Point.Phase switch
            {
                RoutePhase.Cut => Options.CutSpeedMph,
                RoutePhase.Fill => Options.FillSpeedMph,
                RoutePhase.Grade => Options.GradeSpeedMph,
                RoutePhase.Haul => Options.LoadedTravelSpeedMph,
                _ => Options.UnloadedTravelSpeedMph
            };
            return Point.Turning ? Math.Min(Straight, Options.TurnSpeedMph) : Straight;
        }

        /// <summary>
        /// Adds driving time under the right heading.
        /// </summary>
        /// <param name="Time">Totals to add to.</param>
        /// <param name="Point">Route point the time was spent getting to.</param>
        /// <param name="Seconds">Time in seconds.</param>
        private static void AddTime
            (
            HaulGuidanceTimeDto Time,
            RoutePoint Point,
            double Seconds
            )
        {
            if (Point.Turning)
                Time.TurningSeconds += Seconds;
            else if (Point.Phase == RoutePhase.Cut)
                Time.LoadingSeconds += Seconds;
            else if (Point.Phase == RoutePhase.Fill)
                Time.DumpingSeconds += Seconds;
            else if (Point.Phase == RoutePhase.Grade)
                Time.GradingSeconds += Seconds;
            else if (Point.Phase == RoutePhase.Haul)
                Time.HaulingSeconds += Seconds;
            else
                Time.ReturningSeconds += Seconds;
        }

        /// <summary>
        /// Works out which way dirt moves over the field, from where each haul digs to where it dumps.
        /// </summary>
        /// <param name="Grid">Haul grid.</param>
        /// <param name="Passes">Hauls with their changed cells.</param>
        /// <param name="ArrowGrid">Receives the coarser grid the arrows sit on.</param>
        /// <returns>Direction of movement in each arrow cell.</returns>
        private static HaulFlowField BuildFlow
            (
            HaulGrid Grid,
            List<HaulPassDto> Passes,
            out HaulGrid ArrowGrid
            )
        {
            int Width = ((Grid.Width - 1) / ARROW_CELL_BINS) + 1;
            int Height = ((Grid.Height - 1) / ARROW_CELL_BINS) + 1;
            double[,] Fx = new double[Height, Width];
            double[,] Fy = new double[Height, Width];
            double[,] Magnitude = new double[Height, Width];
            bool[,] HasArrow = new bool[Height, Width];
            bool[,] Valid = new bool[Height, Width];
            for (int Row = 0; Row < Grid.Height; Row++)
            {
                for (int Col = 0; Col < Grid.Width; Col++)
                    Valid[Row / ARROW_CELL_BINS, Col / ARROW_CELL_BINS] |= Grid.Valid[Row, Col];
            }

            foreach (HaulPassDto Pass in Passes)
            {
                (double X, double Y) Cut = Middle(Grid, Pass, -1.0);
                (double X, double Y) Fill = Middle(Grid, Pass, 1.0);
                for (int Index = 0; Index < Pass.Cells.Length; Index++)
                {
                    int Row = Pass.Cells[Index] / Grid.Width;
                    int Col = Pass.Cells[Index] % Grid.Width;
                    double Dx = Pass.ChangeM[Index] < 0.0f ? Fill.X - Col : Col - Cut.X;
                    double Dy = Pass.ChangeM[Index] < 0.0f ? Fill.Y - Row : Row - Cut.Y;
                    double Length = Math.Sqrt((Dx * Dx) + (Dy * Dy));
                    if (Length < 1e-6)
                        continue;

                    double Weight = Math.Abs(Pass.ChangeM[Index]) / Length;
                    Fx[Row / ARROW_CELL_BINS, Col / ARROW_CELL_BINS] += Dx * Weight;
                    Fy[Row / ARROW_CELL_BINS, Col / ARROW_CELL_BINS] += Dy * Weight;
                }
            }

            double Strongest = 0.0;
            for (int Row = 0; Row < Height; Row++)
            {
                for (int Col = 0; Col < Width; Col++)
                {
                    Magnitude[Row, Col] = Math.Sqrt((Fx[Row, Col] * Fx[Row, Col]) + (Fy[Row, Col] * Fy[Row, Col]));
                    Strongest = Math.Max(Strongest, Magnitude[Row, Col]);
                }
            }

            for (int Row = 0; Row < Height; Row++)
            {
                for (int Col = 0; Col < Width; Col++)
                {
                    if (!Valid[Row, Col] || Magnitude[Row, Col] <= Strongest * WEAKEST_ARROW_SHARE)
                        continue;

                    HasArrow[Row, Col] = true;
                    Fx[Row, Col] /= Magnitude[Row, Col];
                    Fy[Row, Col] /= Magnitude[Row, Col];
                }
            }

            ArrowGrid = new HaulGrid(
                Grid.GridSizeM * ARROW_CELL_BINS,
                Width,
                Height,
                Grid.MinX,
                Grid.MinY,
                Grid.Zone,
                Grid.IsNorthern,
                new double[Height, Width],
                new double[Height, Width],
                Valid);
            return new HaulFlowField(Fx, Fy, Magnitude, HasArrow, "plan");
        }

        /// <summary>
        /// Finds the middle of a haul's cut or fill, in grid cells.
        /// </summary>
        /// <param name="Grid">Haul grid.</param>
        /// <param name="Pass">Haul.</param>
        /// <param name="Sign">-1 for the cut, 1 for the fill.</param>
        /// <returns>Column and row of the middle.</returns>
        private static (double X, double Y) Middle
            (
            HaulGrid Grid,
            HaulPassDto Pass,
            double Sign
            )
        {
            double X = 0.0;
            double Y = 0.0;
            double Total = 0.0;
            for (int Index = 0; Index < Pass.Cells.Length; Index++)
            {
                double Weight = Math.Max(0.0, Pass.ChangeM[Index] * Sign);
                X += Weight * (Pass.Cells[Index] % Grid.Width);
                Y += Weight * (Pass.Cells[Index] / Grid.Width);
                Total += Weight;
            }

            return Total > 0.0 ? (X / Total, Y / Total) : (0.0, 0.0);
        }
    }
}
