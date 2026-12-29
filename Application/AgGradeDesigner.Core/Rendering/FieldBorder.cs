using AgGradeDesigner.Core.Geo;

namespace AgGradeDesigner.Core.Rendering
{
    /// <summary>
    /// Works out which parts of the field outline to draw. The outline of an ignored area is not part of the field.
    /// </summary>
    public static class FieldBorder
    {
        /// <summary>Distance between the places looked at along the outline, in metres.</summary>
        private const double STEP_M = 1.0;

        /// <summary>Most places looked at along one side.</summary>
        private const int MOST_STEPS = 2000;

        /// <summary>
        /// Splits the field outline where it goes through ignored areas.
        /// </summary>
        /// <param name="Ring">Field outline. The last corner joins the first.</param>
        /// <param name="Surface">Surface that knows the ignored areas.</param>
        /// <returns>Lines to draw. Without ignored areas it is one line that ends where it starts.</returns>
        static public IReadOnlyList<IReadOnlyList<(double Lat, double Lon)>> VisibleParts
            (
            IReadOnlyList<(double Lat, double Lon)> Ring,
            FieldSurfaceSampler Surface
            )
        {
            if (!Surface.HasIgnored || Ring.Count < GeoConstants.MIN_POLYGON_VERTICES)
                return new[] { Ring.Concat(Ring.Take(1)).ToList() };

            List<IReadOnlyList<(double Lat, double Lon)>> Parts = new List<IReadOnlyList<(double Lat, double Lon)>>();
            List<(double Lat, double Lon)>? Part = null;
            for (int Side = 0; Side < Ring.Count; Side++)
            {
                (double Lat, double Lon) From = Ring[Side];
                (double Lat, double Lon) To = Ring[(Side + 1) % Ring.Count];
                double NorthM = (To.Lat - From.Lat) * FieldConstants.METRES_PER_DEGREE_LAT;
                double EastM = (To.Lon - From.Lon) * FieldConstants.METRES_PER_DEGREE_LAT * Math.Cos(From.Lat * Math.PI / 180.0);
                int Steps = Math.Clamp((int)Math.Ceiling(Math.Sqrt((NorthM * NorthM) + (EastM * EastM)) / STEP_M), 1, MOST_STEPS);
                (double Lat, double Lon) At(double Step) => (
                    From.Lat + ((To.Lat - From.Lat) * Step / Steps),
                    From.Lon + ((To.Lon - From.Lon) * Step / Steps));
                for (int Step = 0; Step < Steps; Step++)
                {
                    (double Lat, double Lon) Middle = At(Step + 0.5);
                    if (!Surface.IsIgnored(Middle.Lat, Middle.Lon))
                    {
                        if (Part == null)
                        {
                            Part = new List<(double Lat, double Lon)> { At(Step) };
                            Parts.Add(Part);
                        }

                        continue;
                    }

                    if (Part != null && Step > 0)
                        Part.Add(At(Step));
                    Part = null;
                }

                Part?.Add(To);
            }

            return Parts;
        }
    }
}
