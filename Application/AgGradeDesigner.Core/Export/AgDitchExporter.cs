using System.Globalization;

using Microsoft.Data.Sqlite;

using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Water;

namespace AgGradeDesigner.Core.Export
{
    /// <summary>
    /// Writes the ditches to cut before rain as an <c>.agditch</c> SQLite database (EXPORT-SPEC Appendix B).
    /// </summary>
    static public class AgDitchExporter
    {
        /// <summary>
        /// Writes the ditches in the order to cut them, each from its upper end to its lower end. An old file is replaced.
        /// </summary>
        /// <param name="FilePath">File to write.</param>
        /// <param name="Project">Project with the ditches on the map.</param>
        /// <exception cref="InvalidOperationException">There are no ditches.</exception>
        static public void Export
            (
            string FilePath,
            ProjectDocument Project
            )
        {
            DrainPlan? Plan = Project.Water.DrainPlan;
            if ((Plan == null) || (Plan.Ditches.Count == 0))
                throw new InvalidOperationException("There are no ditches to export.");

            if (File.Exists(FilePath))
                File.Delete(FilePath);

            SqliteConnectionStringBuilder Builder = new SqliteConnectionStringBuilder
            {
                DataSource = FilePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                // A pooled connection would keep the file locked after the export.
                Pooling = false
            };
            using SqliteConnection Connection = new SqliteConnection(Builder.ConnectionString);
            Connection.Open();
            AgControlExporter.ExecuteNonQuery(Connection, null, "PRAGMA foreign_keys = ON;");
            AgControlExporter.ExecuteNonQuery(
                Connection,
                null,
                "PRAGMA user_version = " + AgDitchSchema.USER_VERSION.ToString(CultureInfo.InvariantCulture) + ";");
            foreach (string Statement in AgDitchSchema.CreateStatements)
                AgControlExporter.ExecuteNonQuery(Connection, null, Statement);

            using SqliteTransaction Transaction = Connection.BeginTransaction();
            WriteData(Connection, Transaction, Project, Plan);
            AgControlExporter.WriteBenchmarks(Connection, Transaction, Project.Survey);
            WriteDitches(Connection, Transaction, Plan);
            WritePoints(Connection, Transaction, Plan);
            Transaction.Commit();
        }

        /// <summary>
        /// Writes what the ditches are for, and the same extents and calibration values an <c>.agfield</c> file has.
        /// </summary>
        static private void WriteData
            (
            SqliteConnection Connection,
            SqliteTransaction Transaction,
            ProjectDocument Project,
            DrainPlan Plan
            )
        {
            DitchPoint[] Points = Plan.Ditches.SelectMany(Ditch => Ditch.Profile).ToArray();
            (string Name, double Value)[] Rows =
            [
                (AgDitchSchema.DATA_NAME_HAULS_DONE, Plan.HaulsDone),
                (AgDitchSchema.DATA_NAME_RAINFALL_MM, Project.Water.Settings.PondingRainfallMm),
                (AgDitchSchema.DATA_NAME_CURVE_NUMBER, Project.Water.Settings.PondingCurveNumber),
                (AgDitchSchema.DATA_NAME_DITCH_WIDTH_M, Project.HaulSettings.BladeWidthMm / AgControlConstants.MM_PER_METRE),
                (AgDitchSchema.DATA_NAME_WATER_BEFORE_M3, Plan.BeforeM3),
                (AgDitchSchema.DATA_NAME_WATER_AFTER_M3, Plan.BeforeM3 - Plan.Ditches.Sum(Ditch => Ditch.ReleasedM3)),
                (AgControlConstants.DATA_NAME_MIN_LAT, Points.Min(Point => Point.Latitude)),
                (AgControlConstants.DATA_NAME_MIN_LON, Points.Min(Point => Point.Longitude)),
                (AgControlConstants.DATA_NAME_MAX_LAT, Points.Max(Point => Point.Latitude)),
                (AgControlConstants.DATA_NAME_MAX_LON, Points.Max(Point => Point.Longitude)),
                (AgControlConstants.DATA_NAME_CALIBRATED, AgControlConstants.DATA_CALIBRATED_FALSE),
                (AgControlConstants.DATA_NAME_HEIGHT_OFFSET_M, AgControlConstants.DATA_HEIGHT_OFFSET_M),
                (AgControlConstants.DATA_NAME_EASTING_OFFSET_M, AgControlConstants.DATA_EASTING_OFFSET_M),
                (AgControlConstants.DATA_NAME_NORTHING_OFFSET_M, AgControlConstants.DATA_NORTHING_OFFSET_M),
                (AgControlConstants.DATA_NAME_PRODUCER_DESIGNER, AgControlConstants.DATA_PRODUCER_DESIGNER),
            ];
            foreach ((string Name, double Value) in Rows)
                AgControlExporter.InsertData(Connection, Transaction, Name, Value);
        }

