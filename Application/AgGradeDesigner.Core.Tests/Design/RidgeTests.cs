using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Slices;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Rendering;
using AgGradeDesigner.ViewModels;

namespace AgGradeDesigner.Core.Tests.Design
{
    /// <summary>
    /// Tests for designs that a ridge splits into two areas.
    /// </summary>
    public sealed class RidgeTests
    {
        private const int ZONE = 15;
        private const double WEST = 704000.0;
        private const double SOUTH = 3900000.0;
        private const double WIDTH_M = 200.0;
        private const double HEIGHT_M = 120.0;
        private const double STEP_M = 10.0;

        /// <summary>
        /// Both areas have the same height along the ridge, its top is flat and as wide as asked, and both sides fall at their own slope.
        /// </summary>
        [Theory]
        [InlineData(0.0, 1.0)]
        [InlineData(1.0, 0.0)]
        [InlineData(1.0, 0.7)]
        [InlineData(-0.4, 1.0)]
        public void Design_MeetsAtTheRidgeAndFallsBothWays
            (
            double East,
            double North
            )
        {
            ProjectDocument Project = MakeProject();
            DesignPaletteViewModel Panel = OpenPanel(Project, out SliceEditSession Session);
            Panel.AreaA.CrossSlopePercent = 0.05;
            DrawRidge(Panel, Session, East, North);
            Panel.RidgeWidth = 20.0;
            Panel.AreaA.MainSlopePercent = 0.3;
            Panel.AreaB.MainSlopePercent = 0.2;
            Assert.False(Panel.HasMismatch);

            DesignParameters Design = Panel.ToParameters();
            DesignGrid Grid = new FieldCreator().CreateDesign(Project.Survey!, Design).Grid;
            RidgeGeometry Line = new RidgeGeometry(Design.Ridge!.Ends);
            double HalfM = 10.0 * FieldConstants.METERS_PER_FOOT;
            List<(double Along, double Away, double Z)> Cells = Grid.Bins.Where(Bin => Bin.Valid).Select(Bin =>
            {
                (double Along, double Away) = Line.Measure(
                    Grid.OriginEastingM + ((Bin.X + 0.5) * Grid.BinSizeM),
                    Grid.OriginNorthingM + ((Bin.Y + 0.5) * Grid.BinSizeM));
                return (Along, Away, Bin.ProposedM);
            }).ToList();

            // One grade along the ridge, taken from the cross slope, fits every cell on the flat top from both areas.
            (double Along, double Away, double Z) First = Cells.First(Cell => Math.Abs(Cell.Away) < HalfM);
            double Grade = Line.Resolve(Design.ToAreaA(), IsAreaA: true).Along;
            Assert.Equal(0.0005, Math.Abs(Grade), 6);
            Assert.Contains(Cells, Cell => Cell.Away > 20.0);
            Assert.Contains(Cells, Cell => Cell.Away < -20.0);
            foreach ((double Along, double Away, double Z) in Cells)
            {
                double Expected = First.Z + (Grade * (Along - First.Along)) -
                    (Math.Max(0.0, Math.Abs(Away) - HalfM) * (Away > 0.0 ? 0.003 : 0.002));
                Assert.InRange(Z - Expected, -0.002, 0.002);
            }
        }

        /// <summary>
        /// The cut pays for the fill of both areas together, each at its own ratio, with the import and export counted.
        /// </summary>
        [Fact]
        public void Design_BalancesBothAreasTogether
            (
            )
        {
            ProjectDocument Project = MakeProject();
            DesignPaletteViewModel Panel = OpenPanel(Project, out SliceEditSession Session);
            DrawRidge(Panel, Session, 1.0, 0.7);
            Panel.AreaA.CutFillRatio = 1.1;
            Panel.AreaB.CutFillRatio = 1.4;
            Panel.AreaA.ImportVolume = 300.0;
            Panel.AreaB.ExportVolume = 100.0;

            DesignParameters Design = Panel.ToParameters();
            (DesignGrid Grid, FieldCreator.Statistics Stats) = new FieldCreator().CreateDesign(Project.Survey!, Design);
            (double CutA, double FillA, double CutB, double FillB) = new RidgeSurface(Design).MeasureAreas(Grid);
            double BroughtInM3 = 200.0 / FieldConstants.CUBIC_YARDS_PER_CUBIC_METER;
            Assert.True(FillA > 0.0 && FillB > 0.0);
            Assert.InRange(CutA + CutB + BroughtInM3 - (1.1 * FillA) - (1.4 * FillB), -0.1, 0.1);
            Assert.Equal((CutA + CutB) * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER, Stats.TotalCutCY, 3);

            Project.DesignParameters = Design;
            Project.DesignGrid = Grid;
            Project.CopyCutFillRatioToHaul();
            Assert.Equal(((1.1 * FillA) + (1.4 * FillB)) / (FillA + FillB), Project.HaulSettings.CutFillRatio, 9);
            IReadOnlyList<DesignStatisticsRow> Rows = DesignStatistics.Build(Project)!.ToRows(DisplayUnitSystem.Imperial);
            Assert.Contains(Rows, Row => Row.Name == "Area A main slope");
            Assert.Contains(Rows, Row => Row.Name == "Area B cut / fill");
        }

