using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Export.CutSheet
{
    /// <summary>
    /// A cross section square to the pipeline.
    /// </summary>
    /// <param name="Number">Number on the map.</param>
    /// <param name="StationM">Metres along the pipeline from the first place in the field.</param>
    /// <param name="AlongM">Metres along the ridge line, as the ridge is measured.</param>
    /// <param name="Latitude">Latitude on the pipeline in degrees.</param>
    /// <param name="Longitude">Longitude on the pipeline in degrees.</param>
    /// <param name="ExistingM">Existing ground over the pipeline in metres, or null when it is not in the field there.</param>
    /// <param name="ProposedM">Proposed ground over the pipeline in metres, or null when it is not in the field there.</param>
    /// <param name="LeastFillM">Least fill anywhere in the protected strip on this section in metres. A cut is negative. Null when the strip is not in the field there.</param>
    /// <param name="NearestCutLeftM">Metres from the pipeline to the first cut on the left, or null when there is none.</param>
    /// <param name="NearestCutRightM">Metres from the pipeline to the first cut on the right, or null when there is none.</param>
    /// <param name="IsClosest">True when the cut nearest to the pipeline in the whole field is on this section.</param>
    public sealed record CutSheetPipelineSection(
        int Number,
        double StationM,
        double AlongM,
        double Latitude,
        double Longitude,
        double? ExistingM,
        double? ProposedM,
        double? LeastFillM,
        double? NearestCutLeftM,
        double? NearestCutRightM,
        bool IsClosest);

    /// <summary>
    /// Measures the proposed ground around a pipeline that a ridge protects. Nothing is taken from the design settings on trust:
    /// every cell of the reported ground in the strip is checked.
    /// </summary>
    public sealed class CutSheetPipeline
    {
        /// <summary>Largest cut that is only rounding, in metres. Saved haul plans round heights to less than this.</summary>
        public const double SMALLEST_CUT_M = 0.001;

        /// <summary>Most cross sections at even distances. One more goes where the nearest cut is.</summary>
        private const int MOST_SECTIONS = 11;

        /// <summary>How far to look for a cut on a cross section, in metres.</summary>
        private const double LOOK_M = 400.0;

        /// <summary>Widest cross section to each side in metres.</summary>
        private const double WIDEST_M = 90.0;

        /// <summary>Narrowest cross section to each side, in half widths of the strip.</summary>
        private const double NARROWEST_HALVES = 2.5;

        /// <summary>Ground shown past the first cut, as a share of the distance to it.</summary>
        private const double PAST_CUT_SHARE = 1.4;

        /// <summary>Samples in a cell.</summary>
        private const double SAMPLES_PER_CELL = 2.0;

        /// <summary>Room for rounding when a cell only touches the strip, in metres.</summary>
        private const double TOUCH_M = 1e-6;

        /// <summary>Middle of a cell as a share of its size.</summary>
        private const double CELL_MIDDLE = 0.5;

        private readonly CutSheetSurface _Surface;
        private readonly RidgeGeometry _Line;

        private CutSheetPipeline
            (
            CutSheetSurface Surface,
            DesignRidge Ridge
            )
        {
            _Surface = Surface;
            _Line = new RidgeGeometry(Ridge.Ends);
            HalfM = Math.Max(0.0, Ridge.WidthM) * 0.5;
        }

        /// <summary>Protected distance on each side of the pipeline in metres.</summary>
        public double HalfM { get; }

        /// <summary>Length of the strip in the field in metres.</summary>
        public double LengthM { get; private set; }

        /// <summary>Metres along the ridge line where the strip starts in the field.</summary>
        public double StartAlongM { get; private set; }

        /// <summary>Cells in the strip, or partly in it.</summary>
        public int CellCount { get; private set; }

        /// <summary>Distance between the places that were checked, in metres.</summary>
        public double CellM => _Surface.CellM;

        /// <summary>Deepest cut in the strip in metres, zero when there is none.</summary>
        public double DeepestCutM { get; private set; }

        /// <summary>Least fill in the strip in metres, zero when some of it is cut or left alone.</summary>
        public double LeastFillM { get; private set; }

        /// <summary>Highest fill in the strip in metres.</summary>
        public double MostFillM { get; private set; }

        /// <summary>Distance from the pipeline to the nearest cut on the left in metres, or null when there is none.</summary>
        public double? NearestCutLeftM { get; private set; }

        /// <summary>Distance from the pipeline to the nearest cut on the right in metres, or null when there is none.</summary>
        public double? NearestCutRightM { get; private set; }

        /// <summary>True when nothing is cut in the strip.</summary>
        public bool IsClear => DeepestCutM <= SMALLEST_CUT_M;

        /// <summary>Compass direction to the left, looking along the pipeline.</summary>
        public string LeftLabel => PointOf(_Line.AwayDegA);

        /// <summary>Compass direction to the right.</summary>
        public string RightLabel => PointOf(_Line.AwayDegB);

        /// <summary>Compass point of the end where the distances start.</summary>
        public string StartLabel => PointOf(_Line.BearingDeg + (FieldConstants.DEGREES_FULL_CIRCLE * 0.5));

        /// <summary>Compass point of the other end.</summary>
        public string EndLabel => PointOf(_Line.BearingDeg);

        /// <summary>Ground to show on each side of the pipeline on a cross section, in metres.</summary>
        public double ReachM { get; private set; }

        /// <summary>Cross sections along the pipeline.</summary>
        public IReadOnlyList<CutSheetPipelineSection> Sections { get; private set; } = Array.Empty<CutSheetPipelineSection>();

        /// <summary>
        /// Measures the ground around the pipeline.
        /// </summary>
        /// <param name="Project">Project with a design.</param>
        /// <param name="Surface">Ground the cut sheet reports.</param>
        /// <param name="Units">Units for round distances.</param>
        /// <returns>Measurements, or null when the design has no pipeline in the field.</returns>
        static public CutSheetPipeline? Measure
            (
            ProjectDocument Project,
            CutSheetSurface Surface,
            CutSheetUnits Units
            )
        {
            if (Project.DesignParameters is not { HasRidge: true, Ridge: { IsPipeline: true } Ridge })
                return null;

            CutSheetPipeline Found = new CutSheetPipeline(Surface, Ridge);
            if (!Found.CheckEveryCell(out double ClosestAlongM))
                return null;

            Found.PlaceSections(Units, ClosestAlongM);
            return Found;
        }

        /// <summary>
        /// Finds a place measured from the pipeline.
        /// </summary>
        /// <param name="AlongM">Metres along the ridge line.</param>
        /// <param name="RightM">Metres to the right of it, negative to the left.</param>
        /// <returns>Latitude and longitude in degrees.</returns>
        public (double Latitude, double Longitude) PlaceAt
            (
            double AlongM,
            double RightM
            )
        {
            (double X, double Y) = _Line.PlaceAt(AlongM, -RightM);
            UTM.ToLatLon(_Surface.Zone, _Surface.IsNorthern, X, Y, out double Latitude, out double Longitude);
            return (Latitude, Longitude);
        }

        /// <summary>
        /// Reads the ground on a cross section.
        /// </summary>
        /// <param name="Section">Cross section.</param>
        /// <param name="SpanM">Height from the bottom to the top edge in metres. Every cross section uses the same one, so they can be compared.</param>
        /// <returns>Drawing of it, with the left side on the left.</returns>
        public CutSheetSection Cut
            (
            CutSheetPipelineSection Section,
            double SpanM
            )
        {
            (double[] AtM, double[] ExistingM, double[] ProposedM) = Sample(-ReachM, ReachM, RightM => _Line.PlaceAt(Section.AlongM, -RightM));
            (double Low, double High) = RangeOf(ExistingM, ProposedM);
            double MiddleM = (Low + High) * 0.5;
            return new CutSheetSection
            {
                AtM = AtM,
                ExistingM = ExistingM,
                ProposedM = ProposedM,
                RangeM = (-ReachM, ReachM),
                HeightM = (MiddleM - (SpanM * 0.5), MiddleM + (SpanM * 0.5)),
                StartLabel = LeftLabel,
                EndLabel = RightLabel,
                ProtectedM = HalfM
            };
        }

        /// <summary>
        /// Finds the height range that fits every cross section.
        /// </summary>
        /// <returns>Metres from the bottom to the top edge.</returns>
        public double SectionSpanM
            (
            )
        {
            double SpanM = 0.0;
            foreach (CutSheetPipelineSection Section in Sections)
            {
                (_, double[] ExistingM, double[] ProposedM) = Sample(-ReachM, ReachM, RightM => _Line.PlaceAt(Section.AlongM, -RightM));
                (double Low, double High) = RangeOf(ExistingM, ProposedM);
                SpanM = Math.Max(SpanM, High - Low);
            }

            (double Bottom, double Top) = CutSheetSection.Pad(0.0, SpanM);
            return Top - Bottom;
        }

        /// <summary>
        /// Reads the ground right over the pipeline, from one side of the field to the other.
        /// </summary>
        /// <returns>Drawing of it.</returns>
        public CutSheetSection Profile
            (
            )
        {
            (double[] AtM, double[] ExistingM, double[] ProposedM) = Sample(0.0, LengthM, StationM => _Line.PlaceAt(StartAlongM + StationM, 0.0));
            (double Low, double High) = RangeOf(ExistingM, ProposedM);
            return new CutSheetSection
            {
                AtM = AtM,
                ExistingM = ExistingM,
                ProposedM = ProposedM,
                RangeM = (0.0, LengthM),
                HeightM = CutSheetSection.Pad(Low, High),
                StartLabel = StartLabel,
                EndLabel = EndLabel
            };
        }

        /// <summary>
        /// Checks every cell of the field, in the strip for cuts, and outside it for the nearest one.
        /// </summary>
        /// <param name="ClosestAlongM">Metres along the ridge line of the cut that is nearest to the pipeline. Not a number when nothing is cut.</param>
        /// <returns>False when the strip is not in the field.</returns>
        private bool CheckEveryCell
            (
            out double ClosestAlongM
            )
        {
            double CellReachM = _Line.CellReachM(_Surface.CellM);
            double FirstM = double.PositiveInfinity;
            double LastM = double.NegativeInfinity;
            double LeastM = double.PositiveInfinity;
            double MostM = double.NegativeInfinity;
            double LeftM = double.PositiveInfinity;
            double RightM = double.PositiveInfinity;
            ClosestAlongM = double.NaN;
            for (int Row = 0; Row < _Surface.Rows; Row++)
            {
                for (int Col = 0; Col < _Surface.Cols; Col++)
                {
                    if (!_Surface.Drawn[Row, Col])
                        continue;

                    (double AlongM, double AwayM) = _Line.Measure(
                        _Surface.MinX + ((Col + CELL_MIDDLE) * _Surface.CellM),
                        _Surface.MinY + ((Row + CELL_MIDDLE) * _Surface.CellM));
                    double DepthM = _Surface.Proposed[Row, Col] - _Surface.Existing[Row, Col];

                    // A cell counts from its nearest edge, so one that is only partly in the strip is checked too.
                    double EdgeM = Math.Max(0.0, Math.Abs(AwayM) - CellReachM);
                    if (DepthM < -SMALLEST_CUT_M)
                    {
                        if (EdgeM < Math.Min(LeftM, RightM))
                            ClosestAlongM = AlongM;
                        if (AwayM >= 0.0)
                            LeftM = Math.Min(LeftM, EdgeM);
                        else
                            RightM = Math.Min(RightM, EdgeM);
                    }

                    if (EdgeM > Math.Max(0.0, HalfM - TOUCH_M))
                        continue;

                    CellCount++;
                    LeastM = Math.Min(LeastM, DepthM);
                    MostM = Math.Max(MostM, DepthM);
                    FirstM = Math.Min(FirstM, AlongM);
                    LastM = Math.Max(LastM, AlongM);
                }
            }

            if (CellCount == 0 || LastM <= FirstM)
                return false;

            StartAlongM = FirstM;
            LengthM = LastM - FirstM;
            DeepestCutM = Math.Max(0.0, -LeastM);
            LeastFillM = Math.Max(0.0, LeastM);
            MostFillM = Math.Max(0.0, MostM);
            NearestCutLeftM = double.IsFinite(LeftM) ? LeftM : null;
            NearestCutRightM = double.IsFinite(RightM) ? RightM : null;
            return true;
        }

        /// <summary>
        /// Picks the cross sections: at even distances, and where the nearest cut is.
        /// </summary>
        /// <param name="Units">Units for round distances.</param>
        /// <param name="ClosestAlongM">Metres along the ridge line of the nearest cut, or not a number.</param>
        private void PlaceSections
            (
            CutSheetUnits Units,
            double ClosestAlongM
            )
        {
            double StepM = Units.StakeStepM(LengthM / MOST_SECTIONS);
            List<double> StationsM = new List<double>();
            for (int Number = 1; Number * StepM < LengthM && StationsM.Count < MOST_SECTIONS; Number++)
                StationsM.Add(Number * StepM);
            if (StationsM.Count == 0)
                StationsM.Add(LengthM * 0.5);

            double ClosestM = ClosestAlongM - StartAlongM;
            bool HasClosest = ClosestM >= 0.0 && ClosestM <= LengthM;
            if (HasClosest)
            {
                StationsM.RemoveAll(StationM => Math.Abs(StationM - ClosestM) < _Surface.CellM);
                StationsM.Add(ClosestM);
                StationsM.Sort();
            }

            Sections = StationsM.Select((StationM, Index) => MeasureSection(Index + 1, StationM, HasClosest && StationM == ClosestM)).ToList();
            double FurthestCutM = Sections
                .SelectMany(Section => new[] { Section.NearestCutLeftM, Section.NearestCutRightM })
                .Max() ?? 0.0;
            double RoundM = Units.RoundDistanceM(HalfM > 0.0 ? HalfM : StepM, 1.0);
            double WantedM = Math.Max(Math.Min(FurthestCutM * PAST_CUT_SHARE, WIDEST_M), Math.Max(HalfM * NARROWEST_HALVES, _Surface.CellM * 10.0));
            ReachM = RoundM < WantedM ? Math.Ceiling(WantedM / RoundM) * RoundM : WantedM;
        }

        /// <summary>
        /// Measures one cross section.
        /// </summary>
        /// <param name="Number">Number on the map.</param>
        /// <param name="StationM">Metres from the start of the strip.</param>
        /// <param name="IsClosest">Whether the nearest cut is here.</param>
        /// <returns>Cross section.</returns>
        private CutSheetPipelineSection MeasureSection
            (
            int Number,
            double StationM,
            bool IsClosest
            )
        {
            double AlongM = StartAlongM + StationM;
            double StepM = _Surface.CellM / SAMPLES_PER_CELL;
            double LeastM = double.PositiveInfinity;
            for (double RightM = -HalfM; RightM <= HalfM + TOUCH_M; RightM += StepM)
            {
                (double X, double Y) = _Line.PlaceAt(AlongM, -RightM);
                if (_Surface.TryReadDepth(X, Y, out double DepthM))
                    LeastM = Math.Min(LeastM, DepthM);
            }

            double? NearestCut
                (
                double Side
                )
            {
                for (double AwayM = 0.0; AwayM <= LOOK_M; AwayM += StepM)
                {
                    (double X, double Y) = _Line.PlaceAt(AlongM, -Side * AwayM);
                    if (_Surface.TryReadDepth(X, Y, out double DepthM) && DepthM < -SMALLEST_CUT_M)
                        return AwayM;
                }

                return null;
            }

            (double MiddleX, double MiddleY) = _Line.PlaceAt(AlongM, 0.0);
            bool IsOnField = _Surface.TrySampleUtm(MiddleX, MiddleY, out double ExistingM, out double ProposedM);
            (double Latitude, double Longitude) = PlaceAt(AlongM, 0.0);
            return new CutSheetPipelineSection(
                Number,
                StationM,
                AlongM,
                Latitude,
                Longitude,
                IsOnField ? ExistingM : null,
                IsOnField ? ProposedM : null,
                double.IsFinite(LeastM) ? LeastM : null,
                NearestCut(-1.0),
                NearestCut(1.0),
                IsClosest);
        }

        /// <summary>
        /// Reads the ground at even distances along a line.
        /// </summary>
        /// <param name="FromM">First distance in metres.</param>
        /// <param name="ToM">Last distance in metres.</param>
        /// <param name="Place">Finds the easting and northing at a distance.</param>
        /// <returns>Distances and heights. A height is not a number outside the field.</returns>
        private (double[] AtM, double[] ExistingM, double[] ProposedM) Sample
            (
            double FromM,
            double ToM,
            Func<double, (double X, double Y)> Place
            )
        {
            int Count = Math.Max(2, (int)Math.Ceiling((ToM - FromM) * SAMPLES_PER_CELL / _Surface.CellM) + 1);
            double[] AtM = new double[Count];
            double[] ExistingM = new double[Count];
            double[] ProposedM = new double[Count];
            for (int Index = 0; Index < Count; Index++)
            {
                AtM[Index] = FromM + ((ToM - FromM) * Index / (Count - 1));
                (double X, double Y) = Place(AtM[Index]);
                _Surface.TrySampleUtm(X, Y, out ExistingM[Index], out ProposedM[Index]);
            }

            return (AtM, ExistingM, ProposedM);
        }

        /// <summary>
        /// Finds the lowest and highest of two lines.
        /// </summary>
        /// <param name="ExistingM">Existing ground in metres.</param>
        /// <param name="ProposedM">Proposed ground in metres.</param>
        /// <returns>Heights in metres, zero when there is no ground.</returns>
        static private (double Low, double High) RangeOf
            (
            double[] ExistingM,
            double[] ProposedM
            )
        {
            List<double> Heights = ExistingM.Concat(ProposedM).Where(HeightM => !double.IsNaN(HeightM)).ToList();
            return Heights.Count == 0 ? (0.0, 0.0) : (Heights.Min(), Heights.Max());
        }

        /// <summary>
        /// Names a compass direction.
        /// </summary>
        /// <param name="Degrees">Degrees clockwise from north.</param>
        /// <returns>Text such as NE.</returns>
        static private string PointOf
            (
            double Degrees
            )
        {
            return HaulPlanStatistics.FormatBearing(Degrees).Split(' ')[1];
        }
    }
}
