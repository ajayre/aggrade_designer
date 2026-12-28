using AgGradeDesigner.Core.Export;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Tests.Import;
using AgGradeDesigner.Core.Tests.Integration;
using AgGradeDesigner.Rendering;
using AgGradeDesigner.ViewModels;

using SkiaSharp;

namespace AgGradeDesigner.Core.Tests.Rendering
{
    /// <summary>
    /// The Proposed toggle lays the finished field over the current ground in the haul 3D view, and nowhere else.
    /// </summary>
    [Trait("Category", "HaulRegression")]
    public sealed class ProposedOverlayTests
    {
        private const double CELL_M = 2.0;
        private const double GROUND_M = 100.0;
        private const double OFFSET_M = 0.3;

        /// <summary>
        /// The finished heights sit beside the current ground, which stays as it was.
        /// </summary>
        [Fact]
        public void HaulChannel_KeepsFinishedHeightsApartFromGround
            (
            )
        {
            (_, FieldSurfaceSampler Surface) = CreateHaulSurface();
            FieldSurfaceSampler Copy = new FieldSurfaceSampler();
            Copy.ReplaceFrom(CopyOf(Surface));

            foreach (FieldSurfaceSampler Sampler in new[] { Surface, Copy })
            {
                double[] Offsets = Inside(Sampler).Select(Index => Sampler.HaulTarget[Index] - Sampler.HaulLeveled[Index]).ToArray();
                Assert.All(Inside(Sampler), Index => Assert.InRange(Sampler.HaulLeveled[Index], GROUND_M - 0.001, GROUND_M + 0.001));
                Assert.Equal(-OFFSET_M, Offsets.Min(), 6);
                Assert.Equal(OFFSET_M, Offsets.Max(), 6);
            }

            Surface.ClearHaulLeveledChannel();
            Assert.Empty(Surface.HaulTarget);
        }

        /// <summary>
        /// The sheet covers ground that needs fill. Ground that needs a cut stays clear, but still has grid lines.
        /// </summary>
        [Fact]
        public void Overlay_SheetOnlyWhereGroundIsLow
            (
            )
        {
            (_, FieldSurfaceSampler Surface) = CreateHaulSurface();
            FieldCamera3D Camera = new FieldCamera3D(Surface, 0.0, 0.0, 500.0, 0.0, ReliefView: FieldContentView.Haul);

            Field3DGeometryBuilder.ProposedOverlay Overlay = Field3DGeometryBuilder.BuildProposedOverlay(Surface, Camera);

            // The west half needs fill and the east half needs a cut.
            Assert.NotEmpty(Overlay.MeshVertices);
            Assert.DoesNotContain(Overlay.MeshVertices, Vertex => Vertex.A > 0f && Vertex.ModelZ <= GROUND_M - Camera.MinElevation);
            Assert.Contains(Overlay.LineVertices, Vertex => Vertex.ModelZ > GROUND_M - Camera.MinElevation + 0.2);
            Assert.Contains(Overlay.LineVertices, Vertex => Vertex.ModelZ < GROUND_M - Camera.MinElevation - 0.2);
        }

        /// <summary>
        /// The overlay needs the toggle, the haul view, and a haul position pinned by the 3D view.
        /// </summary>
        [Fact]
        public void Overlay_OnlyInHaulThreeD
            (
            )
        {
            (_, FieldSurfaceSampler Surface) = CreateHaulSurface();
            DisplaySettings On = new DisplaySettings { DesignOverlay = true };

            Assert.True(Field3DGeometryBuilder.ShowsProposedOverlay(On, FieldContentView.Haul, Surface, 0));
            Assert.False(Field3DGeometryBuilder.ShowsProposedOverlay(new DisplaySettings(), FieldContentView.Haul, Surface, 0));
            Assert.False(Field3DGeometryBuilder.ShowsProposedOverlay(On, FieldContentView.Haul, Surface, -1));
            Assert.False(Field3DGeometryBuilder.ShowsProposedOverlay(On, FieldContentView.Existing, Surface, 0));
            Assert.False(Field3DGeometryBuilder.ShowsProposedOverlay(On, FieldContentView.CutFill, Surface, 0));
        }

        /// <summary>
        /// Turning the toggle on changes the picture, and turning it off brings the first picture back.
        /// </summary>
        /// <param name="WithoutVulkan">True to draw on the processor.</param>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Overlay_TurnsOnAndOff
            (
            bool WithoutVulkan
            )
        {
            (ProjectDocument Project, FieldSurfaceSampler Surface) = CreateHaulSurface();
            bool Previous = FieldRenderer.SuppressVulkanFor3D;
            FieldRenderer.SuppressVulkanFor3D = WithoutVulkan;
            try
            {
                byte[] Before = Draw(Project, Surface, Overlay: false);
                byte[] Shown = Draw(Project, Surface, Overlay: true);
                byte[] After = Draw(Project, Surface, Overlay: false);

                Assert.Equal(Before, After);
                int Changed = CountChanged(Before, Shown);
                Assert.True(Changed > Before.Length / 4 / 20, $"Only {Changed} pixels changed.");
            }
            finally
            {
                FieldRenderer.SuppressVulkanFor3D = Previous;
            }
        }