        /// <summary>
        /// Nothing is cut over a pipeline, each area balances its own dirt on its own plane, and the banks are as steep as asked.
        /// </summary>
        [Theory]
        [InlineData(1.0, 0.7, 10.0)]
        [InlineData(0.0, 1.0, 10.0)]
        [InlineData(1.0, 0.0, 4.0)]
        [InlineData(1.0, -0.3, 20.0)]
        public void Pipeline_IsNeverCutAndEachAreaBalances
            (
            double East,
            double North,
            double BankRun
            )
        {
            ProjectDocument Project = MakeProject();
            DesignPaletteViewModel Panel = OpenPanel(Project, out SliceEditSession Session);
            DrawRidge(Panel, Session, East, North);
            Panel.RidgeWidth = 40.0;
            Assert.True(DeepestCutUnderRidge(Project, Panel.ToParameters(), out _) > 0.01);

            // The areas do not have to meet, because the banks make up for the difference.
            Panel.IsPipeline = true;
            Panel.BankRun = BankRun;
            Panel.AreaA.CrossSlopePercent = 0.2;
            Panel.AreaB.MainSlopePercent = 0.25;
            Panel.AreaA.CutFillRatio = 1.1;
            Panel.AreaA.ImportVolume = 200.0;
            Panel.AreaB.ExportVolume = 50.0;
            Assert.False(Panel.HasMismatch);
            DesignParameters Design = Panel.ToParameters();
            Assert.InRange(DeepestCutUnderRidge(Project, Design, out DesignGrid Grid), -1.0, 1e-9);
            Assert.Null(PipelineShortage.Find(Design, Grid));
            (double CutA, double FillA, double CutB, double FillB) = new RidgeSurface(Design).MeasureAreas(Grid);
            Assert.InRange(CutA + (200.0 / FieldConstants.CUBIC_YARDS_PER_CUBIC_METER) - (1.1 * FillA), -0.1, 0.1);
            Assert.InRange(CutB - (50.0 / FieldConstants.CUBIC_YARDS_PER_CUBIC_METER) - (FieldConstants.CUT_FILL_RATIO * FillB), -0.1, 0.1);

            // Each area is one plane, apart from the bank above it.
            RidgeGeometry Line = new RidgeGeometry(Design.Ridge!.Ends);
            double HalfM = Design.Ridge.WidthM * 0.5;
            foreach ((DesignArea Area, bool IsAreaA) in new[] { (Design.ToAreaA(), true), (Design.AreaB!, false) })
            {
                (double Along, double Away) = Line.Resolve(Area, IsAreaA);
                List<(double PastM, double AboveM)> Cells = Grid.Bins.Where(Bin => Bin.Valid).Select(Bin =>
                {
                    (double AlongM, double AwayM) = Line.Measure(
                        Grid.OriginEastingM + ((Bin.X + 0.5) * Grid.BinSizeM),
                        Grid.OriginNorthingM + ((Bin.Y + 0.5) * Grid.BinSizeM));
                    return (AwayM, PastM: Math.Abs(AwayM) - HalfM, Z: Bin.ProposedM - (Along * AlongM) - (Away * (Math.Abs(AwayM) - HalfM)));
                }).Where(Cell => (Cell.AwayM >= 0.0) == IsAreaA && Cell.PastM > 0.0).Select(Cell => (Cell.PastM, Cell.Z)).ToList();
                double PlaneM = Cells.Min(Cell => Cell.AboveM);
                double RidgeM = Cells.Where(Cell => Cell.PastM < 1.0).Max(Cell => Cell.AboveM) - PlaneM;
                Assert.True(Cells.Count(Cell => Cell.AboveM - PlaneM < 1e-6) > Cells.Count / 2);
                Assert.All(Cells, Cell => Assert.True(
                    Cell.AboveM - PlaneM < 1e-6 || Cell.AboveM - PlaneM <= RidgeM - (Cell.PastM * ((1.0 / BankRun) + Away)) + 0.1));
            }

            Project.DesignParameters = Design;
            Project.DesignGrid = Grid;
            Project.CopyCutFillRatioToHaul();
            Assert.Contains(DesignStatistics.Build(Project)!.ToRows(DisplayUnitSystem.Imperial), Row => Row.Name == "Highest fill over pipeline");
        }

