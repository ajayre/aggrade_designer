namespace AgGradeDesigner.Core.Export
{
    /// <summary>
    /// Tables of the <c>.agditch</c> export (EXPORT-SPEC Appendix B). They follow those of <c>.agfield</c>: <c>Ditches</c> is
    /// to <c>DitchPoints</c> what <c>HaulRoutes</c> is to <c>HaulPaths</c>, and <c>Data</c> and <c>Benchmarks</c> are the same.
    /// </summary>
    static public class AgDitchSchema
    {
        /// <summary>File extension including the leading dot.</summary>
        public const string FILE_EXTENSION = ".agditch";

        /// <summary>SQLite <c>PRAGMA user_version</c> of the file.</summary>
        public const int USER_VERSION = 1;

        /// <summary><c>Data.Name</c> key for the hauls done when the ditches are to be cut.</summary>
        public const string DATA_NAME_HAULS_DONE = "HaulsDone";

        /// <summary><c>Data.Name</c> key for the rain the ditches are planned for (millimetres).</summary>
        public const string DATA_NAME_RAINFALL_MM = "RainfallMm";

        /// <summary><c>Data.Name</c> key for the SCS curve number of the ground.</summary>
        public const string DATA_NAME_CURVE_NUMBER = "CurveNumber";

        /// <summary><c>Data.Name</c> key for the width of the ditches (metres).</summary>
        public const string DATA_NAME_DITCH_WIDTH_M = "DitchWidthM";

        /// <summary><c>Data.Name</c> key for the water that rain leaves on the field without the ditches (cubic metres).</summary>
        public const string DATA_NAME_WATER_BEFORE_M3 = "WaterBeforeM3";

        /// <summary><c>Data.Name</c> key for the water it leaves with all of them (cubic metres).</summary>
        public const string DATA_NAME_WATER_AFTER_M3 = "WaterAfterM3";

        /// <summary>
        /// Ordered CREATE TABLE / INDEX statements applied to a new export database.
        /// </summary>
        static public readonly string[] CreateStatements =
        {
            """
            CREATE TABLE Data (
              DataID INTEGER PRIMARY KEY AUTOINCREMENT,
              Name TEXT NOT NULL,
              Value REAL NOT NULL
            );
            """,
            "CREATE UNIQUE INDEX idx_data_name ON Data (Name);",
            """
            CREATE TABLE Benchmarks (
              BenchMarkID INTEGER PRIMARY KEY AUTOINCREMENT,
              Latitude REAL NOT NULL,
              Longitude REAL NOT NULL,
              Name TEXT NOT NULL,
              ElevationM REAL NOT NULL
            );
            """,
            """
            CREATE TABLE Ditches (
              DitchID INTEGER PRIMARY KEY AUTOINCREMENT,
              Ditch INTEGER NOT NULL UNIQUE,
              StartLatitude REAL NOT NULL,
              StartLongitude REAL NOT NULL,
              EndLatitude REAL NOT NULL,
              EndLongitude REAL NOT NULL,
              LengthM REAL NOT NULL,
              MaxDepthMm REAL NOT NULL,
              CutBcy REAL NOT NULL,
              ReleasedM3 REAL NOT NULL,
              UnfinishedRoadM REAL NOT NULL,
              EndsInDitch INTEGER NOT NULL CHECK (EndsInDitch IN (0, 1))
            );
            """,
            """
            CREATE TABLE DitchPoints (
              DitchPointID INTEGER PRIMARY KEY AUTOINCREMENT,
              Ditch INTEGER NOT NULL,
              PointNumber INTEGER NOT NULL,
              Latitude REAL NOT NULL,
              Longitude REAL NOT NULL,
              EastingM REAL NOT NULL,
              NorthingM REAL NOT NULL,
              DepthMm REAL NOT NULL,
              BottomElevationM REAL NOT NULL,
              DistanceM REAL NOT NULL,
              HeadingDeg REAL NOT NULL,
              FOREIGN KEY (Ditch) REFERENCES Ditches(Ditch) ON DELETE CASCADE
            );
            """,
            "CREATE UNIQUE INDEX idx_ditchpoints_ditch_point ON DitchPoints (Ditch, PointNumber);"
        };
    }
}
