using AgGradeDesigner.Controls;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Tests.Import;
using AgGradeDesigner.Core.Tests.Integration;
using AgGradeDesigner.Core.Tests.TestFixtures;

using Avalonia;
using Avalonia.Threading;

namespace AgGradeDesigner.Core.Tests.Rendering
{
    /// <summary>
    /// Opening and closing a bottom panel changes the height of the viewer.
    /// </summary>
    [Collection("ImportHandoff")]
    public sealed class ViewerResizeTests
    {
        private const int WIDTH = 1000;
        private const int CLOSED_HEIGHT = 800;
        private const int OPEN_HEIGHT = 500;
        private const double ZOOM = 40.0;

        /// <summary>
        /// The 2D view keeps showing the same ground from top to bottom, and returns to the same zoom.
        /// </summary>
        [Fact]
        public async Task PanelOpenedAndClosed_KeepsTheGroundInView
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(() =>
            {
                ProjectDocument Project = ImportHandoffProjectFactory.CreateDesignAgdProject();
                Project.ViewerState.Display.Satellite = false;
                FieldViewerControl Viewer = ImportHandoffHarness.CreateViewer(Project, WIDTH, CLOSED_HEIGHT);
                Viewer.ZoomFactor = ZOOM;

                Resize(Viewer, OPEN_HEIGHT);
                Assert.Equal(ZOOM * OPEN_HEIGHT / CLOSED_HEIGHT, Viewer.ZoomFactor, 6);

                Resize(Viewer, CLOSED_HEIGHT);
                Assert.Equal(ZOOM, Viewer.ZoomFactor, 6);
                return Task.FromResult(true);
            });
        }

        private static void Resize
            (
            FieldViewerControl Viewer,
            int Height
            )
        {
            Viewer.Height = Height;
            Viewer.Measure(new Size(WIDTH, Height));
            Viewer.Arrange(new Rect(0, 0, WIDTH, Height));
            Dispatcher.UIThread.RunJobs();
        }
    }
}