        /// <summary>
        /// An area that cannot find enough dirt is still designed, and importing what is reported balances it.
        /// </summary>
        [Fact]
        public void Pipeline_ReportsAShortage
            (
            )
        {
            ProjectDocument Project = MakeProject();
            DesignPaletteViewModel Panel = OpenPanel(Project, out SliceEditSession Session);
            DrawRidge(Panel, Session, 1.0, 0.0);
            Panel.RidgeWidth = 40.0;
            Panel.IsPipeline = true;
            Panel.BankRun = 200.0;
            Panel.AreaA.ExportVolume = 20000.0;
            DesignParameters Design = Panel.ToParameters();
            Assert.InRange(DeepestCutUnderRidge(Project, Design, out DesignGrid Grid), -10.0, 1e-9);
            PipelineShortage Shortage = PipelineShortage.Find(Design, Grid)!;
            Assert.True(Shortage.AreaACy > 1000.0);
            Assert.Equal(0.0, Shortage.AreaBCy);
            Assert.StartsWith("Area A is short", Shortage.Describe(DisplayUnitSystem.Imperial));

            Panel.AreaA.ImportVolume = Math.Ceiling(Shortage.AreaACy);
            DeepestCutUnderRidge(Project, Panel.ToParameters(), out Grid);
            Assert.Null(PipelineShortage.Find(Panel.ToParameters(), Grid));
        }

        /// <summary>
        /// Areas that do not meet are refused, and the panel can fix it.
        /// </summary>
        [Fact]
        public void Mismatch_IsRefusedAndCanBeMatched
            (
            )
        {
            ProjectDocument Project = MakeProject();
            DesignPaletteViewModel Panel = OpenPanel(Project, out SliceEditSession Session);
            DrawRidge(Panel, Session, 1.0, 0.7);
            Assert.True(Panel.CalculateCommand.CanExecute(null));

            Panel.AreaA.CrossSlopePercent = 0.05;
            Assert.True(Panel.HasMismatch);
            Assert.False(Panel.CalculateCommand.CanExecute(null));
            Assert.Throws<InvalidOperationException>(() => new FieldCreator().CreateDesign(Project.Survey!, Panel.ToParameters()));

            Panel.MatchAreaBCommand.Execute(null);
            Assert.Equal(-0.05, Panel.AreaB.CrossSlopePercent, 6);
            Assert.False(Panel.HasMismatch);

            Panel.AreaB.MainSlopeDirectionDeg = (Panel.AreaB.MainSlopeDirectionDeg + 20.0) % 360.0;
            Assert.True(Panel.HasMismatch);
            Panel.MatchAreaBCommand.Execute(null);
            Assert.False(Panel.HasMismatch);
            Assert.True(Panel.CalculateCommand.CanExecute(null));
        }

