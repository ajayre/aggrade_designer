using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Survey;

namespace AgGradeDesigner.Core.Tests.Design
{
    /// <summary>
    /// Verifies that a design with a shape is not treated as the plane that fits it best.
    /// The design is a crown: high along the middle, falling to both sides, with an average slope of zero.
    /// </summary>
    public sealed class ShapedDesignTests
    {
        private const int WIDTH = 81;
        private const double CROWN_FALL_PER_BIN_M = 0.01;
        private const double TOP_M = 30.0;

        /// <summary>The field is cut by this much everywhere.</summary>
        private const double CUT_M = 0.05;

        private const double VIEW_TOLERANCE_M = 0.02;

        /// <summary>
        /// Cut and fill are the difference between the two surfaces, not between the ground and the fitted plane.
        /// </summary>
        /// <param name="Height">Rows of bins.</param>
        [Theory]
        [InlineData(60)]
        [InlineData(200)]
        public void Totals_AreMeasuredToTheDesign
            (
            int Height
            )
        {
            DesignGrid Grid = CreateCrown(Height, Holes: false);

            double ExpectedCutCy = WIDTH * Height * CUT_M * Grid.BinSizeM * Grid.BinSizeM * FieldConstants.CUBIC_YARDS_PER_CUBIC_METER;
            Assert.Equal(ExpectedCutCy, Grid.TotalCutCy, 0.001);
            Assert.Equal(0.0, Grid.TotalFillCy, 0.001);
        }

        /// <summary>
        /// The proposed view shows the crown. The smaller field has fewer bins than the limit for edits to a plane.
        /// </summary>
        /// <param name="Height">Rows of bins.</param>
        /// <param name="Holes">Whether to leave a part of the field without a design.</param>
        [Theory]
        [InlineData(60, false)]
        [InlineData(200, false)]
        [InlineData(200, true)]
        public void ProposedView_ShowsTheDesign
            (
            int Height,
            bool Holes
            )
        {
            DesignGrid Grid = CreateCrown(Height, Holes);
            FieldSurfaceSampler Surface = new FieldSurfaceSampler();
            Surface.BuildFromProject(CreateProject(Grid, Height), Resolution: 128);

            int Checked = 0;
            for (int Row = 0; Row < Surface.SampleHeight; Row++)
            {
                double Lat = Surface.MaxLat - ((Surface.MaxLat - Surface.MinLat) * Row / (Surface.SampleHeight - 1));
                for (int Col = 0; Col < Surface.SampleWidth; Col++)
                {
                    int Cell = (Row * Surface.SampleWidth) + Col;
                    if (!Surface.Valid[Cell])
                        continue;

                    double Lon = Surface.MinLon + ((Surface.MaxLon - Surface.MinLon) * Col / (Surface.SampleWidth - 1));
                    UTM.UTMCoordinate Utm = UTM.FromLatLon(Lat, Lon);
                    double Bx = ((Utm.Easting - Grid.OriginEastingM) / Grid.BinSizeM) - FieldConstants.BIN_CENTER_OFFSET;
                    // Where there is no design, the ground stays as it is, which is 5 cm above the crown.
                    Assert.InRange(Surface.Proposed[Cell], CrownM(Bx) - VIEW_TOLERANCE_M, CrownM(Bx) + VIEW_TOLERANCE_M + (Holes ? CUT_M : 0.0));
                    Checked++;
                }
            }

            Assert.True(Checked > 1000);
        }

        /// <summary>
        /// Contours are drawn although the average slope is zero.
        /// </summary>
        [Fact]
        public void Contours_AreDrawnForLevelAverage
            (
            )
        {
            DesignGrid Grid = CreateCrown(Height: 200, Holes: false);

            Assert.True(Grid.CompositeSlopePercent < ContourVisibility.MinDesignGradeForContoursPercent);
            Assert.True(ContourVisibility.ShouldDrawContours(
                new DisplaySettings { Contours = true },
                CreateProject(Grid, 200),
                FieldContentView.Proposed));
        }

        static private double CrownM
            (
            double Bx
            )
        {
            return TOP_M - (Math.Abs(Bx - (WIDTH / 2)) * CROWN_FALL_PER_BIN_M);
        }

        static private DesignGrid CreateCrown
            (
            int Height,
            bool Holes
            )
        {
            DesignGrid Grid = new DesignGrid
            {
                Width = WIDTH,
                Height = Height,
                UtmZone = 18,
                UtmNorth = true,
                OriginEastingM = 700000.0,
                OriginNorthingM = 5150000.0
            };
            for (int By = 0; By < Height; By++)
            {
                for (int Bx = 0; Bx < WIDTH; Bx++)
                {
                    // The hole is far wider than the viewer spreads the design. It makes the grid sparse too.
                    if (Holes && By >= 60)
                        continue;

                    Grid.Bins.Add(new GridBinData
                    {
                        X = Bx,
                        Y = By,
                        ExistingM = CrownM(Bx) + CUT_M,
                        ProposedM = CrownM(Bx),
                        CentroidLat = double.NaN,
                        CentroidLon = double.NaN,
                        Valid = true
                    });
                }
            }

            DesignPlaneFitter.EnsureExtentsFromOrigin(Grid);
            DesignPlaneFitter.ApplyToGrid(Grid);
            return Grid;
        }

        static private ProjectDocument CreateProject
            (
            DesignGrid Grid,
            int Height
            )
        {
            SurveyModel Survey = new SurveyModel();
            for (int By = 0; By < Height; By++)
            {
                for (int Bx = 0; Bx < WIDTH; Bx++)
                {
                    UTM.ToLatLon(
                        Grid.UtmZone,
                        Grid.UtmNorth,
                        Grid.OriginEastingM + ((Bx + FieldConstants.BIN_CENTER_OFFSET) * Grid.BinSizeM),
                        Grid.OriginNorthingM + ((By + FieldConstants.BIN_CENTER_OFFSET) * Grid.BinSizeM),
                        out double Lat,
                        out double Lon);
                    Survey.InteriorPoints.Add(new TopologyPoint
                    {
                        Latitude = Lat,
                        Longitude = Lon,
                        ExistingElevation = CrownM(Bx) + CUT_M,
                        Code = "3GRD"
                    });
                }
            }

            return new ProjectDocument
            {
                Survey = Survey,
                DesignParameters = new DesignParameters(),
                DesignGrid = Grid,
                SurveySourceFormat = SurveySourceFormat.Agd
            };
        }
    }
}