        static private void WriteDitches
            (
            SqliteConnection Connection,
            SqliteTransaction Transaction,
            DrainPlan Plan
            )
        {
            for (int Index = 0; Index < Plan.Ditches.Count; Index++)
            {
                DrainDitch Ditch = Plan.Ditches[Index];
                using SqliteCommand Command = Connection.CreateCommand();
                Command.Transaction = Transaction;
                Command.CommandText =
                    "INSERT INTO Ditches (Ditch, StartLatitude, StartLongitude, EndLatitude, EndLongitude, LengthM, MaxDepthMm, " +
                    "CutBcy, ReleasedM3, UnfinishedRoadM, EndsInDitch) " +
                    "VALUES ($Ditch, $StartLat, $StartLon, $EndLat, $EndLon, $LengthM, $MaxDepthMm, $CutBcy, $ReleasedM3, $RoadM, $EndsInDitch);";
                Command.Parameters.AddWithValue("$Ditch", Index + 1);
                Command.Parameters.AddWithValue("$StartLat", Ditch.Path[0].Latitude);
                Command.Parameters.AddWithValue("$StartLon", Ditch.Path[0].Longitude);
                Command.Parameters.AddWithValue("$EndLat", Ditch.Path[^1].Latitude);
                Command.Parameters.AddWithValue("$EndLon", Ditch.Path[^1].Longitude);
                Command.Parameters.AddWithValue("$LengthM", Ditch.LengthM);
                // The depth of the ditch leaves out where it cuts through an unfinished road. The machine needs the real one.
                Command.Parameters.AddWithValue(
                    "$MaxDepthMm",
                    Math.Max(Ditch.DeepestM, Ditch.Profile.Max(Point => Point.DepthM)) * AgControlConstants.MM_PER_METRE);
                Command.Parameters.AddWithValue("$CutBcy", Ditch.CutM3 * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER);
                Command.Parameters.AddWithValue("$ReleasedM3", Ditch.ReleasedM3);
                Command.Parameters.AddWithValue("$RoadM", Ditch.RoadCutM);
                Command.Parameters.AddWithValue("$EndsInDitch", Ditch.IsBranch ? 1 : 0);
                Command.ExecuteNonQuery();
            }
        }

        static private void WritePoints
            (
            SqliteConnection Connection,
            SqliteTransaction Transaction,
            DrainPlan Plan
            )
        {
            using SqliteCommand Command = Connection.CreateCommand();
            Command.Transaction = Transaction;
            Command.CommandText =
                "INSERT INTO DitchPoints (Ditch, PointNumber, Latitude, Longitude, EastingM, NorthingM, DepthMm, BottomElevationM, DistanceM, HeadingDeg) " +
                "VALUES ($Ditch, $PointNumber, $Lat, $Lon, $EastingM, $NorthingM, $DepthMm, $BottomM, $DistanceM, $HeadingDeg);";
            SqliteParameter ParamDitch = Command.Parameters.Add("$Ditch", SqliteType.Integer);
            SqliteParameter ParamPointNumber = Command.Parameters.Add("$PointNumber", SqliteType.Integer);
            SqliteParameter ParamLat = Command.Parameters.Add("$Lat", SqliteType.Real);
            SqliteParameter ParamLon = Command.Parameters.Add("$Lon", SqliteType.Real);
            SqliteParameter ParamEasting = Command.Parameters.Add("$EastingM", SqliteType.Real);
            SqliteParameter ParamNorthing = Command.Parameters.Add("$NorthingM", SqliteType.Real);
            SqliteParameter ParamDepth = Command.Parameters.Add("$DepthMm", SqliteType.Real);
            SqliteParameter ParamBottom = Command.Parameters.Add("$BottomM", SqliteType.Real);
            SqliteParameter ParamDistance = Command.Parameters.Add("$DistanceM", SqliteType.Real);
            SqliteParameter ParamHeading = Command.Parameters.Add("$HeadingDeg", SqliteType.Real);
            for (int Ditch = 0; Ditch < Plan.Ditches.Count; Ditch++)
            {
                IReadOnlyList<DitchPoint> Profile = Plan.Ditches[Ditch].Profile;
                List<(double X, double Y)> Places = FieldExits.Project(Profile.Select(Point => new FeatureVertex(Point.Latitude, Point.Longitude)).ToList());
                for (int Index = 0; Index < Profile.Count; Index++)
                {
                    // Heading to the next point. The last point keeps the one before it.
                    int From = Math.Max(0, Math.Min(Index, Profile.Count - 2));
                    int To = Math.Min(From + 1, Profile.Count - 1);
                    double Heading = Math.Atan2(Places[To].X - Places[From].X, Places[To].Y - Places[From].Y) * 180.0 / Math.PI;
                    ParamDitch.Value = Ditch + 1;
                    ParamPointNumber.Value = Index + 1;
                    ParamLat.Value = Profile[Index].Latitude;
                    ParamLon.Value = Profile[Index].Longitude;
                    ParamEasting.Value = Places[Index].X;
                    ParamNorthing.Value = Places[Index].Y;
                    ParamDepth.Value = Profile[Index].DepthM * AgControlConstants.MM_PER_METRE;
                    ParamBottom.Value = Profile[Index].BottomM;
                    ParamDistance.Value = Profile[Index].AtM;
                    ParamHeading.Value = Heading < 0.0 ? Heading + FieldConstants.DEGREES_FULL_CIRCLE : Heading;
                    Command.ExecuteNonQuery();
                }
            }
        }
    }
}
