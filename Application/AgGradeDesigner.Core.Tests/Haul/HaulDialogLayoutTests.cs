using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Tests.Integration;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.ViewModels;
using AgGradeDesigner.Views;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Themes.Fluent;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Checks the haul dialog uses a settings-style sidebar and shows one group at a time.
    /// </summary>
    public sealed class HaulDialogLayoutTests
    {
        /// <summary>Application resource root for the designer theme dictionaries.</summary>
        private static readonly Uri ThemeBaseUri = new Uri("avares://AgGradeDesigner/");

        /// <summary>
        /// Verifies the sidebar lists every group and the content pane shows only the selected group.
        /// </summary>
        [Fact]
        public async Task Sidebar_ShowsOneGroupAtATime
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(MeasureSectionsAsync);
        }

        /// <summary>
        /// Opens the haul dialog, checks the sidebar, then selects another group.
        /// </summary>
        /// <returns>True after the content pane follows the sidebar selection.</returns>
        private static async Task<bool> MeasureSectionsAsync
            (
            )
        {
            Application App = Application.Current
                ?? throw new InvalidOperationException("Headless Avalonia application is not running.");
            int StyleCount = App.Styles.Count;
            int ResourceCount = App.Resources.MergedDictionaries.Count;
            HaulDialog? Dialog = null;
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

                HaulDialogViewModel ViewModel = new HaulDialogViewModel(new HaulSettings(), DisplayUnitSystem.Imperial);
                Dialog = new HaulDialog
                {
                    DataContext = ViewModel
                };
                Dialog.Show();
                await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);

                // The sidebar lists every catalogue group. The content pane shows only the selected one.
                List<Button> Nav = Dialog.GetVisualDescendants().OfType<Button>()
                    .Where(Button => Button.Classes.Contains("settings-nav-item"))
                    .ToList();
                Assert.Equal(ViewModel.Groups.Count, Nav.Count);
                for (int Index = 0; Index < Nav.Count; Index++)
                {
                    TextBlock Label = Assert.IsType<TextBlock>(Nav[Index].Content);
                    Assert.Equal(ViewModel.Groups[Index].Title, Label.Text);
                    Assert.Equal(ViewModel.Groups[Index].IsSelected, Nav[Index].Classes.Contains("active"));
                }

                AssertContentShows(Dialog, ViewModel.Groups[0], ViewModel.Groups[1]);
                Nav[1].Command!.Execute(null);
                await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
                AssertContentShows(Dialog, ViewModel.Groups[1], ViewModel.Groups[0]);
                return true;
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

        /// <summary>
        /// Checks the selected group's captions are on screen and the other group's captions are not.
        /// </summary>
        /// <param name="Dialog">Open haul dialog.</param>
        /// <param name="Shown">Group that should fill the content pane.</param>
        /// <param name="Hidden">Group that should stay in the sidebar only.</param>
        private static void AssertContentShows
            (
            HaulDialog Dialog,
            HaulSettingGroupViewModel Shown,
            HaulSettingGroupViewModel Hidden
            )
        {
            HashSet<string> ShownCaptions = Shown.Rows.Select(Row => Row.Caption).ToHashSet(StringComparer.Ordinal);
            HashSet<string> Visible = Dialog.GetVisualDescendants().OfType<TextBlock>()
                .Select(Block => Block.Text)
                .Where(Text => !string.IsNullOrEmpty(Text))
                .ToHashSet(StringComparer.Ordinal)!;
            Assert.Contains(Shown.Title, Visible);
            foreach (string Caption in ShownCaptions)
                Assert.Contains(Caption, Visible);

            List<string> HiddenOnly = Hidden.Rows
                .Select(Row => Row.Caption)
                .Where(Caption => !ShownCaptions.Contains(Caption))
                .ToList();
            Assert.NotEmpty(HiddenOnly);
            foreach (string Caption in HiddenOnly)
                Assert.DoesNotContain(Caption, Visible);
        }
    }
}
