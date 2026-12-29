using AgGradeDesigner.Core.Export.Generic;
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
    /// Checks the dialog for the generic export.
    /// </summary>
    public sealed class GenericExportDialogTests
    {
        /// <summary>Application resource root for the designer theme dictionaries.</summary>
        private static readonly Uri ThemeBaseUri = new Uri("avares://AgGradeDesigner/");

        /// <summary>
        /// Verifies the lists start on the usual choices, haul routes are only offered with a plan, and Export returns what was picked.
        /// </summary>
        /// <param name="HasHaul">Whether the project has a haul plan.</param>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Dialog_ReturnsChoices
            (
            bool HasHaul
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                Application App = Application.Current!;
                int StyleCount = App.Styles.Count;
                int ResourceCount = App.Resources.MergedDictionaries.Count;
                GenericExportDialog? Dialog = null;
                try
                {
                    // The headless test app does not load the designer theme. The dialog's brushes live there.
                    App.Resources.MergedDictionaries.Add(new ResourceInclude(ThemeBaseUri) { Source = new Uri("avares://AgGradeDesigner/Themes/AgGradeDesigner.axaml") });
                    App.Styles.Add(new FluentTheme());
                    App.Styles.Add(new StyleInclude(ThemeBaseUri) { Source = new Uri("avares://AgGradeDesigner/Themes/AgGradeDesignerStyles.axaml") });
                    GenericExportDialogViewModel Vm = new GenericExportDialogViewModel(HasHaul);
                    Dialog = new GenericExportDialog { DataContext = Vm };
                    bool IsClosed = false;
                    Dialog.Closed += (_, _) => IsClosed = true;
                    Dialog.Show();
                    await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);

                    List<ComboBox> Lists = Dialog.GetVisualDescendants().OfType<ComboBox>().ToList();
                    Assert.Equal(
                        new object[] { GenericExportOptions.DEFAULT_TOLERANCE_FT, GenericExportOptions.DEFAULT_SPACING_FT },
                        Lists.Select(List => List.SelectedItem));
                    CheckBox Routes = Dialog.GetVisualDescendants().OfType<CheckBox>().Single();
                    Assert.Equal(HasHaul, Routes.IsVisible);
                    Assert.Equal(HasHaul, Vm.ToOptions().IncludeHaulRoutes);

                    Lists[0].SelectedItem = 0.05;
                    Lists[1].SelectedItem = 20.0;
                    Routes.IsChecked = false;
                    Dialog.GetVisualDescendants().OfType<Button>().Single(Button => Button.Content is "Export").Command!.Execute(null);

                    Assert.True(IsClosed);
                    Assert.True(Vm.Confirmed);
                    Assert.Equal(new GenericExportOptions(0.05, 20.0, false), Vm.ToOptions());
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
            });
        }
    }
}
