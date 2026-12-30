using System.Buffers.Binary;
using System.Net;
using System.Text;

using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Haul.Animation;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Units;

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
        private const double MAP_EAST = 700000.0;
        private const double MAP_NORTH = 4035000.0;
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
            Assert.Equal(0, Timeline.StepAt(0.0, OmitLandplane: false));
            Assert.Equal(3, Timeline.StepAt(1.0, OmitLandplane: false));
            Assert.Equal("Haul 1/4", Timeline.HaulLabel(0));
            Assert.Equal("Time 0.00 h", Timeline.TimeLabel(0));
            Assert.Equal("Time 1.00 h", Timeline.TimeLabel(1));
            Assert.Equal("Time 4.00 h", Timeline.TimeLabel(3));
            Assert.Equal("Cut 0 CY", Timeline.CutLabel(0));
            Assert.Equal("Cut 500 CY", Timeline.CutLabel(1));
            Assert.Equal("Cut 2,000 CY", Timeline.CutLabel(3));
            Assert.Equal("Cut 1,529 m³", new HaulAnimationTimeline(MakePlan(), DisplayUnitSystem.Metric).CutLabel(3));
            Assert.Equal(300, HaulAnimationTimeline.FrameCount(10.0));
        }

        /// <summary>
        /// Without the landplane passes the animation ends at the last haul, with all the hauls done.
        /// </summary>
        [Fact]
        public void Landplane_CanBeLeftOut
            (
            )
        {
            HaulData Data = MakePlan();
            Assert.False(new HaulAnimationTimeline(Data).HasLandplane);

            LandplanePass Pass = new LandplanePass { Direction = "E", Change = new HaulPassDto { Cells = new[] { 50 }, ChangeM = new[] { 0.2f } }, CloseShare = 1.0 };
            Data.Landplane = new LandplaneResult { LengthFt = 60.0, WidthFt = 10.0, Passes = new[] { Pass, Pass }, CloseShareBefore = 0.5, FillFirst = Array.Empty<FillSpot>() };
            HaulAnimationTimeline Timeline = new HaulAnimationTimeline(Data);
            Assert.True(Timeline.HasLandplane);
            Assert.Equal("Plane 2/2", Timeline.HaulLabel(Timeline.StepAt(1.0, OmitLandplane: false)));

            int Last = Timeline.StepAt(1.0, OmitLandplane: true);
            Assert.Equal("Haul 4/4", Timeline.HaulLabel(Last));
            Assert.Equal("Cut 2,000 CY", Timeline.CutLabel(Last));
            HaulAnimationGround Ground = new HaulAnimationGround(Data);
            Assert.Equal(Data.Grid.Existing[2, 10], Ground.HeightsAt(Last)[50], 0.0001);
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
                Plain with { UseAtlasColors = true },
                Plain with { UseAtlasColors = true, IsThreeD = false },
                Plain with { CameraDirectionDeg = 90.0 },
                Plain with { CameraHeightDeg = 10.0 },
                Plain with { LightDirectionDeg = 100.0 },
                Plain with { LightHeightDeg = 10.0 },
                Plain with { LightIntensity = 0.5 },
                Plain with { LightColor = SKColors.Red },
                Plain with { HeightExaggeration = 3.0 },
                Plain with { ShowHaulNumber = true },
                Plain with { ShowTime = true },
                Plain with { ShowCut = true },
                Plain with { ShowNorthArrow = true }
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
        /// In 3D the brown block ends at the lowest point, and the block depth setting adds ground below that.
        /// </summary>
        [Fact]
        public void SolidGround_ReachesTheLowestPoint
            (
            )
        {
            HaulAnimationSettings Plain = new HaulAnimationSettings { ShowHaulNumber = false, ShowTime = false, CameraHeightDeg = 20.0 };

            // Flat ground at true scale with 4% added: brown all along the front, 4% of the field size high.
            using SKBitmap Flat = Draw(Plain with { HeightExaggeration = 0.0, BlockDepth = 0.04 }, 0.0, 0.01);
            int[] FlatBrown = BrownHeights(Flat);
            int FieldWidth = FlatBrown.Count(Height => Height > 0);
            double Expected = FieldWidth * 0.04 * Math.Cos(double.DegreesToRadians(20.0));
            Assert.InRange(FlatBrown[FRAME_WIDTH / 2], Expected - 3.0, Expected + 2.0);

            // The front edge goes up and down, so the brown is high in places and gone at the low ones.
            using SKBitmap Hilly = Draw(Plain, 0.0);
            int[] HillyBrown = BrownHeights(Hilly);
            Assert.True(HillyBrown.Max() > 2.0 * Expected);
            Assert.Contains(HillyBrown.Skip((FRAME_WIDTH - FieldWidth) / 2 + 10).Take(FieldWidth - 20), Height => Height <= 1);

            // Nothing added: a flat field has no block, because there is no minimum.
            using SKBitmap Bare = Draw(Plain with { HeightExaggeration = 0.0 }, 0.0, 0.01);
            Assert.InRange(BrownHeights(Bare).Max(), 0, 2);

            using SKBitmap Plan = Draw(Plain with { IsThreeD = false, BlockDepth = 0.04 }, 0.0);
            Assert.Equal(0, BrownHeights(Plan).Max());
        }

        /// <summary>
        /// Counts the pixels of solid ground in each column. Its colors are shades of one brown.
        /// </summary>
        /// <param name="Frame">Frame to look at.</param>
        /// <returns>Brown pixels in each column.</returns>
        private static int[] BrownHeights
            (
            SKBitmap Frame
            )
        {
            return Enumerable.Range(0, Frame.Width)
                .Select(X => Enumerable.Range(0, Frame.Height)
                    .Select(Y => Frame.GetPixel(X, Y))
                    .Count(Color => (Color.Blue > 10) && (Color.Blue < 80) &&
                        (Math.Abs((Color.Green / (double)Color.Red) - (90.0 / 134.0)) < 0.03) &&
                        (Math.Abs((Color.Blue / (double)Color.Red) - (52.0 / 134.0)) < 0.03)))
                .ToArray();
        }

        /// <summary>
        /// Atlas colors run from green over yellow to red-brown, and stay at the ends outside the range.
        /// </summary>
        [Fact]
        public void AtlasColors_RunFromGreenToRedBrown
            (
            )
        {
            Assert.Equal(new SKColor(14, 97, 1), AtlasColorRamp.ColorAt(0f));
            Assert.Equal(new SKColor(137, 19, 0), AtlasColorRamp.ColorAt(1f));
            Assert.Equal(AtlasColorRamp.ColorAt(0f), AtlasColorRamp.ColorAt(-1f));
            Assert.Equal(AtlasColorRamp.ColorAt(1f), AtlasColorRamp.ColorAt(2f));
            SKColor Middle = AtlasColorRamp.ColorAt(0.5f);
            Assert.True((Middle.Red > 240) && (Middle.Green > 240) && (Middle.Blue < 80), Middle.ToString());
        }

        /// <summary>
        /// One very low cell does not count as low ground, so it does not use up the green of the atlas colors.
        /// </summary>
        [Fact]
        public void LowGround_LeavesOutExtremeSpots
            (
            )
        {
            HaulAnimationGround Usual = new HaulAnimationGround(MakePlan());
            HaulData Data = MakePlan();
            Data.Payload.Grid!.Existing[10, 10] = 90.0;
            HaulAnimationGround WithPit = new HaulAnimationGround(Data);
            Assert.Equal(90.0, WithPit.MinHeightM, 3);
            Assert.Equal(Usual.LowGroundM, WithPit.LowGroundM, 0.05);
            Assert.Equal(Usual.HighGroundM, WithPit.HighGroundM, 0.05);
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
                using HaulAnimationClip Clip = HaulAnimationGenerator.Generate(MakePlan(), new HaulAnimationSettings { LengthSeconds = 1.0 }, DisplayUnitSystem.Imperial, null, null, null, CancellationToken.None);
                // One second of hauls, then the last frame for three seconds.
                Assert.Equal(4 * HaulAnimationTimeline.FRAMES_PER_SECOND, Clip.FrameCount);
                Assert.Equal(Clip.ReadPng(HaulAnimationTimeline.FRAMES_PER_SECOND - 1), Clip.ReadPng(Clip.FrameCount - 1));
                Assert.NotEqual(Clip.ReadPng(0), Clip.ReadPng(Clip.FrameCount - 1));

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
        /// The logo is in the top right corner with a white outline, so a green one can be seen on green land.
        /// </summary>
        [Fact]
        public void Logo_StandsOutOnAnyBackground
            (
            )
        {
            SKColor LogoColor = new SKColor(55, 130, 45);
            using SKBitmap Picture = new SKBitmap(200, 100);
            Picture.Erase(LogoColor);
            using SKImage Image = SKImage.FromBitmap(Picture);
            using SKData Png = Image.Encode(SKEncodedImageFormat.Png, 100);
            HaulData Data = MakePlan();
            HaulAnimationGround Ground = new HaulAnimationGround(Data);
            HaulAnimationRenderer Renderer = new HaulAnimationRenderer(Ground, new HaulAnimationTimeline(Data)) { Logo = new HaulAnimationLogo(Png.ToArray()) };

            // Counts the pixels in the top right corner that match a color. The frame is large enough for a whole pixel of outline.
            const int WIDTH = 1280;
            const int HEIGHT = 720;
            const int CORNER = 150;
            int Count(SKColor Background, bool ShowLogo, Func<SKColor, bool> Matches)
            {
                HaulAnimationSettings Settings = new HaulAnimationSettings { IsThreeD = false, ShowLogo = ShowLogo, BackgroundColor = Background };
                using SKBitmap Frame = Renderer.Render(Settings, Ground.HeightsAt(0), 0, 0.0, WIDTH, HEIGHT);
                return Enumerable.Range(WIDTH - CORNER, CORNER).SelectMany(X => Enumerable.Range(0, CORNER).Select(Y => Frame.GetPixel(X, Y))).Count(Matches);
            }

            static bool IsWhite(SKColor Color) => (Color.Red > 220) && (Color.Green > 220) && (Color.Blue > 220);
            Assert.True(Count(SKColors.White, true, Color => !IsWhite(Color)) > 5000);
            Assert.Equal(0, Count(SKColors.White, false, Color => !IsWhite(Color)));
            Assert.True(Count(LogoColor, true, IsWhite) > 200);
            Assert.Equal(0, Count(LogoColor, false, IsWhite));
        }

        /// <summary>
        /// The satellite imagery is centered on the field with north up, turns with the camera, and is only shown when asked for.
        /// </summary>
        [Fact]
        public async Task SatelliteImagery_IsPlacedAroundTheField
            (
            )
        {
            HaulData Data = MakePlanOnTheMap();
            HaulAnimationGround Ground = new HaulAnimationGround(Data);
            UTM.ToLatLon(15, true, MAP_EAST + SIZE, MAP_NORTH + SIZE, out double Lat, out double Lon);
            SatelliteTileService Tiles = new SatelliteTileService(new HttpClient(new QuarterTiles(Lat, Lon)));
            using HaulAnimationImagery Imagery = await HaulAnimationImagery.LoadAsync(Data, Tiles, CancellationToken.None);
            HaulAnimationRenderer Renderer = new HaulAnimationRenderer(Ground, new HaulAnimationTimeline(Data)) { Imagery = Imagery };

            SKColor[] Corners(HaulAnimationSettings Settings)
            {
                using SKBitmap Frame = Renderer.Render(Settings, Ground.HeightsAt(0), 0, 0.0, FRAME_WIDTH, FRAME_HEIGHT);
                return new[] { Frame.GetPixel(10, 10), Frame.GetPixel(FRAME_WIDTH - 10, 10), Frame.GetPixel(10, FRAME_HEIGHT - 10), Frame.GetPixel(FRAME_WIDTH - 10, FRAME_HEIGHT - 10) };
            }

            // Northwest red, northeast lime, southwest blue, southeast yellow.
            HaulAnimationSettings Plan = new HaulAnimationSettings { IsThreeD = false, ShowSatellite = true, ShowHaulNumber = false, ShowTime = false };
            Assert.Equal(new[] { SKColors.Red, SKColors.Lime, SKColors.Blue }, Corners(Plan).Take(3));
            Assert.All(Corners(Plan with { ShowSatellite = false }), Color => Assert.Equal(SKColors.White, Color));

            // From the north, south is at the top and west is on the right.
            HaulAnimationSettings FromNorth = Plan with { IsThreeD = true, CameraDirectionDeg = 0.0, CameraHeightDeg = 60.0 };
            SKColor[] Turned = Corners(FromNorth);
            Assert.True((Turned[0].Red > 200) && (Turned[0].Green > 200) && (Turned[0].Blue < 50), Turned[0].ToString());
            Assert.True((Turned[1].Blue > 200) && (Turned[1].Red < 50), Turned[1].ToString());
            Assert.True((Turned[2].Green > 200) && (Turned[2].Red < 50), Turned[2].ToString());
        }

        /// <summary>
        /// A failed download is reported, because a video without its imagery is not what was asked for.
        /// </summary>
        [Fact]
        public async Task SatelliteImagery_ReportsAFailedDownload
            (
            )
        {
            SatelliteTileService Tiles = new SatelliteTileService(new HttpClient(new QuarterTiles(null, null)));
            await Assert.ThrowsAsync<IOException>(() => HaulAnimationImagery.LoadAsync(MakePlanOnTheMap(), Tiles, CancellationToken.None));
        }

        /// <summary>
        /// Every setting comes back from the project file, and a project without an animation gets none.
        /// </summary>
        [Fact]
        public void Settings_AreSavedInTheProject
            (
            )
        {
            HaulAnimationSettings Changed = new HaulAnimationSettings
            {
                IsThreeD = false,
                UseAtlasColors = true,
                CameraDirectionDeg = 10.0,
                CameraHeightDeg = 20.0,
                IsRotating = true,
                RotationDegPerSecond = -30.0,
                LightDirectionDeg = 40.0,
                LightHeightDeg = 50.0,
                LightIntensity = 0.35,
                LightColor = new SKColor(1, 2, 3),
                HeightExaggeration = 0.7,
                BlockDepth = 0.055,
                IsTransparent = true,
                BackgroundColor = new SKColor(4, 5, 6),
                ShowSatellite = true,
                ShowHaulNumber = false,
                ShowTime = false,
                ShowCut = true,
                ShowNorthArrow = true,
                ShowLogo = true,
                OmitLandplane = true,
                LengthSeconds = 12.5,
                HoldFinalFrame = false
            };

            // A setting added later must be changed here too, or this test would not notice that it is not saved.
            HaulAnimationSettings Defaults = new HaulAnimationSettings();
            foreach (System.Reflection.PropertyInfo Setting in typeof(HaulAnimationSettings).GetProperties())
                Assert.False(Equals(Setting.GetValue(Defaults), Setting.GetValue(Changed)), Setting.Name);

            string ProjectPath = Path.Combine(Path.GetTempPath(), $"AgGradeAnimationTest-{Guid.NewGuid():N}.agproject");
            try
            {
                ProjectDocument Project = new ProjectDocument();
                AgDesignSerializer.Save(Project, ProjectPath);
                Assert.Null(AgDesignSerializer.Load(ProjectPath).HaulAnimation);

                Project.HaulAnimation = Changed;
                AgDesignSerializer.Save(Project, ProjectPath);
                Assert.Equal(Changed, AgDesignSerializer.Load(ProjectPath).HaulAnimation);

                Project.ResetToEmpty();
                Assert.Null(Project.HaulAnimation);
            }
            finally
            {
                File.Delete(ProjectPath);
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
        /// <param name="Relief">How uneven the ground is, where 1 is usual.</param>
        /// <returns>The frame.</returns>
        private static SKBitmap Draw
            (
            HaulAnimationSettings Settings,
            double Seconds,
            double Relief = 1.0
            )
        {
            HaulData Data = MakePlan(Relief);
            HaulAnimationGround Ground = new HaulAnimationGround(Data);
            return new HaulAnimationRenderer(Ground, new HaulAnimationTimeline(Data))
                .Render(Settings, Ground.HeightsAt(0), 0, Seconds, FRAME_WIDTH, FRAME_HEIGHT);
        }

        /// <summary>
        /// Makes the usual plan at a real place in Arkansas.
        /// </summary>
        /// <returns>Haul plan.</returns>
        private static HaulData MakePlanOnTheMap
            (
            )
        {
            HaulData Data = MakePlan();
            HaulGrid Grid = Data.Payload.Grid!;
            Data.Payload.Grid = new HaulGrid(Grid.GridSizeM, SIZE, SIZE, MAP_EAST, MAP_NORTH, 15, true, Grid.Existing, Grid.Target, Grid.Valid);
            return Data;
        }

        /// <summary>
        /// Stands in for the tile server. It gives the land in each direction from a point its own color.
        /// </summary>
        private sealed class QuarterTiles : HttpMessageHandler
        {
            private readonly double? _Lat;
            private readonly double? _Lon;

            /// <summary>
            /// Sets the point between the four colors.
            /// </summary>
            /// <param name="Lat">Latitude, or null for a server that is down.</param>
            /// <param name="Lon">Longitude, or null for a server that is down.</param>
            public QuarterTiles
                (
                double? Lat,
                double? Lon
                )
            {
                _Lat = Lat;
                _Lon = Lon;
            }

            /// <inheritdoc/>
            protected override Task<HttpResponseMessage> SendAsync
                (
                HttpRequestMessage Request,
                CancellationToken Token
                )
            {
                if ((_Lat == null) || (_Lon == null))
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

                // The address ends in zoom, row, column.
                int[] Tile = Request.RequestUri!.Segments.TakeLast(3).Select(Part => int.Parse(Part.TrimEnd('/'))).ToArray();
                WebMercator.LatLonToWorldPixel(_Lon.Value, _Lat.Value, Tile[0], out double X, out double Y);
                float West = (float)Math.Clamp(X - (Tile[2] * 256.0), 0.0, 256.0);
                float North = (float)Math.Clamp(Y - (Tile[1] * 256.0), 0.0, 256.0);
                using SKBitmap Picture = new SKBitmap(256, 256);
                using (SKCanvas Canvas = new SKCanvas(Picture))
                {
                    foreach ((SKRect Area, SKColor Color) in new[]
                    {
                        (new SKRect(0f, 0f, West, North), SKColors.Red),
                        (new SKRect(West, 0f, 256f, North), SKColors.Lime),
                        (new SKRect(0f, North, West, 256f), SKColors.Blue),
                        (new SKRect(West, North, 256f, 256f), SKColors.Yellow)
                    })
                    {
                        using SKPaint Paint = new SKPaint { Color = Color };
                        Canvas.DrawRect(Area, Paint);
                    }
                }

                using SKImage Image = SKImage.FromBitmap(Picture);
                using SKData Png = Image.Encode(SKEncodedImageFormat.Png, 100);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Png.ToArray()) });
            }
        }

        /// <summary>
        /// Makes a plan of four one-hour hauls on uneven ground, with one cell that has no survey points.
        /// </summary>
        /// <param name="Relief">How uneven the ground is, where 1 is usual.</param>
        /// <returns>Haul plan.</returns>
        private static HaulData MakePlan
            (
            double Relief = 1.0
            )
        {
            double[,] Existing = new double[SIZE, SIZE];
            double[,] Target = new double[SIZE, SIZE];
            bool[,] Valid = new bool[SIZE, SIZE];
            for (int Row = 0; Row < SIZE; Row++)
            {
                for (int Col = 0; Col < SIZE; Col++)
                {
                    Existing[Row, Col] = 100.0 + (Relief * ((0.4 * Math.Sin(Col * 0.5)) + (0.03 * Row)));
                    Target[Row, Col] = 100.0;
                    Valid[Row, Col] = (Row != 5) || (Col != 5);
                }
            }

            HaulData Data = new HaulData();
            Data.Payload.Grid = new HaulGrid(2.0, SIZE, SIZE, 0.0, 0.0, 15, true, Existing, Target, Valid);
            for (int Haul = 0; Haul < 4; Haul++)
            {
                Data.Payload.OrderedPasses.Add(new HaulPassDto { Cells = new[] { Haul, 150 + Haul }, ChangeM = new[] { -0.1f, 0.1f } });
                Data.Payload.CutFillPairs.Add(new HaulCutFillPairDto { RouteTimeSeconds = 3600.0, LoadBcy = 500.0 });
            }

            return Data;
        }
    }
}