        /// <summary>
        /// Fading the ground out leaves the whole proposed surface, also where the ground is finished or needs a cut.
        /// </summary>
        /// <param name="WithoutVulkan">True to draw on the processor.</param>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Overlay_GroundHidden_ShowsWholeSurface
            (
            bool WithoutVulkan
            )
        {
            (ProjectDocument Project, FieldSurfaceSampler Surface) = CreateHaulSurface();
            bool Previous = FieldRenderer.SuppressVulkanFor3D;
            FieldRenderer.SuppressVulkanFor3D = WithoutVulkan;
            try
            {
                byte[] Ground = Draw(Project, Surface, Overlay: false);
                byte[] Empty = Draw(Project, Surface, Overlay: false, OpacityPercent: 0.0);
                byte[] Proposed = Draw(Project, Surface, Overlay: true, OpacityPercent: 0.0);

                Assert.InRange(CountChanged(Empty, Proposed) / (double)CountChanged(Empty, Ground), 0.95, 1.05);
            }
            finally
            {
                FieldRenderer.SuppressVulkanFor3D = Previous;
            }
        }

        /// <summary>
        /// Only the locked 2D view counts as a plan view. A tilted 3D view does not.
        /// </summary>
        [Theory]
        [InlineData(32.0, false)]
        [InlineData(60.0, false)]
        [InlineData(87.0, false)]
        [InlineData(89.0, true)]
        public void Camera_PitchInDegrees
            (
            double PitchDeg,
            bool PlanView
            )
        {
            (_, FieldSurfaceSampler Surface) = CreateHaulSurface();
            FieldCamera3D Camera = new FieldCamera3D(Surface, 0.0, PitchDeg, 500.0, 0.0);

            Assert.Equal(PitchDeg, Camera.PitchDeg, 6);
            Assert.Equal(PlanView, Camera.IsPlanView);
        }

        /// <summary>
        /// Counts the pixels that differ between two pictures.
        /// </summary>
        private static int CountChanged
            (
            byte[] First,
            byte[] Second
            )
        {
            return Enumerable.Range(0, First.Length / 4).Count(Pixel => !First.AsSpan(Pixel * 4, 4).SequenceEqual(Second.AsSpan(Pixel * 4, 4)));
        }

        /// <summary>
        /// The surface exports write the current ground only, whether or not the overlay is on.
        /// </summary>
        [Fact]
        public void Export_IgnoresOverlay
            (
            )
        {
            (ProjectDocument Project, _) = CreateHaulSurface();
            string Folder = Directory.CreateTempSubdirectory("overlay-export").FullName;
            try
            {
                byte[][] Files = new[] { false, true }.SelectMany(Overlay =>
                {
                    Project.ViewerState.Display.DesignOverlay = Overlay;
                    string Model = Path.Combine(Folder, $"{Overlay}.obj");
                    string Image = Path.Combine(Folder, $"{Overlay}.tif");
                    HaulSurfaceObjExporter.Export(Model, Project, 0);
                    HaulSurfaceGeoTiffExporter.Export(Image, Project, 0);
                    return new[] { File.ReadAllBytes(Model), File.ReadAllBytes(Image) };
                }).ToArray();

                Assert.Equal(Files[0], Files[2]);
                Assert.Equal(Files[1], Files[3]);

                // The test ground is level, so any proposed height in the model would show as a second elevation.
                string[] Heights = System.Text.Encoding.UTF8.GetString(Files[2]).Split('\n')
                    .Where(Line => Line.StartsWith("v ", StringComparison.Ordinal))
                    .Select(Line => Line.Split(' ')[2])
                    .Distinct()
                    .ToArray();
                Assert.Single(Heights);
            }
            finally
            {
                Directory.Delete(Folder, recursive: true);
            }
        }

        /// <summary>
        /// The toggle can only be used in the haul 3D view, and its key shows only while it is on there.
        /// </summary>
        [Fact]
        public async Task Toggle_EnabledOnlyInHaulThreeD
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(() =>
            {
                MainWindowViewModel ViewModel = new MainWindowViewModel { DesignOverlayToggle = true };
                foreach ((bool Haul, bool ThreeD) in new[] { (false, false), (false, true), (true, false), (true, true) })
                {
                    ViewModel.IsHaulActive = Haul;
                    ViewModel.IsThreeD = ThreeD;
                    Assert.Equal(Haul && ThreeD, ViewModel.DesignOverlayToggleEnabled);
                    Assert.Equal(Haul && ThreeD, ViewModel.ShowDesignOverlayKey);
                }

                ViewModel.DesignOverlayToggle = false;
                Assert.False(ViewModel.ShowDesignOverlayKey);
                return Task.FromResult(true);
            });
        }

