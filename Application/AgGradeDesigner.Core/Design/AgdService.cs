using System.Globalization;
using System.Text;

using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.IO;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Survey;

namespace AgGradeDesigner.Core.Design
{
    /// <summary>
    /// Survey, design parameters, and grid produced by importing an AGD comma-separated file.
    /// </summary>

    public sealed class AgdImportResult
    {
        /// <summary>Benchmarks and topology points read from the AGD file.</summary>
        public SurveyModel Survey { get; set; } = new SurveyModel();

        /// <summary>Design parameters; populated with defaults when inferred from AGD grid rows.</summary>
        public DesignParameters Parameters { get; set; } = new DesignParameters();

        /// <summary>Bin grid reconstructed from AGD elevation rows in UTM coordinates.</summary>
        public DesignGrid Grid { get; set; } = new DesignGrid();

        /// <summary>What to tell the user when the design gives no usable cut-to-fill ratio, or null.</summary>
        public string? CutFillRatioNote { get; set; }
    }

    /// <summary>
    /// Imports and exports Trimble-style AGD comma-separated field design files.
    /// </summary>

    static public class AgdService
    {
        /// <summary>
        /// Estimated average byte length of one AGD CSV row for progress sizing.
        /// </summary>

        private const int AVERAGE_BYTES_PER_AGD_ROW = 48;
        /// <summary>
        /// Divisor used to throttle parse-progress reporting during AGD import.
        /// </summary>

        private const int PROGRESS_REPORT_STRIDE_DIVISOR = 50;
        /// <summary>
        /// Maximum progress percent allocated to AGD row parsing.
        /// </summary>

        private const int PARSE_PROGRESS_MAX_PERCENT = 80;
        /// <summary>
        /// Progress percent reported when AGD grid construction starts.
        /// </summary>

        private const int GRID_BUILD_PROGRESS_PERCENT = 82;
        /// <summary>
        /// Progress percent reported when AGD import completes.
        /// </summary>

        private const int IMPORT_COMPLETE_PROGRESS_PERCENT = 100;
        /// <summary>
        /// Empty-bin margin preserved when compacting imported AGD grids.
        /// </summary>

        private const int COMPACT_GRID_MARGIN_BINS = 1;
        /// <summary>
        /// Extra edge padding bins added after AGD grid compaction.
        /// </summary>

        private const int COMPACT_GRID_EDGE_PADDING_BINS = 2;
        /// <summary>Expected CSV header line for AGD export.</summary>
        private const string HEADER_LINE =
            "Latitude (deg), Longitude (deg), Elevation Existing(m), Elevation Proposed(m), CutFill(m), Code, Comments";

