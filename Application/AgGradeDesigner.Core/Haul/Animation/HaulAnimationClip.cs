using SkiaSharp;

namespace AgGradeDesigner.Core.Haul.Animation
{
    /// <summary>
    /// A generated animation. Its frames are PNG pictures in a temporary file that is deleted on dispose.
    /// </summary>
    public sealed class HaulAnimationClip : IDisposable
    {
        /// <summary>Buffer size of the temporary file.</summary>
        private const int FILE_BUFFER_BYTES = 1 << 20;

        /// <summary>Guards the file and the frame list.</summary>
        private readonly object _Gate = new object();

        /// <summary>Temporary file with the frames one after another.</summary>
        private readonly FileStream _File;

        /// <summary>Place of each frame in the file.</summary>
        private readonly List<(long Start, int Length)> _Frames = new List<(long Start, int Length)>();

        /// <summary>Whether the file is closed and gone.</summary>
        private bool _Disposed;

        /// <summary>
        /// Starts an empty animation.
        /// </summary>
        /// <param name="Settings">Settings it is made with.</param>
        /// <param name="Width">Frame width in pixels.</param>
        /// <param name="Height">Frame height in pixels.</param>
        public HaulAnimationClip
            (
            HaulAnimationSettings Settings,
            int Width,
            int Height
            )
        {
            this.Settings = Settings;
            this.Width = Width;
            this.Height = Height;
            _File = new FileStream(
                Path.Combine(Path.GetTempPath(), $"AgGradeAnimation-{Guid.NewGuid():N}.tmp"),
                FileMode.CreateNew,
                FileAccess.ReadWrite,
                FileShare.None,
                FILE_BUFFER_BYTES,
                FileOptions.DeleteOnClose);
        }

        /// <summary>Settings the animation was made with.</summary>
        public HaulAnimationSettings Settings { get; }

        /// <summary>Frame width in pixels.</summary>
        public int Width { get; }

        /// <summary>Frame height in pixels.</summary>
        public int Height { get; }

        /// <summary>Number of frames.</summary>
        public int FrameCount
        {
            get
            {
                lock (_Gate)
                    return _Frames.Count;
            }
        }

        /// <summary>
        /// Adds a frame at the end.
        /// </summary>
        /// <param name="Png">PNG picture.</param>
        public void Append
            (
            byte[] Png
            )
        {
            lock (_Gate)
            {
                _File.Seek(0, SeekOrigin.End);
                _Frames.Add((_File.Position, Png.Length));
                _File.Write(Png);
            }
        }

        /// <summary>
        /// Shows the last frame again. The repeats take no more space in the temporary file.
        /// </summary>
        /// <param name="Times">Number of repeats.</param>
        public void RepeatLast
            (
            int Times
            )
        {
            lock (_Gate)
                _Frames.AddRange(Enumerable.Repeat(_Frames[^1], Times));
        }

        /// <summary>
        /// Reads the PNG picture of a frame.
        /// </summary>
        /// <param name="Frame">Frame, from 0.</param>
        /// <returns>PNG picture.</returns>
        public byte[] ReadPng
            (
            int Frame
            )
        {
            lock (_Gate)
            {
                ObjectDisposedException.ThrowIf(_Disposed, this);
                (long Start, int Length) = _Frames[Frame];
                byte[] Png = new byte[Length];
                _File.Seek(Start, SeekOrigin.Begin);
                _File.ReadExactly(Png);
                return Png;
            }
        }

        /// <summary>
        /// Reads a frame as pixels.
        /// </summary>
        /// <param name="Frame">Frame, from 0.</param>
        /// <returns>The frame in BGRA order. The caller disposes it.</returns>
        public SKBitmap ReadFrame
            (
            int Frame
            )
        {
            SKImageInfo Layout = new SKImageInfo(Width, Height, SKColorType.Bgra8888, Settings.IsTransparent ? SKAlphaType.Premul : SKAlphaType.Opaque);
            return SKBitmap.Decode(ReadPng(Frame), Layout)
                ?? throw new InvalidDataException("An animation frame could not be read.");
        }

        /// <summary>
        /// Closes and deletes the temporary file.
        /// </summary>
        public void Dispose
            (
            )
        {
            lock (_Gate)
            {
                _Disposed = true;
                _File.Dispose();
            }
        }
    }
}
