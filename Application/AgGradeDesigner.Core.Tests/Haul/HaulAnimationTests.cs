using System.Buffers.Binary;
using System.Text;

using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Haul.Animation;

using SkiaSharp;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Checks the haul animation's ground, frames, labels and video files (HAUL-SPEC §7.4.46–§7.4.53).
    /// </summary>
    public sealed class HaulAnimationTests
    {
        private const double SAME_HEIGHT_M = 0.0001;
        private const int SIZE = 20;
        private const int FRAME_WIDTH = 320;
        private const int FRAME_HEIGHT = 180;

        /// <summary>
        /// The ground matches the haul map's at any step, also after going back.
        /// </summary>
        [Fact]
        public void Ground_MatchesTheHaulMap
            (
            )
        {
            HaulData Data = MakePlan();
            HaulAnimationGround Ground = new HaulAnimationGround(Data);
            foreach (int Step in new[] { 0, 2, 3, 1, 0 })
            {
                float[] Heights = Ground.HeightsAt(Step);
                HaulGrid Expected = HaulGridLeveling.BuildAfterPasses(Data.Grid, Data.PassesShownAtStep(Step));
                for (int Cell = 0; Cell < Heights.Length; Cell++)
                {
                    if (Expected.Valid[Cell / SIZE, Cell % SIZE])
                        Assert.Equal(Expected.Existing[Cell / SIZE, Cell % SIZE], Heights[Cell], SAME_HEIGHT_M);
                }
            }
        }

        /// <summary>
        /// A cell without survey points is filled from its neighbors, but an ignored area stays open.
        /// </summary>
        [Fact]
        public void Gaps_AreFilledUnlessIgnored
            (
            )
        {
            HaulData Data = MakePlan();
            int Gap = (5 * SIZE) + 5;
            Assert.True(new HaulAnimationGround(Data).Shown[Gap]);

            (double X, double Y)[] Ring = { (9.0, 9.0), (13.0, 9.0), (13.0, 13.0), (9.0, 13.0) };
            Data.SetIgnored(new ExclusionRings(new[] { Ring }));
            Assert.False(new HaulAnimationGround(Data).Shown[Gap]);
        }

        /// <summary>
        /// The animation starts at the first haul with no time gone by, and ends at the last with all of it.
        /// </summary>
        [Fact]
        public void Timeline_RunsFromFirstToLastHaul
            (
            )
        {
            HaulAnimationTimeline Timeline = new HaulAnimationTimeline(MakePlan());
            Assert.Equal(0, Timeline.StepAt(0.0));
            Assert.Equal(3, Timeline.StepAt(1.0));
            Assert.Equal("Haul 1/4", Timeline.HaulLabel(0));
            Assert.Equal("Time 0.00 h", Timeline.TimeLabel(0));
            Assert.Equal("Time 1.00 h", Timeline.TimeLabel(1));
            Assert.Equal("Time 4.00 h", Timeline.TimeLabel(3));
            Assert.Equal(300, HaulAnimationTimeline.FrameCount(10.0));
        }

        /// <summary>
        /// The background color, transparency, light and camera all reach the frame.
        /// </summary>
        [Fact]
        public void Settings_ChangeTheFrame
            (
            )
        {
            HaulAnimationSettings Plain = new HaulAnimationSettings { ShowHaulNumber = false, ShowTime = false, BackgroundColor = SKColors.Navy };
            using SKBitmap Usual = Draw(Plain, 0.0);
            Assert.Equal(SKColors.Navy, Usual.GetPixel(0, 0));
            Assert.Equal(byte.MaxValue, Usual.GetPixel(FRAME_WIDTH / 2, FRAME_HEIGHT / 2).Alpha);

            using SKBitmap Clear = Draw(Plain with { IsTransparent = true }, 0.0);
            Assert.Equal(0, Clear.GetPixel(0, 0).Alpha);
            Assert.Equal(byte.MaxValue, Clear.GetPixel(FRAME_WIDTH / 2, FRAME_HEIGHT / 2).Alpha);

            foreach (HaulAnimationSettings Changed in new[]
            {
                Plain with { IsThreeD = false },
                Plain with { CameraDirectionDeg = 90.0 },
                Plain with { CameraHeightDeg = 10.0 },
                Plain with { LightDirectionDeg = 100.0 },
                Plain with { LightHeightDeg = 10.0 },
                Plain with { LightIntensity = 0.5 },
                Plain with { LightColor = SKColors.Red },
                Plain with { HeightExaggeration = 3.0 },
                Plain with { ShowHaulNumber = true },
                Plain with { ShowTime = true }
            })
            {
                using SKBitmap Frame = Draw(Changed, 0.0);
                Assert.False(Usual.Bytes.AsSpan().SequenceEqual(Frame.Bytes), Changed.ToString());
            }

            using SKBitmap TurnedStart = Draw(Plain with { IsRotating = true }, 0.0);
            using SKBitmap TurnedLater = Draw(Plain with { IsRotating = true }, 2.0);
            Assert.False(TurnedStart.Bytes.AsSpan().SequenceEqual(TurnedLater.Bytes));
        }

        /// <summary>
        /// A transparent animation is only offered as .mov, whatever extension is typed.
        /// </summary>
        [Fact]
        public void Transparent_IsOnlySavedAsMov
            (
            )
        {
            HaulAnimationSettings Clear = new HaulAnimationSettings { IsTransparent = true };
            Assert.Equal(new[] { ".mov" }, HaulAnimationExporter.ExtensionsFor(Clear));
            Assert.Equal("a.mov", HaulAnimationExporter.ResolvePath("a.mp4", Clear));
            Assert.Equal("a v1.2.mov", HaulAnimationExporter.ResolvePath("a v1.2", Clear));
            Assert.Equal("a.mov", HaulAnimationExporter.ResolvePath("a.mov", new HaulAnimationSettings()));
        }

        /// <summary>
        /// Generates a short animation and saves it in both formats. The .mov must point at its PNG frames.
        /// </summary>
        [Fact]
        public void GeneratedAnimation_IsSaved
            (
            )
        {
            string Folder = Directory.CreateTempSubdirectory("AgGradeAnimationTest").FullName;
            try
            {
                using HaulAnimationClip Clip = HaulAnimationGenerator.Generate(MakePlan(), new HaulAnimationSettings { LengthSeconds = 1.0 }, null, CancellationToken.None);
                Assert.Equal(HaulAnimationTimeline.FRAMES_PER_SECOND, Clip.FrameCount);

                string MovPath = Path.Combine(Folder, "a.mov");
                HaulAnimationExporter.Save(Clip, MovPath, null, CancellationToken.None);
                byte[] Mov = File.ReadAllBytes(MovPath);
                int Table = Mov.AsSpan().LastIndexOf(Encoding.ASCII.GetBytes("co64"));
                int LastEntry = Table + 12 + ((Clip.FrameCount - 1) * sizeof(long));
                int LastFrame = (int)BinaryPrimitives.ReadInt64BigEndian(Mov.AsSpan(LastEntry));
                byte[] Png = Clip.ReadPng(Clip.FrameCount - 1);
                Assert.True(Mov.AsSpan(LastFrame, Png.Length).SequenceEqual(Png));

                if (OperatingSystem.IsWindows())
                {
                    string Mp4Path = Path.Combine(Folder, "a.mp4");
                    HaulAnimationExporter.Save(Clip, Mp4Path, null, CancellationToken.None);
                    Assert.Equal("ftyp", Encoding.ASCII.GetString(File.ReadAllBytes(Mp4Path), 4, 4));
                }

                Assert.Empty(Directory.GetFiles(Folder, "*.part.*"));
            }
            finally
            {
                Directory.Delete(Folder, recursive: true);
            }
        }

        /// <summary>
        /// Stopping an export leaves an older file as it was.
        /// </summary>
        [Fact]
        public void CancelledExport_KeepsTheOldFile
            (
            )
        {
            string Folder = Directory.CreateTempSubdirectory("AgGradeAnimationTest").FullName;
            try
            {
                string MovPath = Path.Combine(Folder, "a.mov");
                File.WriteAllText(MovPath, "old");
                using HaulAnimationClip Clip = new HaulAnimationClip(new HaulAnimationSettings(), FRAME_WIDTH, FRAME_HEIGHT);
                Clip.Append(new byte[] { 1 });
                Assert.Throws<OperationCanceledException>(() => HaulAnimationExporter.Save(Clip, MovPath, null, new CancellationToken(canceled: true)));
                Assert.Equal("old", File.ReadAllText(MovPath));
                Assert.Single(Directory.GetFiles(Folder));
            }
            finally
            {
                Directory.Delete(Folder, recursive: true);
            }
        }

        /// <summary>
        /// Draws the first step.
        /// </summary>
        /// <param name="Settings">Animation settings.</param>
        /// <param name="Seconds">Time since the start.</param>
        /// <returns>The frame.</returns>
        private static SKBitmap Draw
            (
            HaulAnimationSettings Settings,
            double Seconds
            )
        {
            HaulData Data = MakePlan();
            HaulAnimationGround Ground = new HaulAnimationGround(Data);
            return new HaulAnimationRenderer(Ground, new HaulAnimationTimeline(Data))
                .Render(Settings, Ground.HeightsAt(0), 0, Seconds, FRAME_WIDTH, FRAME_HEIGHT);
        }

        /// <summary>
        /// Makes a plan of four one-hour hauls on uneven ground, with one cell that has no survey points.
        /// </summary>
        /// <returns>Haul plan.</returns>
        private static HaulData MakePlan
            (
            )
        {
            double[,] Existing = new double[SIZE, SIZE];
            double[,] Target = new double[SIZE, SIZE];
            bool[,] Valid = new bool[SIZE, SIZE];
            for (int Row = 0; Row < SIZE; Row++)
            {
                for (int Col = 0; Col < SIZE; Col++)
                {
                    Existing[Row, Col] = 100.0 + (0.4 * Math.Sin(Col * 0.5)) + (0.03 * Row);
                    Target[Row, Col] = 100.0;
                    Valid[Row, Col] = (Row != 5) || (Col != 5);
                }
            }

            HaulData Data = new HaulData();
            Data.Payload.Grid = new HaulGrid(2.0, SIZE, SIZE, 0.0, 0.0, 15, true, Existing, Target, Valid);
            for (int Haul = 0; Haul < 4; Haul++)
            {
                Data.Payload.OrderedPasses.Add(new HaulPassDto { Cells = new[] { Haul, 150 + Haul }, ChangeM = new[] { -0.1f, 0.1f } });
                Data.Payload.CutFillPairs.Add(new HaulCutFillPairDto { RouteTimeSeconds = 3600.0 });
            }

            return Data;
        }
    }
}
