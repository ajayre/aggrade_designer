using System.IO.Compression;
using System.Text.Json;

using AgGradeDesigner.Core.Geo;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Saves a haul plan as text and reads it back.
    /// The ground, the cell changes and the waypoints run to millions of numbers, so they are packed and compressed.
    /// </summary>
    public static class HaulDataSerializer
    {
        private const double HEIGHT_STEPS_PER_M = 100000.0;
        private const double POSITION_STEPS_PER_M = 1000.0;
        private const double DEPTH_STEPS_PER_MM = 10.0;
        private const double HEADING_STEPS_PER_DEG = 100.0;

        private static readonly string[] Actions = { "START", "RETURN", "CUT", "HAUL", "FILL", "GRADE", "MOVE" };

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        };

        /// <summary>
        /// Writes a plan as JSON text.
        /// </summary>
        /// <param name="Payload">Plan to save.</param>
        /// <returns>JSON text.</returns>
        public static string SerializePayload
            (
            HaulPersistedPayload Payload
            )
        {
            Payload.Packed = Pack(Payload);
            try
            {
                return JsonSerializer.Serialize(Payload, JsonOptions);
            }
            finally
            {
                Payload.Packed = string.Empty;
            }
        }

        /// <summary>
        /// Reads a plan from JSON text.
        /// </summary>
        /// <param name="Json">JSON text.</param>
        /// <returns>The plan, or null when it is damaged or was made by an older haul engine.</returns>
        public static HaulPersistedPayload? DeserializePayload
            (
            string Json
            )
        {
            if (string.IsNullOrWhiteSpace(Json))
                return null;

            try
            {
                // intent: an old plan has fields of the same name with other contents, so the version is read first
                using (JsonDocument Document = JsonDocument.Parse(Json))
                {
                    if (!Document.RootElement.TryGetProperty("version", out JsonElement Version) ||
                        !Version.TryGetInt32(out int Number) ||
                        Number != HaulPersistedPayload.CURRENT_VERSION)
                    {
                        return null;
                    }
                }

                HaulPersistedPayload? Payload = JsonSerializer.Deserialize<HaulPersistedPayload>(Json, JsonOptions);
                if (Payload == null)
                    return null;

                Unpack(Payload);
                Payload.Packed = string.Empty;
                return Payload;
            }
            catch (Exception Ex) when (Ex is JsonException or FormatException or IOException or InvalidDataException)
            {
                return null;
            }
        }

        /// <summary>
        /// Wraps a plan that was read from a project.
        /// </summary>
        /// <param name="Payload">Plan, or null.</param>
        /// <returns>Haul data, or null when there is no usable plan.</returns>
        public static HaulData? FromPayload
            (
            HaulPersistedPayload? Payload
            )
        {
            if (Payload == null || Payload.OrderedPasses.Count == 0 || Payload.Grid == null)
                return null;

            return new HaulData { Payload = Payload };
        }

        /// <summary>
        /// Packs the ground, the cell changes and the waypoints.
        /// </summary>
        /// <param name="Payload">Plan to pack.</param>
        /// <returns>Base-64 text, empty when the plan has no ground.</returns>
        private static string Pack
            (
            HaulPersistedPayload Payload
            )
        {
            if (Payload.Grid == null)
                return string.Empty;

            using MemoryStream Bytes = new MemoryStream();
            using (GZipStream Zip = new GZipStream(Bytes, CompressionLevel.Optimal, leaveOpen: true))
            using (BufferedStream Buffered = new BufferedStream(Zip, 1 << 16))
            using (BinaryWriter Writer = new BinaryWriter(Buffered))
            {
                WriteGrid(Writer, Payload.Grid);
                foreach (HaulPassDto Pass in Payload.OrderedPasses)
                    WriteCells(Writer, Pass);
                WriteGuidance(Writer, Payload.GuidancePoints);
            }

            return Convert.ToBase64String(Bytes.GetBuffer(), 0, (int)Bytes.Length);
        }

        /// <summary>
        /// Restores what <see cref="Pack"/> packed.
        /// </summary>
        /// <param name="Payload">Plan whose packed text is read.</param>
        private static void Unpack
            (
            HaulPersistedPayload Payload
            )
        {
            if (Payload.Packed.Length == 0)
                return;

            using MemoryStream Bytes = new MemoryStream(Convert.FromBase64String(Payload.Packed));
            using GZipStream Zip = new GZipStream(Bytes, CompressionMode.Decompress);
            using BufferedStream Buffered = new BufferedStream(Zip, 1 << 16);
            using BinaryReader Reader = new BinaryReader(Buffered);
            HaulGrid Grid = ReadGrid(Reader);
            Payload.Grid = Grid;
            foreach (HaulPassDto Pass in Payload.OrderedPasses)
                ReadCells(Reader, Pass);
            Payload.GuidancePoints = ReadGuidance(Reader, Grid);
        }

        /// <summary>
        /// Writes the ground. Each height is stored as its change from the last one.
        /// </summary>
        /// <param name="Writer">Packed output.</param>
        /// <param name="Grid">Ground to write.</param>
        private static void WriteGrid
            (
            BinaryWriter Writer,
            HaulGrid Grid
            )
        {
            Writer.Write(Grid.GridSizeM);
            Writer.Write(Grid.Width);
            Writer.Write(Grid.Height);
            Writer.Write(Grid.MinX);
            Writer.Write(Grid.MinY);
            Writer.Write(Grid.Zone);
            Writer.Write(Grid.IsNorthern);
            int LastGround = 0;
            int LastCut = 0;
            for (int Row = 0; Row < Grid.Height; Row++)
            {
                for (int Col = 0; Col < Grid.Width; Col++)
                {
                    Writer.Write(Grid.Valid[Row, Col]);
                    if (!Grid.Valid[Row, Col])
                        continue;

                    int Ground = Steps(Grid.Existing[Row, Col], HEIGHT_STEPS_PER_M);
                    int Cut = Ground - Steps(Grid.Target[Row, Col], HEIGHT_STEPS_PER_M);
                    WriteSigned(Writer, Ground - LastGround);
                    WriteSigned(Writer, Cut - LastCut);
                    LastGround = Ground;
                    LastCut = Cut;
                }
            }
        }

        /// <summary>
        /// Reads the ground.
        /// </summary>
        /// <param name="Reader">Packed input.</param>
        /// <returns>The grid.</returns>
        private static HaulGrid ReadGrid
            (
            BinaryReader Reader
            )
        {
            double GridSizeM = Reader.ReadDouble();
            int Width = Reader.ReadInt32();
            int Height = Reader.ReadInt32();
            double MinX = Reader.ReadDouble();
            double MinY = Reader.ReadDouble();
            int Zone = Reader.ReadInt32();
            bool IsNorthern = Reader.ReadBoolean();
            if (Width <= 0 || Height <= 0 || (long)Width * Height > int.MaxValue)
                throw new InvalidDataException("The saved haul ground has no usable size.");

            double[,] Existing = new double[Height, Width];
            double[,] Target = new double[Height, Width];
            bool[,] Valid = new bool[Height, Width];
            int Ground = 0;
            int Cut = 0;
            for (int Row = 0; Row < Height; Row++)
            {
                for (int Col = 0; Col < Width; Col++)
                {
                    Valid[Row, Col] = Reader.ReadBoolean();
                    if (!Valid[Row, Col])
                        continue;

                    Ground += ReadSigned(Reader);
                    Cut += ReadSigned(Reader);
                    Existing[Row, Col] = Ground / HEIGHT_STEPS_PER_M;
                    Target[Row, Col] = (Ground - Cut) / HEIGHT_STEPS_PER_M;
                }
            }

            return new HaulGrid(GridSizeM, Width, Height, MinX, MinY, Zone, IsNorthern, Existing, Target, Valid);
        }

        /// <summary>
        /// Writes the cells one haul changes.
        /// </summary>
        /// <param name="Writer">Packed output.</param>
        /// <param name="Pass">Haul to write.</param>
        private static void WriteCells
            (
            BinaryWriter Writer,
            HaulPassDto Pass
            )
        {
            Writer.Write7BitEncodedInt(Pass.Cells.Length);
            int LastCell = 0;
            int LastChange = 0;
            for (int Index = 0; Index < Pass.Cells.Length; Index++)
            {
                int Change = Steps(Pass.ChangeM[Index], HEIGHT_STEPS_PER_M);
                WriteSigned(Writer, Pass.Cells[Index] - LastCell);
                WriteSigned(Writer, Change - LastChange);
                LastCell = Pass.Cells[Index];
                LastChange = Change;
            }
        }

        /// <summary>
        /// Reads the cells one haul changes.
        /// </summary>
        /// <param name="Reader">Packed input.</param>
        /// <param name="Pass">Haul that receives them.</param>
        private static void ReadCells
            (
            BinaryReader Reader,
            HaulPassDto Pass
            )
        {
            int Count = Reader.Read7BitEncodedInt();
            Pass.Cells = new int[Count];
            Pass.ChangeM = new float[Count];
            int Cell = 0;
            int Change = 0;
            for (int Index = 0; Index < Count; Index++)
            {
                Cell += ReadSigned(Reader);
                Change += ReadSigned(Reader);
                Pass.Cells[Index] = Cell;
                Pass.ChangeM[Index] = (float)(Change / HEIGHT_STEPS_PER_M);
            }
        }

        /// <summary>
        /// Writes the waypoints.
        /// </summary>
        /// <param name="Writer">Packed output.</param>
        /// <param name="Points">Waypoints in driving order.</param>
        private static void WriteGuidance
            (
            BinaryWriter Writer,
            List<HaulGuidancePointDto> Points
            )
        {
            Writer.Write7BitEncodedInt(Points.Count);
            long LastX = 0;
            long LastY = 0;
            int LastPass = 0;
            int LastHeading = 0;
            foreach (HaulGuidancePointDto Point in Points)
            {
                int Action = Array.IndexOf(Actions, Point.Action);
                if (Action < 0)
                    throw new InvalidOperationException("Unknown haul action: " + Point.Action);

                long X = (long)Math.Round(Point.X * POSITION_STEPS_PER_M);
                long Y = (long)Math.Round(Point.Y * POSITION_STEPS_PER_M);
                int Heading = Steps(Point.HeadingDeg, HEADING_STEPS_PER_DEG);
                bool Down = Point.Blade == HaulPlanConverter.BLADE_DOWN;
                Writer.Write((byte)((Action << 1) | (Down ? 1 : 0)));
                WriteSigned(Writer, Point.PassNo - LastPass);
                Writer.Write7BitEncodedInt64(Zigzag(X - LastX));
                Writer.Write7BitEncodedInt64(Zigzag(Y - LastY));
                WriteSigned(Writer, Heading - LastHeading);
                Writer.Write7BitEncodedInt(Steps(Point.DepthMm, DEPTH_STEPS_PER_MM));
                LastX = X;
                LastY = Y;
                LastPass = Point.PassNo;
                LastHeading = Heading;
            }
        }

        /// <summary>
        /// Reads the waypoints.
        /// </summary>
        /// <param name="Reader">Packed input.</param>
        /// <param name="Grid">Ground, for its UTM zone.</param>
        /// <returns>Waypoints in driving order.</returns>
        private static List<HaulGuidancePointDto> ReadGuidance
            (
            BinaryReader Reader,
            HaulGrid Grid
            )
        {
            int Count = Reader.Read7BitEncodedInt();
            List<HaulGuidancePointDto> Points = new List<HaulGuidancePointDto>(Count);
            long X = 0;
            long Y = 0;
            int Pass = 0;
            int Heading = 0;
            for (int Index = 0; Index < Count; Index++)
            {
                byte Kind = Reader.ReadByte();
                if ((Kind >> 1) >= Actions.Length)
                    throw new InvalidDataException("The saved haul route has an unknown action.");

                Pass += ReadSigned(Reader);
                X += Unzigzag(Reader.Read7BitEncodedInt64());
                Y += Unzigzag(Reader.Read7BitEncodedInt64());
                Heading += ReadSigned(Reader);
                double Easting = X / POSITION_STEPS_PER_M;
                double Northing = Y / POSITION_STEPS_PER_M;
                UTM.ToLatLon(Grid.Zone, Grid.IsNorthern, Easting, Northing, out double Lat, out double Lon);
                Points.Add(new HaulGuidancePointDto
                {
                    Seq = Index + 1,
                    PassNo = Pass,
                    Action = Actions[Kind >> 1],
                    Blade = (Kind & 1) == 1 ? HaulPlanConverter.BLADE_DOWN : HaulPlanConverter.BLADE_UP,
                    X = Easting,
                    Y = Northing,
                    Lat = Lat,
                    Lon = Lon,
                    HeadingDeg = Heading / HEADING_STEPS_PER_DEG,
                    DepthMm = Reader.Read7BitEncodedInt() / DEPTH_STEPS_PER_MM
                });
            }

            return Points;
        }

        /// <summary>
        /// Rounds a value to whole storage steps.
        /// </summary>
        /// <param name="Value">Value to store.</param>
        /// <param name="PerUnit">Steps in one unit.</param>
        /// <returns>Whole steps.</returns>
        private static int Steps
            (
            double Value,
            double PerUnit
            )
        {
            return (int)Math.Round(Value * PerUnit);
        }

        /// <summary>
        /// Writes a small signed number in few bytes.
        /// </summary>
        /// <param name="Writer">Packed output.</param>
        /// <param name="Value">Number to write.</param>
        private static void WriteSigned
            (
            BinaryWriter Writer,
            int Value
            )
        {
            Writer.Write7BitEncodedInt64(Zigzag(Value));
        }

        /// <summary>
        /// Reads a number written by <see cref="WriteSigned"/>.
        /// </summary>
        /// <param name="Reader">Packed input.</param>
        /// <returns>The number.</returns>
        private static int ReadSigned
            (
            BinaryReader Reader
            )
        {
            return (int)Unzigzag(Reader.Read7BitEncodedInt64());
        }

        /// <summary>
        /// Folds negative numbers in between the positive ones, so that small numbers of either sign stay short.
        /// </summary>
        /// <param name="Value">Signed number.</param>
        /// <returns>Number that is zero or more.</returns>
        private static long Zigzag
            (
            long Value
            )
        {
            return (Value << 1) ^ (Value >> 63);
        }

        /// <summary>
        /// Undoes <see cref="Zigzag"/>.
        /// </summary>
        /// <param name="Value">Folded number.</param>
        /// <returns>Signed number.</returns>
        private static long Unzigzag
            (
            long Value
            )
        {
            return (long)((ulong)Value >> 1) ^ -(Value & 1);
        }
    }
}
