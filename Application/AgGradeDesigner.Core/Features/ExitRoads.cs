namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// Finds roads that lie across a field exit. Once built, they close a current exit, and hold the pipe of a final one.
    /// </summary>
    public static class ExitRoads
    {
        /// <summary>A road this close outside its toe still blocks the exit, in metres.</summary>
        private const double SLACK_M = 3.0;

        /// <summary>
        /// A road whose middle is this close to the exit always counts, in metres. Roads cut the corners of a field, so there can
        /// be a strip between the road and the field edge.
        /// </summary>
        private const double NEAR_M = 12.0;

        /// <summary>A pipe comes out this far past the toe, in metres.</summary>
        private const double PAST_TOE_M = 1.5;

        /// <summary>An exit this close to the middle of a road has no side of its own, in metres.</summary>
        private const double ON_MIDDLE_M = 0.5;

        /// <summary>Distance between the places looked at along an exit, in metres.</summary>
        private const double STEP_M = 2.0;

        /// <summary>A road that covers less of a long exit than this leaves enough of it open.</summary>
        private const double MOST_OPEN_SHARE = 0.5;

        /// <summary>
        /// Finds the road over an exit.
        /// </summary>
        /// <param name="Exit">Exit to look at.</param>
        /// <param name="Roads">Roads of the project.</param>
        /// <returns>The road, or null when none covers half of the exit.</returns>
        public static RoadFeature? FindAcross
            (
            FieldExitFeature Exit,
            IEnumerable<RoadFeature> Roads
            )
        {
            List<(double X, double Y)> Places = FieldExits.Walk(FieldExits.Project(Exit.Path), STEP_M).ToList();
            return Roads.FirstOrDefault(Road =>
            {
                int Covered = PlacesUnder(Places, Road).Count();
                return (Covered > 0) && (Covered >= Places.Count * MOST_OPEN_SHARE);
            });
        }

        /// <summary>
        /// Lays the pipe of a final exit: straight across the road over it, from just past the toe on the field side.
        /// </summary>
        /// <param name="Exit">Final exit.</param>
        /// <param name="Roads">Roads of the project.</param>
        /// <returns>The pipe. Without a road it starts at the exit.</returns>
        internal static FinalExitPipe PipeOf
            (
            FieldExitFeature Exit,
            IReadOnlyList<RoadFeature> Roads
            )
        {
            (double X, double Y) At = FieldExits.Project(Exit.Path)[0];
            if (FindAcross(Exit, Roads) is not RoadFeature Road)
                return new FinalExitPipe(At, [At], Exit.DepthM);

            double Out = Toe(Road) + PAST_TOE_M;
            (_, (double X, double Y) On, (double X, double Y) Along) = PlacesUnder([At], Road).First();
            List<(double X, double Y)> Mouths = new List<(double X, double Y)>();
            // Which side the exit is on. An exit on the middle of the road can have its pipe start on either side.
            double Side = ((At.X - On.X) * -Along.Y) + ((At.Y - On.Y) * Along.X);
            if (Side < ON_MIDDLE_M)
                Mouths.Add((On.X - (Along.Y * Out), On.Y + (Along.X * Out)));
            if (Side > -ON_MIDDLE_M)
                Mouths.Add((On.X + (Along.Y * Out), On.Y - (Along.X * Out)));
            return new FinalExitPipe(On, Mouths, Exit.DepthM);
        }

        private static double Toe
            (
            RoadFeature Road
            )
        {
            return RoadCrossSection.ToeOffsetM(Road.BedWidthM, Road.HeightM, Road.SideSlope);
        }

        /// <summary>
        /// Lists the places a road covers, each with the nearest place on the middle of the road and which way the road runs there.
        /// </summary>
        private static IEnumerable<((double X, double Y) Place, (double X, double Y) On, (double X, double Y) Along)> PlacesUnder
            (
            IEnumerable<(double X, double Y)> Places,
            RoadFeature Road
            )
        {
            List<(double X, double Y)> Line = FieldExits.Project(Road.Vertices);
            double Within = Math.Max(NEAR_M, Toe(Road) + SLACK_M);
            foreach ((double X, double Y) Place in Places)
            {
                double Best = double.PositiveInfinity;
                (double X, double Y) On = default;
                (double X, double Y) Along = default;
                for (int Index = 1; Index < Line.Count; Index++)
                {
                    (double X, double Y) Near = NearestOn(Line[Index - 1], Line[Index], Place.X, Place.Y);
                    double Away = Length(Place.X - Near.X, Place.Y - Near.Y);
                    double Side = Length(Line[Index].X - Line[Index - 1].X, Line[Index].Y - Line[Index - 1].Y);
                    if ((Away >= Best) || (Side <= 0.0))
                        continue;

                    Best = Away;
                    On = Near;
                    Along = ((Line[Index].X - Line[Index - 1].X) / Side, (Line[Index].Y - Line[Index - 1].Y) / Side);
                }

                if (Best <= Within)
                    yield return (Place, On, Along);
            }
        }

        private static double Length
            (
            double X,
            double Y
            )
        {
            return Math.Sqrt((X * X) + (Y * Y));
        }

        /// <summary>
        /// Finds the place on a straight line nearest to another place.
        /// </summary>
        internal static (double X, double Y) NearestOn
            (
            (double X, double Y) From,
            (double X, double Y) To,
            double X,
            double Y
            )
        {
            double Dx = To.X - From.X;
            double Dy = To.Y - From.Y;
            double Squared = (Dx * Dx) + (Dy * Dy);
            double Share = Squared > 0.0 ? Math.Clamp((((X - From.X) * Dx) + ((Y - From.Y) * Dy)) / Squared, 0.0, 1.0) : 0.0;
            return (From.X + (Dx * Share), From.Y + (Dy * Share));
        }

        /// <summary>
        /// Measures how far a place is from a line.
        /// </summary>
        /// <param name="Line">Line in metres.</param>
        /// <param name="X">Easting.</param>
        /// <param name="Y">Northing.</param>
        /// <returns>Distance in metres.</returns>
        internal static double DistanceTo
            (
            IReadOnlyList<(double X, double Y)> Line,
            double X,
            double Y
            )
        {
            double Best = double.PositiveInfinity;
            for (int Index = 1; Index < Line.Count; Index++)
            {
                (double X, double Y) Near = NearestOn(Line[Index - 1], Line[Index], X, Y);
                Best = Math.Min(Best, Length(X - Near.X, Y - Near.Y));
            }

            return Best;
        }
    }
}