        /// <summary>
        /// The buttons follow the ridge, and the slopes start straight away from it and turn with it.
        /// </summary>
        [Fact]
        public void Panel_CreatesEditsAndDeletesTheRidge
            (
            )
        {
            ProjectDocument Project = MakeProject();
            DesignPaletteViewModel Panel = OpenPanel(Project, out SliceEditSession Session);
            Assert.True(Panel.CreateRidgeCommand.CanExecute(null));
            Assert.False(Panel.EditRidgeCommand.CanExecute(null));
            Assert.False(Panel.DeleteRidgeCommand.CanExecute(null));
            Assert.Null(Project.ShownRidge);

            Panel.AreaA.ImportVolume = 50.0;
            DrawRidge(Panel, Session, 0.05, 1.0);
            Assert.False(Session.IsOpen);
            Assert.False(Panel.CreateRidgeCommand.CanExecute(null));
            Assert.True(Panel.EditRidgeCommand.CanExecute(null));
            Assert.True(Panel.DeleteRidgeCommand.CanExecute(null));
            Assert.Equal(0.0, Panel.AreaB.ImportVolume);
            RidgeGeometry Line = new RidgeGeometry(Project.ShownRidge!.Ends);
            Assert.InRange(Line.AngleDeg, 1.0, 5.0);
            Assert.StartsWith(Line.AngleDeg.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture), Panel.RidgeAngleText);
            Assert.Equal(Line.AngleDeg + 270.0, Panel.AreaA.MainSlopeDirectionDeg, 2);
            Assert.Equal(Line.AngleDeg + 90.0, Panel.AreaB.MainSlopeDirectionDeg, 2);

            // Turning the ridge a little past north must not swap the areas.
            Panel.EditRidgeCommand.Execute(null);
            Assert.True(Panel.IsEditing);
            SliceGeometry Field = Session.Geometry!;
            (double Latitude, double Longitude) Fixed = Field.ToLatLon(0.0, 0.0);
            foreach (double East in new[] { 0.02, -0.02, -0.05 })
            {
                (double Latitude, double Longitude) Pulled = Field.ToLatLon(East * 50.0, 50.0);
                Session.BeginDrag();
                Session.DragEnd(Fixed.Latitude, Fixed.Longitude, Pulled.Latitude, Pulled.Longitude);
                Session.FinishDrag();
            }

            Assert.InRange(new RidgeGeometry(Project.ShownRidge!.Ends).AngleDeg, 175.0, 179.0);
            Assert.InRange(Panel.AreaA.MainSlopeDirectionDeg, 265.0, 269.0);
            Assert.InRange(Panel.AreaB.MainSlopeDirectionDeg, 85.0, 89.0);
            Assert.False(Panel.HasMismatch);

            Panel.EditRidgeCommand.Execute(null);
            Assert.False(Session.IsOpen);
            Panel.DeleteRidgeCommand.Execute(null);
            Assert.False(Panel.HasRidge);
            Assert.Null(Project.ShownRidge);
            Assert.False(Panel.ToParameters().HasRidge);
            Assert.True(Panel.CreateRidgeCommand.CanExecute(null));
        }

