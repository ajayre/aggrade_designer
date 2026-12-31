using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Maps project data and user haul settings to <see cref="HaulBuilder.HaulBuilderOptions"/> (§6.1).
    /// </summary>
    public static class HaulOptionsBuilder
    {
        /// <summary>
        /// Minimum lane count sent with a placed road.
        /// The engine's own default is two lanes, which would widen a bed the user made narrower than that.
        /// Pan lane count still grows when the bed needs more than one lane.
        /// </summary>
        private const int PLACED_ROAD_MIN_LANES = 1;

        /// <summary>Half of the pad diameter. The haul top radius is the design-vehicle turn plus clearance.</summary>
        private const double PAD_RADIUS_OF_DIAMETER = 0.5;

        /// <summary>
        /// Builds haul engine options for the active project and user settings.
        /// Committed wells and roads are included. A road drawn past the field is clipped to the boundary.
        /// Exclusions are areas the machine may not enter. Reference points are names on the map and are not sent.
        /// </summary>
        /// <param name="Project">Open project with survey and design.</param>
        /// <param name="Settings">Persisted user haul defaults.</param>
        /// <param name="AgdPath">Temporary AGD file path passed to the engine.</param>
        /// <returns>Configured options ready for <see cref="HaulBuilder.HaulBuilderEngine.Run"/>.</returns>
        public static HaulBuilder.HaulBuilderOptions Build
            (
            ProjectDocument Project,
            HaulSettings Settings,
            string AgdPath
            )
        {
            if (Project.DesignParameters == null)
                throw new InvalidOperationException("Design parameters are required to generate haul data.");

            HaulBuilder.HaulBuilderOptions Options = BuildField(Project, Settings);
            Options.AgdPath = AgdPath;
            Options.DebugTracePath = HaulDebugTraceSession.NextFilePath();
            return Options;
        }

        /// <summary>
        /// Builds the options that do not need a design: the machine, the roads and wells, and the exclusions.
        /// </summary>
        /// <param name="Project">Open project with a survey.</param>
        /// <param name="Settings">Haul settings.</param>
        /// <returns>Options without a survey file.</returns>
        internal static HaulBuilder.HaulBuilderOptions BuildField
            (
            ProjectDocument Project,
            HaulSettings Settings
            )
        {
            HaulBuilder.HaulBuilderOptions Options = new HaulBuilder.HaulBuilderOptions
            {
                ToleranceMm = Settings.ToleranceMm,
                StopBcyPerAcre = Settings.StopBcyPerAcre,
                SmallestLoadPct = Settings.SmallestLoadPct,
                MaxStepMm = Settings.MaxStepMm,
                LeaveFieldFt = Settings.LeaveFieldFt,
                ScraperCapacityLcy = Settings.ScraperCapacityLcy,
                SwellFactor = Settings.SwellFactor,
                CutFillRatio = Settings.CutFillRatio,
                MaxDepthMm = Settings.MaxDepthMm,
                BladeWidthMm = Settings.BladeWidthMm,
                EquipmentWidthFt = Settings.EquipmentWidthFt,
                EquipmentLengthFt = Settings.EquipmentLengthFt,
                MinimumTurningDiameterFt = Settings.TurningCircleFt,
                FieldEfficiency = Settings.FieldEfficiency,
                CutSpeedMph = Settings.LoadingSpeedMph,
                LoadedTravelSpeedMph = Settings.HaulSpeedMph,
                FillSpeedMph = Settings.DumpingSpeedMph,
                UnloadedTravelSpeedMph = Settings.ReturnSpeedMph,
                TurnSpeedMph = Settings.TurnSpeedMph,
                GradeSpeedMph = Settings.GradeSpeedMph
            };
            if (Settings.MaxFuelGalPerHour is double FuelGalPerHour)
                Options.MaxFuelGalPerHour = FuelGalPerHour;
            if (Settings.PricePerGallon is double PricePerGallon)
                Options.DieselPricePerGallon = PricePerGallon;

            if (Settings.Pivot && (Project.Features.Pivot is PivotFeature Pivot))
            {
                (double Easting, double Northing) = ToProjectMetres(Pivot.Latitude, Pivot.Longitude);
                Options.Pivot = new HaulBuilder.CenterPivot(Easting, Northing)
                {
                    // Zero has the engine fit the arm to the ground it works on.
                    ArmLengthFt = Pivot.IsFitted ? 0.0 : MetresToFeet(Pivot.ArmLengthM),
                    ArmWidthFt = MetresToFeet(Pivot.ArmWidthM),
                    ClearanceFt = Settings.PivotClearanceFt
                };
            }

            // intent: only features the user saved are built; an empty list leaves the field without a road or pad
            ApplyFieldFeatures(Options, Project);
            Options.KeepOut.AddRange(ExclusionRings.FromFeatures(Project.Features).Rings);
            Options.FieldExits.AddRange(FieldExits.FromFeatures(Project.Features).ForHaulPlan());
            return Options;
        }

        /// <summary>
        /// Copies committed wells and roads into the engine options.
        /// A road may be drawn past the field edge. Haul receives the part inside the boundary,
        /// so the centreline meets the edge instead of stopping short of it.
        /// Crown slope, grade warning, pad height, pad side slope, slope-away, and casing exclusion
        /// stay unset so they inherit the engine defaults.
        /// </summary>
        /// <param name="Options">Options that receive the placed geometry.</param>
        /// <param name="Project">Project whose saved wells, roads, and field boundary are read.</param>
        private static void ApplyFieldFeatures
            (
            HaulBuilder.HaulBuilderOptions Options,
            ProjectDocument Project
            )
        {
            FieldFeatureSet Features = Project.Features;
            IReadOnlyList<(double Lat, double Lon)>? Boundary = FieldBoundaryResolver.Resolve(
                Project.Survey,
                Project.DesignGrid);
            for (int Index = 0; Index < Features.Roads.Count; Index++)
            {
                RoadFeature Road = Features.Roads[Index];
                // A centreline needs a start and an end. A shorter draft is not a road the haul can build.
                if (Road.Vertices.Count < FieldFeatureSet.MIN_ROAD_VERTICES)
                    continue;

                // A road that leaves the field and comes back is two centrelines. Each ends on the boundary.
                List<List<FeatureVertex>> Pieces = RoadFieldClip.Clip(Road.Vertices, Boundary);
                for (int PieceIndex = 0; PieceIndex < Pieces.Count; PieceIndex++)
                {
                    HaulBuilder.RoadCentreline Piece = ToRoadCentreline(Road, Pieces[PieceIndex]);
                    Piece.Name = Pieces.Count == 1 ? Road.Name : $"{Road.Name} part {PieceIndex + 1}";
                    Options.Roads.Add(Piece);
                }
            }

            for (int Index = 0; Index < Features.Wells.Count; Index++)
            {
                WellFeature Well = Features.Wells[Index];
                (double Easting, double Northing) = ToProjectMetres(Well.Latitude, Well.Longitude);
                HaulBuilder.WellPad Pad = new HaulBuilder.WellPad(Easting, Northing);
                // The circle drawn around the well is the pad top. Height and side slope stay at the engine defaults.
                ApplyPadDiameter(Pad, Options, Well.PadDiameterM);
                Options.WellPads.Add(Pad);
            }
        }

        /// <summary>
        /// Builds one engine centreline from the inside part of a saved road.
        /// </summary>
        /// <param name="Road">Road saved on the project. Its bed, height, and slope are copied.</param>
        /// <param name="Vertices">Centreline after clipping to the field, in decimal degrees.</param>
        /// <returns>Centreline in project metres, with the bed, height, and side slope in feet.</returns>
        private static HaulBuilder.RoadCentreline ToRoadCentreline
            (
            RoadFeature Road,
            IReadOnlyList<FeatureVertex> Vertices
            )
        {
            (double X, double Y)[] Projected = new (double X, double Y)[Vertices.Count];
            for (int Index = 0; Index < Vertices.Count; Index++)
            {
                FeatureVertex Vertex = Vertices[Index];
                Projected[Index] = ToProjectMetres(Vertex.Latitude, Vertex.Longitude);
            }

            return ToRoadCentreline(Projected, Road.BedWidthM, Road.HeightM, Road.SideSlope);
        }

        /// <summary>
        /// Builds one engine centreline from vertices already in project metres.
        /// </summary>
        /// <param name="Vertices">Centreline vertices in project metres.</param>
        /// <param name="BedWidthM">Full road bed width in metres.</param>
        /// <param name="HeightM">Embankment height in metres.</param>
        /// <param name="SideSlope">Horizontal run per one vertical.</param>
        /// <returns>Centreline with the bed, height, and side slope in feet.</returns>
        internal static HaulBuilder.RoadCentreline ToRoadCentreline
            (
            IReadOnlyList<(double X, double Y)> Vertices,
            double BedWidthM,
            double HeightM,
            double SideSlope
            )
        {
            return new HaulBuilder.RoadCentreline(Vertices)
            {
                MinLanes = PLACED_ROAD_MIN_LANES,
                MinRoadbedFt = MetresToFeet(BedWidthM),
                HeightFt = MetresToFeet(HeightM),
                SideSlope = SideSlope
            };
        }

        /// <summary>
        /// Sets the pad top radius to half the diameter drawn around the well.
        /// The engine adds its default clearance outside the design-vehicle turn, so the turn is the remainder.
        /// A diameter smaller than that clearance uses the whole radius as the turn and no extra clearance.
        /// </summary>
        /// <param name="Pad">Pad that receives the radius.</param>
        /// <param name="Options">Engine options whose default clearance is used when it fits.</param>
        /// <param name="PadDiameterM">Pad diameter in metres.</param>
        private static void ApplyPadDiameter
            (
            HaulBuilder.WellPad Pad,
            HaulBuilder.HaulBuilderOptions Options,
            double PadDiameterM
            )
        {
            double RadiusFt = MetresToFeet(PadDiameterM) * PAD_RADIUS_OF_DIAMETER;
            if (!double.IsFinite(RadiusFt) || (RadiusFt <= 0.0))
                return;

            double ClearanceFt = Options.PadClearanceFt;
            if (RadiusFt > ClearanceFt)
            {
                Pad.DesignTurnRadiusFt = RadiusFt - ClearanceFt;
                return;
            }

            Pad.ClearanceFt = 0.0;
            Pad.DesignTurnRadiusFt = RadiusFt;
        }

        /// <summary>
        /// Projects one field location into the UTM metres the haul grid uses.
        /// </summary>
        /// <param name="Latitude">Latitude in decimal degrees.</param>
        /// <param name="Longitude">Longitude in decimal degrees.</param>
        /// <returns>Easting and northing in metres.</returns>
        private static (double Easting, double Northing) ToProjectMetres
            (
            double Latitude,
            double Longitude
            )
        {
            UTM.UTMCoordinate Projected = UTM.FromLatLon(Latitude, Longitude);
            return (Projected.Easting, Projected.Northing);
        }

        /// <summary>
        /// Converts a stored length to the feet the haul engine expects.
        /// </summary>
        /// <param name="Metres">Length in metres.</param>
        /// <returns>The same length in feet.</returns>
        private static double MetresToFeet
            (
            double Metres
            )
        {
            return Metres / FieldConstants.METERS_PER_FOOT;
        }
    }
}
