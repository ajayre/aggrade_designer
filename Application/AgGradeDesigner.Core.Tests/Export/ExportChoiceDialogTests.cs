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
    /// Checks the export dialog offers the haul surface only while the haul display is active.
    /// </summary>
    public sealed class ExportChoiceDialogTests
    {
        /// <summary>Application resource root for the designer theme dictionaries.</summary>
        private static readonly Uri ThemeBaseUri = new Uri("avares://AgGradeDesigner/");

        /// <summary>
        /// Verifies the haul surface buttons follow the haul display and pick their own formats.
        /// </summary>
        [Fact]
        public async Task HaulSurfaceButtons_ShowOnlyWithHaulDisplay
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
        /// Opens the dialog and presses each visible haul surface button.
        /// </summary>
        /// <param name="IsHaulDisplayed">Whether the haul display is active.</param>
        /// <returns>Export kind each visible button selects, top to bottom.</returns>
        private static async Task<List<ExportChoiceViewModel.ExportKind>> VisibleHaulButtonsAsync
            (
            bool IsHaulDisplayed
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

                ExportChoiceViewModel ViewModel = new ExportChoiceViewModel { IsHaulDisplayed = IsHaulDisplayed };
                Dialog = new ExportChoiceDialog { DataContext = ViewModel };
                Dialog.Show();
                await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);

                List<Button> Buttons = Dialog.GetVisualDescendants().OfType<Button>()
                    .Where(Button => Button.IsEffectivelyVisible &&
                        Button.Content is string Caption &&
                        Caption.Contains("haul surface", StringComparison.Ordinal))
                    .ToList();
                List<ExportChoiceViewModel.ExportKind> Kinds = new List<ExportChoiceViewModel.ExportKind>();
                foreach (Button Button in Buttons)
                {
                    Button.Command!.Execute(null);
                    Kinds.Add(ViewModel.SelectedKind);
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
