using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

using SkiaSharp;

using AgGradeDesigner.Controls;
using AgGradeDesigner.ViewModels;

namespace AgGradeDesigner.Rendering
{
    /// <summary>
    /// Writes the field view and the cross section to PNG and JPEG files.
    /// </summary>
    static public class ViewImageExport
    {
        /// <summary>Extension of a PNG picture.</summary>
        public const string PNG_EXTENSION = ".png";

        /// <summary>Extension of a JPEG picture.</summary>
        public const string JPEG_EXTENSION = ".jpg";

        private const int JPEG_QUALITY = 95;
        private const double BASE_DPI = 96.0;

        // The chart is lines and text, so it is drawn larger than on screen to stay sharp in a document.
        private const double MIN_SLICE_SCALE = 2.0;
        private const double DEFAULT_SLICE_WIDTH = 1000.0;
        private const double DEFAULT_SLICE_HEIGHT = 320.0;
        private const double MIN_SLICE_WIDTH = 480.0;
        private const double MIN_SLICE_HEIGHT = 160.0;

        private static readonly IBrush SliceBackground = new SolidColorBrush(Color.FromRgb(0x1A, 0x1D, 0x1A));
        private static readonly IBrush SliceText = new SolidColorBrush(Color.FromRgb(0xE8, 0xEC, 0xE8));

        /// <summary>
        /// Builds a file name from the project and what the picture shows.
        /// </summary>
        /// <param name="ProjectName">Project name.</param>
        /// <param name="PictureName">What the picture shows. A slice name can hold characters a file name cannot.</param>
        /// <param name="Extension">File extension including the leading dot.</param>
        /// <returns>Suggested file name.</returns>
        static public string SuggestFileName
            (
            string ProjectName,
            string PictureName,
            string Extension
            )
        {
            string Name = $"{ProjectName} {PictureName}";
            return string.Join("-", Name.Split(System.IO.Path.GetInvalidFileNameChars())).Trim() + Extension;
        }

        /// <summary>
        /// Writes the field view as it is on screen, without the panels that float over it.
        /// </summary>
        /// <param name="Viewer">Field viewer.</param>
        /// <param name="Scale">Screen pixels in one layout unit.</param>
        /// <param name="FilePath">File to write. Its extension picks the format.</param>
        static public void SaveView
            (
            Control Viewer,
            double Scale,
            string FilePath
            )
        {
            Save(Viewer, Scale, FilePath);
        }

        /// <summary>
        /// Writes the cross section with its name and a key to its lines.
        /// </summary>
        /// <param name="Slices">Slice panel.</param>
        /// <param name="ChartSize">Size of the chart on screen, or null when it is not on screen.</param>
        /// <param name="Scale">Screen pixels in one layout unit.</param>
        /// <param name="FilePath">File to write. Its extension picks the format.</param>
        static public void SaveSlice
            (
            SlicePaletteViewModel Slices,
            Size? ChartSize,
            double Scale,
            string FilePath
            )
        {
            Size Shown = ChartSize ?? new Size(DEFAULT_SLICE_WIDTH, DEFAULT_SLICE_HEIGHT);
            StackPanel Header = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8.0,
                Margin = new Thickness(12.0, 10.0, 12.0, 6.0)
            };
            Header.Children.Add(Label(Slices.SelectedRow?.Name ?? string.Empty, FontWeight.Bold));
            AddKey(Header, "Existing", SliceChart.OriginalBrush);
            if (Slices.ShowCurrent)
                AddKey(Header, "Current", SliceChart.CurrentBrush);
            if (Slices.ShowProposed)
                AddKey(Header, "Proposed", SliceChart.ProposedBrush);

            // A chart of its own, so the picture never has the pointer's readout on it.
            SliceChart Chart = new SliceChart
            {
                Profile = Slices.Profile,
                Units = Slices.DisplayUnits,
                LockAxes = Slices.LockAxes,
                Width = Math.Max(Shown.Width, MIN_SLICE_WIDTH),
                Height = Math.Max(Shown.Height, MIN_SLICE_HEIGHT)
            };
            StackPanel Picture = new StackPanel { Background = SliceBackground };
            Picture.Children.Add(Header);
            Picture.Children.Add(Chart);
            Picture.Measure(Size.Infinity);
            Picture.Arrange(new Rect(Picture.DesiredSize));

