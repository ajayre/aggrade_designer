using AgGradeDesigner.Core.Geo;

namespace AgGradeDesigner.Core.Features
{
    /// <summary>
    /// Clips a road centreline to the field boundary.
    /// Points the user placed outside the field are kept on the road. The portion sent to
    /// haul, and the bed drawn on the map, stops where the centreline crosses the boundary
    /// so the road is not left short of the edge.
    /// </summary>
    static public class RoadFieldClip
    {
        /// <summary>Vertices closer than this are one point, in metres.</summary>
        private const double MIN_VERTEX_SEPARATION_M = 0.001;

        /// <summary>
        /// Cross product below this, in square metres, means the centreline segment is parallel to a boundary edge.
        /// </summary>
        private const double PARALLEL_CROSS_M2 = 1e-6;

        /// <summary>
        /// Intersections this close to a segment end are the endpoint already on the cut list.
        /// </summary>
        private const double ENDPOINT_T = 1e-9;

        /// <summary>The ring projected last.</summary>
        static private volatile RingInMetres? _LastRing;

        /// <summary>A field ring and the same ring in metres.</summary>
        private sealed record RingInMetres
            (
            IReadOnlyList<(double Lat, double Lon)> Source,
            UTM.UTMCoordinate Zone,
            List<(double X, double Y)> Ring
            );

        /// <summary>
        /// Keeps the parts of a centreline that lie inside the field.
        /// A road that leaves and comes back becomes more than one piece. Each piece starts
        /// and ends on the boundary when the original line crossed it.
        /// </summary>
        /// <param name="Vertices">Centreline in the order the user placed it. Points may lie outside the field.</param>
        /// <param name="BoundaryLatLon">Closed field ring. Null or a short ring leaves the centreline unchanged.</param>
        /// <returns>Inside pieces. Empty when no part of the centreline is inside the field.</returns>
        static public List<List<FeatureVertex>> Clip
            (
            IReadOnlyList<FeatureVertex> Vertices,
            IReadOnlyList<(double Lat, double Lon)>? BoundaryLatLon
            )
        {
            List<List<FeatureVertex>> Unclipped = new List<List<FeatureVertex>>();
            if (Vertices.Count == 0)
                return Unclipped;

            if ((BoundaryLatLon == null) || (BoundaryLatLon.Count < GeoConstants.MIN_POLYGON_VERTICES))
            {
                Unclipped.Add(CopyVertices(Vertices));
                return Unclipped;
            }

            RingInMetres Field = InMetres(BoundaryLatLon);
            UTM.UTMCoordinate Zone = Field.Zone;
            List<(double X, double Y)> Ring = Field.Ring;

            (double X, double Y)[] Centre = new (double X, double Y)[Vertices.Count];
            for (int Index = 0; Index < Vertices.Count; Index++)
            {
                UTM.UTMCoordinate Point = UTM.FromLatLon(Vertices[Index].Latitude, Vertices[Index].Longitude);
                Centre[Index] = (Point.Easting, Point.Northing);
            }

            List<List<(double X, double Y)>> Pieces = ClipMetres(Centre, Ring);
            List<List<FeatureVertex>> Result = new List<List<FeatureVertex>>(Pieces.Count);
            for (int PieceIndex = 0; PieceIndex < Pieces.Count; PieceIndex++)
            {
                List<(double X, double Y)> Piece = Pieces[PieceIndex];
                List<FeatureVertex> Geographic = new List<FeatureVertex>(Piece.Count);
                for (int Index = 0; Index < Piece.Count; Index++)
                {
                    // A point the user placed is kept as they placed it. Only a boundary crossing is a new coordinate.
                    if (TryOriginalVertex(Piece[Index], Centre, Vertices, out FeatureVertex Original))
                    {
                        Geographic.Add(Original);
                        continue;
                    }

                    UTM.ToLatLon(
                        Zone.Zone,
                        Zone.IsNorthernHemisphere,
                        Piece[Index].X,
                        Piece[Index].Y,
                        out double Latitude,
                        out double Longitude);
                    Geographic.Add(new FeatureVertex(Latitude, Longitude));
                }

                if (Geographic.Count >= FieldFeatureSet.MIN_ROAD_VERTICES)
                    Result.Add(Geographic);
            }

            return Result;
        }

