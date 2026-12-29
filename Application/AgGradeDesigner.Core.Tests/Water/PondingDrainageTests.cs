using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Water;

namespace AgGradeDesigner.Core.Tests.Water
{
    /// <summary>
    /// Verifies where water can leave a field in the ponding analysis (WATER-SPEC §8.1.11).
    /// </summary>
    public sealed class PondingDrainageTests
    {
        /// <summary>Grid cells along each side of the synthetic fields.</summary>
        private const int GRID_SIZE = 41;

        /// <summary>Centre row and column of the synthetic fields.</summary>
        private const int CENTRE = GRID_SIZE / 2;

        /// <summary>Depth in metres that counts as ponded.</summary>
        private const float PONDED_M = 0.001f;

        /// <summary>
        /// Verifies a low spot ponds when blank cells surround the whole field, as in a survey-only grid.
        /// </summary>
        [Fact]
        public void Compute_FieldNotTouchingGridBorder_FindsPond
            (
            )
        {
            float[,] Dem = CreateDem((Row, Col) => IsInDiamond(Row, Col, 15), (Row, Col) => IsInDiamond(Row, Col, 3) ? 9.8f : 10.0f);

            WaterLayerCacheEntry Entry = Compute(Dem);

            Assert.True(DepthAt(Entry, CENTRE, CENTRE) > PONDED_M);
            Assert.False(DepthAt(Entry, CENTRE, CENTRE + 10) > PONDED_M);
        }

        /// <summary>
        /// Verifies an even slope never ponds against a curved field edge that is away from the grid border.
        /// </summary>
        [Fact]
        public void Compute_EvenSlopeWithCurvedEdge_StaysDry
            (
            )
        {
            // The disc touches the grid border at four points only; the lowest ground is on the curve between two of them.
            float[,] Dem = CreateDem(
                (Row, Col) => ((Row - CENTRE) * (Row - CENTRE)) + ((Col - CENTRE) * (Col - CENTRE)) <= CENTRE * CENTRE,
                (Row, Col) => 10.0f - (0.01f * (Row + Col)));

            WaterLayerCacheEntry Entry = Compute(Dem);

            Assert.DoesNotContain(Entry.PondDepthM, Depth => Depth > PONDED_M);
        }

        /// <summary>
        /// Verifies a gap in the data inside the field does not drain the pond around it.
        /// </summary>
        [Fact]
        public void Compute_GapInsidePond_DoesNotDrainIt
            (
            )
        {
            float[,] Dem = CreateDem(
                (Row, Col) => IsInDiamond(Row, Col, 15) && ((Row != CENTRE) || (Col != CENTRE)),
                (Row, Col) => IsInDiamond(Row, Col, 4) ? 9.8f : 10.0f);

            WaterLayerCacheEntry Entry = Compute(Dem);

            Assert.True(DepthAt(Entry, CENTRE, CENTRE + 1) > PONDED_M);
        }

        /// <summary>
        /// Verifies a project with a survey and no design gets ponding, and that calculating again replaces the stored layer.
        /// </summary>
        [Fact]
        public async Task ComputeAsync_SurveyOnlyProject_FindsPondAndReplacesOldLayer
            (
            )
        {
            ProjectDocument Project = CreateSurveyOnlyProject();
            Assert.False(Project.HasDesign);

            await WaterLayerCalculator.ComputeAsync(Project, FieldContentView.Existing, RouteScrubIndex: 0);
            WaterLayerCacheEntry? First = Project.Water.ExistingSurfaceCache;
            Assert.NotNull(First);
            Assert.Contains(First!.PondDepthM, Depth => Depth > PONDED_M);

            await WaterLayerCalculator.ComputeAsync(Project, FieldContentView.Existing, RouteScrubIndex: 0);
            Assert.NotSame(First, Project.Water.ExistingSurfaceCache);
        }

