using AgGradeDesigner.Controls;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Tests.Import;
using AgGradeDesigner.Core.Tests.Integration;
using AgGradeDesigner.Core.Tests.TestFixtures;
using AgGradeDesigner.Core.Water;

namespace AgGradeDesigner.Core.Tests.Rendering
{
    /// <summary>
    /// Finished frames are kept when the view changes, and never shown once the data they were drawn from has changed.
    /// </summary>
    [Collection("ImportHandoff")]
    [Trait("Category", "RenderingRegression")]
    public sealed class ViewSwitchFrameReuseTests
    {
        /// <summary>
        /// Every view that has been shown is ready when it is shown again, in 2D and 3D, below full opacity too.
        /// </summary>
        [Fact]
        public async Task ShownViews_AreReadyAgain
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                FieldViewerControl Viewer = CreateViewer(out ProjectDocument Project);
                Project.ViewerState.Display.TopoCutFillOpacityPercent = 80.0;
                (ViewMode Mode, FieldContentView View)[] Shown =
                {
                    (ViewMode.TwoD, FieldContentView.Existing),
                    (ViewMode.TwoD, FieldContentView.Proposed),
                    (ViewMode.TwoD, FieldContentView.CutFill),
                    (ViewMode.ThreeD, FieldContentView.Existing),
                    (ViewMode.ThreeD, FieldContentView.Proposed),
                    (ViewMode.ThreeD, FieldContentView.CutFill)
                };
                foreach ((ViewMode Mode, FieldContentView View) in Shown)
                    await ShowAsync(Viewer, Project, Mode, View);

                foreach ((ViewMode Mode, FieldContentView View) in Shown)
                    Assert.True(await ShowAsync(Viewer, Project, Mode, View), $"{View} {Mode} was drawn again.");

                return true;
            });
        }

        /// <summary>
        /// Each kind of edit makes every kept frame out of date without anyone asking for it.
        /// </summary>
        /// <param name="Edit">What changes.</param>
        [Theory]
        [InlineData("design edited in place")]
        [InlineData("survey edited in place")]
        [InlineData("design replaced")]
        [InlineData("haul replaced")]
        [InlineData("water settings")]
        [InlineData("water layer")]
        public async Task EditedData_IsNeverShownFromAnOldFrame
            (
            string Edit
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                FieldViewerControl Viewer = CreateViewer(out ProjectDocument Project);
                await ShowAsync(Viewer, Project, ViewMode.TwoD, FieldContentView.Proposed);
                await ShowAsync(Viewer, Project, ViewMode.ThreeD, FieldContentView.Proposed);
                Assert.True(Viewer.HasCachedFrameForMode(ViewMode.TwoD));
                Assert.True(Viewer.HasCachedFrameForMode(ViewMode.ThreeD));

                switch (Edit)
                {
                    case "design edited in place":
                        Project.TopoGeometryDirty.MarkProposedDirty();
                        break;
                    case "survey edited in place":
                        Project.TopoGeometryDirty.MarkExistingDirty();
                        break;
                    case "design replaced":
                        Project.DesignGrid = ImportHandoffProjectFactory.CreateDesignAgdProject().DesignGrid;
                        break;
                    case "haul replaced":
                        Project.HaulData = new HaulData();
                        break;
                    case "water settings":
                        Project.Water.Settings = Project.Water.Settings.Clone();
                        break;
                    default:
                        Project.Water.ProposedSurfaceCache = new WaterLayerCacheEntry();
                        break;
                }

                Assert.False(Viewer.HasCachedFrameForMode(ViewMode.TwoD));
                Assert.False(Viewer.HasCachedFrameForMode(ViewMode.ThreeD));
                return true;
            });
        }

        /// <summary>
        /// A design changed in place reaches the ground that is drawn, with no other call to the viewer.
        /// </summary>
        [Fact]
        public async Task DesignEditedInPlace_IsSampledAgain
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                FieldViewerControl Viewer = CreateViewer(out ProjectDocument Project);
                await ShowAsync(Viewer, Project, ViewMode.TwoD, FieldContentView.Proposed);
                Viewer.FieldSurface.ComputeScalarRange(FieldContentView.Proposed, out double LowBefore, out _);

                const double RAISE_M = 1.0;
                for (int Index = 0; Index < Project.DesignGrid!.Bins.Count; Index++)
                    Project.DesignGrid.Bins[Index].ProposedM += RAISE_M;

                Project.TopoGeometryDirty.MarkProposedDirty();
                Assert.False(await ShowAsync(Viewer, Project, ViewMode.TwoD, FieldContentView.Proposed));
                Viewer.FieldSurface.ComputeScalarRange(FieldContentView.Proposed, out double LowAfter, out _);
                Assert.Equal(LowBefore + RAISE_M, LowAfter, 2);
                return true;
            });
        }

        /// <summary>
        /// The same survey gives the same ground every time.
        /// </summary>
        [Fact]
        public void SurfaceOfOneSurvey_IsRepeatable
            (
            )
        {
            ProjectDocument Project = ImportHandoffProjectFactory.CreateFakeField01Project();
            FieldSurfaceSampler First = new FieldSurfaceSampler();
            First.BuildFromProject(Project);
            for (int Trial = 0; Trial < 3; Trial++)
            {
                FieldSurfaceSampler Again = new FieldSurfaceSampler();
                Again.BuildFromProject(Project);
                Assert.Equal(First.Existing, Again.Existing);
            }
        }

        private static FieldViewerControl CreateViewer
            (
            out ProjectDocument Project
            )
        {
            Project = ImportHandoffProjectFactory.CreateDesignAgdProject();
            Project.ViewerState.Display.Satellite = false;
            FieldViewerControl Viewer = ImportHandoffHarness.CreateViewer(Project);
            Viewer.SuppressSynchronousPrepare = false;
            Viewer.EnsureSurfaceBuiltForFit();
            return Viewer;
        }

        /// <summary>Shows a view, and tells whether its frame was ready.</summary>
        private static async Task<bool> ShowAsync
            (
            FieldViewerControl Viewer,
            ProjectDocument Project,
            ViewMode Mode,
            FieldContentView View
            )
        {
            Project.ViewerState.ViewMode = Mode;
            Project.ViewerState.FieldContentView = View;
            Viewer.ViewMode = Mode;
            Viewer.ContentView = View;
            return await Viewer.PrepareViewAsync(null, Mode);
        }
    }
}
