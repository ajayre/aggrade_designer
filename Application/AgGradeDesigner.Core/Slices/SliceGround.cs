using AgGradeDesigner.Core.Export.CutSheet;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Survey;

namespace AgGradeDesigner.Core.Slices
{
    /// <summary>
    /// Ground heights that slices are cut through. It keeps its own copy, so a slice can be dragged without reading the project again.
    /// </summary>
    public sealed class SliceGround
    {
        private const double CELL_MIDDLE = 0.5;
        private const double SAMPLES_PER_CELL = 2.0;
        private const int MAX_SAMPLES = 4000;

        // Above this many cells for each known height, the gaps between them have to be bridged.
        private const double COARSE_RATIO = 1.5;
        private const double REACH_SPACINGS = 1.5;
        private const int WIDEST_REACH = 4;
        private const double SURVEY_CELL_SHARE = 0.5;
        private const double SAME_PLACE = 1e-6;

        private static readonly string[] CompassPoints = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        private readonly double _CellM;
        private readonly double _MinX;
        private readonly double _MinY;
        private readonly int _Width;
        private readonly int _Height;
        private readonly bool[,] _Valid;
        private readonly double[,] _Original;
        private readonly double[,]? _Current;
        private readonly double[,]? _Proposed;
        private readonly (double Low, double High) _RangeM;

        // Cells to look around in when the heights are far apart. Zero when they fill the grid.
        private readonly int _Reach;
        private readonly List<(double X, double Y)>? _Ring;

        // Areas that count as outside the field. The heights around them must not fill them in.
        private readonly ExclusionRings _Ignored;

        private SliceGround
            (
            double CellM,
            double MinX,
            double MinY,
            bool[,] Valid,
            double[,] Original,
            double[,]? Current,
            double[,]? Proposed,
            IReadOnlyList<(double Lat, double Lon)>? Boundary,
            ExclusionRings? Ignored = null
            )
        {
            _Ignored = Ignored ?? ExclusionRings.None;
            _CellM = CellM;
            _MinX = MinX;
            _MinY = MinY;
            _Height = Valid.GetLength(0);
            _Width = Valid.GetLength(1);
            _Valid = Valid;
            _Original = Original;
            _Current = Current;
            _Proposed = Proposed;
            _RangeM = FindRange();
            if (Boundary == null)
                return;

            int Known = 0;
            foreach (bool Cell in Valid)
                Known += Cell ? 1 : 0;

            _Ring = BoundaryMask.BuildUtmRing(Boundary);
            double Ratio = (AreaM2(_Ring) - _Ignored.AreaWithinM2(_Ring)) / (Math.Max(1, Known) * CellM * CellM);
            if (Ratio > COARSE_RATIO)
                _Reach = (int)Math.Ceiling(REACH_SPACINGS * Math.Sqrt(Ratio));
        }

        /// <summary>
        /// Reads the original and the proposed ground of a design.
        /// </summary>
        /// <param name="Design">Design grid.</param>
        /// <param name="Boundary">Field boundary.</param>
        /// <param name="Exclusions">Areas where the ground stays as it is, or null for none.</param>
        /// <returns>Ground to slice.</returns>
        public static SliceGround FromDesign
            (
            DesignGrid Design,
            IReadOnlyList<(double Lat, double Lon)> Boundary,
            ExclusionRings? Exclusions = null
            )
        {
            int Rows = Math.Max(1, Design.Height);
            int Cols = Math.Max(1, Design.Width);
            bool[,] Valid = new bool[Rows, Cols];
            double[,] Original = new double[Rows, Cols];
            double[,] Proposed = new double[Rows, Cols];
            foreach (GridBinData Bin in Design.Bins)
            {
                if (!Bin.Valid || Bin.ExistingM == FieldConstants.BIN_NO_DATA_SENTINEL ||
                    Bin.X < 0 || Bin.Y < 0 || Bin.X >= Cols || Bin.Y >= Rows)
                    continue;

                Valid[Bin.Y, Bin.X] = true;
                Original[Bin.Y, Bin.X] = Bin.ExistingM;
                Proposed[Bin.Y, Bin.X] = (Exclusions?.ContainsBin(Design, Bin) == true) ? Bin.ExistingM : Bin.ProposedM;
            }

            return new SliceGround(
                Design.BinSizeM,
                Design.OriginEastingM,
                Design.OriginNorthingM,
                Valid,
                Original,
                null,
                Proposed,
                Boundary,
                Design.Ignored);
        }

        /// <summary>
        /// Uses the ground a cut sheet reports, so its cross sections and its volumes say the same thing.
        /// </summary>
        /// <param name="Surface">Ground before and after.</param>
        /// <returns>Ground to slice.</returns>
        public static SliceGround FromCutSheet
            (
            CutSheetSurface Surface
            )
        {
            return new SliceGround(
                Surface.CellM,
                Surface.MinX,
                Surface.MinY,
                Surface.Drawn,
                Surface.Existing,
                null,
                Surface.Proposed,
                null);
        }