        /// <summary>
        /// Reads an AGD file into survey points, benchmarks, and a reconstructed design grid.
        /// </summary>
        /// <param name="FilePath">Path to the AGD comma-separated file.</param>
        /// <param name="Progress">Optional 0–100 progress reporter for file parsing and grid build.</param>
        /// <returns>Imported survey, parameters, and grid.</returns>
        /// <exception cref="InvalidDataException">File is empty or field crosses UTM zone boundaries.</exception>
        static public AgdImportResult Import
            (
            string FilePath,
            IProgress<int>? Progress = null
            )
        {
            if (!File.Exists(FilePath))
                throw new FileNotFoundException("AGD file was not found.", FilePath);

            Progress?.Report(0);
            long FileLength = Math.Max(1, new FileInfo(FilePath).Length);
            long BytesRead = 0;

            int EstimatedRows = DelimitedTextParser.EstimateRowCapacity(FilePath, AverageBytesPerRow: AVERAGE_BYTES_PER_AGD_ROW);
            AgdImportResult Result = new AgdImportResult();
            List<(double Lat, double Lon, double Existing, double Proposed, bool Measured)> DataRows =
                new List<(double Lat, double Lon, double Existing, double Proposed, bool Measured)>(EstimatedRows);

            bool SawDataRow = false;
            int ProgressStride = Math.Max(1, EstimatedRows / PROGRESS_REPORT_STRIDE_DIVISOR);
            int ParsedRows = 0;
            using (StreamReader Reader = new StreamReader(FilePath))
            {
                string? Line = Reader.ReadLine();
                if (Line == null)
                    throw new InvalidDataException("AGD file is empty.");

                BytesRead += Line.Length + 2;

                while ((Line = Reader.ReadLine()) != null)
                {
                    if (Line.Length == 0)
                        continue;

                    BytesRead += Line.Length + 2;
                    ReadOnlySpan<char> Row = Line.AsSpan().Trim();
                    if (Row.IsEmpty)
                        continue;

                    if (!TryParseAgdRow(Row, out double Lat, out double Lon, out double ExistingM, out double ProposedM, out double CutFillM, out ReadOnlySpan<char> Code))
                        continue;

                    SawDataRow = true;
                    if (DelimitedTextParser.IsBenchmarkCode(Code))
                    {
                        Result.Survey.Benchmarks.Add(new Benchmark(Lat, Lon, Code.ToString(), ExistingM));
                        continue;
                    }

                    // Other programs give the boundary only an existing elevation.
                    if (DelimitedTextParser.CodeEquals(Code, "2PER"))
                    {
                        if (!double.IsNaN(ExistingM))
                        {
                            Result.Survey.BoundaryPoints.Add(new TopologyPoint
                            {
                                Latitude = Lat,
                                Longitude = Lon,
                                ExistingElevation = ExistingM,
                                ProposedElevation = ProposedM,
                                CutFill = ProposedM - ExistingM,
                                Code = Code.ToString()
                            });
                        }
                    }
                    else if (!double.IsNaN(ProposedM))
                    {
                        // Rows with no proposed elevation, such as OptiSurface zone outlines, are not design points.
                        bool Measured = !double.IsNaN(ExistingM);
                        if (Measured)
                        {
                            Result.Survey.InteriorPoints.Add(new TopologyPoint
                            {
                                Latitude = Lat,
                                Longitude = Lon,
                                ExistingElevation = ExistingM,
                                ProposedElevation = ProposedM,
                                CutFill = ProposedM - ExistingM,
                                Code = Code.IsEmpty ? null : Code.ToString()
                            });
                        }

                        // A design point without ground still gives its cut or fill, which puts the ground under it.
                        double GroundM = Measured ? ExistingM : ProposedM - CutFillM;
                        if (!double.IsNaN(GroundM))
                            DataRows.Add((Lat, Lon, GroundM, ProposedM, Measured));
                    }

                    ParsedRows++;
                    if ((ParsedRows % ProgressStride) == 0)
                    {
                        int ParsePercent = (int)Math.Min(PARSE_PROGRESS_MAX_PERCENT, BytesRead * PARSE_PROGRESS_MAX_PERCENT / FileLength);
                        Progress?.Report(ParsePercent);
                    }
                }
            }

            if (!SawDataRow)
                throw new InvalidDataException("AGD file is empty.");

            Progress?.Report(GRID_BUILD_PROGRESS_PERCENT);
            BuildGridFromAgdRows(Result, DataRows);
            Progress?.Report(IMPORT_COMPLETE_PROGRESS_PERCENT);
            return Result;
        }

