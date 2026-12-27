using AgGradeDesigner.Rendering;

using SkiaSharp;

namespace AgGradeDesigner.Core.Tests.Export
{
    /// <summary>
    /// Checks the picture files of the field view and the cross section.
    /// </summary>
    public sealed class ViewImageExportTests
    {
        /// <summary>
        /// Verifies the extension picks the format, and see-through parts come out black in both.
        /// </summary>
        /// <param name="Extension">File extension.</param>
        /// <param name="Expected">Format the file must have.</param>
        [Theory]
        [InlineData(".png", SKEncodedImageFormat.Png)]
        [InlineData(".jpg", SKEncodedImageFormat.Jpeg)]
        [InlineData(".JPG", SKEncodedImageFormat.Jpeg)]
        public void Encode_WritesFormatOfExtension
            (
            string Extension,
            SKEncodedImageFormat Expected
            )
        {
            using SKBitmap Source = new SKBitmap(32, 16, SKColorType.Bgra8888, SKAlphaType.Premul);
            Source.Erase(SKColors.Transparent);
            Source.Erase(SKColors.Red, new SKRectI(16, 0, 32, 16));
            using SKImage Image = SKImage.FromBitmap(Source);
            using SKData Png = Image.Encode(SKEncodedImageFormat.Png, 100);

            byte[] Written = ViewImageExport.Encode(Png.ToArray(), Extension);

            using SKCodec Codec = SKCodec.Create(new MemoryStream(Written));
            Assert.Equal(Expected, Codec.EncodedFormat);
            using SKBitmap Read = SKBitmap.Decode(Written);
            Assert.Equal((32, 16), (Read.Width, Read.Height));
            Assert.InRange(Read.GetPixel(4, 8).Red, 0, 8);
            Assert.Equal(255, Read.GetPixel(4, 8).Alpha);
            Assert.InRange(Read.GetPixel(28, 8).Red, 245, 255);
        }

        /// <summary>
        /// Verifies a slice name with characters a file name cannot hold still gives a usable name.
        /// </summary>
        [Fact]
        public void SuggestFileName_ReplacesInvalidCharacters
            (
            )
        {
            Assert.Equal("Shop 2 3D view.png", ViewImageExport.SuggestFileName("Shop 2", "3D view", ".png"));
            Assert.Equal("Shop 2 N-S.jpg", ViewImageExport.SuggestFileName("Shop 2", "N/S", ".jpg"));
        }
    }
}