            Save(Picture, Math.Max(Scale, MIN_SLICE_SCALE), FilePath);
        }

        /// <summary>
        /// Adds one line of the chart to the key.
        /// </summary>
        /// <param name="Header">Row that holds the key.</param>
        /// <param name="Name">Name of the surface.</param>
        /// <param name="Brush">Colour of its line.</param>
        private static void AddKey
            (
            StackPanel Header,
            string Name,
            IBrush Brush
            )
        {
            Header.Children.Add(new Rectangle
            {
                Width = 16.0,
                Height = 3.0,
                Fill = Brush,
                Margin = new Thickness(12.0, 0.0, 0.0, 0.0),
                VerticalAlignment = VerticalAlignment.Center
            });
            Header.Children.Add(Label(Name, FontWeight.Normal));
        }

        /// <summary>
        /// Creates a label for the row above the chart.
        /// </summary>
        /// <param name="Value">Label text.</param>
        /// <param name="Weight">Text weight.</param>
        /// <returns>Label.</returns>
        private static TextBlock Label
            (
            string Value,
            FontWeight Weight
            )
        {
            return new TextBlock
            {
                Text = Value,
                FontSize = 12.0,
                FontWeight = Weight,
                Foreground = SliceText,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        /// <summary>
        /// Draws a control and writes the picture.
        /// </summary>
        /// <param name="Source">Control that has been laid out.</param>
        /// <param name="Scale">Pixels in one layout unit.</param>
        /// <param name="FilePath">File to write. Its extension picks the format.</param>
        /// <exception cref="InvalidOperationException">There is nothing to draw, or the picture could not be made.</exception>
        private static void Save
            (
            Control Source,
            double Scale,
            string FilePath
            )
        {
            // Rounded down like the viewer's own frames, so there is no unpainted line along the edge.
            PixelSize Pixels = new PixelSize((int)(Math.Floor(Source.Bounds.Width) * Scale), (int)(Math.Floor(Source.Bounds.Height) * Scale));
            if (Pixels.Width < 1 || Pixels.Height < 1)
                throw new InvalidOperationException("There is no view on screen to export.");

            using RenderTargetBitmap Target = new RenderTargetBitmap(Pixels, new Vector(BASE_DPI * Scale, BASE_DPI * Scale));
            Target.Render(Source);
            using MemoryStream Png = new MemoryStream();
            Target.Save(Png);
            byte[] Bytes = Encode(Png.ToArray(), System.IO.Path.GetExtension(FilePath));
            File.WriteAllBytes(FilePath, Bytes);
        }

        /// <summary>
        /// Turns a drawn picture into the bytes of the file.
        /// </summary>
        /// <param name="Png">Picture as PNG bytes.</param>
        /// <param name="Extension">File extension including the leading dot.</param>
        /// <returns>PNG or JPEG bytes. Both are opaque, because JPEG has no transparency.</returns>
        /// <exception cref="InvalidOperationException">The picture could not be read or written.</exception>
        static public byte[] Encode
            (
            byte[] Png,
            string Extension
            )
        {
            using SKBitmap Drawn = SKBitmap.Decode(Png)
                ?? throw new InvalidOperationException("The picture could not be drawn.");
            using SKBitmap Opaque = new SKBitmap(new SKImageInfo(Drawn.Width, Drawn.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
            using (SKCanvas Canvas = new SKCanvas(Opaque))
            {
                Canvas.Clear(SKColors.Black);
                Canvas.DrawBitmap(Drawn, 0, 0);
            }

            bool IsJpeg = string.Equals(Extension, JPEG_EXTENSION, StringComparison.OrdinalIgnoreCase);
            using SKImage Image = SKImage.FromBitmap(Opaque);
            using SKData Data = Image.Encode(IsJpeg ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, JPEG_QUALITY)
                ?? throw new InvalidOperationException("The picture could not be written.");
            return Data.ToArray();
        }
    }
}