        /// <summary>
        /// Parses one AGD data row into geographic coordinates, elevations, and code text.
        /// </summary>
        static private bool TryParseAgdRow
            (
            ReadOnlySpan<char> Row,
            out double Lat,
            out double Lon,
            out double ExistingM,
            out double ProposedM,
            out double CutFillM,
            out ReadOnlySpan<char> Code
            )
        {
            Lat = 0;
            Lon = 0;
            ExistingM = 0;
            ProposedM = 0;
            CutFillM = 0;
            Code = ReadOnlySpan<char>.Empty;

            int FieldIndex = 0;
            int Index = 0;
            ReadOnlySpan<char> ExistingText = ReadOnlySpan<char>.Empty;
            ReadOnlySpan<char> ProposedText = ReadOnlySpan<char>.Empty;
            ReadOnlySpan<char> CutFillText = ReadOnlySpan<char>.Empty;
            ReadOnlySpan<char> CodeText = ReadOnlySpan<char>.Empty;

            while (Index <= Row.Length)
            {
                int FieldStart = Index;
                while (Index < Row.Length && Row[Index] != ',')
                    Index++;

                ReadOnlySpan<char> Field = Row[FieldStart..Index].Trim();
                switch (FieldIndex)
                {
                    case 0:
                        if (Field.IsEmpty || !double.TryParse(Field, NumberStyles.Float, CultureInfo.InvariantCulture, out Lat))
                            return false;
                        break;
                    case 1:
                        if (Field.IsEmpty || !double.TryParse(Field, NumberStyles.Float, CultureInfo.InvariantCulture, out Lon))
                            return false;
                        break;
                    case 2:
                        ExistingText = Field;
                        break;
                    case 3:
                        ProposedText = Field;
                        break;
                    case 4:
                        CutFillText = Field;
                        break;
                    case 5:
                        CodeText = Field;
                        break;
                }

                FieldIndex++;
                if (Index >= Row.Length)
                    break;
                Index++;
            }

            if (FieldIndex < 4)
                return false;

            if (!DelimitedTextParser.TryParseOptionalDouble(ProposedText, out ProposedM))
                ProposedM = double.NaN;

            if (!DelimitedTextParser.TryParseOptionalDouble(CutFillText, out CutFillM))
                CutFillM = double.NaN;

            Code = CodeText;
            if (!DelimitedTextParser.TryParseOptionalDouble(ExistingText, out ExistingM))
            {
                ExistingM = double.NaN;
                return !Code.IsEmpty;
            }

            return true;
        }

        /// <summary>
        /// Writes survey benchmarks and valid grid bins to an AGD comma-separated file.
        /// </summary>
        /// <param name="FilePath">Destination file path.</param>
        /// <param name="Survey">Survey containing benchmarks to export first.</param>
        /// <param name="Grid">Design grid whose valid bins become data rows.</param>
        /// <param name="Parameters">Design parameters (reserved for future AGD fields).</param>
        static public void Export
            (
            string FilePath,
            SurveyModel Survey,
            DesignGrid Grid,
            DesignParameters Parameters
            )
        {
            StringBuilder Sb = new StringBuilder();
            Sb.AppendLine(HEADER_LINE);

            // List main benchmark rows before secondary benchmarks for AGD reader compatibility.
            foreach (Benchmark Bm in Survey.Benchmarks.OrderBy(Benchmark =>
                Benchmark.Name.Contains("mb", StringComparison.OrdinalIgnoreCase) ? 0 : 1))
            {
                Sb.AppendLine(string.Join(",",
                    Bm.Location.Latitude.ToString("F8", CultureInfo.InvariantCulture),
                    Bm.Location.Longitude.ToString("F8", CultureInfo.InvariantCulture),
                    Bm.Elevation.ToString("F3", CultureInfo.InvariantCulture),
                    "",
                    "",
                    Bm.Name,
                    ""));
            }

            IEnumerable<GridBinData> ValidBins = Grid.Bins
                .Where(Bin => Bin.Valid && Bin.ExistingM != FieldConstants.BIN_NO_DATA_SENTINEL)
                .OrderBy(Bin => Bin.Y * Grid.Width + Bin.X);

            foreach (GridBinData Bin in ValidBins)
            {
                double CutFill = Bin.ProposedM - Bin.ExistingM;
                Sb.AppendLine(string.Join(",",
                    Bin.CentroidLat.ToString("F8", CultureInfo.InvariantCulture),
                    Bin.CentroidLon.ToString("F8", CultureInfo.InvariantCulture),
                    Bin.ExistingM.ToString("F3", CultureInfo.InvariantCulture),
                    Bin.ProposedM.ToString("F3", CultureInfo.InvariantCulture),
                    CutFill.ToString("F3", CultureInfo.InvariantCulture),
                    "3GRD",
                    ""));
            }

            File.WriteAllText(FilePath, Sb.ToString(), Encoding.UTF8);
        }

