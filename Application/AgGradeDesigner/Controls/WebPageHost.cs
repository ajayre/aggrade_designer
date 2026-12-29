using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

using Microsoft.Web.WebView2.Core;

namespace AgGradeDesigner.Controls
{
    /// <summary>
    /// Shows a web page inside a window using the Microsoft Edge WebView2 Runtime, which is part of Windows 11.
    /// The browser lives in a native child window that Avalonia creates, moves and destroys with this control.
    /// </summary>
    public sealed class WebPageHost : NativeControlHost
    {
        /// <summary>Native window the browser is placed in, or null while it does not exist.</summary>
        private IPlatformHandle? _NativeWindow;

        /// <summary>Running browser, or null before it starts and after it closes.</summary>
        private CoreWebView2Controller? _Controller;

        /// <summary>Window whose movements the browser is told about.</summary>
        private Window? _Window;

        /// <summary>
        /// Starts the browser. Call it once the window is open.
        /// </summary>
        /// <param name="DataFolder">Folder for the browser's private files. It must be writable.</param>
        /// <returns>The browser, or null when the window closed while it was starting.</returns>
        public async Task<CoreWebView2?> StartAsync
            (
            string DataFolder
            )
        {
            IPlatformHandle NativeWindow = _NativeWindow ?? throw new InvalidOperationException("The window is not open yet.");
            CoreWebView2Environment BrowserEnvironment = await CoreWebView2Environment.CreateAsync(userDataFolder: DataFolder);
            if (_NativeWindow != NativeWindow) return null;

            CoreWebView2Controller Controller = await BrowserEnvironment.CreateCoreWebView2ControllerAsync(NativeWindow.Handle);
            if (_NativeWindow != NativeWindow)
            {
                // The window closed during the wait, so nothing else would ever close this browser.
                Controller.Close();
                return null;
            }

            _Controller = Controller;
            _Window = TopLevel.GetTopLevel(this) as Window;
            if (_Window != null)
            {
                _Window.PositionChanged += OnWindowMoved;
                _Window.ScalingChanged += OnScalingChanged;
            }

            FitBrowser();
            Controller.IsVisible = true;
            return Controller.CoreWebView2;
        }

        /// <inheritdoc/>
        protected override IPlatformHandle CreateNativeControlCore
            (
            IPlatformHandle Parent
            )
        {
            _NativeWindow = base.CreateNativeControlCore(Parent);
            return _NativeWindow;
        }

        /// <inheritdoc/>
        protected override void DestroyNativeControlCore
            (
            IPlatformHandle Control
            )
        {
            if (_Window != null)
            {
                _Window.PositionChanged -= OnWindowMoved;
                _Window.ScalingChanged -= OnScalingChanged;
                _Window = null;
            }

            // The browser must close before the native window that holds it.
            _Controller?.Close();
            _Controller = null;
            _NativeWindow = null;
            base.DestroyNativeControlCore(Control);
        }

        /// <summary>
        /// Resizes the browser with the control.
        /// </summary>
        /// <param name="e">Property change details.</param>
        protected override void OnPropertyChanged
            (
            AvaloniaPropertyChangedEventArgs e
            )
        {
            base.OnPropertyChanged(e);
            if (e.Property == BoundsProperty) FitBrowser();
        }

        /// <summary>
        /// Makes the browser fill the native window. The browser measures in screen pixels.
        /// </summary>
        private void FitBrowser
            (
            )
        {
            if (_Controller == null) return;

            double Scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            _Controller.Bounds = new System.Drawing.Rectangle(
                0,
                0,
                (int)Math.Ceiling(Bounds.Width * Scale),
                (int)Math.Ceiling(Bounds.Height * Scale));
        }

        /// <summary>
        /// Tells the browser that the window moved, so its tooltips open in the right place.
        /// </summary>
        /// <param name="sender">Window that moved.</param>
        /// <param name="e">New position.</param>
        private void OnWindowMoved
            (
            object? sender,
            PixelPointEventArgs e
            )
        {
            _Controller?.NotifyParentWindowPositionChanged();
        }

        /// <summary>
        /// Refits the browser when the window moves to a screen with different scaling.
        /// </summary>
        /// <param name="sender">Window whose scaling changed.</param>
        /// <param name="e">Event details.</param>
        private void OnScalingChanged
            (
            object? sender,
            EventArgs e
            )
        {
            FitBrowser();
        }
    }
}
