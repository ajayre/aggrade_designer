using AgGradeDesigner.Core;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Survey;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Tests.Import;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Services;
using AgGradeDesigner.ViewModels;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Unit tests for haul settings, options mapping, and project persistence (HAUL-SPEC §8).
    /// </summary>
    public sealed class HaulIntegrationTests
    {
        /// <summary>
        /// Verifies default haul settings when the Haul element is absent on open.
        /// </summary>
        [Fact]
        public void Open_AppliesDefaultHaulSettingsWhenElementMissing
            (
            )
        {
            string ProjectPath = TempFile.Path(".agproject");
            try
            {
                ProjectDocument Project = ImportHandoffProjectFactory.CreateDesignAgdProject();
                AgDesignSerializer.Save(Project, ProjectPath);

                string Xml = AgProjectArchive.Read(ProjectPath);
                // intent: drop the whole Haul element, including Guidance/Optimization/Ponding children
                int Start = Xml.IndexOf("<Haul", StringComparison.Ordinal);
                int End = Xml.IndexOf("</Haul>", Start, StringComparison.Ordinal);
                Xml = End >= 0
                    ? Xml.Remove(Start, End + "</Haul>".Length - Start)
                    : Xml.Remove(Start, Xml.IndexOf("/>", Start, StringComparison.Ordinal) + 2 - Start);
                AgProjectArchive.Write(ProjectPath, Xml);

                ProjectDocument Reloaded = AgDesignSerializer.Load(ProjectPath);
                HaulSettings Defaults = new HaulSettings();
                Assert.Equal(Defaults.ScraperCapacityLcy, Reloaded.HaulSettings.ScraperCapacityLcy);
                Assert.Equal(Defaults.BladeWidthMm, Reloaded.HaulSettings.BladeWidthMm);
                Assert.Equal(Defaults.EquipmentLengthFt, Reloaded.HaulSettings.EquipmentLengthFt);
            }
            finally
            {
                TempFile.DeleteIfExists(ProjectPath);
            }
        }

        /// <summary>
        /// Verifies equipment length is passed through to HaulBuilder options.
        /// </summary>
        [Fact]
        public void HaulOptionsBuilder_PassesEquipmentLengthFt
            (
            )
        {
            ProjectDocument Project = ImportHandoffProjectFactory.CreateDesignAgdProject();
            HaulSettings Settings = new HaulSettings { EquipmentLengthFt = 72.0 };

            HaulBuilder.HaulBuilderOptions Options = HaulOptionsBuilder.Build(Project, Settings, "unused.agd");
            Assert.Equal(72.0, Options.EquipmentLengthFt);
        }

        /// <summary>
        /// Verifies default equipment length is 43 ft.
        /// </summary>
        [Fact]
        public void HaulSettings_DefaultEquipmentLength
            (
            )
        {
            HaulSettings Defaults = new HaulSettings();
            Assert.Equal(43.0, Defaults.EquipmentLengthFt);
        }

        /// <summary>
        /// Verifies default turning diameter matches the HaulBuilder production default.
        /// </summary>
        [Fact]
        public void HaulSettings_DefaultTurningCircle
            (
            )
        {
            HaulSettings Defaults = new HaulSettings();
            Assert.Equal(new HaulBuilder.HaulBuilderOptions().MinimumTurningDiameterFt, Defaults.TurningCircleFt);
        }

        /// <summary>
        /// Verifies imperial/metric display conversion for haul capacity.
        /// </summary>
        [Fact]
        public void DisplayUnits_ConvertScraperCapacity
            (
            )
        {
            double Lcy = 10.0;
            double MetricDisplay = HaulDisplayUnits.ScraperCapacityToDisplay(Lcy, DisplayUnitSystem.Metric);
            double RoundTrip = HaulDisplayUnits.ScraperCapacityLcyFromDisplay(MetricDisplay, DisplayUnitSystem.Metric);
            Assert.Equal(Lcy, RoundTrip, precision: 6);
        }

        /// <summary>
        /// Verifies inch depth entry keeps five decimal places through store, options, and display.
        /// </summary>
        [Fact]
        public void DisplayUnits_DepthInches_PreservesFiveDecimalPlaces
            (
            )
        {
            const double EnteredInches = 1.12345;
            double StoredMm = HaulDisplayUnits.DepthMmFromDisplay(EnteredInches, DisplayUnitSystem.Imperial);
            double Displayed = HaulDisplayUnits.DepthToDisplay(StoredMm, DisplayUnitSystem.Imperial);
            Assert.Equal(EnteredInches, Displayed);

            ProjectDocument Project = ImportHandoffProjectFactory.CreateDesignAgdProject();
            HaulSettings Settings = new HaulSettings { MaxDepthMm = StoredMm, ToleranceMm = StoredMm };
            HaulBuilder.HaulBuilderOptions Options = HaulOptionsBuilder.Build(Project, Settings, "unused.agd");
            Assert.Equal(StoredMm, Options.MaxDepthMm);
            Assert.Equal(StoredMm, Options.ToleranceMm);
        }

        /// <summary>
        /// Verifies millimetre depth entry is stored and displayed as whole millimetres.
        /// </summary>
        [Fact]
        public void DisplayUnits_DepthMillimetres_UsesZeroDecimalPlaces
            (
            )
        {
            const double EnteredMm = 28.6;
            double StoredMm = HaulDisplayUnits.DepthMmFromDisplay(EnteredMm, DisplayUnitSystem.Metric);
            Assert.Equal(29.0, StoredMm);
            Assert.Equal(29.0, HaulDisplayUnits.DepthToDisplay(StoredMm, DisplayUnitSystem.Metric));
        }

        /// <summary>
        /// Verifies foot length entry keeps five decimal places through store and display.
        /// </summary>
        [Fact]
        public void DisplayUnits_LengthFeet_PreservesFiveDecimalPlaces
            (
            )
        {
            const double EnteredFeet = 7.12345;
            double StoredFt = HaulDisplayUnits.LengthFtFromDisplay(EnteredFeet, DisplayUnitSystem.Imperial);
            Assert.Equal(EnteredFeet, StoredFt);
            Assert.Equal(EnteredFeet, HaulDisplayUnits.LengthToDisplay(StoredFt, DisplayUnitSystem.Imperial));
        }

        /// <summary>
        /// Verifies blade width feet entry keeps five decimal places through millimetre storage.
        /// </summary>
        [Fact]
        public void DisplayUnits_BladeWidthFeet_PreservesFiveDecimalPlaces
            (
            )
        {
            const double EnteredFeet = 8.12345;
            double StoredMm = HaulDisplayUnits.BladeWidthMmFromDisplay(EnteredFeet, DisplayUnitSystem.Imperial);
            Assert.Equal(EnteredFeet, HaulDisplayUnits.BladeWidthToDisplay(StoredMm, DisplayUnitSystem.Imperial));
        }

        /// <summary>
        /// Verifies a fresh haul setup matches the proof equipment, speeds, and trip guidance,
        /// and uses the current route-order defaults.
        /// </summary>
        [Fact]
        public void HaulSettings_DefaultsMatchProofRun
            (
            )
        {
            HaulSettings Settings = new HaulSettings();

            Assert.Equal(10.0, Settings.ToleranceMm);
            Assert.Equal(1.3, Settings.SwellFactor);
            Assert.Equal(61.0, Settings.MaxDepthMm);
            Assert.Equal(20.0, Settings.ScraperCapacityLcy);
            Assert.Equal(2590.8, Settings.BladeWidthMm, precision: 6);
            Assert.Equal(45.0, Settings.TurningCircleFt);
            Assert.Equal(4.0, Settings.LoadingSpeedMph);
            Assert.Equal(10.0, Settings.HaulSpeedMph);
            Assert.Equal(5.0, Settings.DumpingSpeedMph);
            Assert.Equal(13.0, Settings.ReturnSpeedMph);
            Assert.Equal(0.8, Settings.FieldEfficiency);
        }

        /// <summary>
        /// Verifies a project with no placed wells or roads sends none, and that crown, grade,
        /// slope-away, and casing exclusion stay at the engine defaults.
        /// </summary>
        [Fact]
        public void HaulOptionsBuilder_OmitsRoadsAndPadsWhenNoneArePlaced
            (
            )
        {
            ProjectDocument Project = ImportHandoffProjectFactory.CreateDesignAgdProject();
            HaulBuilder.HaulBuilderOptions Options = HaulOptionsBuilder.Build(Project, new HaulSettings(), "unused.agd");

            Assert.Empty(Options.Roads);
            Assert.Empty(Options.WellPads);
            Assert.Equal(2.0, Options.RoadCrossSlopePct);
            Assert.Equal(1.5, Options.PadSlopeAwayPct);
            Assert.Equal(10.0, Options.PadExclusionRadiusFt);
        }

        /// <summary>Latitude of the first placed feature in the haul-options test.</summary>
        private const double PLACED_FEATURE_LATITUDE = 40.0;

        /// <summary>Longitude of the first placed feature in the haul-options test.</summary>
        private const double PLACED_FEATURE_LONGITUDE = -105.0;

        /// <summary>Degrees added between road vertices and between the two wells.</summary>
        private const double PLACED_FEATURE_OFFSET_DEG = 0.01;

        /// <summary>Finished bed of the placed road, in feet. An 8.5 ft blade and a 3:1 slope give 14 ft.</summary>
        private const double PLACED_ROAD_BED_WIDTH_FT = 14.0;

        /// <summary>Pad diameter smaller than twice the engine clearance, so the whole radius is the turn.</summary>
        private const double SMALL_PAD_DIAMETER_FT = 4.0;

        /// <summary>How close a projected metre or a foot value must match.</summary>
        private const int PLACED_FEATURE_PRECISION = 6;

        /// <summary>Half of a pad diameter. The haul top radius is the turn plus clearance.</summary>
        private const double PAD_RADIUS_OF_DIAMETER = 0.5;

        /// <summary>
        /// Verifies saved wells and roads are sent in project metres, and a reference point is not.
        /// </summary>
        [Fact]
        public void HaulOptionsBuilder_SendsPlacedWellsAndRoads
            (
            )
        {
            ProjectDocument Project = ImportHandoffProjectFactory.CreateDesignAgdProject();
            double BedM = PLACED_ROAD_BED_WIDTH_FT * FieldConstants.METERS_PER_FOOT;
            double HeightM = RoadCrossSection.DEFAULT_HEIGHT_FT * FieldConstants.METERS_PER_FOOT;
            double MidLatitude = PLACED_FEATURE_LATITUDE + PLACED_FEATURE_OFFSET_DEG;
            double MidLongitude = PLACED_FEATURE_LONGITUDE + PLACED_FEATURE_OFFSET_DEG;
            double EndLatitude = MidLatitude + PLACED_FEATURE_OFFSET_DEG;
            double EndLongitude = MidLongitude + PLACED_FEATURE_OFFSET_DEG;
            // A few metres inside a field bin. A larger step can leave the boundary and the haul centreline is then clipped.
            const double INSIDE_STEP_DEG = 0.00002;
            GridBinData Anchor = MiddleValidBin(Project);
            double RoadLatitude = Anchor.CentroidLat;
            double RoadLongitude = Anchor.CentroidLon;
            double RoadMidLongitude = RoadLongitude + INSIDE_STEP_DEG;
            double RoadEndLongitude = RoadMidLongitude + INSIDE_STEP_DEG;
            Project.Features.AddRoad(
                new FeatureVertex[]
                {
                    new FeatureVertex(RoadLatitude, RoadLongitude),
                    new FeatureVertex(RoadLatitude, RoadMidLongitude),
                    new FeatureVertex(RoadLatitude, RoadEndLongitude)
                },
                BedM,
                HeightM,
                RoadCrossSection.DEFAULT_SIDE_SLOPE);
            // One vertex is not a road. It must not be sent.
            Project.Features.AddRoad(
                new FeatureVertex[] { new FeatureVertex(EndLatitude, EndLongitude) },
                BedM,
                HeightM,
                RoadCrossSection.DEFAULT_SIDE_SLOPE);
            Project.Features.AddWell(
                PLACED_FEATURE_LATITUDE,
                PLACED_FEATURE_LONGITUDE,
                FieldFeatureSet.DEFAULT_PAD_DIAMETER_FT * FieldConstants.METERS_PER_FOOT);
            Project.Features.AddWell(
                MidLatitude,
                MidLongitude,
                SMALL_PAD_DIAMETER_FT * FieldConstants.METERS_PER_FOOT);
            Project.Features.AddReferencePoint(EndLatitude, EndLongitude, "North gate");

            HaulBuilder.HaulBuilderOptions Options = HaulOptionsBuilder.Build(Project, new HaulSettings(), "unused.agd");

            HaulBuilder.RoadCentreline Road = Assert.Single(Options.Roads);
            Assert.Equal(3, Road.Vertices.Count);
            AssertProjected(RoadLatitude, RoadLongitude, Road.Vertices[0].X, Road.Vertices[0].Y);
            AssertProjected(RoadLatitude, RoadMidLongitude, Road.Vertices[1].X, Road.Vertices[1].Y);
            AssertProjected(RoadLatitude, RoadEndLongitude, Road.Vertices[2].X, Road.Vertices[2].Y);
            Assert.Equal(1, Road.MinLanes);
            Assert.Equal(PLACED_ROAD_BED_WIDTH_FT, Road.MinRoadbedFt!.Value, PLACED_FEATURE_PRECISION);
            Assert.Equal(RoadCrossSection.DEFAULT_HEIGHT_FT, Road.HeightFt!.Value, PLACED_FEATURE_PRECISION);
            Assert.Equal(RoadCrossSection.DEFAULT_SIDE_SLOPE, Road.SideSlope);
            Assert.Null(Road.CrossSlopePct);

            Assert.Equal(2, Options.WellPads.Count);
            HaulBuilder.WellPad FullPad = Options.WellPads[0];
            AssertProjected(PLACED_FEATURE_LATITUDE, PLACED_FEATURE_LONGITUDE, FullPad.X, FullPad.Y);
            Assert.Equal(
                FieldFeatureSet.DEFAULT_PAD_DIAMETER_FT * PAD_RADIUS_OF_DIAMETER,
                PadTopRadiusFt(Options, FullPad),
                PLACED_FEATURE_PRECISION);
            Assert.Null(FullPad.HeightFt);
            Assert.Null(FullPad.SideSlope);
            Assert.Null(FullPad.SlopeAwayPct);
            Assert.Null(FullPad.ExclusionRadiusFt);

            HaulBuilder.WellPad SmallPad = Options.WellPads[1];
            AssertProjected(MidLatitude, MidLongitude, SmallPad.X, SmallPad.Y);
            Assert.Equal(0.0, SmallPad.ClearanceFt);
            Assert.Equal(
                SMALL_PAD_DIAMETER_FT * PAD_RADIUS_OF_DIAMETER,
                SmallPad.DesignTurnRadiusFt!.Value,
                PLACED_FEATURE_PRECISION);
        }

        /// <summary>South edge of the clip field, in decimal degrees.</summary>
        private const double CLIP_SOUTH = 40.00;

        /// <summary>North edge of the clip field, in decimal degrees.</summary>
        private const double CLIP_NORTH = 40.02;

        /// <summary>West edge of the clip field, in decimal degrees.</summary>
        private const double CLIP_WEST = -93.00;

        /// <summary>East edge of the clip field, in decimal degrees.</summary>
        private const double CLIP_EAST = -92.98;

        /// <summary>How close a hauled endpoint must lie to the field edge, in decimal degrees.</summary>
        private const double CLIP_BOUNDARY_TOLERANCE_DEG = 0.0002;

        /// <summary>
        /// Verifies a road drawn past the field is sent only up to the boundary, and a road that misses the field is not sent.
        /// </summary>
        [Fact]
        public void HaulOptionsBuilder_ClipsRoadToTheFieldBoundary
            (
            )
        {
            SurveyModel Survey = new SurveyModel();
            Survey.BoundaryPoints.Add(new TopologyPoint { Latitude = CLIP_SOUTH, Longitude = CLIP_WEST });
            Survey.BoundaryPoints.Add(new TopologyPoint { Latitude = CLIP_SOUTH, Longitude = CLIP_EAST });
            Survey.BoundaryPoints.Add(new TopologyPoint { Latitude = CLIP_NORTH, Longitude = CLIP_EAST });
            Survey.BoundaryPoints.Add(new TopologyPoint { Latitude = CLIP_NORTH, Longitude = CLIP_WEST });
            ProjectDocument Project = new ProjectDocument
            {
                DesignParameters = new DesignParameters(),
                Survey = Survey
            };

            double BedM = PLACED_ROAD_BED_WIDTH_FT * FieldConstants.METERS_PER_FOOT;
            double HeightM = RoadCrossSection.DEFAULT_HEIGHT_FT * FieldConstants.METERS_PER_FOOT;
            const double ROAD_LATITUDE = 40.01;
            Project.Features.AddRoad(
                new FeatureVertex[]
                {
                    new FeatureVertex(ROAD_LATITUDE, CLIP_WEST - 0.01),
                    new FeatureVertex(ROAD_LATITUDE, -92.99),
                    new FeatureVertex(ROAD_LATITUDE, CLIP_EAST + 0.01)
                },
                BedM,
                HeightM,
                RoadCrossSection.DEFAULT_SIDE_SLOPE);
            Project.Features.AddRoad(
                new FeatureVertex[]
                {
                    new FeatureVertex(ROAD_LATITUDE, CLIP_WEST - 0.03),
                    new FeatureVertex(ROAD_LATITUDE, CLIP_WEST - 0.02)
                },
                BedM,
                HeightM,
                RoadCrossSection.DEFAULT_SIDE_SLOPE);

            HaulBuilder.HaulBuilderOptions Options = HaulOptionsBuilder.Build(Project, new HaulSettings(), "unused.agd");

            HaulBuilder.RoadCentreline Road = Assert.Single(Options.Roads);
            Assert.Equal(3, Road.Vertices.Count);
            UTM.UTMCoordinate Zone = UTM.FromLatLon(ROAD_LATITUDE, CLIP_WEST);
            UTM.ToLatLon(Zone.Zone, Zone.IsNorthernHemisphere, Road.Vertices[0].X, Road.Vertices[0].Y, out _, out double WestLongitude);
            UTM.ToLatLon(Zone.Zone, Zone.IsNorthernHemisphere, Road.Vertices[2].X, Road.Vertices[2].Y, out _, out double EastLongitude);
            Assert.InRange(WestLongitude, CLIP_WEST - CLIP_BOUNDARY_TOLERANCE_DEG, CLIP_WEST + CLIP_BOUNDARY_TOLERANCE_DEG);
            Assert.InRange(EastLongitude, CLIP_EAST - CLIP_BOUNDARY_TOLERANCE_DEG, CLIP_EAST + CLIP_BOUNDARY_TOLERANCE_DEG);
            AssertProjected(ROAD_LATITUDE, -92.99, Road.Vertices[1].X, Road.Vertices[1].Y);
        }

        /// <summary>
        /// Returns a valid design bin near the middle of the field, so a short road placed there stays inside.
        /// </summary>
        /// <param name="Project">Project whose design grid is searched.</param>
        /// <returns>A valid bin.</returns>
        private static GridBinData MiddleValidBin
            (
            ProjectDocument Project
            )
        {
            DesignGrid Grid = Project.DesignGrid
                ?? throw new InvalidOperationException("The design fixture has no grid.");
            int ValidCount = 0;
            for (int Index = 0; Index < Grid.Bins.Count; Index++)
            {
                if (Grid.Bins[Index].Valid)
                    ValidCount++;
            }

            int Target = ValidCount / 2;
            int Seen = 0;
            for (int Index = 0; Index < Grid.Bins.Count; Index++)
            {
                GridBinData Bin = Grid.Bins[Index];
                if (!Bin.Valid)
                    continue;

                if (Seen == Target)
                    return Bin;

                Seen++;
            }

            throw new InvalidOperationException("The design fixture has no valid bin.");
        }

        /// <summary>
        /// Checks that a haul coordinate is the UTM easting and northing of a latitude and longitude.
        /// </summary>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <param name="Easting">Easting sent to the haul, in metres.</param>
        /// <param name="Northing">Northing sent to the haul, in metres.</param>
        private static void AssertProjected
            (
            double Latitude,
            double Longitude,
            double Easting,
            double Northing
            )
        {
            UTM.UTMCoordinate Projected = UTM.FromLatLon(Latitude, Longitude);
            Assert.Equal(Projected.Easting, Easting, PLACED_FEATURE_PRECISION);
            Assert.Equal(Projected.Northing, Northing, PLACED_FEATURE_PRECISION);
        }

        /// <summary>
        /// Pad top radius the haul will build: the design-vehicle turn plus clearance.
        /// An unset override uses the engine default.
        /// </summary>
        /// <param name="Options">Options that hold the defaults.</param>
        /// <param name="Pad">Pad whose overrides are applied.</param>
        /// <returns>Top radius in feet.</returns>
        private static double PadTopRadiusFt
            (
            HaulBuilder.HaulBuilderOptions Options,
            HaulBuilder.WellPad Pad
            )
        {
            double TurnFt = Pad.DesignTurnRadiusFt ?? Options.PadDesignTurnRadiusFt;
            double ClearanceFt = Pad.ClearanceFt ?? Options.PadClearanceFt;
            return TurnFt + ClearanceFt;
        }

        /// <summary>
        /// Verifies haul dialog OK returns accepted settings for project persistence.
        /// </summary>
        [Fact]
        public void HaulDialogOk_ReturnsAcceptedHaulSettings
            (
            )
        {
            HaulSettings ProjectSettings = new HaulSettings { ScraperCapacityLcy = 10.0 };
            HaulDialogViewModel Dialog = new HaulDialogViewModel(ProjectSettings, DisplayUnitSystem.Imperial);
            Dialog.Row("ToleranceMm").Text = "0.5";
            Dialog.OkCommand.Execute(null);

            Assert.True(Dialog.Confirmed);
            Assert.False(Dialog.RunHaulAfterClose);
            Assert.Equal(12.7, Dialog.ToHaulSettings().ToleranceMm, 6);
            Assert.Equal(10.0, Dialog.ToHaulSettings().ScraperCapacityLcy);
        }

        /// <summary>
        /// Verifies haul dialog OK &amp; Run requests haul generation after close.
        /// </summary>
        [Fact]
        public void HaulDialogOkAndRun_RequestsHaulGeneration
            (
            )
        {
            HaulDialogViewModel Dialog = new HaulDialogViewModel(new HaulSettings(), DisplayUnitSystem.Imperial);
            Dialog.OkAndRunCommand.Execute(null);

            Assert.True(Dialog.Confirmed);
            Assert.True(Dialog.RunHaulAfterClose);
        }
    }
}