        /// <summary>
        /// Builds a UTM-aligned design grid from parsed AGD data rows, fits the design plane,
        /// and attaches grid and inferred parameters to the import result.
        /// </summary>
        /// <param name="Result">Import result receiving grid and default parameters.</param>
        /// <param name="Rows">Latitude/longitude rows with existing and proposed elevations.</param>
        /// <exception cref="InvalidDataException">Rows span more than one UTM zone or hemisphere.</exception>
        static private void BuildGridFromAgdRows
            (
            AgdImportResult Result,
            List<(double Lat, double Lon, double Existing, double Proposed, bool Measured)> Rows
            )
        {
            if (!Rows.Exists(Row => Row.Measured))
                return;

            double MinLat = Rows.Min(Row => Row.Lat);
            double MinLon = Rows.Min(Row => Row.Lon);
            UTM.UTMCoordinate Sw = UTM.FromLatLon(MinLat, MinLon);
            int Zone = Sw.Zone;
            bool North = Sw.IsNorthernHemisphere;

            double MinX = double.MaxValue, MinY = double.MaxValue, MaxX = double.MinValue, MaxY = double.MinValue;
            List<DesignSample> Samples = new List<DesignSample>(Rows.Count);

            foreach ((double Lat, double Lon, double Existing, double Proposed, bool Measured) Row in Rows)
            {
                UTM.UTMCoordinate C = UTM.FromLatLon(Row.Lat, Row.Lon);
                if ((C.Zone != Zone) || (C.IsNorthernHemisphere != North))
                    throw new InvalidDataException("Field crosses UTM zone boundaries.");

                Samples.Add(new DesignSample(C.Easting, C.Northing, Row.Existing, Row.Proposed, Row.Measured));
            }

            double SpacingM = CoarseGridFiller.MeasureSpacingM(Samples);
            bool IsCoarse = CoarseGridFiller.IsCoarse(SpacingM);
            if (!IsCoarse)
            {
                // Every bin of the field has its own row, so a row without ground is not in the field.
                Rows = Rows.Where(Row => Row.Measured).ToList();
                Samples.RemoveAll(Sample => !Sample.Measured);
            }

            foreach (DesignSample Sample in Samples)
            {
                MinX = Math.Min(MinX, Sample.EastingM);
                MinY = Math.Min(MinY, Sample.NorthingM);
                MaxX = Math.Max(MaxX, Sample.EastingM);
                MaxY = Math.Max(MaxY, Sample.NorthingM);
            }

            // Match FieldCreator padding so bin indices align with the grid origin.
            double PaddingM = IsCoarse ? FieldConstants.BIN_SIZE_M : ChoosePaddingM(Samples, MinX, MinY);
            MinX -= PaddingM;
            MinY -= PaddingM;
            MaxX += FieldConstants.BIN_SIZE_M;
            MaxY += FieldConstants.BIN_SIZE_M;

            int Width = (int)Math.Ceiling((MaxX - MinX) / FieldConstants.BIN_SIZE_M) + 1;
            int Height = (int)Math.Ceiling((MaxY - MinY) / FieldConstants.BIN_SIZE_M) + 1;
            MaxX = MinX + Width * FieldConstants.BIN_SIZE_M;
            MaxY = MinY + Height * FieldConstants.BIN_SIZE_M;

            DesignGrid Grid = new DesignGrid
            {
                Width = Width,
                Height = Height,
                UtmZone = Zone,
                UtmNorth = North,
                OriginEastingM = MinX,
                OriginNorthingM = MinY,
                MinX = MinX,
                MinY = MinY,
                MaxX = MaxX,
                MaxY = MaxY,
                PlaneA = 0,
                PlaneB = 0,
                PlaneC = 0
            };

            if (IsCoarse)
            {
                // The rest of Designer clips to the boundary, so one that is not around the design would hide it.
                if (!CoarseGridFiller.Fill(Grid, Samples, SpacingM, BuildBoundaryRing(Result.Survey)))
                    Result.Survey.BoundaryPoints.Clear();
            }
            else
                AddOneBinPerSample(Grid, Samples, Rows);

            CompactGridToPopulatedBins(Grid);
            DesignPlaneFitter.ApplyToGrid(Grid);
            Result.Grid = Grid;
            Result.Parameters = DesignPlaneFitter.InferParametersFromGrid(Grid);
            Result.CutFillRatioNote = DesignPlaneFitter.InferCutFillRatio(Grid).Note;
        }

