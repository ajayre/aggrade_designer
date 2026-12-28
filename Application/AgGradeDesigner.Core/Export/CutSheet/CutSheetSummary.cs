using System.Text.RegularExpressions;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;

using SkiaSharp;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// A benchmark as the cut sheet lists it.
    /// </summary>
    /// <param name="Name">Name.</param>
    /// <param name="EastM">Metres east of the master benchmark.</param>
    /// <param name="NorthM">Metres north of the master benchmark.</param>
    /// <param name="ElevationM">Elevation in metres.</param>
    /// <param name="ProposedM">Proposed ground at the benchmark in metres, or null when it is off the field.</param>
    public sealed record CutSheetBenchmark(string Name, double EastM, double NorthM, double ElevationM, double? ProposedM);

    /// <summary>
    /// The part of a road that is in the field. Only that part is built, even when the road was drawn past the edge.
    /// </summary>
    /// <param name="Road">Road as it was drawn.</param>
    /// <param name="Pieces">Lines inside the field. A road that leaves and comes back has several.</param>
    /// <param name="LengthM">Length inside the field in metres.</param>
    public sealed record CutSheetRoad(RoadFeature Road, IReadOnlyList<List<FeatureVertex>> Pieces, double LengthM);

    /// <summary>
    /// The numbers on the cut sheet. Depth is proposed minus existing, so cut is negative and fill is positive.
    /// </summary>
    public sealed class CutSheetSummary
    {
        /// <summary>Most cut bands, and most fill bands.</summary>
        private const int MOST_BANDS_PER_SIDE = 6;

        /// <summary>Most elevation bands.</summary>
        private const int MOST_ELEVATION_BANDS = 12;

        /// <summary>Room for rounding when a range ends exactly on a step, as a share of the step.</summary>
        private const double STEP_SLACK = 1e-6;

        /// <summary>Middle of a cell as a share of its size.</summary>
        private const double CELL_MIDDLE = 0.5;

        /// <summary>Cut colours, shallow to deep.</summary>
        static private readonly SKColor[] CutColors =
        {
            new SKColor(0xFFFBD5CF), new SKColor(0xFFF5AAA0), new SKColor(0xFFEC7C70),
            new SKColor(0xFFD94F45), new SKColor(0xFFB32F2A), new SKColor(0xFF7F1B1A)
        };

        /// <summary>Fill colours, shallow to deep.</summary>
        static private readonly SKColor[] FillColors =
        {
            new SKColor(0xFFCCE3FD), new SKColor(0xFF9DC8F7), new SKColor(0xFF6AABF1),
            new SKColor(0xFF338CED), new SKColor(0xFF1B64BE), new SKColor(0xFF0E3D7E)
        };

        /// <summary>On grade colour.</summary>
        static private readonly SKColor OnGradeColor = new SKColor(0xFFE9E9E4);

        /// <summary>Lowest ground colour.</summary>
        static private readonly SKColor LowGroundColor = new SKColor(0xFFFBF1DC);

        /// <summary>Highest ground colour.</summary>
        static private readonly SKColor HighGroundColor = new SKColor(0xFF7A4A12);

        /// <summary>Ground before and after.</summary>
        public required CutSheetSurface Surface { get; init; }

        /// <summary>Metres east and north of the master benchmark.</summary>
        public required CutSheetFrame Frame { get; init; }

        /// <summary>Cut and fill bands from the deepest cut to the deepest fill.</summary>
        public required IReadOnlyList<CutSheetBand> DepthBands { get; init; }

        /// <summary>Elevation bands from low to high. The existing and proposed maps share them.</summary>
        public required IReadOnlyList<CutSheetBand> ElevationBands { get; init; }

        /// <summary>Benchmarks, master first.</summary>
        public required IReadOnlyList<CutSheetBenchmark> Benchmarks { get; init; }

        /// <summary>Field edge, or null when unknown.</summary>
        public required IReadOnlyList<(double Lat, double Lon)>? Boundary { get; init; }

        /// <summary>Roads, clipped at the field edge. A road that is all outside is left out.</summary>
        public required IReadOnlyList<CutSheetRoad> Roads { get; init; }

        /// <summary>Field area in square metres.</summary>
        public double AreaM2 { get; private set; }

        /// <summary>Cut in cubic metres.</summary>
        public double CutM3 { get; private set; }

        /// <summary>Fill in cubic metres.</summary>
        public double FillM3 { get; private set; }

        /// <summary>Deepest cut in metres.</summary>
        public double MaxCutM { get; private set; }

        /// <summary>Highest fill in metres.</summary>
        public double MaxFillM { get; private set; }

        /// <summary>Metres east and north of the master benchmark to the deepest cut.</summary>
        public (double East, double North) MaxCutAt { get; private set; }

        /// <summary>Metres east and north of the master benchmark to the highest fill.</summary>
        public (double East, double North) MaxFillAt { get; private set; }

        /// <summary>Lowest and highest existing ground in metres.</summary>
        public (double Low, double High) ExistingRangeM { get; private set; }

        /// <summary>Lowest and highest proposed ground in metres.</summary>
        public (double Low, double High) ProposedRangeM { get; private set; }

        /// <summary>Whether one slope and direction describe the whole design.</summary>
        public bool IsPlane { get; private set; }

        /// <summary>Cut divided by fill, or null when there is no fill.</summary>
        public double? CutFillRatio => FillM3 > 0.0 ? CutM3 / FillM3 : null;

        /// <summary>
        /// Adds up the project's ground.
        /// </summary>
        /// <param name="Project">Project with a design.</param>
        /// <param name="Units">Units for the bands.</param>
        /// <returns>Numbers for the cut sheet.</returns>
        static public CutSheetSummary Build
            (
            ProjectDocument Project,
            CutSheetUnits Units
            )
        {
            return Build(Project, Units, CutSheetSurface.FromProject(Project), null);
        }

        /// <summary>
        /// Adds up some ground of a project.
        /// </summary>
        /// <param name="Project">Project with a design.</param>
        /// <param name="Units">Units for the bands.</param>
        /// <param name="Surface">Ground to add up.</param>
        /// <param name="Beside">Other ground it is compared with, or null. Both get the same bands, so the same colour means the same depth.</param>
        /// <returns>Numbers for the cut sheet.</returns>
        static public CutSheetSummary Build
            (
            ProjectDocument Project,
            CutSheetUnits Units,
            CutSheetSurface Surface,
            CutSheetSurface? Beside
            )
        {
            IReadOnlyList<Benchmark> Marks = Project.Survey?.Benchmarks ?? new List<Benchmark>();
            Benchmark? Master = CutSheetFrame.FindMaster(Marks);
            CutSheetFrame Frame;
            if (Master != null)
            {
                Frame = new CutSheetFrame(Master.Location.Latitude, Master.Location.Longitude);
            }
            else
            {
                UTM.ToLatLon(Surface.Zone, Surface.IsNorthern, Surface.MinX, Surface.MinY, out double Latitude, out double Longitude);
                Frame = new CutSheetFrame(Latitude, Longitude);
            }

            Extremes Found = Measure(Surface);
            Extremes Other = Beside == null ? Found : Measure(Beside);
            IReadOnlyList<(double Lat, double Lon)>? Boundary = FieldBoundaryResolver.Resolve(Project.Survey, Project.DesignGrid);
            CutSheetSummary Summary = new CutSheetSummary
            {
                Surface = Surface,
                Frame = Frame,
                Boundary = Boundary,
                Roads = ClipRoads(Project.Features.Roads, Boundary, Frame),
                DepthBands = BuildDepthBands(Units, Math.Min(Found.LowDepthM, Other.LowDepthM), Math.Max(Found.HighDepthM, Other.HighDepthM)),
                ElevationBands = BuildElevationBands(
                    Units,
                    Math.Min(Math.Min(Found.Existing.Low, Found.Proposed.Low), Other.Proposed.Low),
                    Math.Max(Math.Max(Found.Existing.High, Found.Proposed.High), Other.Proposed.High)),
                Benchmarks = Marks
                    .OrderBy(Mark => ReferenceEquals(Mark, Master) ? 0 : 1)
                    .Select(Mark => ListBenchmark(Mark, Surface, Frame))
                    .ToList()
            };
            Summary.MaxCutM = Math.Max(0.0, -Found.LowDepthM);
            Summary.MaxFillM = Math.Max(0.0, Found.HighDepthM);
            Summary.MaxCutAt = CellAt(Surface, Frame, Found.LowRow, Found.LowCol);
            Summary.MaxFillAt = CellAt(Surface, Frame, Found.HighRow, Found.HighCol);
            Summary.ExistingRangeM = Found.Existing;
            Summary.ProposedRangeM = Found.Proposed;
            Summary.IsPlane = Project.DesignParameters?.HasRidge != true && DesignPlaneFitter.FitsPlane(Project.DesignGrid!);
            Summary.AddUp();
            return Summary;
        }

        /// <summary>
        /// Clips the roads at the field edge, the same way the haul planner does.
        /// </summary>
        /// <param name="Roads">Roads as they were drawn.</param>
        /// <param name="Boundary">Field edge, or null to keep the roads whole.</param>
        /// <param name="Frame">Metres from the master benchmark.</param>
        /// <returns>Roads with a part in the field.</returns>
        static private List<CutSheetRoad> ClipRoads
            (
            IReadOnlyList<RoadFeature> Roads,
            IReadOnlyList<(double Lat, double Lon)>? Boundary,
            CutSheetFrame Frame
            )
        {
            List<CutSheetRoad> Clipped = new List<CutSheetRoad>();
            foreach (RoadFeature Road in Roads)
            {
                List<List<FeatureVertex>> Pieces = RoadFieldClip.Clip(Road.Vertices, Boundary)
                    .Where(Piece => Piece.Count >= FieldFeatureSet.MIN_ROAD_VERTICES)
                    .ToList();
                if (Pieces.Count == 0)
                    continue;

                double LengthM = 0.0;
                foreach (List<FeatureVertex> Piece in Pieces)
                {
                    for (int Index = 1; Index < Piece.Count; Index++)
                    {
                        (double East0, double North0) = Frame.ToLocal(Piece[Index - 1].Latitude, Piece[Index - 1].Longitude);
                        (double East1, double North1) = Frame.ToLocal(Piece[Index].Latitude, Piece[Index].Longitude);
                        LengthM += Math.Sqrt(((East1 - East0) * (East1 - East0)) + ((North1 - North0) * (North1 - North0)));
                    }
                }

                Clipped.Add(new CutSheetRoad(Road, Pieces, LengthM));
            }

            return Clipped;
        }

        /// <summary>Extremes of the ground, and where they are.</summary>
        private sealed class Extremes
        {
            public double LowDepthM = double.PositiveInfinity;
            public int LowRow;
            public int LowCol;
            public double HighDepthM = double.NegativeInfinity;
            public int HighRow;
            public int HighCol;
            public (double Low, double High) Existing = (double.PositiveInfinity, double.NegativeInfinity);
            public (double Low, double High) Proposed = (double.PositiveInfinity, double.NegativeInfinity);
        }

        /// <summary>
        /// Finds the extremes of the ground.
        /// </summary>
        /// <param name="Surface">Ground.</param>
        /// <returns>Extremes.</returns>
        static private Extremes Measure
            (
            CutSheetSurface Surface
            )
        {
            Extremes Found = new Extremes();
            for (int Row = 0; Row < Surface.Rows; Row++)
            {
                for (int Col = 0; Col < Surface.Cols; Col++)
                {
                    if (!Surface.Valid[Row, Col])
                        continue;

                    double ExistingM = Surface.Existing[Row, Col];
                    double ProposedM = Surface.Proposed[Row, Col];
                    double DepthM = ProposedM - ExistingM;
                    if (DepthM < Found.LowDepthM)
                        (Found.LowDepthM, Found.LowRow, Found.LowCol) = (DepthM, Row, Col);
                    if (DepthM > Found.HighDepthM)
                        (Found.HighDepthM, Found.HighRow, Found.HighCol) = (DepthM, Row, Col);
                    Found.Existing = (Math.Min(Found.Existing.Low, ExistingM), Math.Max(Found.Existing.High, ExistingM));
                    Found.Proposed = (Math.Min(Found.Proposed.Low, ProposedM), Math.Max(Found.Proposed.High, ProposedM));
                }
            }

            return Found;
        }

        /// <summary>
        /// Adds each cell to its band and to the totals.
        /// </summary>
        private void AddUp
            (
            )
        {
            double CellM2 = Surface.CellM * Surface.CellM;
            for (int Row = 0; Row < Surface.Rows; Row++)
            {
                for (int Col = 0; Col < Surface.Cols; Col++)
                {
                    if (!Surface.Valid[Row, Col])
                        continue;

                    double DepthM = Surface.Proposed[Row, Col] - Surface.Existing[Row, Col];
                    CutSheetBand Band = DepthBands[CutSheetBand.Find(DepthBands, DepthM)];
                    Band.AreaM2 += CellM2;
                    if (DepthM < 0.0)
                        Band.CutM3 -= DepthM * CellM2;
                    else
                        Band.FillM3 += DepthM * CellM2;
                }
            }

            AreaM2 = DepthBands.Sum(Band => Band.AreaM2);
            CutM3 = DepthBands.Sum(Band => Band.CutM3);
            FillM3 = DepthBands.Sum(Band => Band.FillM3);
        }

        /// <summary>
        /// Divides cut and fill into round bands of equal depth. The same depth has the same strength of colour on both sides.
        /// </summary>
        /// <param name="Units">Units.</param>
        /// <param name="LowM">Deepest cut in metres, negative.</param>
        /// <param name="HighM">Highest fill in metres.</param>
        /// <returns>Bands from the deepest cut to the deepest fill.</returns>
        static internal IReadOnlyList<CutSheetBand> BuildDepthBands
            (
            CutSheetUnits Units,
            double LowM,
            double HighM
            )
        {
            double StepM = Math.Max(Units.RoundStepM(Math.Max(-LowM, HighM), MOST_BANDS_PER_SIDE), Units.RoundStepM(2.0 * Units.OnGradeM, 1));
            int CutCount = CountSteps(-LowM, StepM, Units.OnGradeM);
            int FillCount = CountSteps(HighM, StepM, Units.OnGradeM);
            int Deepest = Math.Max(CutCount, FillCount);
            List<CutSheetBand> Bands = new List<CutSheetBand>();
            for (int Index = CutCount; Index > 0; Index--)
            {
                double ShallowM = Index == 1 ? Units.OnGradeM : (Index - 1) * StepM;
                Bands.Add(new CutSheetBand
                {
                    LowM = Index == CutCount ? double.NegativeInfinity : -Index * StepM,
                    HighM = -ShallowM,
                    Label = $"{Units.FormatHeight(ShallowM)} – {Units.FormatHeight(Index * StepM)}",
                    Color = PickColor(CutColors, Index, Deepest)
                });
            }

            Bands.Add(new CutSheetBand
            {
                LowM = CutCount == 0 ? double.NegativeInfinity : -Units.OnGradeM,
                HighM = FillCount == 0 ? double.PositiveInfinity : Units.OnGradeM,
                Label = $"± {Units.FormatHeight(Units.OnGradeM)}",
                Color = OnGradeColor
            });
            for (int Index = 1; Index <= FillCount; Index++)
            {
                double ShallowM = Index == 1 ? Units.OnGradeM : (Index - 1) * StepM;
                Bands.Add(new CutSheetBand
                {
                    LowM = ShallowM,
                    HighM = Index == FillCount ? double.PositiveInfinity : Index * StepM,
                    Label = $"{Units.FormatHeight(ShallowM)} – {Units.FormatHeight(Index * StepM)}",
                    Color = PickColor(FillColors, Index, Deepest)
                });
            }

            return Bands;
        }

        /// <summary>
        /// Counts the bands on one side of grade.
        /// </summary>
        /// <param name="DeepestM">Deepest cut or fill in metres, positive.</param>
        /// <param name="StepM">Depth of a band in metres.</param>
        /// <param name="OnGradeM">Largest depth that counts as on grade, in metres.</param>
        /// <returns>Number of bands.</returns>
        static private int CountSteps
            (
            double DeepestM,
            double StepM,
            double OnGradeM
            )
        {
            return DeepestM <= OnGradeM ? 0 : Math.Max(1, (int)Math.Ceiling((DeepestM / StepM) - STEP_SLACK));
        }

        /// <summary>
        /// Spreads the colours over the bands.
        /// </summary>
        /// <param name="Colors">Colours, shallow to deep.</param>
        /// <param name="Index">Band number from 1.</param>
        /// <param name="Count">Bands on the deeper side.</param>
        /// <returns>Colour.</returns>
        static private SKColor PickColor
            (
            SKColor[] Colors,
            int Index,
            int Count
            )
        {
            return Count <= 1
                ? Colors[Colors.Length / 2]
                : Colors[(int)Math.Round((Index - 1) * (Colors.Length - 1) / (double)(Count - 1))];
        }

        /// <summary>
        /// Divides the ground into round elevation bands.
        /// </summary>
        /// <param name="Units">Units.</param>
        /// <param name="LowM">Lowest ground in metres.</param>
        /// <param name="HighM">Highest ground in metres.</param>
        /// <returns>Bands from low to high.</returns>
        static internal IReadOnlyList<CutSheetBand> BuildElevationBands
            (
            CutSheetUnits Units,
            double LowM,
            double HighM
            )
        {
            // Starting on a round height can take one band more than the range alone needs.
            double StepM = Units.RoundStepM(HighM - LowM, MOST_ELEVATION_BANDS - 1);
            int First = (int)Math.Floor((LowM / StepM) + STEP_SLACK);
            int Last = Math.Max(First + 1, (int)Math.Ceiling((HighM / StepM) - STEP_SLACK));
            List<CutSheetBand> Bands = new List<CutSheetBand>();
            for (int Index = First; Index < Last; Index++)
            {
                double Share = Last - First == 1 ? CELL_MIDDLE : (Index - First) / (double)(Last - First - 1);
                Bands.Add(new CutSheetBand
                {
                    LowM = Index * StepM,
                    HighM = (Index + 1) * StepM,
                    Label = $"{Units.FormatHeight(Index * StepM)} – {Units.FormatHeight((Index + 1) * StepM)}",
                    Color = Mix(LowGroundColor, HighGroundColor, Share)
                });
            }

            return Bands;
        }

        /// <summary>
        /// Mixes two colours.
        /// </summary>
        /// <param name="From">First colour.</param>
        /// <param name="To">Second colour.</param>
        /// <param name="Share">Share of the second colour.</param>
        /// <returns>Colour.</returns>
        static internal SKColor Mix
            (
            SKColor From,
            SKColor To,
            double Share
            )
        {
            return new SKColor(
                (byte)Math.Round(From.Red + ((To.Red - From.Red) * Share)),
                (byte)Math.Round(From.Green + ((To.Green - From.Green) * Share)),
                (byte)Math.Round(From.Blue + ((To.Blue - From.Blue) * Share)));
        }

        /// <summary>
        /// Measures a benchmark from the master benchmark.
        /// </summary>
        /// <param name="Mark">Benchmark.</param>
        /// <param name="Surface">Ground.</param>
        /// <param name="Frame">Metres from the master benchmark.</param>
        /// <returns>Row for the cut sheet.</returns>
        static private CutSheetBenchmark ListBenchmark
            (
            Benchmark Mark,
            CutSheetSurface Surface,
            CutSheetFrame Frame
            )
        {
            (double East, double North) = Frame.ToLocal(Mark.Location.Latitude, Mark.Location.Longitude);
            UTM.UTMCoordinate At = UTM.FromLatLon(Mark.Location.Latitude, Mark.Location.Longitude);
            bool OnField = Surface.TrySampleUtm(At.Easting, At.Northing, out _, out double ProposedM);

            return new CutSheetBenchmark(BenchmarkName(Mark.Name), East, North, Mark.Elevation, OnField ? ProposedM : null);
        }

        /// <summary>
        /// Cleans the name of a benchmark. Survey files put a point number in front of the code, as in 0MB.
        /// </summary>
        /// <param name="Name">Name in the survey.</param>
        /// <returns>Name to print.</returns>
        static internal string BenchmarkName
            (
            string? Name
            )
        {
            return Regex.Replace((Name ?? string.Empty).Trim(), @"^\d+(?=(MB|BM))", string.Empty, RegexOptions.IgnoreCase);
        }

        /// <summary>
        /// Finds the middle of a cell.
        /// </summary>
        /// <param name="Surface">Ground.</param>
        /// <param name="Frame">Metres from the master benchmark.</param>
        /// <param name="Row">Row.</param>
        /// <param name="Col">Column.</param>
        /// <returns>Metres east and north.</returns>
        static private (double East, double North) CellAt
            (
            CutSheetSurface Surface,
            CutSheetFrame Frame,
            int Row,
            int Col
            )
        {
            UTM.ToLatLon(
                Surface.Zone,
                Surface.IsNorthern,
                Surface.MinX + ((Col + CELL_MIDDLE) * Surface.CellM),
                Surface.MinY + ((Row + CELL_MIDDLE) * Surface.CellM),
                out double Latitude,
                out double Longitude);
            return Frame.ToLocal(Latitude, Longitude);
        }
    }
}
