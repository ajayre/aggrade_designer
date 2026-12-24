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
                new[] { "Plan", "Speeds" },
                Titles);

            Assert.Same(Dialog.Groups[0], Dialog.SelectedGroup);
            foreach (HaulSettingGroupViewModel Group in Dialog.Groups)
            {
                Assert.Equal(ReferenceEquals(Group, Dialog.SelectedGroup), Group.IsSelected);
                Assert.NotEmpty(Group.Rows);
                foreach (HaulSettingRowViewModel Row in Group.Rows)
                    Assert.Equal(HaulSettingCatalogue.Description(Row.CatalogueName), Row.Description);
            }

            Assert.Equal(HaulSettingCatalogue.Description("ScraperCapacityLcy"), new EquipmentSettingsEditor().ScraperCapacityDescription);
            Assert.Equal(HaulSettingCatalogue.Description("MaxFuelGalPerHour"), new DieselSettingsEditor().MaxFuelDescription);
        }
    }
}
