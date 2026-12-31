using AgGradeDesigner.Core.Tests.Integration;
using AgGradeDesigner.ViewModels;
using AgGradeDesigner.Views;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AgGradeDesigner.Core.Tests.Export
{
    /// <summary>
    /// Checks the export dialog offers the haul surface, view and slice exports when they apply.
    /// </summary>
    public sealed class ExportChoiceDialogTests
    {
        /// <summary>Tabs of the dialog.</summary>
        private const int TABS = 4;

        /// <summary>Application resource root for the designer theme dictionaries.</summary>
        private static readonly Uri ThemeBaseUri = new Uri("avares://AgGradeDesigner/");

        /// <summary>
        /// Verifies the haul surface buttons follow the haul display and pick their own formats.
        /// </summary>
        [Fact]
        public async Task HaulSurfaceButtons_WorkOnlyWithHaulDisplay
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                Assert.Empty(await VisibleHaulButtonsAsync(IsHaulDisplayed: false));

                List<ExportChoiceViewModel.ExportKind> Kinds = await VisibleHaulButtonsAsync(IsHaulDisplayed: true);
                Assert.Equal(
                    new[] { ExportChoiceViewModel.ExportKind.HaulSurfaceObj, ExportChoiceViewModel.ExportKind.HaulSurfaceGeoTiff },
                    Kinds);
                return true;
            });
        }

        /// <summary>
        /// Verifies the view buttons name the view on screen, and the slice buttons follow the cross section.
        /// </summary>
        [Fact]
        public async Task PictureButtons_FollowViewAndSlice
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                ExportChoiceViewModel.ExportKind[] ViewKinds = { ExportChoiceViewModel.ExportKind.ViewPng, ExportChoiceViewModel.ExportKind.ViewJpeg };
                ExportChoiceViewModel.ExportKind[] SliceKinds = { ExportChoiceViewModel.ExportKind.SlicePng, ExportChoiceViewModel.ExportKind.SliceJpeg, ExportChoiceViewModel.ExportKind.SliceCsv };

                Assert.Equal(ViewKinds, await PressButtonsAsync(new ExportChoiceViewModel { HasSurvey = true }, "2D view"));
                Assert.Equal(ViewKinds, await PressButtonsAsync(new ExportChoiceViewModel { HasSurvey = true, IsThreeD = true }, "3D view"));
                Assert.Empty(await PressButtonsAsync(new ExportChoiceViewModel { HasSurvey = true }, "Slice"));
                Assert.Equal(SliceKinds, await PressButtonsAsync(new ExportChoiceViewModel { HasSurvey = true, HasSlice = true }, "Slice"));
                return true;
            });
        }

        /// <summary>
        /// Verifies the cut sheet button picks the PDF, and the other systems button the generic files.
        /// </summary>
        [Fact]
        public async Task CutSheetAndOtherSystemsButtons_PickTheirFiles
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                Assert.Equal(
                    new[] { ExportChoiceViewModel.ExportKind.CutSheet },
                    await PressButtonsAsync(new ExportChoiceViewModel { HasDesign = true }, "Cut sheet"));
                Assert.Equal(
                    new[] { ExportChoiceViewModel.ExportKind.Generic },
                    await PressButtonsAsync(new ExportChoiceViewModel { HasDesign = true }, "Other systems"));
                return true;
            });
        }

        /// <summary>
        /// Every export is on one of the tabs, once, and the ditches need ditches.
        /// </summary>
        [Fact]
        public async Task EveryExport_IsOnOneTab
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                ExportChoiceViewModel All = new ExportChoiceViewModel { HasSurvey = true, HasDesign = true, IsHaulDisplayed = true, HasSlice = true, HasDitches = true };
                List<ExportChoiceViewModel.ExportKind> Kinds = (await PressButtonsAsync(All, "")).Where(Kind => Kind != ExportChoiceViewModel.ExportKind.None).ToList();
                Assert.Equal(Enum.GetValues<ExportChoiceViewModel.ExportKind>().Where(Kind => Kind != ExportChoiceViewModel.ExportKind.None), Kinds.Order());
                Assert.Empty(await PressButtonsAsync(new ExportChoiceViewModel { HasSurvey = true, HasDesign = true, IsHaulDisplayed = true }, "Ditches"));

                // It opens on the tab that was used last.
                All.SelectedTab = 2;
                Assert.Equal(2, new ExportChoiceViewModel().SelectedTab);
                return true;
            });
        }

        /// <summary>
        /// Opens the dialog and presses each visible haul surface button.
        /// </summary>
        /// <param name="IsHaulDisplayed">Whether the haul display is active.</param>
        /// <returns>Export kind each visible button selects, top to bottom.</returns>
        private static Task<List<ExportChoiceViewModel.ExportKind>> VisibleHaulButtonsAsync
            (
            bool IsHaulDisplayed
            )
        {
            return PressButtonsAsync(new ExportChoiceViewModel { IsHaulDisplayed = IsHaulDisplayed }, "haul surface");
        }

        /// <summary>
        /// Opens the dialog and presses each button that can be pressed, on every tab, whose caption holds a text.
        /// </summary>
        /// <param name="ViewModel">Dialog state.</param>
        /// <param name="CaptionPart">Text to look for.</param>
        /// <returns>Export kind each of them selects, tab by tab, top to bottom.</returns>
        private static async Task<List<ExportChoiceViewModel.ExportKind>> PressButtonsAsync
            (
            ExportChoiceViewModel ViewModel,
            string CaptionPart
            )
        {
            Application App = Application.Current
                ?? throw new InvalidOperationException("Headless Avalonia application is not running.");
            int StyleCount = App.Styles.Count;
            int ResourceCount = App.Resources.MergedDictionaries.Count;
            ExportChoiceDialog? Dialog = null;
            try
            {
                // The headless test app does not load the designer theme. The dialog's brushes live there.
                App.Resources.MergedDictionaries.Add(new ResourceInclude(ThemeBaseUri)
                {
                    Source = new Uri("avares://AgGradeDesigner/Themes/AgGradeDesigner.axaml")
                });
                App.Styles.Add(new FluentTheme());
                App.Styles.Add(new StyleInclude(ThemeBaseUri)
                {
                    Source = new Uri("avares://AgGradeDesigner/Themes/AgGradeDesignerStyles.axaml")
                });

                List<ExportChoiceViewModel.ExportKind> Kinds = new List<ExportChoiceViewModel.ExportKind>();
                for (int Tab = 0; Tab < TABS; Tab++)
                {
                    // Choosing an export closes the dialog, so each tab gets its own.
                    ViewModel.SelectedTab = Tab;
                    Dialog = new ExportChoiceDialog { DataContext = ViewModel };
                    Dialog.Show();
                    await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
                    List<Button> Buttons = Dialog.GetVisualDescendants().OfType<Button>()
                        .Where(Button => Button.IsEffectivelyVisible &&
                            Button.IsEffectivelyEnabled &&
                            Button.Content is string Caption &&
                            Caption.Contains(CaptionPart, StringComparison.Ordinal))
                        .ToList();
                    foreach (Button Button in Buttons)
                    {
                        Button.Command!.Execute(null);
                        Kinds.Add(ViewModel.SelectedKind);
                    }

                    Dialog.Close();
                }

                return Kinds;
            }
            finally
            {
                Dialog?.Close();
                while (App.Styles.Count > StyleCount)
                    App.Styles.RemoveAt(App.Styles.Count - 1);
                while (App.Resources.MergedDictionaries.Count > ResourceCount)
                    App.Resources.MergedDictionaries.RemoveAt(App.Resources.MergedDictionaries.Count - 1);
            }
        }
    }
}
