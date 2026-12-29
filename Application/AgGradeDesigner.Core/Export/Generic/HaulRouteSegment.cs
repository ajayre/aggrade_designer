using AgGradeDesigner.Core.Haul;

namespace AgGradeDesigner.Core.Export.Generic
{
    /// <summary>
    /// One stretch of a haul in which the machine does one thing.
    /// </summary>
    public sealed class HaulRouteSegment
    {
        /// <summary>Activity while digging.</summary>
        public const string CUT = "cut";

        /// <summary>Activity while dumping.</summary>
        public const string FILL = "fill";

        /// <summary>
        /// Creates a segment.
        /// </summary>
        /// <param name="Trip">Haul number from 1.</param>
        /// <param name="Number">Segment number in the haul, from 1.</param>
        /// <param name="Activity">What the machine does, in lower case.</param>
        /// <param name="Points">Waypoints in driving order.</param>
        private HaulRouteSegment
            (
            int Trip,
            int Number,
            string Activity,
            List<HaulGuidancePointDto> Points
            )
        {
            this.Trip = Trip;
            this.Number = Number;
            this.Activity = Activity;
            this.Points = Points;
        }

        /// <summary>Haul number from 1.</summary>
        public int Trip { get; }

        /// <summary>Segment number in the haul, from 1.</summary>
        public int Number { get; }

        /// <summary>What the machine does: return, cut, haul, fill, grade, or move.</summary>
        public string Activity { get; }

        /// <summary>Waypoints in driving order, from where the last segment ended.</summary>
        public IReadOnlyList<HaulGuidancePointDto> Points { get; }

        /// <summary>Whether dirt is dug or dumped.</summary>
        public bool MovesDirt => Activity == CUT || Activity == FILL;

        /// <summary>Dirt dug or dumped, in bank cubic yards.</summary>
        public double VolumeBcy { get; private set; }

        /// <summary>Dirt in the bowl at the end, in bank cubic yards.</summary>
        public double LoadBcy { get; private set; }

        /// <summary>Height of the blade's edge at each waypoint in metres. Empty unless dirt is moved.</summary>
        public IReadOnlyList<double> BladeM { get; private set; } = Array.Empty<double>();

        /// <summary>
        /// Splits a haul plan into segments.
        /// </summary>
        /// <param name="Data">Haul plan.</param>
        /// <returns>Segments in driving order.</returns>
        static public IReadOnlyList<HaulRouteSegment> FromPlan
            (
            HaulData Data
            )
        {
            List<HaulRouteSegment> All = new List<HaulRouteSegment>();
            HaulGrid Ground = Data.Grid.WithOwnGround();
            HaulGuidancePointDto? Before = null;
            for (int Haul = 0; Haul < Data.Payload.OrderedPasses.Count; Haul++)
            {
                List<HaulRouteSegment> Trip = new List<HaulRouteSegment>();
                foreach (HaulGuidancePointDto Point in Data.GuidanceAtStep(Haul))
                {
                    // A waypoint's action is what happens on the way to it, so a segment starts at the waypoint before.
                    string Activity = Point.Action.ToLowerInvariant();
                    if (Before != null)
                    {
                        if (Trip.Count == 0 || Trip[Trip.Count - 1].Activity != Activity)
                            Trip.Add(new HaulRouteSegment(Haul + 1, Trip.Count + 1, Activity, new List<HaulGuidancePointDto> { Before }));
                        ((List<HaulGuidancePointDto>)Trip[Trip.Count - 1].Points).Add(Point);
                    }

                    Before = Point;
                }

                HaulPassDto Pass = Data.Payload.OrderedPasses[Haul];
                MeasureVolumes(Trip, Pass, Ground);
                for (int Index = 0; Index < Pass.Cells.Length; Index++)
                    Ground.Existing[Pass.Cells[Index] / Ground.Width, Pass.Cells[Index] % Ground.Width] += Pass.ChangeM[Index];

                // The blade's edge leaves the finished ground behind it, whether it digs or spreads.
                foreach (HaulRouteSegment Segment in Trip.Where(Segment => Segment.MovesDirt))
                    Segment.BladeM = Segment.Points.Select(Point => GroundAt(Ground, Point.X, Point.Y)).ToList();
                All.AddRange(Trip);
            }

            return All;
        }