        /// <summary>
        /// Draws the haul 3D view.
        /// </summary>
        /// <param name="Project">Project.</param>
        /// <param name="Surface">Field samples with haul ground.</param>
        /// <param name="Overlay">True to lay the proposed surface over the ground.</param>
        /// <param name="OpacityPercent">Opacity of the ground.</param>
        /// <returns>Pixels.</returns>
        private static byte[] Draw
            (
            ProjectDocument Project,
            FieldSurfaceSampler Surface,
            bool Overlay,
            double OpacityPercent = DisplaySettings.OPACITY_PERCENT_MAX
            )
        {
            const int Width = 400;
            const int Height = 300;
            using SKBitmap Bitmap = new SKBitmap(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using SKCanvas Canvas = new SKCanvas(Bitmap);
            FieldRenderer.Draw3D(
                Canvas,
                SKRect.Create(Width, Height),
                Project,
                Surface,
                FieldContentView.Haul,
                new DisplaySettings { DesignOverlay = Overlay, SurveyPoints = false, TopoCutFillOpacityPercent = OpacityPercent },
                HeadingDeg: 200.0,
                PitchDeg: 40.0,
                DistanceM: (Surface.MaxLat - Surface.MinLat) * FieldConstants.METRES_PER_DEGREE_LAT * 1.5,
                VerticalExaggeration: 0.0,
                (Surface.MinLat + Surface.MaxLat) / 2.0,
                (Surface.MinLon + Surface.MaxLon) / 2.0,
                Satellite: null,
                FieldRenderPass.Monolithic,
                HaulRouteScrubIndex: 0);
            Canvas.Flush();
            return Bitmap.Bytes;
        }

        /// <summary>
        /// Lists the samples inside the field.
        /// </summary>
        private static int[] Inside
            (
            FieldSurfaceSampler Surface
            )
        {
            return Enumerable.Range(0, Surface.Valid.Length).Where(Index => Surface.Valid[Index]).ToArray();
        }

        /// <summary>
        /// Copies the samples, because replacing a surface empties its source.
        /// </summary>
        private static FieldSurfaceSampler CopyOf
            (
            FieldSurfaceSampler Source
            )
        {
            FieldSurfaceSampler Copy = new FieldSurfaceSampler();
            Copy.CopyScalarsFrom(Source);
            return Copy;
        }

        /// <summary>
        /// Creates a field with level ground whose west half is to be filled and whose east half is to be cut.
        /// </summary>
        /// <returns>Project with a haul plan, and samples that hold the ground before the first haul.</returns>
        private static (ProjectDocument Project, FieldSurfaceSampler Surface) CreateHaulSurface
            (
            )
        {
            ProjectDocument Project = ImportHandoffProjectFactory.CreateFakeField01Project();
            FieldSurfaceSampler Surface = new FieldSurfaceSampler();
            Surface.BuildFromProject(Project);
            UTM.UTMCoordinate[] Corners =
            {
                UTM.FromLatLon(Surface.MinLat, Surface.MinLon),
                UTM.FromLatLon(Surface.MinLat, Surface.MaxLon),
                UTM.FromLatLon(Surface.MaxLat, Surface.MinLon),
                UTM.FromLatLon(Surface.MaxLat, Surface.MaxLon)
            };
            double MinX = Corners.Min(Corner => Corner.Easting) - (5.0 * CELL_M);
            double MinY = Corners.Min(Corner => Corner.Northing) - (5.0 * CELL_M);
            int Width = (int)Math.Ceiling((Corners.Max(Corner => Corner.Easting) - MinX) / CELL_M) + 5;
            int Height = (int)Math.Ceiling((Corners.Max(Corner => Corner.Northing) - MinY) / CELL_M) + 5;
            double[,] Existing = new double[Height, Width];
            double[,] Target = new double[Height, Width];
            bool[,] Valid = new bool[Height, Width];
            for (int Row = 0; Row < Height; Row++)
            {
                for (int Col = 0; Col < Width; Col++)
                {
                    Existing[Row, Col] = GROUND_M;
                    Target[Row, Col] = GROUND_M + (Col < Width / 2 ? OFFSET_M : -OFFSET_M);
                    Valid[Row, Col] = true;
                }
            }

            HaulData Data = new HaulData();
            Data.Payload.OrderedPasses.Add(new HaulPassDto());
            Data.Payload.Grid = new HaulGrid(CELL_M, Width, Height, MinX, MinY, Corners[0].Zone, Corners[0].IsNorthernHemisphere, Existing, Target, Valid);
            Project.HaulData = Data;
            HaulSurfaceBuilder.BuildHaulLeveledChannelForScrubIndex(Data, Project, 0, Surface);
            Project.TopoGeometryDirty.MarkHaulDirty();
            return (Project, Surface);
        }
    }
}