        /// <summary>
        /// Reads the original ground and the design with its roads and pads built in.
        /// </summary>
        /// <param name="Finished">Existing and finished heights.</param>
        /// <param name="Exclusions">Areas where the ground stays as it is.</param>
        /// <returns>Ground to slice.</returns>
        public static SliceGround FromFinished
            (
            HaulGrid Finished,
            ExclusionRings Exclusions
            )
        {
            return FromCutSheet(CutSheetSurface.WithFeatures(Finished, Exclusions));
        }

        /// <summary>
        /// Reads the ground of a haul plan at one slider step.
        /// </summary>
        /// <param name="Before">Ground before the first haul.</param>
        /// <param name="Driven">Hauls and landplane passes already driven.</param>
        /// <returns>Ground to slice. The proposed ground includes roads and pads.</returns>
        public static SliceGround FromHaul
            (
            HaulGrid Before,
            IReadOnlyList<HaulPassDto> Driven
            )
        {
            HaulGrid Now = Driven.Count == 0 ? Before : HaulGridLeveling.BuildAfterPasses(Before, Driven);
            return new SliceGround(
                Before.GridSizeM,
                Before.MinX,
                Before.MinY,
                Before.Valid,
                Before.Existing,
                Now.Existing,
                Before.Target,
                null);
        }

        /// <summary>
        /// Reads the original ground of a survey that has no design yet.
        /// </summary>
        /// <param name="Survey">Survey.</param>
        /// <param name="Boundary">Field boundary.</param>
        /// <returns>Ground to slice.</returns>
        public static SliceGround FromSurvey
            (
            SurveyModel Survey,
            IReadOnlyList<(double Lat, double Lon)> Boundary
            )
        {
            List<(double X, double Y, double Z)> Points = Survey.UsedInteriorPoints
                .Concat(Survey.UsedBoundaryPoints)
                .Select(Point =>
                {
                    UTM.UTMCoordinate Utm = UTM.FromLatLon(Point.Latitude, Point.Longitude);
                    return (Utm.Easting, Utm.Northing, Point.ExistingElevation);
                })
                .ToList();
            List<(double X, double Y)> Ring = BoundaryMask.BuildUtmRing(Boundary);
            double SpacingM = Math.Sqrt((AreaM2(Ring) - Survey.Ignored.AreaWithinM2(Ring)) / Points.Count);
            double CellM = Math.Max(FieldConstants.BIN_SIZE_M, SpacingM * SURVEY_CELL_SHARE);
            double MinX = Points.Min(Point => Point.X);
            double MinY = Points.Min(Point => Point.Y);
            int Cols = (int)((Points.Max(Point => Point.X) - MinX) / CellM) + 1;
            int Rows = (int)((Points.Max(Point => Point.Y) - MinY) / CellM) + 1;
            double[,] Original = new double[Rows, Cols];
            int[,] Count = new int[Rows, Cols];
            bool[,] Valid = new bool[Rows, Cols];
            foreach ((double X, double Y, double Z) in Points)
            {
                int Col = (int)((X - MinX) / CellM);
                int Row = (int)((Y - MinY) / CellM);
                Count[Row, Col]++;
                Original[Row, Col] += (Z - Original[Row, Col]) / Count[Row, Col];
                Valid[Row, Col] = true;
            }

            return new SliceGround(CellM, MinX, MinY, Valid, Original, null, null, Boundary, Survey.Ignored);
        }