        /// <summary>
        /// Shares a haul's load over the segments that dig and dump it, by the ground each one changed.
        /// </summary>
        /// <param name="Trip">Segments of the haul.</param>
        /// <param name="Pass">Haul with its changed cells.</param>
        /// <param name="Grid">Haul grid.</param>
        static private void MeasureVolumes
            (
            List<HaulRouteSegment> Trip,
            HaulPassDto Pass,
            HaulGrid Grid
            )
        {
            foreach (string Activity in new[] { CUT, FILL })
            {
                List<HaulRouteSegment> Segments = Trip.Where(Segment => Segment.Activity == Activity).ToList();
                if (Segments.Count == 0)
                    continue;

                double[] Moved = new double[Segments.Count];
                for (int Index = 0; Segments.Count > 1 && Index < Pass.Cells.Length; Index++)
                {
                    if (Pass.ChangeM[Index] < 0.0f != (Activity == CUT))
                        continue;

                    (double X, double Y) = Grid.CellCenterXy(Pass.Cells[Index] % Grid.Width, Pass.Cells[Index] / Grid.Width);
                    int Nearest = Enumerable.Range(0, Segments.Count).MinBy(Segment => Segments[Segment].DistanceSquared(X, Y));
                    Moved[Nearest] += Math.Abs(Pass.ChangeM[Index]);
                }

                double Total = Moved.Sum();
                for (int Index = 0; Index < Segments.Count; Index++)
                    Segments[Index].VolumeBcy = Pass.LoadBcy * (Total > 0.0 ? Moved[Index] / Total : 1.0 / Segments.Count);
            }

            double Load = 0.0;
            foreach (HaulRouteSegment Segment in Trip)
            {
                Load += Segment.Activity == CUT ? Segment.VolumeBcy : Segment.Activity == FILL ? -Segment.VolumeBcy : 0.0;
                // Rounding must not leave a trace of dirt, or less than none.
                Segment.LoadBcy = Math.Max(0.0, Math.Round(Load, 6));
            }
        }

        /// <summary>
        /// Measures how far a place is from the segment.
        /// </summary>
        /// <param name="X">Easting in metres.</param>
        /// <param name="Y">Northing in metres.</param>
        /// <returns>Distance squared, in square metres.</returns>
        private double DistanceSquared
            (
            double X,
            double Y
            )
        {
            double Least = double.PositiveInfinity;
            for (int Index = 1; Index < Points.Count; Index++)
            {
                double Dx = Points[Index].X - Points[Index - 1].X;
                double Dy = Points[Index].Y - Points[Index - 1].Y;
                double Length2 = (Dx * Dx) + (Dy * Dy);
                double Along = Length2 > 0.0
                    ? Math.Clamp((((X - Points[Index - 1].X) * Dx) + ((Y - Points[Index - 1].Y) * Dy)) / Length2, 0.0, 1.0)
                    : 0.0;
                double AwayX = X - Points[Index - 1].X - (Along * Dx);
                double AwayY = Y - Points[Index - 1].Y - (Along * Dy);
                Least = Math.Min(Least, (AwayX * AwayX) + (AwayY * AwayY));
            }

            return Least;
        }

        /// <summary>
        /// Reads the ground in the nearest cell of the field.
        /// </summary>
        /// <param name="Ground">Ground heights.</param>
        /// <param name="X">Easting in metres.</param>
        /// <param name="Y">Northing in metres.</param>
        /// <returns>Height in metres.</returns>
        static private double GroundAt
            (
            HaulGrid Ground,
            double X,
            double Y
            )
        {
            int MiddleCol = (int)Math.Floor((X - Ground.MinX) / Ground.GridSizeM);
            int MiddleRow = (int)Math.Floor((Y - Ground.MinY) / Ground.GridSizeM);
            // Runs start and stop at the field edge, where the waypoint can be just outside the last cell.
            for (int Reach = 0; Reach <= Math.Max(Ground.Width, Ground.Height); Reach++)
            {
                double Least = double.PositiveInfinity;
                double Height = 0.0;
                for (int Row = Math.Max(0, MiddleRow - Reach); Row <= Math.Min(Ground.Height - 1, MiddleRow + Reach); Row++)
                {
                    for (int Col = Math.Max(0, MiddleCol - Reach); Col <= Math.Min(Ground.Width - 1, MiddleCol + Reach); Col++)
                    {
                        if (!Ground.Valid[Row, Col])
                            continue;

                        (double CellX, double CellY) = Ground.CellCenterXy(Col, Row);
                        double Distance2 = ((CellX - X) * (CellX - X)) + ((CellY - Y) * (CellY - Y));
                        if (Distance2 < Least)
                            (Least, Height) = (Distance2, Ground.Existing[Row, Col]);
                    }
                }

                if (double.IsFinite(Least))
                    return Height;
            }

            throw new InvalidOperationException("The haul plan has no ground. Generate it again.");
        }
    }
}
