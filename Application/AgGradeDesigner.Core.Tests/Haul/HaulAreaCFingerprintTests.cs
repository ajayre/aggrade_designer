using System.Diagnostics;
using System.Text.Json;

using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Tests.TestFixtures;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Checks Area C planned through <see cref="HaulOptionsBuilder"/> matches the library ProfileReport fingerprints.
    /// The AGD is the original Shop Test Area C file. Profile fields stay unset so the profile fills them.
    /// </summary>
    public sealed class HaulAreaCFingerprintTests
    {
        /// <summary>Area C Finish fingerprint from ProfileReport at the profiles library.</summary>
        private const string FINISH_FINGERPRINT =
            "31992f7ccfb17e6dc27c5c727b2a229bfe2e847d58a1074eb5d12829fe2d7605";

        /// <summary>Area C Intermediate fingerprint from ProfileReport at the profiles library.</summary>
        private const string INTERMEDIATE_FINGERPRINT =
            "6ef939fe3168af34fd3f64aa07ba24b96455b878a2ce5772a2bde19c14a9fb06";

        /// <summary>Maximum depth in <c>settings/area-c.json</c>, millimetres.</summary>
        private const double AREA_C_MAX_DEPTH_MM = 60.999878;

        /// <summary>Finish tolerance in <c>settings/area-c.json</c>, millimetres.</summary>
        private const double AREA_C_TOLERANCE_MM = 9.99998;

        /// <summary>Full-load fuel rate in <c>settings/area-c.json</c>, gallons per hour.</summary>
        private const double AREA_C_FUEL_GAL_PER_HOUR = 12.5;

        /// <summary>Drawbar horsepower in <c>settings/area-c.json</c>.</summary>
        private const double AREA_C_DRAWBAR_HP = 176.35;

        /// <summary>Diesel price in <c>settings/area-c.json</c>, dollars per gallon.</summary>
        private const double AREA_C_PRICE_PER_GALLON = 4.82;

        /// <summary>Cut to fill ratio the library uses when the settings file does not name one.</summary>
        private const double AREA_C_CUT_FILL_RATIO = 1.2;

        /// <summary>Settings file ProfileReport applies for Area C.</summary>
        private const string AREA_C_SETTINGS =
            @"C:\Users\andy\source\haul-profiles\settings\area-c.json";

        /// <summary>ProfileReport project. Built only when the Designer fingerprint does not match.</summary>
        private const string PROFILE_REPORT_PROJECT =
            @"C:\Users\andy\source\haul-profiles\DotNET\ProfileReport\ProfileReport.csproj";

        /// <summary>
        /// Verifies Area C Finish matches the recorded ProfileReport fingerprint.
        /// </summary>
        [Fact]
        public void AreaC_Finish_MatchesProfileReport
            (
            )
        {
            AssertFingerprint(HaulBuilder.PlanProfile.Finish, FINISH_FINGERPRINT);
        }

        /// <summary>
        /// Verifies Area C Intermediate matches the recorded ProfileReport fingerprint.
        /// </summary>
        [Fact]
        public void AreaC_Intermediate_MatchesProfileReport
            (
            )
        {
            AssertFingerprint(HaulBuilder.PlanProfile.Intermediate, INTERMEDIATE_FINGERPRINT);
        }

        /// <summary>
        /// Plans Area C and compares the fingerprint. A mismatch also runs ProfileReport on the same AGD.
        /// </summary>
        /// <param name="Profile">Finish or Intermediate.</param>
        /// <param name="Expected">Fingerprint ProfileReport recorded for that profile.</param>
        private static void AssertFingerprint
            (
            HaulBuilder.PlanProfile Profile,
            string Expected
            )
        {
            string AgdPath = Path.Combine(TestDataPaths.TestDataDirectory, "Shop Test Area C.agd");
            Assert.True(File.Exists(AgdPath), "Shop Test Area C.agd was not found beside the test data.");

            HaulSettings Settings = new HaulSettings
            {
                PlanProfile = Profile,
                MaxDepthMm = AREA_C_MAX_DEPTH_MM,
                ToleranceMm = AREA_C_TOLERANCE_MM,
                AllowLeaveField = true,
                MaxFuelGalPerHour = AREA_C_FUEL_GAL_PER_HOUR,
                MaxDrawbarHp = AREA_C_DRAWBAR_HP,
                PricePerGallon = AREA_C_PRICE_PER_GALLON
            };
            ProjectDocument Project = new ProjectDocument
            {
                DesignParameters = new DesignParameters
                {
                    CutFillRatio = AREA_C_CUT_FILL_RATIO
                }
            };

            HaulBuilder.HaulBuilderOptions Options = HaulOptionsBuilder.Build(Project, Settings, AgdPath);
            HaulBuilder.HaulBuilderResult Result = new HaulBuilder.HaulBuilderEngine().Run(Options);
            string Actual = Result.PlanFingerprint ?? string.Empty;
            Remember(Profile, Actual);

            if (string.Equals(Actual, Expected, StringComparison.Ordinal))
                return;

            // intent: a cell-count difference shows up as ProfileReport disagreeing on this same file
            string Reported = ProfileReportFingerprint(AgdPath, Profile);
            Assert.Fail(
                "Area C " + Profile
                + " fingerprint " + Actual
                + " did not match " + Expected
                + ". ProfileReport on the same AGD returned " + Reported + ".");
        }

        /// <summary>
        /// Writes the Designer fingerprint where the task report can quote it.
        /// </summary>
        /// <param name="Profile">Profile that was planned.</param>
        /// <param name="Fingerprint">Fingerprint the engine returned.</param>
        private static void Remember
            (
            HaulBuilder.PlanProfile Profile,
            string Fingerprint
            )
        {
            string Dir = @"C:\Users\andy\source\haul-profiles\output\profiles\T14";
            Directory.CreateDirectory(Dir);
            string Path = System.IO.Path.Combine(Dir, "area-c-" + Profile.ToString().ToLowerInvariant() + "-fingerprint.txt");
            File.WriteAllText(Path, Fingerprint + Environment.NewLine);
        }

        /// <summary>
        /// Runs ProfileReport on the same AGD and settings file and reads its fingerprint.
        /// </summary>
        /// <param name="AgdPath">AGD the Designer run used.</param>
        /// <param name="Profile">Finish or Intermediate.</param>
        /// <returns>The fingerprint from summary.json, or the process output when that file is missing.</returns>
        private static string ProfileReportFingerprint
            (
            string AgdPath,
            HaulBuilder.PlanProfile Profile
            )
        {
            string OutDir = Path.Combine(
                @"C:\Users\andy\source\haul-profiles\output\profiles\T14",
                "profile-report-area-c-" + Profile.ToString().ToLowerInvariant());
            Directory.CreateDirectory(OutDir);
            string Arguments =
                "run --project \"" + PROFILE_REPORT_PROJECT + "\" -c Release -- run"
                + " --name area-c --agd \"" + AgdPath + "\""
                + " --out \"" + OutDir + "\""
                + " --settings \"" + AREA_C_SETTINGS + "\""
                + " --plan-profile " + Profile;

            ProcessStartInfo Start = new ProcessStartInfo("dotnet", Arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using Process Process = Process.Start(Start)
                ?? throw new InvalidOperationException("ProfileReport did not start.");
            string Output = Process.StandardOutput.ReadToEnd();
            string Error = Process.StandardError.ReadToEnd();
            Process.WaitForExit();

            string SummaryPath = Path.Combine(OutDir, "summary.json");
            if (!File.Exists(SummaryPath))
                return "exit " + Process.ExitCode + " " + Output + " " + Error;

            using JsonDocument Document = JsonDocument.Parse(File.ReadAllText(SummaryPath));
            if (Document.RootElement.TryGetProperty("fingerprint", out JsonElement Fingerprint))
                return Fingerprint.GetString() ?? string.Empty;

            return "exit " + Process.ExitCode + " summary had no fingerprint";
        }
    }
}