        /// <summary>
        /// Cuts the ground along a line.
        /// </summary>
        /// <param name="Ends">Line across the field.</param>
        /// <param name="Places">Benchmarks and reference points to mark, or null.</param>
        /// <returns>Heights along the line, or null when the line crosses no ground.</returns>
        public SliceProfile? Cut
            (
            SliceEnds Ends,
            IReadOnlyList<SlicePlace>? Places = null
            )
        {
            UTM.UTMCoordinate Start = UTM.FromLatLon(Ends.StartLatitude, Ends.StartLongitude);
            UTM.UTMCoordinate End = UTM.FromLatLon(Ends.EndLatitude, Ends.EndLongitude);
            double Dx = End.Easting - Start.Easting;
            double Dy = End.Northing - Start.Northing;
            double LengthM = Math.Sqrt((Dx * Dx) + (Dy * Dy));
            if (!(LengthM > 0.0))
                return null;

            int Count = Math.Clamp((int)Math.Ceiling(LengthM * SAMPLES_PER_CELL / _CellM) + 1, 2, MAX_SAMPLES);
            double[] Original = new double[Count];
            double[]? Current = _Current == null ? null : new double[Count];
            double[]? Proposed = _Proposed == null ? null : new double[Count];
            int First = -1;
            int Last = -1;
            for (int Index = 0; Index < Count; Index++)
            {
                double Along = Index / (double)(Count - 1);
                double Weight = Sample(
                    Start.Easting + (Dx * Along),
                    Start.Northing + (Dy * Along),
                    out double OriginalM,
                    out double CurrentM,
                    out double ProposedM);
                bool OnGround = Weight > 0.0;
                Original[Index] = OnGround ? OriginalM : double.NaN;
                if (Current != null)
                    Current[Index] = OnGround ? CurrentM : double.NaN;
                if (Proposed != null)
                    Proposed[Index] = OnGround ? ProposedM : double.NaN;
                if (!OnGround)
                    continue;

                if (First < 0)
                    First = Index;
                Last = Index;
            }

            if (First < 0 || Last == First)
                return null;

            double StepM = LengthM / (Count - 1);
            int Point = (int)Math.Round(SliceGeometry.BearingDeg(Ends) / 45.0) % CompassPoints.Length;
            Range OnField = First..(Last + 1);
            double[] OriginalOnField = Original[OnField];
            List<SliceMark> Marks = MarkPlaces(
                Places ?? Array.Empty<SlicePlace>(),
                Start.Easting + (Dx * First / (Count - 1)),
                Start.Northing + (Dy * First / (Count - 1)),
                Dx / LengthM,
                Dy / LengthM,
                StepM,
                OriginalOnField);
            return new SliceProfile
            {
                DistanceM = Enumerable.Range(0, Last - First + 1).Select(Index => Index * StepM).ToArray(),
                OriginalM = OriginalOnField,
                CurrentM = Current?[OnField],
                ProposedM = Proposed?[OnField],
                Marks = Marks,
                StartM = First * StepM,
                LineM = LengthM,
                FieldRangeM = _RangeM,
                StartLabel = CompassPoints[(Point + 4) % CompassPoints.Length],
                EndLabel = CompassPoints[Point]
            };
        }

        /// <summary>
        /// Finds the lowest and highest ground in the field.
        /// </summary>
        /// <returns>Lowest and highest height in metres.</returns>
        private (double Low, double High) FindRange
            (
            )
        {
            double Low = double.PositiveInfinity;
            double High = double.NegativeInfinity;
            foreach (double[,]? HeightM in new[] { _Original, _Current, _Proposed })
            {
                if (HeightM == null)
                    continue;

                for (int Row = 0; Row < _Height; Row++)
                {
                    for (int Col = 0; Col < _Width; Col++)
                    {
                        if (!_Valid[Row, Col])
                            continue;

                        Low = Math.Min(Low, HeightM[Row, Col]);
                        High = Math.Max(High, HeightM[Row, Col]);
                    }
                }
            }

            return (Low, High);
        }

        /// <summary>
        /// Puts benchmarks and reference points at the nearest place on the slice.
        /// </summary>
        /// <param name="Places">Places to mark.</param>
        /// <param name="StartX">Easting of the first ground on the slice in metres.</param>
        /// <param name="StartY">Northing of the first ground on the slice in metres.</param>
        /// <param name="AlongX">Unit direction east.</param>
        /// <param name="AlongY">Unit direction north.</param>
        /// <param name="StepM">Distance between samples in metres.</param>
        /// <param name="OriginalM">Existing ground along the slice in metres.</param>
        /// <returns>Marks on the slice.</returns>
        private List<SliceMark> MarkPlaces
            (
            IReadOnlyList<SlicePlace> Places,
            double StartX,
            double StartY,
            double AlongX,
            double AlongY,
            double StepM,
            double[] OriginalM
            )
        {
            List<SliceMark> Marks = new List<SliceMark>();
            foreach (SlicePlace Place in Places)
            {
                UTM.UTMCoordinate At = UTM.FromLatLon(Place.Latitude, Place.Longitude);
                double East = At.Easting - StartX;
                double North = At.Northing - StartY;
                double DistanceM = Math.Clamp((East * AlongX) + (North * AlongY), 0.0, (OriginalM.Length - 1) * StepM);
                double AwayX = East - (AlongX * DistanceM);
                double AwayY = North - (AlongY * DistanceM);

                // A reference point has no height of its own. At the very edge there may be no ground right under it.
                double HeightM = Place.HeightM ??
                    (Sample(At.Easting, At.Northing, out double GroundM, out _, out _) > 0.0
                        ? GroundM
                        : OriginalM[(int)Math.Round(DistanceM / StepM)]);
                if (double.IsFinite(HeightM))
                    Marks.Add(new SliceMark(Place.Name, Place.IsBenchmark, DistanceM, HeightM, Math.Sqrt((AwayX * AwayX) + (AwayY * AwayY))));
            }

            return Marks;
        }