        /// <summary>
        /// Chooses the space between the first points and the grid origin so that the most points get their own bin.
        /// With one bin of padding, the points of a file that Designer wrote lie on the edge between two bins, where
        /// rounding puts two points in one bin and leaves the next one empty. Half a bin more puts them in the middle.
        /// </summary>
        /// <param name="Samples">Design points.</param>
        /// <param name="MinX">Lowest easting of the points.</param>
        /// <param name="MinY">Lowest northing of the points.</param>
        /// <returns>Padding in metres.</returns>
        static private double ChoosePaddingM
            (
            List<DesignSample> Samples,
            double MinX,
            double MinY
            )
        {
            int CountFilledBins
                (
                double PaddingM
                )
            {
                HashSet<(int Bx, int By)> Filled = new HashSet<(int Bx, int By)>(Samples.Count);
                foreach (DesignSample Sample in Samples)
                {
                    Filled.Add((
                        (int)Math.Floor((Sample.EastingM - (MinX - PaddingM)) / FieldConstants.BIN_SIZE_M),
                        (int)Math.Floor((Sample.NorthingM - (MinY - PaddingM)) / FieldConstants.BIN_SIZE_M)));
                }

                return Filled.Count;
            }

            const double WHOLE_BIN_M = FieldConstants.BIN_SIZE_M;
            const double CENTRED_M = FieldConstants.BIN_SIZE_M * (1.0 + FieldConstants.BIN_CENTER_OFFSET);
            return CountFilledBins(CENTRED_M) > CountFilledBins(WHOLE_BIN_M) ? CENTRED_M : WHOLE_BIN_M;
        }

        /// <summary>
        /// Puts each design point in the bin that it lies in, for files with a point for every bin.
        /// </summary>
        /// <param name="Grid">Empty grid with its origin and size set.</param>
        /// <param name="Samples">Design points.</param>
        /// <param name="Rows">The rows that the design points came from, in the same order.</param>
        static private void AddOneBinPerSample
            (
            DesignGrid Grid,
            List<DesignSample> Samples,
            List<(double Lat, double Lon, double Existing, double Proposed, bool Measured)> Rows
            )
        {
            Dictionary<(int Bx, int By), (double SumExisting, double SumProposed, double SumLat, double SumLon, int Count)> Grouped =
                new Dictionary<(int Bx, int By), (double SumExisting, double SumProposed, double SumLat, double SumLon, int Count)>(Samples.Count);

            for (int Index = 0; Index < Samples.Count; Index++)
            {
                DesignSample Row = Samples[Index];
                int Bx = (int)Math.Floor((Row.EastingM - Grid.OriginEastingM) / FieldConstants.BIN_SIZE_M);
                int By = (int)Math.Floor((Row.NorthingM - Grid.OriginNorthingM) / FieldConstants.BIN_SIZE_M);
                if ((Bx < 0) || (Bx >= Grid.Width) || (By < 0) || (By >= Grid.Height))
                    continue;

                (int Bx, int By) Key = (Bx, By);
                if (Grouped.TryGetValue(Key, out (double SumExisting, double SumProposed, double SumLat, double SumLon, int Count) Agg))
                    Grouped[Key] = (Agg.SumExisting + Row.ExistingM, Agg.SumProposed + Row.ProposedM, Agg.SumLat + Rows[Index].Lat, Agg.SumLon + Rows[Index].Lon, Agg.Count + 1);
                else
                    Grouped[Key] = (Row.ExistingM, Row.ProposedM, Rows[Index].Lat, Rows[Index].Lon, 1);
            }

            foreach (KeyValuePair<(int Bx, int By), (double SumExisting, double SumProposed, double SumLat, double SumLon, int Count)> Entry in Grouped)
            {
                (int Bx, int By) = Entry.Key;
                (double SumExisting, double SumProposed, double SumLat, double SumLon, int Count) = Entry.Value;
                Grid.Bins.Add(new GridBinData
                {
                    X = Bx,
                    Y = By,
                    ExistingM = SumExisting / Count,
                    ProposedM = SumProposed / Count,
                    CentroidLat = SumLat / Count,
                    CentroidLon = SumLon / Count,
                    Valid = true
                });
            }
        }

