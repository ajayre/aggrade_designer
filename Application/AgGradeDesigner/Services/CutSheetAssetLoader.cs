using AgGradeDesigner.Core.Export.CutSheet;

using Avalonia.Platform;

namespace AgGradeDesigner.Services
{
    /// <summary>
    /// Loads the fonts and the logo that the cut sheet is drawn with.
    /// </summary>
    static public class CutSheetAssetLoader
    {
        /// <summary>Folder of the font the application itself uses.</summary>
        private const string FONT_FOLDER = "avares://Avalonia.Fonts.Inter/Assets/";

        /// <summary>Logo in the main window.</summary>
        private const string LOGO = "avares://AgGradeDesigner/Assets/AgGrade-Logo.png";

        /// <summary>
        /// Loads the files.
        /// </summary>
        /// <returns>Fonts and logo.</returns>
        static public CutSheetAssets Load
            (
            )
        {
            return new CutSheetAssets
            {
                RegularFont = Read(FONT_FOLDER + "Inter-Regular.ttf"),
                SemiBoldFont = Read(FONT_FOLDER + "Inter-SemiBold.ttf"),
                BoldFont = Read(FONT_FOLDER + "Inter-Bold.ttf"),
                LogoPng = ReadLogo()
            };
        }

        /// <summary>
        /// Reads the AgGrade logo.
        /// </summary>
        /// <returns>PNG picture with a see-through background, or null when it is missing.</returns>
        static public byte[]? ReadLogo
            (
            )
        {
            return Read(LOGO);
        }

        /// <summary>
        /// Reads one file.
        /// </summary>
        /// <param name="Address">Address inside the application.</param>
        /// <returns>Contents, or null when it is missing. The cut sheet has a fallback for each.</returns>
        static private byte[]? Read
            (
            string Address
            )
        {
            Uri Place = new Uri(Address);
            if (!AssetLoader.Exists(Place))
                return null;

            using Stream Source = AssetLoader.Open(Place);
            using MemoryStream Copy = new MemoryStream();
            Source.CopyTo(Copy);
            return Copy.ToArray();
        }
    }
}