        /// <summary>
        /// Projects a field ring, or gives back the last one projected when it is the same list.
        /// The map clips every line of every road each time it is drawn, always to the same ring of thousands of points.
        /// </summary>
        /// <param name="BoundaryLatLon">Closed field ring.</param>
        /// <returns>The ring in easting and northing.</returns>
        static private RingInMetres InMetres
            (
            IReadOnlyList<(double Lat, double Lon)> BoundaryLatLon
            )
        {
            RingInMetres? Last = _LastRing;
            if ((Last != null) && ReferenceEquals(Last.Source, BoundaryLatLon) && (Last.Ring.Count == BoundaryLatLon.Count))
                return Last;

            List<(double X, double Y)> Ring = new List<(double X, double Y)>(BoundaryLatLon.Count);
            for (int Index = 0; Index < BoundaryLatLon.Count; Index++)
            {
                UTM.UTMCoordinate BoundaryPoint = UTM.FromLatLon(BoundaryLatLon[Index].Lat, BoundaryLatLon[Index].Lon);
                Ring.Add((BoundaryPoint.Easting, BoundaryPoint.Northing));
            }

            RingInMetres Made = new RingInMetres(
                BoundaryLatLon,
                UTM.FromLatLon(BoundaryLatLon[0].Lat, BoundaryLatLon[0].Lon),
                Ring);
            _LastRing = Made;
            return Made;
        }

        /// <summary>
        /// Finds the placed vertex that a clipped point still is.
        /// A boundary crossing is a new point and does not match.
        /// </summary>
        /// <param name="Point">Clipped vertex in metres.</param>
        /// <param name="Centre">Placed vertices in the same metres.</param>
        /// <param name="Vertices">Placed vertices in decimal degrees.</param>
        /// <param name="Original">The placed vertex, when this point is one of them.</param>
        /// <returns>True when the clipped point is a vertex the user placed.</returns>
        static private bool TryOriginalVertex
            (
            (double X, double Y) Point,
            (double X, double Y)[] Centre,
            IReadOnlyList<FeatureVertex> Vertices,
            out FeatureVertex Original
            )
        {
            for (int Index = 0; Index < Centre.Length; Index++)
            {
                double Dx = Point.X - Centre[Index].X;
                double Dy = Point.Y - Centre[Index].Y;
                if (((Dx * Dx) + (Dy * Dy)) <= (MIN_VERTEX_SEPARATION_M * MIN_VERTEX_SEPARATION_M))
                {
                    Original = Vertices[Index];
                    return true;
                }
            }

            Original = default;
            return false;
        }

        /// <summary>
        /// Copies a centreline so the caller can keep the original placement.
        /// </summary>
        /// <param name="Vertices">Centreline to copy.</param>
        /// <returns>A new list with the same positions.</returns>
        static private List<FeatureVertex> CopyVertices
            (
            IReadOnlyList<FeatureVertex> Vertices
            )
        {
            List<FeatureVertex> Copy = new List<FeatureVertex>(Vertices.Count);
            for (int Index = 0; Index < Vertices.Count; Index++)
                Copy.Add(Vertices[Index]);

            return Copy;
        }

        /// <summary>
        /// Clips one centreline, already in metres, to a closed ring in the same plane.
        /// </summary>
        /// <param name="Centre">Centreline vertices in easting and northing.</param>
        /// <param name="Ring">Field ring in easting and northing. The last edge closes to the first vertex.</param>
        /// <returns>Inside pieces in metres.</returns>
        static private List<List<(double X, double Y)>> ClipMetres
            (
            (double X, double Y)[] Centre,
            List<(double X, double Y)> Ring
            )
        {
            List<List<(double X, double Y)>> Pieces = new List<List<(double X, double Y)>>();
            List<(double X, double Y)> Current = new List<(double X, double Y)>();
            for (int Segment = 0; Segment < Centre.Length - 1; Segment++)
                AppendInside(Centre[Segment], Centre[Segment + 1], Ring, ref Current, Pieces);

            if (Current.Count >= FieldFeatureSet.MIN_ROAD_VERTICES)
                Pieces.Add(Current);

            return Pieces;
        }