        /// <summary>
        /// Gets the 2PER boundary in UTM metres.
        /// </summary>
        /// <param name="Survey">Survey with the boundary points of the file.</param>
        /// <returns>Ring in order around the field, or an empty list when the file has no boundary.</returns>
        static private List<(double X, double Y)> BuildBoundaryRing
            (
            SurveyModel Survey
            )
        {
            List<(double Lat, double Lon)> Points = Survey.BoundaryPoints
                .Select(Point => (Point.Latitude, Point.Longitude))
                .ToList();
            return BoundaryMask.BuildUtmRing(BoundaryMask.OrderBoundaryLatLon(Points));
        }

        /// <summary>
        /// Reindexes a sparse AGD grid to a tight width/height around populated bins only.
        /// </summary>
        static private void CompactGridToPopulatedBins
            (
            DesignGrid Grid
            )
        {
            if (Grid.Bins.Count == 0)
            {
                Grid.Width = 0;
                Grid.Height = 0;
                return;
            }

            int MinBx = Grid.Bins.Min(B => B.X);
            int MinBy = Grid.Bins.Min(B => B.Y);
            int MaxBx = Grid.Bins.Max(B => B.X);
            int MaxBy = Grid.Bins.Max(B => B.Y);

            // Keep one empty bin margin so bilinear interpolation has corner neighbours when possible.
            int OriginBx = Math.Max(0, MinBx - COMPACT_GRID_MARGIN_BINS);
            int OriginBy = Math.Max(0, MinBy - COMPACT_GRID_MARGIN_BINS);
            int CompactWidth = (MaxBx - OriginBx) + COMPACT_GRID_EDGE_PADDING_BINS;
            int CompactHeight = (MaxBy - OriginBy) + COMPACT_GRID_EDGE_PADDING_BINS;

            double OriginEastingM = Grid.OriginEastingM + OriginBx * FieldConstants.BIN_SIZE_M;
            double OriginNorthingM = Grid.OriginNorthingM + OriginBy * FieldConstants.BIN_SIZE_M;
            double MaxEastingM = OriginEastingM + CompactWidth * FieldConstants.BIN_SIZE_M;
            double MaxNorthingM = OriginNorthingM + CompactHeight * FieldConstants.BIN_SIZE_M;

            foreach (GridBinData Bin in Grid.Bins)
            {
                Bin.X -= OriginBx;
                Bin.Y -= OriginBy;
            }

            Grid.Width = CompactWidth;
            Grid.Height = CompactHeight;
            Grid.OriginEastingM = OriginEastingM;
            Grid.OriginNorthingM = OriginNorthingM;
            Grid.MinX = OriginEastingM;
            Grid.MinY = OriginNorthingM;
            Grid.MaxX = MaxEastingM;
            Grid.MaxY = MaxNorthingM;
        }
    }
}
