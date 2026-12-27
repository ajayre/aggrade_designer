using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Tests.Integration;
using AgGradeDesigner.Core.Tests.TestFixtures;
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
    /// Checks the landowner form and that its answers stay with the project.
    /// </summary>
    public sealed class CutSheetDialogTests
    {
        /// <summary>Application resource root for the designer theme dictionaries.</summary>
        private static readonly Uri ThemeBaseUri = new Uri("avares://AgGradeDesigner/");

        /// <summary>
        /// Verifies each box shows the saved answer and changes the right one, and Export closes the form.
        /// </summary>
        [Fact]
        public async Task Form_ReadsAndWritesEachAnswer
            (
            )
        {
            await HeadlessAvaloniaBootstrap.RunOnUiThreadAsync(async () =>
            {
                Application App = Application.Current!;
                int StyleCount = App.Styles.Count;
                int ResourceCount = App.Resources.MergedDictionaries.Count;
                PropertyDetails Property = new PropertyDetails { Landowner = "A", County = "B", FarmNumber = "0012", TractNumber = "34" };
                CutSheetDialog? Dialog = null;
                try
                {
                    App.Resources.MergedDictionaries.Add(new ResourceInclude(ThemeBaseUri) { Source = new Uri("avares://AgGradeDesigner/Themes/AgGradeDesigner.axaml") });
                    App.Styles.Add(new FluentTheme());
                    App.Styles.Add(new StyleInclude(ThemeBaseUri) { Source = new Uri("avares://AgGradeDesigner/Themes/AgGradeDesignerStyles.axaml") });
                    CutSheetDialogViewModel Vm = new CutSheetDialogViewModel(Property);
                    Dialog = new CutSheetDialog { DataContext = Vm };
                    bool IsClosed = false;
                    Dialog.Closed += (_, _) => IsClosed = true;
                    Dialog.Show();
                    await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);

                    List<TextBox> Boxes = Dialog.GetVisualDescendants().OfType<TextBox>().ToList();
                    Assert.Equal(new[] { "A", "B", "0012", "34" }, Boxes.Select(Box => Box.Text));
                    for (int Index = 0; Index < Boxes.Count; Index++)
                        Boxes[Index].Text = " new " + Index;
                    Dialog.GetVisualDescendants().OfType<Button>().Single(Button => Button.Content is "Export").Command!.Execute(null);

                    Assert.True(IsClosed);
                    Assert.True(Vm.Confirmed);
                    Assert.True(Vm.ApplyTo(Property));
                    Assert.Equal(("new 0", "new 1", "new 2", "new 3"), (Property.Landowner, Property.County, Property.FarmNumber, Property.TractNumber));
                    Assert.False(Vm.ApplyTo(Property));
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

        /// <summary>
        /// Verifies the answers survive saving and opening, and a project without any opens with blanks.
        /// </summary>
        [Fact]
        public void Answers_StayWithTheProject
            (
            )
        {
            string FilePath = TempFile.Path(ProjectDocument.FILE_EXTENSION);
            try
            {
                ProjectDocument Project = new ProjectDocument();
                AgDesignSerializer.Save(Project, FilePath);
                Assert.True(AgDesignSerializer.Load(FilePath).Property.IsEmpty);

                // A pasted control character would otherwise stop the project from saving.
                Project.Property.Landowner = "Smith & Sons \"Farm\"\u0001";
                Project.Property.FarmNumber = "0012";
                AgDesignSerializer.Save(Project, FilePath);
                PropertyDetails Loaded = AgDesignSerializer.Load(FilePath).Property;
                Assert.Equal(("Smith & Sons \"Farm\"", "", "0012", ""), (Loaded.Landowner, Loaded.County, Loaded.FarmNumber, Loaded.TractNumber));

                Project.ResetToEmpty();
                Assert.True(Project.Property.IsEmpty);
            }
            finally
            {
                TempFile.DeleteIfExists(FilePath);
            }
        }
    }
}