        /// <summary>
        /// Adds the inside portion of one segment. A crossing starts or ends the current piece.
        /// </summary>
        /// <param name="Start">Segment start in metres.</param>
        /// <param name="End">Segment end in metres.</param>
        /// <param name="Ring">Field ring in metres.</param>
        /// <param name="Current">Piece being built. Replaced when the line leaves the field.</param>
        /// <param name="Pieces">Finished inside pieces.</param>
        static private void AppendInside
            (
            (double X, double Y) Start,
            (double X, double Y) End,
            List<(double X, double Y)> Ring,
            ref List<(double X, double Y)> Current,
            List<List<(double X, double Y)>> Pieces
            )
        {
            List<(double X, double Y, double T)> Cuts = new List<(double X, double Y, double T)>
            {
                (Start.X, Start.Y, 0.0)
            };

            int EdgeCount = Ring.Count;
            for (int Edge = 0; Edge < EdgeCount; Edge++)
            {
                (double X, double Y) EdgeStart = Ring[Edge];
                (double X, double Y) EdgeEnd = Ring[(Edge + 1) % EdgeCount];
                if (!TryCross(Start, End, EdgeStart, EdgeEnd, out double T, out double HitX, out double HitY))
                    continue;

                // The segment ends are already on the cut list. A hit there would duplicate them.
                if ((T <= ENDPOINT_T) || (T >= 1.0 - ENDPOINT_T))
                    continue;

                Cuts.Add((HitX, HitY, T));
            }

            Cuts.Add((End.X, End.Y, 1.0));
            Cuts.Sort((Left, Right) => Left.T.CompareTo(Right.T));

            for (int Index = 0; Index < Cuts.Count - 1; Index++)
            {
                (double X, double Y, double T) From = Cuts[Index];
                (double X, double Y, double T) To = Cuts[Index + 1];
                if (To.T - From.T <= ENDPOINT_T)
                    continue;

                double MidT = (From.T + To.T) * 0.5;
                double MidX = Start.X + ((End.X - Start.X) * MidT);
                double MidY = Start.Y + ((End.Y - Start.Y) * MidT);
                if (!BoundaryMask.IsInsideBoundary(MidX, MidY, Ring))
                {
                    // The line has left the field. Keep the piece that ended on the boundary.
                    if (Current.Count >= FieldFeatureSet.MIN_ROAD_VERTICES)
                        Pieces.Add(Current);

                    Current = new List<(double X, double Y)>();
                    continue;
                }

                AddSeparated(Current, (From.X, From.Y));
                AddSeparated(Current, (To.X, To.Y));
            }
        }

        /// <summary>
        /// Appends a vertex when it is not the same place as the previous one.
        /// </summary>
        /// <param name="Piece">Piece being built.</param>
        /// <param name="Point">Candidate vertex in metres.</param>
        static private void AddSeparated
            (
            List<(double X, double Y)> Piece,
            (double X, double Y) Point
            )
        {
            if (Piece.Count > 0)
            {
                (double X, double Y) Previous = Piece[Piece.Count - 1];
                double Dx = Point.X - Previous.X;
                double Dy = Point.Y - Previous.Y;
                if (((Dx * Dx) + (Dy * Dy)) < (MIN_VERTEX_SEPARATION_M * MIN_VERTEX_SEPARATION_M))
                    return;
            }

            Piece.Add(Point);
        }

        /// <summary>
        /// Finds where a centreline segment crosses one boundary edge.
        /// </summary>
        /// <param name="Start">Centreline segment start.</param>
        /// <param name="End">Centreline segment end.</param>
        /// <param name="EdgeStart">Boundary edge start.</param>
        /// <param name="EdgeEnd">Boundary edge end.</param>
        /// <param name="T">Distance along the centreline segment, from 0 to 1.</param>
        /// <param name="HitX">Crossing easting in metres.</param>
        /// <param name="HitY">Crossing northing in metres.</param>
        /// <returns>True when the segments cross.</returns>
        static private bool TryCross
            (
            (double X, double Y) Start,
            (double X, double Y) End,
            (double X, double Y) EdgeStart,
            (double X, double Y) EdgeEnd,
            out double T,
            out double HitX,
            out double HitY
            )
        {
            T = 0.0;
            HitX = 0.0;
            HitY = 0.0;
            double Sx = End.X - Start.X;
            double Sy = End.Y - Start.Y;
            double Ex = EdgeEnd.X - EdgeStart.X;
            double Ey = EdgeEnd.Y - EdgeStart.Y;
            double Denominator = Cross(Sx, Sy, Ex, Ey);
            if (Math.Abs(Denominator) < PARALLEL_CROSS_M2)
                return false;

            double Qx = EdgeStart.X - Start.X;
            double Qy = EdgeStart.Y - Start.Y;
            T = Cross(Qx, Qy, Ex, Ey) / Denominator;
            double U = Cross(Qx, Qy, Sx, Sy) / Denominator;
            if ((T < 0.0) || (T > 1.0) || (U < 0.0) || (U > 1.0))
                return false;

            HitX = Start.X + (Sx * T);
            HitY = Start.Y + (Sy * T);
            return true;
        }

        /// <summary>
        /// Two-dimensional cross product.
        /// </summary>
        /// <param name="Ax">First vector easting.</param>
        /// <param name="Ay">First vector northing.</param>
        /// <param name="Bx">Second vector easting.</param>
        /// <param name="By">Second vector northing.</param>
        /// <returns>Signed area of the parallelogram.</returns>
        static private double Cross
            (
            double Ax,
            double Ay,
            double Bx,
            double By
            )
        {
            return (Ax * By) - (Ay * Bx);
        }
    }
}