        /// <summary>
        /// A ridge comes back from a saved project before and after the design is calculated, and showing it is not an edit.
        /// </summary>
        [Fact]
        public void SaveAndLoad_KeepsTheRidge
            (
            )
        {
            string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".agproject");
            try
            {
                ProjectDocument Project = MakeProject();
                DesignPaletteViewModel Panel = OpenPanel(Project, out SliceEditSession Session);
                DrawRidge(Panel, Session, 1.0, -0.7);
                Panel.RidgeWidth = 14.0;
                Panel.IsPipeline = true;
                Panel.BankRun = 6.0;
                Panel.AreaB.MainSlopePercent = 0.25;
                AgDesignSerializer.Save(Project, Path);
                ProjectDocument Loaded = AgDesignSerializer.Load(Path);
                Assert.False(Loaded.HasDesign);
                Assert.Equal(Project.DesignInputs!.Ridge, Loaded.DesignInputs!.Ridge);
                Assert.Equal(0.25, Loaded.DesignInputs.AreaB!.MainSlopePercent);

                Loaded.DesignParameters = Loaded.DesignInputs;
                Loaded.DesignInputs = null;
                Loaded.DesignGrid = new FieldCreator().CreateDesign(Loaded.Survey!, Loaded.DesignParameters).Grid;
                AgDesignSerializer.Save(Loaded, Path);
                Loaded = AgDesignSerializer.Load(Path);
                Assert.True(Loaded.DesignParameters!.HasRidge);

                DesignPaletteViewModel Again = OpenPanel(Loaded, out _);
                Assert.True(Again.HasRidge);
                Assert.Equal(14.0, Again.RidgeWidth, 9);
                Assert.True(Again.IsPipeline);
                Assert.Equal(6.0, Again.BankRun);
                Again.EditRidgeCommand.Execute(null);
                Again.EditRidgeCommand.Execute(null);
                Assert.Null(Loaded.DesignInputs);
            }
            finally
            {
                TempFile.DeleteIfExists(Path);
            }
        }

        /// <summary>
        /// The names of the areas go on their own side of the ridge, inside the field.
        /// </summary>
        [Fact]
        public void AreaNames_AreOnTheirOwnSide
            (
            )
        {
            ProjectDocument Project = MakeProject();
            DesignPaletteViewModel Panel = OpenPanel(Project, out SliceEditSession Session);
            DrawRidge(Panel, Session, 1.0, 0.0);
            SliceGeometry Field = Session.Geometry!;
            SliceEnds Ends = Project.ShownRidge!.Ends;
            (double Latitude, double Longitude) A = Field.MiddleOfSide(Ends, Left: true)!.Value;
            (double Latitude, double Longitude) B = Field.MiddleOfSide(Ends, Left: false)!.Value;
            Assert.InRange(Field.ToMetres(A.Latitude, A.Longitude).Y, 20.0, 40.0);
            Assert.InRange(Field.ToMetres(B.Latitude, B.Longitude).Y, -40.0, -20.0);
            UTM.UTMCoordinate Place = UTM.FromLatLon(A.Latitude, A.Longitude);
            Assert.True(new RidgeSurface(Panel.ToParameters()).IsInAreaA(Place.Easting, Place.Northing));
        }

        /// <summary>
        /// Perp points a main slope straight away from the ridge again, and leaves the other area alone.
        /// </summary>
        [Fact]
        public void Perp_PointsTheSlopeStraightAway
            (
            )
        {
            DesignPaletteViewModel Panel = OpenPanel(MakeProject(), out SliceEditSession Session);
            Assert.False(Panel.AreaA.IsBesideRidge);
            DrawRidge(Panel, Session, 1.0, 0.7);
            Assert.True(Panel.AreaA.IsBesideRidge && Panel.AreaB.IsBesideRidge);
            double AwayA = Panel.AreaA.MainSlopeDirectionDeg;
            double AwayB = Panel.AreaB.MainSlopeDirectionDeg;
            Panel.AreaA.MainSlopeDirectionDeg = 10.0;
            Panel.AreaB.MainSlopeDirectionDeg = 200.0;

            Panel.AreaB.PerpendicularCommand.Execute(null);
            Assert.Equal(10.0, Panel.AreaA.MainSlopeDirectionDeg);
            Assert.Equal(AwayB, Panel.AreaB.MainSlopeDirectionDeg);
            Panel.AreaA.PerpendicularCommand.Execute(null);
            Assert.Equal(AwayA, Panel.AreaA.MainSlopeDirectionDeg);
            Assert.Equal(AwayA, Panel.ToParameters().MainSlopeDirectionDeg);
            Assert.False(Panel.HasMismatch);
        }

        /// <summary>
        /// The arrows point downhill on the calculated design, each in its own area, and a level slope has none.
        /// </summary>
        [Theory]
        [InlineData(1.0, 0.7)]
        [InlineData(0.0, 1.0)]
        [InlineData(1.0, -0.2)]
        public void Arrows_PointDownhill
            (
            double East,
            double North
            )
        {
            ProjectDocument Project = MakeProject();
            DesignPaletteViewModel Panel = OpenPanel(Project, out SliceEditSession Session);
            DrawRidge(Panel, Session, East, North);
            Assert.Equal(2, SlopeArrows.Build(Panel.ToParameters(), Session.Geometry!).Count);

            Panel.AreaA.MainSlopePercent = 0.3;
            Panel.AreaA.CrossSlopePercent = 0.05;
            Panel.MatchAreaBCommand.Execute(null);
            DesignParameters Design = Panel.ToParameters();
            IReadOnlyList<SlopeArrow> Arrows = SlopeArrows.Build(Design, Session.Geometry!);
            RidgeSurface Surface = new RidgeSurface(Design);
            RidgeGeometry Line = new RidgeGeometry(Design.Ridge!.Ends);
            Assert.Equal(4, Arrows.Count);
            foreach (SlopeArrow Arrow in Arrows)
            {
                UTM.UTMCoordinate Tail = UTM.FromLatLon(Arrow.Line.StartLatitude, Arrow.Line.StartLongitude);
                UTM.UTMCoordinate Tip = UTM.FromLatLon(Arrow.Line.EndLatitude, Arrow.Line.EndLongitude);
                double LengthM = Math.Sqrt(Math.Pow(Tip.Easting - Tail.Easting, 2.0) + Math.Pow(Tip.Northing - Tail.Northing, 2.0));
                double FallM = Surface.ShapeM(Tail.Easting, Tail.Northing) - Surface.ShapeM(Tip.Easting, Tip.Northing);
                Assert.Equal(Arrow.IsMain ? (Arrow.IsAreaA ? 0.3 : 0.1) : 0.05, FallM / LengthM * 100.0, 3);
                Assert.Equal(Arrow.IsAreaA, Surface.IsInAreaA(Tip.Easting, Tip.Northing));
                double GoesAwayM = Math.Abs(Line.Measure(Tip.Easting, Tip.Northing).AwayM) - Math.Abs(Line.Measure(Tail.Easting, Tail.Northing).AwayM);
                Assert.True(!Arrow.IsMain || GoesAwayM > 5.0);
            }

            // Slopes turned a long way still keep to their own area.
            Panel.AreaA.MainSlopeDirectionDeg = (Panel.AreaA.MainSlopeDirectionDeg + 60.0) % 360.0;
            Panel.AreaB.MainSlopeDirectionDeg = (Panel.AreaB.MainSlopeDirectionDeg + 60.0) % 360.0;
            foreach (SlopeArrow Arrow in SlopeArrows.Build(Panel.ToParameters(), Session.Geometry!))
            {
                UTM.UTMCoordinate Tip = UTM.FromLatLon(Arrow.Line.EndLatitude, Arrow.Line.EndLongitude);
                Assert.Equal(Arrow.IsAreaA, Line.Measure(Tip.Easting, Tip.Northing).AwayM > 0.0);
            }

            Panel.UseExistingTopology = true;
            Assert.Empty(SlopeArrows.Build(Panel.ToParameters(), Session.Geometry!));
        }

        /// <summary>
        /// Without a ridge the arrows start in the middle of the field and turn with the main slope direction.
        /// </summary>
        [Theory]
        [InlineData(0.0, 0.05)]
        [InlineData(135.0, 0.0)]
        [InlineData(290.0, -0.05)]
        public void Arrows_WithoutRidgeStartInTheMiddle
            (
            double DirectionDeg,
            double CrossPercent
            )
        {
            DesignPaletteViewModel Panel = OpenPanel(MakeProject(), out SliceEditSession Session);
            SliceGeometry Field = Session.Geometry!;
            Panel.AreaA.CrossSlopePercent = CrossPercent;
            Panel.AreaA.MainSlopeDirectionDeg = DirectionDeg;
            IReadOnlyList<SlopeArrow> Arrows = SlopeArrows.BuildWholeField(Panel.ToParameters(), Field);
            Assert.Equal(new[] { true, false }, Arrows.Select(Arrow => Arrow.IsMain));
            foreach (SlopeArrow Arrow in Arrows)
            {
                (double X, double Y) Tail = Field.ToMetres(Arrow.Line.StartLatitude, Arrow.Line.StartLongitude);
                Assert.InRange(Tail.X, -5.0, 5.0);
                Assert.InRange(Tail.Y, -5.0, 5.0);
                double WantedDeg = Arrow.IsMain
                    ? DirectionDeg
                    : DirectionDeg + DesignParameters.CROSS_TURN_DEG + (CrossPercent < 0.0 ? 180.0 : 0.0);
                double OffDeg = RidgeGeometry.Normalize(new RidgeGeometry(Arrow.Line).BearingDeg - WantedDeg + 180.0) - 180.0;
                Assert.InRange(OffDeg, -0.3, 0.3);
            }

            Panel.UseExistingTopology = true;
            Assert.Empty(SlopeArrows.BuildWholeField(Panel.ToParameters(), Field));
            Panel.UseExistingTopology = false;
            DrawRidge(Panel, Session, 1.0, 0.0);
            Assert.Empty(SlopeArrows.BuildWholeField(Panel.ToParameters(), Field));
        }

        /// <summary>
        /// The surface on screen is the design right up to the edge of the field, so its contours run parallel to the ridge there too.
        /// </summary>
        [Fact]
        public void ShownSurface_IsTheDesignUpToTheEdge
            (
            )
        {
            ProjectDocument Project = MakeProject();
            DesignPaletteViewModel Panel = OpenPanel(Project, out SliceEditSession Session);
            DrawRidge(Panel, Session, 1.0, 0.7);
            Project.DesignParameters = Panel.ToParameters();
            Project.DesignGrid = new FieldCreator().CreateDesign(Project.Survey!, Project.DesignParameters).Grid;
            FieldSurfaceSampler Shown = new FieldSurfaceSampler();
            Shown.BuildFromProject(Project);

            RidgeSurface Surface = new RidgeSurface(Project.DesignParameters);
            GridBinData Known = Project.DesignGrid.Bins.First(Bin => Bin.Valid);
            UTM.UTMCoordinate KnownAt = UTM.FromLatLon(Known.CentroidLat, Known.CentroidLon);
            double HeightM = Known.ProposedM - Surface.ShapeM(KnownAt.Easting, KnownAt.Northing);
            double WorstM = 0.0;
            foreach (GridBinData Bin in Project.DesignGrid.Bins.Where(Bin => Bin.Valid))
            {
                UTM.UTMCoordinate At = UTM.FromLatLon(Bin.CentroidLat, Bin.CentroidLon);
                double ShownM = Shown.SampleProposed(Bin.CentroidLat, Bin.CentroidLon);
                if (double.IsFinite(ShownM))
                    WorstM = Math.Max(WorstM, Math.Abs(ShownM - HeightM - Surface.ShapeM(At.Easting, At.Northing)));
            }

            // At 0.1% this keeps a contour within three metres of where the design has it. The crest is rounded by about as much.
            Assert.InRange(WorstM, 0.0, 0.003);
        }

        /// <summary>
        /// The ground is drawn on the same grid as the camera and everything on top of it. This field is where grid north is off true north.
        /// </summary>
        [Fact]
        public void ShownGround_IsOnTheGridOfTheCamera
            (
            )
        {
            FieldSurfaceSampler Shown = new FieldSurfaceSampler();
            Shown.BuildFromProject(MakeProject());
            FieldCamera3D Camera = new FieldCamera3D(Shown, 0.0, 30.0, 500.0, 1.0, null, null, FieldContentView.Existing);
            Field3DGeometryBuilder.FieldLocalMetresProjection Ground = Field3DGeometryBuilder.FieldLocalMetresProjection.FromSurface(Shown);
            foreach ((double Lat, double Lon) in new[]
            {
                (Shown.MinLat, Shown.MinLon), (Shown.MinLat, Shown.MaxLon), (Shown.MaxLat, Shown.MinLon), (Shown.MaxLat, Shown.MaxLon)
            })
            {
                (double EastM, double NorthM) = Ground.LatLonToFieldMetres(Lat, Lon);
                (double CameraEastM, double CameraNorthM, _) = Camera.ToModelSpace(Lat, Lon, Shown.MinElevation, FlatPlane: true);
                Assert.InRange(EastM - CameraEastM, -0.05, 0.05);
                Assert.InRange(NorthM - CameraNorthM, -0.05, 0.05);
            }
        }

        /// <summary>
        /// Calculates a design and finds the deepest cut in the cells that the top of the ridge reaches into.
        /// </summary>
        /// <param name="Project">Project with a survey.</param>
        /// <param name="Design">Design settings with a ridge.</param>
        /// <param name="Grid">Calculated design.</param>
        /// <returns>Metres, negative when there is only fill.</returns>
        static private double DeepestCutUnderRidge
            (
            ProjectDocument Project,
            DesignParameters Design,
            out DesignGrid Grid
            )
        {
            DesignGrid Made = new FieldCreator().CreateDesign(Project.Survey!, Design).Grid;
            Grid = Made;
            RidgeGeometry Line = new RidgeGeometry(Design.Ridge!.Ends);
            return Made.Bins.Where(Bin => Bin.Valid && new[] { (0.0, 0.0), (0.0, 1.0), (1.0, 0.0), (1.0, 1.0) }.Any(Corner => Math.Abs(Line.Measure(
                Made.OriginEastingM + ((Bin.X + Corner.Item1) * Made.BinSizeM),
                Made.OriginNorthingM + ((Bin.Y + Corner.Item2) * Made.BinSizeM)).AwayM) < Design.Ridge.WidthM * 0.5))
                .Max(Bin => Bin.ExistingM - Bin.ProposedM);
        }

        /// <summary>
        /// The lines beside the ridge are where its flat top ends in the design, area A first.
        /// </summary>
        [Fact]
        public void LinesBesideTheRidge_AreItsWidthApart
            (
            )
        {
            DesignPaletteViewModel Panel = OpenPanel(MakeProject(), out SliceEditSession Session);
            DrawRidge(Panel, Session, 1.0, 0.7);
            foreach (double WidthFt in new[] { 10.0, 80.0 })
            {
                Panel.RidgeWidth = WidthFt;
                DesignRidge Ridge = Panel.ToParameters().Ridge!;
                RidgeGeometry Line = new RidgeGeometry(Ridge.Ends);
                foreach (double Side in new[] { 1.0, -1.0 })
                {
                    SliceEnds Edge = Session.Geometry!.Beside(Ridge.Ends, Side * Ridge.WidthM * 0.5);
                    foreach ((double Lat, double Lon) in new[] { (Edge.StartLatitude, Edge.StartLongitude), (Edge.EndLatitude, Edge.EndLongitude) })
                    {
                        UTM.UTMCoordinate At = UTM.FromLatLon(Lat, Lon);
                        Assert.Equal(Side * WidthFt * 0.5, Line.Measure(At.Easting, At.Northing).AwayM / FieldConstants.METERS_PER_FOOT, 0.2);
                    }
                }
            }
        }

        /// <summary>
        /// Draws a ridge through the middle of the field with two clicks.
        /// </summary>
        /// <param name="Panel">Design panel.</param>
        /// <param name="Session">Ridge line.</param>
        /// <param name="East">Way the ridge runs, east.</param>
        /// <param name="North">Way the ridge runs, north.</param>
        static private void DrawRidge
            (
            DesignPaletteViewModel Panel,
            SliceEditSession Session,
            double East,
            double North
            )
        {
            Panel.CreateRidgeCommand.Execute(null);
            Assert.True(Panel.IsDrawing);
            (double Latitude, double Longitude) From = Session.Geometry!.ToLatLon(-10.0 * East, -10.0 * North);
            (double Latitude, double Longitude) To = Session.Geometry.ToLatLon(10.0 * East, 10.0 * North);
            Assert.False(Session.PickPoint(From.Latitude, From.Longitude));
            Assert.True(Session.PickPoint(To.Latitude, To.Longitude));
            Assert.True(Panel.HasRidge);
            Assert.False(Panel.IsDrawing);
        }

        /// <summary>
        /// Opens the Design panel on a project.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <param name="Session">Ridge line of the panel.</param>
        /// <returns>Panel.</returns>
        static private DesignPaletteViewModel OpenPanel
            (
            ProjectDocument Project,
            out SliceEditSession Session
            )
        {
            Session = new SliceEditSession();
            DesignPaletteViewModel Panel = new DesignPaletteViewModel(
                () => Project, Session, () => DisplayUnitSystem.Imperial, () => false, () => { }, _ => Task.CompletedTask);
            Panel.Reload();
            return Panel;
        }

        /// <summary>
        /// Makes a 200 by 120 metre field that rolls gently.
        /// </summary>
        /// <returns>Project with a survey.</returns>
        static private ProjectDocument MakeProject
            (
            )
        {
            SurveyModel Survey = new SurveyModel();
            for (double Y = 0.0; Y <= HEIGHT_M; Y += STEP_M)
            {
                for (double X = 0.0; X <= WIDTH_M; X += STEP_M)
                {
                    UTM.ToLatLon(ZONE, true, WEST + X, SOUTH + Y, out double Latitude, out double Longitude);
                    Survey.InteriorPoints.Add(new TopologyPoint
                    {
                        Latitude = Latitude,
                        Longitude = Longitude,
                        ExistingElevation = 30.0 - (0.002 * X) + (0.15 * Math.Sin(X / 40.0) * Math.Cos(Y / 30.0))
                    });
                }
            }

            foreach ((double X, double Y) in new[] { (0.0, 0.0), (WIDTH_M, 0.0), (WIDTH_M, HEIGHT_M), (0.0, HEIGHT_M) })
            {
                UTM.ToLatLon(ZONE, true, WEST + X, SOUTH + Y, out double Latitude, out double Longitude);
                Survey.BoundaryPoints.Add(new TopologyPoint { Latitude = Latitude, Longitude = Longitude, ExistingElevation = 30.0 - (0.002 * X) });
            }

            return new ProjectDocument { Survey = Survey };
        }
    }
}
