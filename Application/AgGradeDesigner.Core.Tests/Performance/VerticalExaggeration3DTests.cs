using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Rendering.Vulkan;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Rendering;

using SkiaSharp;

namespace AgGradeDesigner.Core.Tests.Performance
{
    /// <summary>
    /// Guards 3D rendering at true-scale vertical exaggeration (slider at 0×).
    /// </summary>
    [Trait("Category", "RenderingRegression")]
    public sealed class VerticalExaggeration3DTests
    {
        /// <summary>
        /// The Shop 2 existing topo must render at true scale without throwing.
        /// </summary>
        [Fact]
        public void TheShop2_Existing_Draw3D_TrueScale_DoesNotThrow()
        {
            string Shop2Path = Path.Combine(TestDataPaths.TestDataDirectory, "TheShop2_2ft.agd");
            if (!File.Exists(Shop2Path))
                return;

            (FieldSurfaceSampler Surface, ProjectDocument Project) = FieldRenderer3DBenchmark.BuildShop2Scene();
            DisplaySettings Display = FieldRenderer3DBenchmark.CreateDefaultDisplay(Satellite: false);
            Display.VerticalExaggeration = 0.0;

            FieldRenderer3DBenchmark.Render3DFrame(Surface, Project, Display);
        }

        /// <summary>
        /// True scale with satellite and hillshade enabled must also complete.
        /// </summary>
        [Fact]
        public void TheShop2_Existing_Draw3D_TrueScale_WithSatelliteAndHillshade_DoesNotThrow()
        {
            string Shop2Path = Path.Combine(TestDataPaths.TestDataDirectory, "TheShop2_2ft.agd");
            if (!File.Exists(Shop2Path))
                return;

            (FieldSurfaceSampler Surface, ProjectDocument Project) = FieldRenderer3DBenchmark.BuildShop2Scene();
            DisplaySettings Display = new DisplaySettings
            {
                Satellite = true,
                Contours = true,
                Hillshade = true,
                VerticalExaggeration = 0.0
            };

            SatelliteTileService Satellite = new SatelliteTileService();
            double OrbitLat = (Surface.MinLat + Surface.MaxLat) * 0.5;
            double OrbitLon = (Surface.MinLon + Surface.MaxLon) * 0.5;
            (int Zoom, IReadOnlyList<(int TileX, int TileY)> Tiles) = SatelliteMapLayout3D.ComputePlinthTiles(
                OrbitLat,
                OrbitLon,
                1609.344 * 2.0 * Math.Sqrt(2.0),
                MetresPerPixel: 3.0);
            foreach ((int TileX, int TileY) in Tiles)
                FieldRenderer3DBenchmark.SeedSolidSatelliteTile(Satellite, Zoom, TileX, TileY, new SKColor(90, 110, 70));

            FieldRenderer3DBenchmark.Render3DFrame(Surface, Project, Display, Satellite: Satellite);
        }

        /// <summary>
        /// The same slope must look equally steep in every view, also when the haul leaves high ground in a corner.
        /// </summary>
        [Fact]
        public void Camera_UsesOneHeightScaleForEveryView
            (
            )
        {
            (FieldSurfaceSampler Surface, _) = FieldRenderer3DBenchmark.BuildFakeField01Scene();
            double ScaleOf(FieldContentView View) => new FieldCamera3D(Surface, 45.0, 35.0, 800.0, 1.0, null, null, View).ReliefScale;

            double[] Ground = (double[])Surface.Proposed.Clone();
            Surface.SetHaulLeveledChannel(Ground);
            double Expected = ScaleOf(FieldContentView.Existing);
            Assert.Equal(Expected, ScaleOf(FieldContentView.Proposed));
            Assert.Equal(Expected, ScaleOf(FieldContentView.Haul));

            double[] WithCorner = (double[])Ground.Clone();
            WithCorner[Array.FindIndex(Surface.Valid, IsValid => IsValid)] += 5.0;
            Surface.SetHaulLeveledChannel(WithCorner);
            Assert.Equal(Expected, ScaleOf(FieldContentView.Haul));
        }

        /// <summary>
        /// Orbiting must reuse the exaggerated vertices, and changing the exaggeration must not.
        /// </summary>
        [Fact]
        public void BuildFrame_ReusesVerticesUntilExaggerationChanges
            (
            )
        {
            (FieldSurfaceSampler Surface, ProjectDocument Project) = FieldRenderer3DBenchmark.BuildFakeField01Scene();
            DisplaySettings Display = FieldRenderer3DBenchmark.CreateDefaultDisplay(Satellite: false);
            GpuFieldFrame Frame(double HeadingDeg, double Exaggeration) => Field3DGeometryBuilder.BuildFrame(
                Surface,
                Project,
                FieldContentView.Existing,
                Display,
                new FieldCamera3D(Surface, HeadingDeg, 35.0, 800.0, Exaggeration, null, null, FieldContentView.Existing),
                SKRect.Create(0, 0, 640, 480));

            GpuFieldFrame First = Frame(45.0, 1.0);
            GpuFieldFrame Turned = Frame(90.0, 1.0);
            GpuFieldFrame Taller = Frame(90.0, 2.0);
            GpuFieldFrame Back = Frame(90.0, 1.0);

            Assert.NotEmpty(First.MeshVertices);
            Assert.Same(First.MeshVertices, Turned.MeshVertices);
            Assert.NotEqual(First.MeshVertices.Max(Vertex => Vertex.ModelZ), Taller.MeshVertices.Max(Vertex => Vertex.ModelZ));
            Assert.Equal(First.MeshVertices.Select(Vertex => Vertex.ModelZ), Back.MeshVertices.Select(Vertex => Vertex.ModelZ));
        }
    }
}