        /// <summary>
        /// Builds a survey of a square field with a bowl in the middle and no design.
        /// </summary>
        /// <returns>Survey-only project.</returns>
        private static ProjectDocument CreateSurveyOnlyProject
            (
            )
        {
            const int STEPS = 20;
            const double STEP_DEGREES = 0.0001;
            SurveyModel Survey = new SurveyModel();
            for (Int32 Row = 0; Row <= STEPS; Row++)
            {
                for (Int32 Col = 0; Col <= STEPS; Col++)
                {
                    double FromCentre = Math.Sqrt(Math.Pow(Row - (STEPS / 2), 2) + Math.Pow(Col - (STEPS / 2), 2));
                    Survey.InteriorPoints.Add(CreatePoint(Row * STEP_DEGREES, Col * STEP_DEGREES, 30.0 - Math.Max(0.0, 0.1 * (6.0 - FromCentre))));
                }
            }

            double Side = STEPS * STEP_DEGREES;
            for (Int32 Step = 0; Step < STEPS; Step++)
                Survey.BoundaryPoints.Add(CreatePoint(0.0, Step * STEP_DEGREES, 30.0));
            for (Int32 Step = 0; Step < STEPS; Step++)
                Survey.BoundaryPoints.Add(CreatePoint(Step * STEP_DEGREES, Side, 30.0));
            for (Int32 Step = STEPS; Step > 0; Step--)
                Survey.BoundaryPoints.Add(CreatePoint(Side, Step * STEP_DEGREES, 30.0));
            for (Int32 Step = STEPS; Step > 0; Step--)
                Survey.BoundaryPoints.Add(CreatePoint(Step * STEP_DEGREES, 0.0, 30.0));

            return new ProjectDocument { Survey = Survey };
        }

        /// <summary>
        /// Creates a survey point at an offset from the south-west corner of the synthetic field.
        /// </summary>
        /// <param name="NorthDegrees">Offset north in degrees.</param>
        /// <param name="EastDegrees">Offset east in degrees.</param>
        /// <param name="ElevationM">Existing elevation in metres.</param>
        /// <returns>Survey point.</returns>
        private static TopologyPoint CreatePoint
            (
            double NorthDegrees,
            double EastDegrees,
            double ElevationM
            )
        {
            return new TopologyPoint
            {
                Latitude = 36.41 + NorthDegrees,
                Longitude = -90.67 + EastDegrees,
                ExistingElevation = ElevationM,
            };
        }

        /// <summary>
        /// Builds a grid with elevations inside the field and no data elsewhere.
        /// </summary>
        /// <param name="InField">Returns true for cells in the field.</param>
        /// <param name="Elevation">Returns the elevation in metres of a field cell.</param>
        /// <returns>Row-major elevations.</returns>
        private static float[,] CreateDem
            (
            Func<int, int, bool> InField,
            Func<int, int, float> Elevation
            )
        {
            float[,] Dem = new float[GRID_SIZE, GRID_SIZE];
            for (Int32 Row = 0; Row < GRID_SIZE; Row++)
            {
                for (Int32 Col = 0; Col < GRID_SIZE; Col++)
                    Dem[Row, Col] = InField(Row, Col) ? Elevation(Row, Col) : WaterElevationGridBuilder.NO_DATA_VALUE;
            }

            return Dem;
        }

        /// <summary>
        /// Returns true when a cell is within a diamond about the grid centre.
        /// </summary>
        /// <param name="Row">Cell row.</param>
        /// <param name="Col">Cell column.</param>
        /// <param name="Radius">Cells from the centre to each corner of the diamond.</param>
        /// <returns>True when the cell is in the diamond.</returns>
        private static bool IsInDiamond
            (
            int Row,
            int Col,
            int Radius
            )
        {
            return Math.Abs(Row - CENTRE) + Math.Abs(Col - CENTRE) <= Radius;
        }

        /// <summary>
        /// Runs the ponding analysis on a synthetic grid with default settings.
        /// </summary>
        /// <param name="Dem">Row-major elevations.</param>
        /// <returns>Computed water layer.</returns>
        private static WaterLayerCacheEntry Compute
            (
            float[,] Dem
            )
        {
            return PondingAnalysisEngine.Compute(
                new WaterElevationGridBuilder.ElevationGrid
                {
                    Dem = Dem,
                    Rows = GRID_SIZE,
                    Cols = GRID_SIZE,
                    CellSizeM = 1.0,
                    MinLat = 40.0,
                    MaxLat = 40.01,
                    MinLon = -88.0,
                    MaxLon = -87.99,
                },
                new WaterSettings(),
                WaterBasisSurfaceKind.Existing,
                RouteScrubIndex: null);
        }

        /// <summary>
        /// Returns the pond depth at a cell; dry cells hold NaN.
        /// </summary>
        /// <param name="Entry">Computed water layer.</param>
        /// <param name="Row">Cell row.</param>
        /// <param name="Col">Cell column.</param>
        /// <returns>Pond depth in metres.</returns>
        private static float DepthAt
            (
            WaterLayerCacheEntry Entry,
            int Row,
            int Col
            )
        {
            return Entry.PondDepthM[(Row * GRID_SIZE) + Col];
        }
    }
}
