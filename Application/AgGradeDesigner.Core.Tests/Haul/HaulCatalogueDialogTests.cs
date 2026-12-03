using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.ViewModels;

namespace AgGradeDesigner.Core.Tests.Haul
{
    /// <summary>
    /// Checks the haul dialog follows the library catalogue: sidebar order and tooltips.
    /// </summary>
    public sealed class HaulCatalogueDialogTests
    {
        /// <summary>Where the text dump of the dialog is left for the task report.</summary>
        private const string LAYOUT_PATH =
            @"C:\Users\andy\source\haul-profiles\output\profiles\T14\haul-dialog-layout.txt";

        /// <summary>
        /// Verifies the sidebar lists Plan, Field, Machine, Optimization, Pivot, and Ponding,
        /// Plan starts selected, and every tooltip is the catalogue sentence.
        /// </summary>
        [Fact]
        public void Dialog_FollowsCatalogueOrderAndDescriptions
            (
            )
        {
            HaulDialogViewModel Dialog = new HaulDialogViewModel(new HaulSettings(), DisplayUnitSystem.Imperial);
            string[] Titles = Dialog.Groups.Select(Group => Group.Title).ToArray();
            Assert.Equal(
                new[]
                {
                    "Plan",
                    "Field",
                    "Machine",
                    "Advanced optimisation",
                    "Pivot",
                    "Ponding"
                },
                Titles);

            Assert.Same(Dialog.Groups[0], Dialog.SelectedGroup);
            foreach (HaulSettingGroupViewModel Group in Dialog.Groups)
            {
                Assert.Equal(ReferenceEquals(Group, Dialog.SelectedGroup), Group.IsSelected);
                Assert.NotEmpty(Group.Rows);
                foreach (HaulSettingRowViewModel Row in Group.Rows)
                    Assert.Equal(HaulCatalogueText.Description(Row.CatalogueName), Row.Description);
            }

            Assert.DoesNotContain(Dialog.Groups, Group => Group.Title is "Diesel" or "Roads and pads" or "Output and images" or "Debug");
            Assert.Equal(HaulCatalogueText.Description("ScraperCapacityLcy"), new EquipmentSettingsEditor().ScraperCapacityDescription);
            Assert.Equal(HaulCatalogueText.Description("Diesel.MaxFuelGalPerHour"), new DieselSettingsEditor().MaxFuelDescription);

            Directory.CreateDirectory(Path.GetDirectoryName(LAYOUT_PATH)!);
            File.WriteAllText(LAYOUT_PATH, Dialog.DescribeLayout());
        }
    }
}
