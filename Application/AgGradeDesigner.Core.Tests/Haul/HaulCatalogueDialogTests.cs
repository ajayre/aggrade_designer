using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Tests.Import;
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
        /// Verifies the sidebar lists Plan, Speeds and Pivot,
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
                new[] { "Plan", "Speeds", "Pivot" },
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

        /// <summary>
        /// The biggest step between lanes is shown and typed in inches, and reaches the haul engine in millimetres.
        /// </summary>
        [Fact]
        public void Dialog_SetsTheBiggestStepBetweenLanes
            (
            )
        {
            HaulDialogViewModel Dialog = new HaulDialogViewModel(new HaulSettings(), DisplayUnitSystem.Imperial);
            Assert.Equal("12", Dialog.Row("MaxStepMm").Text);
            Dialog.Row("MaxStepMm").Text = "6";
            Assert.Null(Dialog.TryCommit());
            HaulSettings Settings = Dialog.ToHaulSettings();
            Assert.Equal(152.4, Settings.MaxStepMm, 6);
            Assert.Equal(152.4, HaulOptionsBuilder.Build(ImportHandoffProjectFactory.CreateDesignAgdProject(), Settings, "field.agd").MaxStepMm, 6);

            Dialog.Row("MaxStepMm").Text = "-1";
            Assert.Equal("The biggest step between lanes must be zero or more.", Dialog.TryCommit());
        }
    }
}