        /// <summary>
        /// Reads the heights at a place.
        /// </summary>
        /// <param name="X">Easting in metres.</param>
        /// <param name="Y">Northing in metres.</param>
        /// <param name="OriginalM">Original ground in metres.</param>
        /// <param name="CurrentM">Current ground in metres.</param>
        /// <param name="ProposedM">Proposed ground in metres.</param>
        /// <returns>Weight of the heights found. Zero outside the field.</returns>
        private double Sample
            (
            double X,
            double Y,
            out double OriginalM,
            out double CurrentM,
            out double ProposedM
            )
        {
            OriginalM = 0.0;
            CurrentM = 0.0;
            ProposedM = 0.0;
            double Weight = 0.0;
            if (_Ignored.Contains(X, Y))
                return Weight;

            double ColAt = ((X - _MinX) / _CellM) - CELL_MIDDLE;
            double RowAt = ((Y - _MinY) / _CellM) - CELL_MIDDLE;
            int Col = (int)Math.Floor(ColAt);
            int Row = (int)Math.Floor(RowAt);
            if (_Reach == 0)
            {
                double Right = ColAt - Col;
                double Up = RowAt - Row;
                Add(Row, Col, (1.0 - Right) * (1.0 - Up), ref Weight, ref OriginalM, ref CurrentM, ref ProposedM);
                Add(Row, Col + 1, Right * (1.0 - Up), ref Weight, ref OriginalM, ref CurrentM, ref ProposedM);
                Add(Row + 1, Col, (1.0 - Right) * Up, ref Weight, ref OriginalM, ref CurrentM, ref ProposedM);
                Add(Row + 1, Col + 1, Right * Up, ref Weight, ref OriginalM, ref CurrentM, ref ProposedM);
            }
            else if (BoundaryMask.IsInsideBoundary(X, Y, _Ring!))
            {
                for (int Reach = _Reach; Weight <= 0.0 && Reach <= _Reach * WIDEST_REACH; Reach *= 2)
                {
                    for (int NearRow = Row - Reach; NearRow <= Row + Reach + 1; NearRow++)
                    {
                        for (int NearCol = Col - Reach; NearCol <= Col + Reach + 1; NearCol++)
                        {
                            double Across = NearCol - ColAt;
                            double Along = NearRow - RowAt;
                            double Away = Math.Sqrt((Across * Across) + (Along * Along));
                            if (Away >= Reach)
                                continue;

                            // Fades to nothing at the reach, so the ground has no steps where a height drops out.
                            double Near = (Reach - Away) / (Reach * (Away + SAME_PLACE));
                            Add(NearRow, NearCol, Near * Near, ref Weight, ref OriginalM, ref CurrentM, ref ProposedM);
                        }
                    }
                }
            }

            if (Weight > 0.0)
            {
                OriginalM /= Weight;
                CurrentM /= Weight;
                ProposedM /= Weight;
            }

            return Weight;
        }

        /// <summary>
        /// Adds one cell to a weighted height.
        /// </summary>
        /// <param name="Row">Cell row.</param>
        /// <param name="Col">Cell column.</param>
        /// <param name="Share">Weight of the cell.</param>
        /// <param name="Weight">Weight so far.</param>
        /// <param name="OriginalM">Weighted original ground so far.</param>
        /// <param name="CurrentM">Weighted current ground so far.</param>
        /// <param name="ProposedM">Weighted proposed ground so far.</param>
        private void Add
            (
            int Row,
            int Col,
            double Share,
            ref double Weight,
            ref double OriginalM,
            ref double CurrentM,
            ref double ProposedM
            )
        {
            if (Row < 0 || Col < 0 || Row >= _Height || Col >= _Width || !_Valid[Row, Col])
                return;

            Weight += Share;
            OriginalM += Share * _Original[Row, Col];
            if (_Current != null)
                CurrentM += Share * _Current[Row, Col];
            if (_Proposed != null)
                ProposedM += Share * _Proposed[Row, Col];
        }

        /// <summary>
        /// Measures the area inside a ring.
        /// </summary>
        /// <param name="Ring">Ring in metres.</param>
        /// <returns>Square metres.</returns>
        private static double AreaM2
            (
            List<(double X, double Y)> Ring
            )
        {
            double Twice = 0.0;
            (double X, double Y) Origin = Ring[0];
            for (int Index = 0; Index < Ring.Count; Index++)
            {
                (double X, double Y) A = Ring[Index];
                (double X, double Y) B = Ring[(Index + 1) % Ring.Count];
                Twice += ((A.X - Origin.X) * (B.Y - Origin.Y)) - ((B.X - Origin.X) * (A.Y - Origin.Y));
            }

            return Math.Abs(Twice) * 0.5;
        }
    }
}
