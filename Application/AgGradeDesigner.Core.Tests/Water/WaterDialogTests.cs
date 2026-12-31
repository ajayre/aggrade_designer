using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Persistence;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Core.Water;
using AgGradeDesigner.ViewModels;

namespace AgGradeDesigner.Core.Tests.Water
{
    /// <summary>
    /// The storm, the soil and the curve number in the Water dialog.
    /// </summary>
    public sealed class WaterDialogTests
    {
        /// <summary>
        /// The curve numbers are those of TR-55 for newly graded ground, moved for dry and wet ground, and each finds its choice again.
        /// </summary>
        [Theory]
        [InlineData(SoilType.Sand, 58u, 77u, 89u)]
        [InlineData(SoilType.SandyLoam, 58u, 77u, 89u)]
        [InlineData(SoilType.Loam, 72u, 86u, 93u)]
        [InlineData(SoilType.SiltLoam, 72u, 86u, 93u)]
        [InlineData(SoilType.SandyClayLoam, 81u, 91u, 96u)]
        [InlineData(SoilType.Clay, 87u, 94u, 97u)]
        public void CurveNumber_ComesFromSoilAndWetness
            (
            SoilType Soil,
            uint Dry,
            uint Normal,
            uint Wet
            )
        {
            foreach ((SoilWetness Wetness, uint Expected) in new[] { (SoilWetness.Dry, Dry), (SoilWetness.Normal, Normal), (SoilWetness.Wet, Wet) })
            {
                Assert.Equal(Expected, SoilRunoff.CurveNumber(Soil, Wetness));
                (SoilType Found, SoilWetness Same) = SoilRunoff.Find(Expected)!.Value;
                Assert.Equal(Wetness, Same);
                Assert.Equal(Expected, SoilRunoff.CurveNumber(Found, Same));
            }

            Assert.Equal((SoilType.Loam, SoilWetness.Normal), SoilRunoff.Find(85));
            Assert.Null(SoilRunoff.Find(65));
        }

        /// <summary>
        /// Half an inch can be typed. Soil and wetness set the curve number, and a typed one shows its soil and wetness.
        /// </summary>
        [Fact]
        public void Dialog_TakesHalfAnInch_AndSoil
            (
            )
        {
            WaterDialogViewModel Dialog = new WaterDialogViewModel(new WaterSettings(), DisplayUnitSystem.Imperial);
            Assert.Equal("2", Dialog.PondingRainfallDisplay);
            Assert.Equal(SoilType.Loam, Dialog.Soil!.Soil);
            Assert.Equal(SoilWetness.Normal, Dialog.Wetness!.Wetness);
            Assert.Equal("85", Dialog.PondingCurveNumberDisplay);
            Dialog.OkCommand.Execute(null);
            Assert.True(Dialog.Confirmed);
            Assert.True(Dialog.ToWaterSettings().MatchesHydrologySettings(new WaterSettings()));

            Dialog.PondingRainfallDisplay = "0.5";
            Assert.StartsWith("About 2% ", Dialog.RunoffText, StringComparison.Ordinal);
            Dialog.Wetness = Dialog.WetnessOptions[2];
            Assert.Equal("93", Dialog.PondingCurveNumberDisplay);
            Assert.StartsWith("About 22% ", Dialog.RunoffText, StringComparison.Ordinal);
            Dialog.Soil = Dialog.SoilOptions[0];
            Assert.Equal("89", Dialog.PondingCurveNumberDisplay);
            Dialog.OkCommand.Execute(null);
            Assert.Equal(12.7, Dialog.ToWaterSettings().PondingRainfallMm);
            Assert.Equal(89u, Dialog.ToWaterSettings().PondingCurveNumber);

            Dialog.PondingCurveNumberDisplay = "65";
            Assert.Null(Dialog.Soil);
            Assert.Null(Dialog.Wetness);
            Assert.Equal("All of this rain soaks in.", Dialog.RunoffText);
            Dialog.PondingCurveNumberDisplay = "94";
            Assert.Equal(SoilType.ClayLoam, Dialog.Soil!.Soil);
            Dialog.PondingRainfallDisplay = "half";
            Assert.Equal("", Dialog.RunoffText);
        }

        /// <summary>
        /// Every soil is in the list, and the one that was chosen comes back although others have the same curve number.
        /// </summary>
        [Fact]
        public void ChosenSoil_ComesBack
            (
            )
        {
            WaterDialogViewModel Dialog = new WaterDialogViewModel(new WaterSettings(), DisplayUnitSystem.Imperial);
            Assert.Equal(Enum.GetValues<SoilType>(), Dialog.SoilOptions.Select(Each => Each.Soil));
            Dialog.Soil = Dialog.SoilOptions.First(Each => Each.Soil == SoilType.SiltyClay);
            Dialog.Wetness = Dialog.WetnessOptions.First(Each => Each.Wetness == SoilWetness.Wet);
            Dialog.OkCommand.Execute(null);

            ProjectDocument Project = new ProjectDocument();
            Project.Water.Settings = Dialog.ToWaterSettings();
            string File = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".agproject");
            try
            {
                AgDesignSerializer.Save(Project, File);
                WaterDialogViewModel Again = new WaterDialogViewModel(AgDesignSerializer.Load(File).Water.Settings, DisplayUnitSystem.Imperial);
                Assert.Equal(SoilType.SiltyClay, Again.Soil!.Soil);
                Assert.Equal(SoilWetness.Wet, Again.Wetness!.Wetness);
                Assert.Equal("97", Again.PondingCurveNumberDisplay);
            }
            finally
            {
                System.IO.File.Delete(File);
            }
        }
    }
}
