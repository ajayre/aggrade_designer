using System.Globalization;

using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Units;

using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace AgGradeDesigner.Rendering
{
    /// <summary>
    /// One color of the ditches in 3D.
    /// </summary>
    /// <param name="Fill">Color.</param>
    /// <param name="Text">Depths it stands for, with their unit.</param>
    public sealed record DitchDepthKey(IBrush Fill, string Text);

    /// <summary>
    /// Colors of the ditches in 3D, by depth.
    /// </summary>
    public static class DitchDepthColors
    {
        /// <summary>Depths where one color ends and the next starts, in metres: 0.5, 1 and 1.5 ft.</summary>
        private static readonly double[] LimitsM = [0.1524, 0.3048, 0.4572];

        /// <summary>Fill of each band, the shallow one first. They belong to no thread.</summary>
        public static readonly IReadOnlyList<IBrush> Fills =
        [
            new ImmutableSolidColorBrush(Color.FromRgb(255, 236, 110)),
            new ImmutableSolidColorBrush(Color.FromRgb(255, 160, 30)),
            new ImmutableSolidColorBrush(Color.FromRgb(226, 44, 30)),
            new ImmutableSolidColorBrush(Color.FromRgb(150, 30, 190)),
        ];

        /// <summary>
        /// Finds the band a depth is in.
        /// </summary>
        /// <param name="DepthM">Depth in metres.</param>
        /// <returns>Index in <see cref="Fills"/>.</returns>
        public static int BandOf
            (
            double DepthM
            )
        {
            // A ditch at the deepest it may be is not over it.
            int Band = 0;
            while ((Band < LimitsM.Length) && (DepthM > LimitsM[Band] + 0.005))
                Band++;
            return Band;
        }

        /// <summary>
        /// Lists the colors with their depths.
        /// </summary>
        /// <param name="Units">Units of the depths.</param>
        /// <returns>One row for each color, the shallow one first.</returns>
        public static IReadOnlyList<DitchDepthKey> KeyFor
            (
            DisplayUnitSystem Units
            )
        {
            string Depth(int Limit) => FeatureLengthFormat.ToDisplay(LimitsM[Limit], Units).ToString("0.##", CultureInfo.InvariantCulture);
            string Unit = FeatureLengthFormat.UnitLabel(Units);
            return
            [
                new DitchDepthKey(Fills[0], $"up to {Depth(0)} {Unit}"),
                new DitchDepthKey(Fills[1], $"{Depth(0)} to {Depth(1)} {Unit}"),
                new DitchDepthKey(Fills[2], $"{Depth(1)} to {Depth(2)} {Unit}"),
                new DitchDepthKey(Fills[3], "deeper, through unfinished road"),
            ];
        }
    }
}
