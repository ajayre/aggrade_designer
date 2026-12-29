using System.Runtime.InteropServices;

using Avalonia;
using Avalonia.Controls;

namespace AgGradeDesigner.Helpers
{
    /// <summary>
    /// Sizes a window by what is visible on screen. Windows counts invisible resize borders as part of a window,
    /// so setting its size directly leaves it looking slightly too small.
    /// </summary>
    static internal class WindowSizer
    {
        /// <summary>Asks for the edges of a window as they appear on screen.</summary>
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

        /// <summary>Leaves the window's place in front of or behind other windows alone.</summary>
        private const uint SWP_NOZORDER = 0x0004;

        /// <summary>
        /// Moves and resizes a window
        /// </summary>
        /// <param name="Target">Window to change</param>
        /// <param name="Visible">Visible area it should cover, title bar included, in screen pixels</param>
        static public void SetVisibleBounds
            (
            Window Target,
            PixelRect Visible
            )
        {
            if (!OperatingSystem.IsWindows()) return;

            IntPtr Handle = Target.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (!GetWindowRect(Handle, out NativeRect Whole)) return;
            if (DwmGetWindowAttribute(Handle, DWMWA_EXTENDED_FRAME_BOUNDS, out NativeRect Shown, Marshal.SizeOf<NativeRect>()) != 0) return;

            // Grow the requested area by the invisible border on each side.
            int Left = Visible.X - (Shown.Left - Whole.Left);
            int Top = Visible.Y - (Shown.Top - Whole.Top);
            int Right = Visible.Right + (Whole.Right - Shown.Right);
            int Bottom = Visible.Bottom + (Whole.Bottom - Shown.Bottom);
            SetWindowPos(Handle, IntPtr.Zero, Left, Top, Right - Left, Bottom - Top, SWP_NOZORDER);
        }

        /// <summary>
        /// Reads a window's edges, including its invisible borders
        /// </summary>
        /// <param name="Handle">Native window</param>
        /// <param name="Bounds">Edges in screen pixels</param>
        /// <returns>False when the window does not exist</returns>
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static private extern bool GetWindowRect(IntPtr Handle, out NativeRect Bounds);

        /// <summary>
        /// Moves and resizes a native window
        /// </summary>
        /// <param name="Handle">Native window</param>
        /// <param name="InsertAfter">Not used with <see cref="SWP_NOZORDER"/></param>
        /// <param name="X">Left edge in screen pixels</param>
        /// <param name="Y">Top edge in screen pixels</param>
        /// <param name="Width">Width in screen pixels</param>
        /// <param name="Height">Height in screen pixels</param>
        /// <param name="Flags">SWP options</param>
        /// <returns>True when it worked</returns>
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static private extern bool SetWindowPos(IntPtr Handle, IntPtr InsertAfter, int X, int Y, int Width, int Height, uint Flags);

        /// <summary>
        /// Reads a window's edges as drawn by the desktop
        /// </summary>
        /// <param name="Handle">Native window</param>
        /// <param name="Attribute">Attribute to read</param>
        /// <param name="Value">Edges in screen pixels</param>
        /// <param name="Size">Size of the value in bytes</param>
        /// <returns>Zero when it worked</returns>
        [DllImport("dwmapi.dll")]
        static private extern int DwmGetWindowAttribute(IntPtr Handle, int Attribute, out NativeRect Value, int Size);

        /// <summary>
        /// Rectangle layout used by Windows.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            /// <summary>Left edge.</summary>
            public int Left;

            /// <summary>Top edge.</summary>
            public int Top;

            /// <summary>Right edge.</summary>
            public int Right;

            /// <summary>Bottom edge.</summary>
            public int Bottom;
        }
    }
}
