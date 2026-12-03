using System.Xml.Linq;

using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Tests.Import;
using AgGradeDesigner.Core.Tests.TestFixtures;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Loads a design saved by Designer main, which still names settings the library has removed or renamed.
    /// </summary>
    public sealed class HaulLegacySettingsTests
    {
        /// <summary>Old minimum-work length that must not survive a switch that is off.</summary>
        private const double STORED_LENGTH_FT = 18.0;

        /// <summary>Old optimisation floor that is now the packing top-up.</summary>
        private const double OLD_PACKING_FLOOR = 0.33;

        /// <summary>
        /// Verifies a main-shaped project file migrates the removed and renamed haul settings.
        /// The enable switch off becomes a zero length. Join1m becomes a 1 m entry and a zero exit.
        /// Guidance leave-field moves up. The old optimisation floor becomes the packing floor.
        /// Removed guidance, consolidation, and ponding-tool attributes are ignored.
        /// </summary>
        [Fact]
        public void Load_MigratesMainDesignFile
            (
            )
        {
            string ProjectPath = TempFile.Path(".agproject");
            try
            {
                WriteLegacyProject(
                    ProjectPath,
                    EnableMinimumWork: false,
                    StoredLengthFt: STORED_LENGTH_FT,
                    LineupMode: "Join1m");

                ProjectDocument Loaded = AgDesignSerializer.Load(ProjectPath);
                HaulSettings Settings = Loaded.HaulSettings;
                Assert.Equal(0.0, Settings.MinimumWorkLengthFt);
                Assert.Equal(HaulProfileDefaults.JoinEntryFt, Settings.EntryLineupFt);
                Assert.True(Settings.EntryLineupWasSet);
                Assert.Equal(0.0, Settings.ExitStraightFt);
                Assert.True(Settings.ExitStraightWasSet);
                Assert.Equal(true, Settings.AllowLeaveField);
                Assert.Equal(OLD_PACKING_FLOOR, Settings.Optimization.PackingMinLoadPct);

                AgDesignSerializer.Save(Loaded, ProjectPath);
                string Saved = AgProjectArchive.Read(ProjectPath);
                Assert.DoesNotContain("enableMinimumWorkLength", Saved, StringComparison.Ordinal);
                Assert.DoesNotContain("Guidance", Saved, StringComparison.Ordinal);
                Assert.DoesNotContain("lineupMode", Saved, StringComparison.Ordinal);
                Assert.Contains("minimumWorkLengthFt=\"0", Saved, StringComparison.Ordinal);
                Assert.Contains("allowLeaveField=\"true\"", Saved, StringComparison.Ordinal);
                Assert.Contains("packingMinLoadPct=\"0.33", Saved, StringComparison.Ordinal);
            }
            finally
            {
                TempFile.DeleteIfExists(ProjectPath);
            }
        }

        /// <summary>
        /// Verifies the old switch-on default stays half the equipment length, and Current stays blank.
        /// A zero length with the switch on is the old "use half the equipment" value, which is null now.
        /// </summary>
        [Fact]
        public void Load_OldEnabledZeroLengthStaysUnsetAndCurrentLineupStaysBlank
            (
            )
        {
            string ProjectPath = TempFile.Path(".agproject");
            try
            {
                WriteLegacyProject(
                    ProjectPath,
                    EnableMinimumWork: true,
                    StoredLengthFt: 0.0,
                    LineupMode: "Current");

                HaulSettings Settings = AgDesignSerializer.Load(ProjectPath).HaulSettings;
                Assert.Null(Settings.MinimumWorkLengthFt);
                Assert.False(Settings.EntryLineupWasSet);
                Assert.False(Settings.ExitStraightWasSet);
                Assert.Null(Settings.EntryLineupFt);
                Assert.Null(Settings.ExitStraightFt);
            }
            finally
            {
                TempFile.DeleteIfExists(ProjectPath);
            }
        }

        /// <summary>
        /// Verifies the same migration when the old names are in the user-settings JSON.
        /// </summary>
        [Fact]
        public void Load_MigratesUserSettingsJson
            (
            )
        {
            string Path = TempFile.Path(".json");
            try
            {
                File.WriteAllText(Path, LegacyUserSettingsJson(EnableMinimumWork: false, LineupMode: "Join1m"));
                HaulSettings Settings = new UserSettingsStore(Path).LoadHaulSettings();
                Assert.Equal(0.0, Settings.MinimumWorkLengthFt);
                Assert.Equal(HaulProfileDefaults.JoinEntryFt, Settings.EntryLineupFt);
                Assert.True(Settings.EntryLineupWasSet);
                Assert.Equal(0.0, Settings.ExitStraightFt);
                Assert.Equal(true, Settings.AllowLeaveField);
                Assert.Equal(OLD_PACKING_FLOOR, Settings.Optimization.PackingMinLoadPct);

                File.WriteAllText(Path, LegacyUserSettingsJson(EnableMinimumWork: true, LineupMode: "Current", LengthFt: 0.0));
                HaulSettings Current = new UserSettingsStore(Path).LoadHaulSettings();
                Assert.Null(Current.MinimumWorkLengthFt);
                Assert.False(Current.EntryLineupWasSet);
                Assert.False(Current.ExitStraightWasSet);
            }
            finally
            {
                TempFile.DeleteIfExists(Path);
            }
        }

        /// <summary>
        /// Saves a current project, then replaces its haul element with the shape Designer main wrote.
        /// </summary>
        /// <param name="ProjectPath">Project file to rewrite.</param>
        /// <param name="EnableMinimumWork">Old minimum-work switch.</param>
        /// <param name="StoredLengthFt">Old length stored beside that switch.</param>
        /// <param name="LineupMode">Old lineup name, Join1m or Current.</param>
        private static void WriteLegacyProject
            (
            string ProjectPath,
            bool EnableMinimumWork,
            double StoredLengthFt,
            string LineupMode
            )
        {
            ProjectDocument Project = ImportHandoffProjectFactory.CreateDesignAgdProject();
            AgDesignSerializer.Save(Project, ProjectPath);

            XDocument Document = XDocument.Parse(AgProjectArchive.Read(ProjectPath));
            XNamespace Ns = ProjectDocument.SCHEMA_NAMESPACE;
            XElement Haul = Document.Descendants(Ns + "Haul").Single();
            // intent: this is the element a file from Designer main still contains, including names the library dropped
            Haul.ReplaceWith(new XElement(
                Ns + "Haul",
                new XAttribute("enableMinimumWorkLength", EnableMinimumWork ? "true" : "false"),
                new XAttribute("minimumWorkLengthFt", StoredLengthFt.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                new XAttribute("lineupMode", LineupMode),
                new XAttribute("zones", "4"),
                new XAttribute("turnThresholdDeg", "15"),
                new XAttribute("pixelsPerCell", "40"),
                new XAttribute("flowArrowStrideCells", "4"),
                new XAttribute("randomSeed", "7"),
                new XElement(
                    Ns + "Guidance",
                    new XAttribute("allowLeaveField", "true"),
                    new XAttribute("arcSpeedMph", "6.5"),
                    new XAttribute("gradeLaneSpeedMph", "6.5"),
                    new XAttribute("shortJointRadii", "9"),
                    new XAttribute("steerHeadingDeg", "22")),
                new XElement(
                    Ns + "Optimization",
                    new XAttribute("minTripLoadPct", OLD_PACKING_FLOOR.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    new XAttribute("enableRouteConsolidation", "false"),
                    new XAttribute("enableCycleChainOptimization", "true"),
                    new XAttribute("clusterModeAverageWindow", "7"),
                    new XAttribute("pairRefinementRounds", "3")),
                new XElement(
                    Ns + "Ponding",
                    new XAttribute("whiteBoxToolsPath", @"C:\nope"),
                    new XAttribute("whiteBoxToolsWorkDirectory", @"C:\work"))));
            AgProjectArchive.Write(ProjectPath, Document.ToString());
        }

        /// <summary>
        /// User-settings JSON that still uses the names Designer main wrote.
        /// </summary>
        /// <param name="EnableMinimumWork">Old minimum-work switch.</param>
        /// <param name="LineupMode">Old lineup name.</param>
        /// <param name="LengthFt">Old stored length.</param>
        /// <returns>A document the user-settings store can load.</returns>
        private static string LegacyUserSettingsJson
            (
            bool EnableMinimumWork,
            string LineupMode,
            double LengthFt = STORED_LENGTH_FT
            )
        {
            string Enabled = EnableMinimumWork ? "true" : "false";
            string Length = LengthFt.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return
                "{\n" +
                "  \"schemaVersion\": 2,\n" +
                "  \"haul\": {\n" +
                "    \"enableMinimumWorkLength\": " + Enabled + ",\n" +
                "    \"minimumWorkLengthFt\": " + Length + ",\n" +
                "    \"lineupMode\": \"" + LineupMode + "\",\n" +
                "    \"guidance\": { \"allowLeaveField\": true, \"arcSpeedMph\": 6.5, \"steerHeadingDeg\": 22 },\n" +
                "    \"optimization\": {\n" +
                "      \"minTripLoadPct\": " + OLD_PACKING_FLOOR.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\n" +
                "      \"enableRouteConsolidation\": false,\n" +
                "      \"clusterModeAverageWindow\": 7\n" +
                "    }\n" +
                "  }\n" +
                "}\n";
        }
    }
}
