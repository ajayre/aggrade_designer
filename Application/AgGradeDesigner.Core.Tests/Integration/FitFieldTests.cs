using Avalonia.Controls;

using AgGradeDesigner.Controls;
using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Tests.Haul;
using AgGradeDesigner.Core.Tests.TestFixtures;

namespace AgGradeDesigner.Core.Tests.Integration
{
    /// <summary>
    /// The button that fits the field in the view.
    /// </summary>
    public sealed class FitFieldTests
    {
        /// <summary>
        /// However far the view has been moved, the field is back in the middle and fills it. In 3D the direction stays.
        /// </summary>
        [Theory]
        [InlineData(ViewMode.TwoD)]
        [InlineData(ViewMode.ThreeD)]
        public async Task Fit_BringsTheFieldBack
            (
            ViewMode Mode
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                ProjectDocument Project = HaulPlanTests.OpenAgd("Shop Test Area C.agd");
                Assert.True(FieldBounds.TryFromProject(Project, out FieldBounds Field));
                FieldViewerControl Viewer = new FieldViewerControl
                {
                    Project = Project,
                    ViewMode = Mode,
                    CentreLatitude = Field.CentreLat,
                    CentreLongitude = Field.CentreLon,
                    OrbitCentreLatitude = Field.CentreLat,
                    OrbitCentreLongitude = Field.CentreLon,
                    OrbitHeadingDeg = 77.0,
                    OrbitPitchDeg = 33.0,
                };
                Window Host = new Window { Width = 800, Height = 600, Content = Viewer };
                Host.Show();
                await Viewer.PrepareViewAsync(null, null);
                Viewer.FitToField();
                double Zoom = Viewer.ZoomFactor;
                double Distance = Viewer.OrbitDistanceM;

                Viewer.CentreLatitude += 0.02;
                Viewer.OrbitCentreLatitude += 0.02;
                Viewer.ZoomFactor *= 3.0;
                Viewer.OrbitDistanceM *= 3.0;
                int Moves = 0;
                Viewer.ViewCentreChanged += (_, _) => Moves++;
                Viewer.FitToField();
                Assert.Equal(1, Moves);
                if (Mode == ViewMode.TwoD)
                {
                    Assert.Equal(Field.CentreLat, Viewer.CentreLatitude, 1e-9);
                    Assert.Equal(Zoom, Viewer.ZoomFactor, 1e-9);
                }
                else
                {
                    Assert.Equal(Field.CentreLat, Viewer.OrbitCentreLatitude, 1e-9);
                    Assert.Equal(Distance, Viewer.OrbitDistanceM, Distance * 0.01);
                    Assert.Equal(77.0, Viewer.OrbitHeadingDeg);
                    Assert.Equal(33.0, Viewer.OrbitPitchDeg);
                }

                Host.Close();
                return true;
            });
        }
    }
}
