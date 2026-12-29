using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Rendering
{
    /// <summary>
    /// Finds the heights to draw the outline of an ignored area at in 3D.
    /// </summary>
    public static class OutlineHeights
    {
        /// <summary>
        /// Puts an outline on the surface of a view. There is no ground inside an ignored area or past the field, so there
        /// the line runs evenly from one place on the surface to the next. The height of the nearest edge would jump about.
        /// </summary>
        /// <param name="Surface">Surface of the view.</param>
        /// <param name="View">View.</param>
        /// <param name="Places">Places along the outline.</param>
        /// <param name="IsClosed">True when the last place joins the first.</param>
        /// <returns>Height of each place in metres. NaN when the field has no ground.</returns>
        static public double[] Along
            (
            FieldSurfaceSampler Surface,
            FieldContentView View,
            IReadOnlyList<(double Lat, double Lon)> Places,
            bool IsClosed
            )
        {
            double[] HeightM = Places.Select(Place => Surface.SampleScalar(View, Place.Lat, Place.Lon)).ToArray();
            int[] Known = Enumerable.Range(0, HeightM.Length).Where(Index => double.IsFinite(HeightM[Index])).ToArray();
            if (Known.Length == 0)
            {
                // The outline does not touch the field, so it is level with the nearest edge.
                double EdgeM = Places.Count == 0 ? double.NaN : Surface.SampleScalarPastEdge(View, Places[0].Lat, Places[0].Lon);
                Array.Fill(HeightM, EdgeM);
                return HeightM;
            }

            double[] AlongM = new double[Places.Count + 1];
            for (int Index = 0; Index < Places.Count; Index++)
            {
                (double Lat, double Lon) From = Places[Index];
                (double Lat, double Lon) To = Places[(Index + 1) % Places.Count];
                double North = To.Lat - From.Lat;
                double East = (To.Lon - From.Lon) * Math.Cos(From.Lat * Math.PI / 180.0);
                AlongM[Index + 1] = AlongM[Index] + (Math.Sqrt((North * North) + (East * East)) * FieldConstants.METRES_PER_DEGREE_LAT);
            }

            double RoundM = AlongM[Places.Count];
            for (int Gap = 0; Gap < Known.Length; Gap++)
            {
                int From = Known[Gap];
                bool IsLast = Gap == Known.Length - 1;
                int To = IsLast ? Known[0] : Known[Gap + 1];
                double LengthM = AlongM[To] - AlongM[From] + (IsLast ? RoundM : 0.0);
                for (int Index = (From + 1) % Places.Count; Index != To; Index = (Index + 1) % Places.Count)
                {
                    double DistanceM = AlongM[Index] - AlongM[From] + (Index < From ? RoundM : 0.0);
                    // An open line does not go on from its end to its start.
                    double Share = IsLast && !IsClosed ? (Index > From ? 0.0 : 1.0) : LengthM > 0.0 ? DistanceM / LengthM : 0.0;
                    HeightM[Index] = HeightM[From] + ((HeightM[To] - HeightM[From]) * Share);
                }
            }

            return HeightM;
        }
    }
}
