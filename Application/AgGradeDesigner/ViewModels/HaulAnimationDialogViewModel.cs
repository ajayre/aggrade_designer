using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Haul.Animation;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Services;

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using SkiaSharp;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// Haul animation settings with a live preview, generation, playback and export (HAUL-SPEC §7.4.46).
    /// </summary>
    public sealed partial class HaulAnimationDialogViewModel : ViewModelBase
    {
        /// <summary>Preview width in pixels.</summary>
        private const int PREVIEW_WIDTH = 960;

        /// <summary>Preview height in pixels.</summary>
        private const int PREVIEW_HEIGHT = 540;

        /// <summary>Screen resolution of a frame, where one frame pixel is one drawing unit.</summary>
        private const double FRAME_DPI = 96.0;

        /// <summary>Percent per 1.0 of the animation settings.</summary>
        private const double PERCENT = 100.0;

        /// <summary>Height scale shown when the height exaggeration is 0. Same as the 3D view.</summary>
        private const double UNEXAGGERATED = 1.0;

        /// <summary>Settings used to draw, which start a new preview when they change.</summary>
        private static readonly HashSet<string> SettingNames = new HashSet<string>
        {
            nameof(IsThreeD), nameof(UseAtlasColors), nameof(CameraDirectionDeg), nameof(CameraHeightDeg), nameof(IsRotating), nameof(RotationSpeed),
            nameof(LightDirectionDeg), nameof(LightHeightDeg), nameof(LightIntensity), nameof(LightColor), nameof(HeightExaggeration), nameof(BlockDepth),
            nameof(IsTransparent), nameof(BackgroundColor), nameof(ShowSatellite), nameof(ShowHaulNumber), nameof(ShowTime), nameof(ShowCut), nameof(ShowNorthArrow), nameof(ShowLogo), nameof(OmitLandplane), nameof(LengthSeconds), nameof(HoldFinalFrame)
        };

        /// <summary>Satellite tile downloads. Shared by all dialogs, so opening one again does not download again.</summary>
        private static readonly SatelliteTileService SatelliteTiles = new SatelliteTileService();

        /// <summary>AgGrade logo, read the first time a frame needs it.</summary>
        private static readonly Lazy<HaulAnimationLogo?> Logo = new Lazy<HaulAnimationLogo?>(
            () => CutSheetAssetLoader.ReadLogo() is byte[] Png ? new HaulAnimationLogo(Png) : null);

        /// <summary>Haul plan being animated.</summary>
        private readonly HaulData _Data;

        /// <summary>Steps and labels of the plan.</summary>
        private readonly HaulAnimationTimeline _Timeline;

        /// <summary>Units of the volume label.</summary>
        private readonly DisplayUnitSystem _Units = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;

        /// <summary>Moves the playback on.</summary>
        private readonly DispatcherTimer _PlayTimer;

        /// <summary>Time since the last playback move.</summary>
        private readonly Stopwatch _PlayClock = new Stopwatch();

        /// <summary>Ground used by the preview. Only the frame worker touches it.</summary>
        private HaulAnimationGround? _PreviewGround;

        /// <summary>Renderer used by the preview. Only the frame worker touches it.</summary>
        private HaulAnimationRenderer? _PreviewRenderer;

        /// <summary>Generated animation, if there is one.</summary>
        private HaulAnimationClip? _Clip;

        /// <summary>Satellite imagery, once it has been downloaded.</summary>
        private HaulAnimationImagery? _Imagery;

        /// <summary>Download of the satellite imagery, once it has been started.</summary>
        private Task<HaulAnimationImagery>? _ImageryTask;

        /// <summary>Stops the download of the satellite imagery when the dialog closes.</summary>
        private readonly CancellationTokenSource _ImageryCts = new CancellationTokenSource();

        /// <summary>Stops the generation or export under way.</summary>
        private CancellationTokenSource? _WorkCts;

        /// <summary>Whether a new frame has been asked for.</summary>
        private bool _FrameWanted;

        /// <summary>Whether the frame worker is running.</summary>
        private bool _FramePumpRunning;

        /// <summary>Whether the dialog has closed.</summary>
        private bool _Closed;

        /// <summary>
        /// Starts with the settings given.
        /// </summary>
        /// <param name="Data">Haul plan.</param>
        /// <param name="Initial">Settings to start with.</param>
        public HaulAnimationDialogViewModel
            (
            HaulData Data,
            HaulAnimationSettings Initial
            )
        {
            _Data = Data;
            _Timeline = new HaulAnimationTimeline(Data, _Units);
            _IsThreeD = Initial.IsThreeD;
            _UseAtlasColors = Initial.UseAtlasColors;
            _CameraDirectionDeg = Initial.CameraDirectionDeg;
            _CameraHeightDeg = Initial.CameraHeightDeg;
            _IsRotating = Initial.IsRotating;
            _RotationSpeed = Initial.RotationDegPerSecond;
            _LightDirectionDeg = Initial.LightDirectionDeg;
            _LightHeightDeg = Initial.LightHeightDeg;
            _LightIntensity = Initial.LightIntensity * PERCENT;
            _LightColor = ToAvalonia(Initial.LightColor);
            _HeightExaggeration = Initial.HeightExaggeration;
            _BlockDepth = Initial.BlockDepth * PERCENT;
            _IsTransparent = Initial.IsTransparent;
            _BackgroundColor = ToAvalonia(Initial.BackgroundColor);
            _ShowSatellite = Initial.ShowSatellite;
            _ShowHaulNumber = Initial.ShowHaulNumber;
            _ShowTime = Initial.ShowTime;
            _ShowCut = Initial.ShowCut;
            _ShowNorthArrow = Initial.ShowNorthArrow;
            _ShowLogo = Initial.ShowLogo;
            _OmitLandplane = Initial.OmitLandplane;
            _LengthSeconds = (decimal)Initial.LengthSeconds;
            _HoldFinalFrame = Initial.HoldFinalFrame;

            _PlayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0 / HaulAnimationTimeline.FRAMES_PER_SECOND) };
            _PlayTimer.Tick += (_, _) => AdvancePlayback();
            RequestFrame();
            if (ShowSatellite)
                _ = ShowImageryAsync();
        }

        /// <summary>Asks the user where to save the video. Receives the allowed extensions and returns the path, or null.</summary>
        public Func<IReadOnlyList<string>, Task<string?>>? PickSavePath { get; set; }

        /// <summary>Whether to animate the 3D view.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsTwoD))]
        private bool _IsThreeD;

        /// <summary>Whether to animate the plan view.</summary>
        public bool IsTwoD
        {
            get => !IsThreeD;
            set => IsThreeD = !value;
        }

        /// <summary>Whether to color the ground by its elevation.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(UseCutFillColors))]
        private bool _UseAtlasColors;

        /// <summary>Whether to color the ground by the cut or fill left.</summary>
        public bool UseCutFillColors
        {
            get => !UseAtlasColors;
            set => UseAtlasColors = !value;
        }

        /// <summary>Compass direction the camera stands in, in degrees.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CameraDirectionLabel))]
        private double _CameraDirectionDeg;

        /// <summary>Camera height above the horizon, in degrees.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CameraHeightLabel))]
        private double _CameraHeightDeg;

        /// <summary>Whether the camera goes around the field.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsStatic))]
        private bool _IsRotating;

        /// <summary>Whether the camera stands still.</summary>
        public bool IsStatic
        {
            get => !IsRotating;
            set => IsRotating = !value;
        }

        /// <summary>Camera speed in degrees per second. Negative goes counterclockwise.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(RotationSpeedLabel))]
        private double _RotationSpeed;

        /// <summary>Compass direction the light comes from, in degrees.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(LightDirectionLabel))]
        private double _LightDirectionDeg;

        /// <summary>Light height above the horizon, in degrees.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(LightHeightLabel))]
        private double _LightHeightDeg;

        /// <summary>Light strength in percent.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(LightIntensityLabel))]
        private double _LightIntensity;

        /// <summary>Light color.</summary>
        [ObservableProperty]
        private Color _LightColor;

        /// <summary>Height exaggeration, on the same scale as the 3D view.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HeightExaggerationLabel))]
        private double _HeightExaggeration;

        /// <summary>Solid ground below the lowest elevation, in percent of the field length.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(BlockDepthLabel))]
        private double _BlockDepth;

        /// <summary>Whether the background is see-through.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasBackgroundColor))]
        [NotifyPropertyChangedFor(nameof(FormatNote))]
        private bool _IsTransparent;

        /// <summary>Whether the background has a color.</summary>
        public bool HasBackgroundColor
        {
            get => !IsTransparent;
            set => IsTransparent = !value;
        }

        /// <summary>Background color.</summary>
        [ObservableProperty]
        private Color _BackgroundColor;

        /// <summary>Whether to show satellite imagery on the ground around the field.</summary>
        [ObservableProperty]
        private bool _ShowSatellite;

        /// <summary>Whether to show the haul number.</summary>
        [ObservableProperty]
        private bool _ShowHaulNumber;

        /// <summary>Whether to show the working time.</summary>
        [ObservableProperty]
        private bool _ShowTime;

        /// <summary>Whether to show the volume cut so far.</summary>
        [ObservableProperty]
        private bool _ShowCut;

        /// <summary>Whether to show which way is north.</summary>
        [ObservableProperty]
        private bool _ShowNorthArrow;

        /// <summary>Whether to show the AgGrade logo.</summary>
        [ObservableProperty]
        private bool _ShowLogo;

        /// <summary>Whether to end at the last haul, without the landplane passes.</summary>
        [ObservableProperty]
        private bool _OmitLandplane;

        /// <summary>Animation length in seconds. Null while its box is empty.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(PositionLabel))]
        private decimal? _LengthSeconds;

        /// <summary>Whether to hold the last frame at the end.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(PositionLabel))]
        private bool _HoldFinalFrame;

        /// <summary>Part of the animation gone by, from 0 to 1. The hold at the end counts too.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(PositionLabel))]
        private double _Position;

        /// <summary>Whether the preview or the animation is playing.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(PlayLabel))]
        private bool _IsPlaying;

        /// <summary>Whether an animation is being generated or saved.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsIdle))]
        [NotifyCanExecuteChangedFor(nameof(GenerateCommand))]
        [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
        private bool _IsBusy;

        /// <summary>Part of the generation or export done, in percent.</summary>
        [ObservableProperty]
        private double _WorkPercent;

        /// <summary>What is happening, or what went wrong.</summary>
        [ObservableProperty]
        private string _StatusText = string.Empty;

        /// <summary>Frame on display.</summary>
        [ObservableProperty]
        private WriteableBitmap? _Frame;

        /// <summary>Whether the settings can be changed.</summary>
        public bool IsIdle => !IsBusy;

        /// <summary>Whether the plan has times and volumes to show.</summary>
        public bool HasTime => _Timeline.HasTime;

        /// <summary>Whether the plan has landplane passes.</summary>
        public bool HasLandplane => _Timeline.HasLandplane;

        /// <summary>Whether the generated animation still matches the settings.</summary>
        public bool HasCurrentClip => (_Clip != null) && (_Clip.Settings == ToSettings());

        /// <summary>Says whether the preview or the generated animation is on display.</summary>
        public string ViewTitle => HasCurrentClip ? "Animation" : "Preview";

        /// <summary>Camera direction as a bearing.</summary>
        public string CameraDirectionLabel => HaulPlanStatistics.FormatBearing(CameraDirectionDeg);

        /// <summary>Camera height in degrees.</summary>
        public string CameraHeightLabel => FormatDegrees(CameraHeightDeg);

        /// <summary>Camera speed in degrees per second.</summary>
        public string RotationSpeedLabel => FormatDegrees(RotationSpeed) + "/s";

        /// <summary>Light direction as a bearing.</summary>
        public string LightDirectionLabel => HaulPlanStatistics.FormatBearing(LightDirectionDeg);

        /// <summary>Light height in degrees.</summary>
        public string LightHeightLabel => FormatDegrees(LightHeightDeg);

        /// <summary>Light strength in percent.</summary>
        public string LightIntensityLabel => LightIntensity.ToString("0", CultureInfo.InvariantCulture) + "%";

        /// <summary>Height exaggeration, worded like the 3D view's.</summary>
        public string HeightExaggerationLabel => (HeightExaggeration + UNEXAGGERATED).ToString("F1", CultureInfo.InvariantCulture) + "×";

        /// <summary>Solid ground below the lowest elevation, in percent of the field length.</summary>
        public string BlockDepthLabel => BlockDepth.ToString("0.#", CultureInfo.InvariantCulture) + "%";

        /// <summary>Caption of the play button.</summary>
        public string PlayLabel => IsPlaying ? "Pause" : "Play";

        /// <summary>Time on display and whole length.</summary>
        public string PositionLabel => $"{FormatClock(Position * ToSettings().TotalSeconds)} / {FormatClock(ToSettings().TotalSeconds)}";

        /// <summary>Says which video format the background allows.</summary>
        public string FormatNote => IsTransparent
            ? "Saves as .mov. MP4 cannot hold a transparent background."
            : string.Empty;

        /// <summary>Animation length within its limits. The shortest one stands in for an empty box.</summary>
        private double UsedLengthSeconds => Math.Clamp(
            (double)(LengthSeconds ?? 0m),
            HaulAnimationSettings.MIN_LENGTH_SECONDS,
            HaulAnimationSettings.MAX_LENGTH_SECONDS);

        /// <summary>
        /// Collects the settings for drawing.
        /// </summary>
        /// <returns>Animation settings.</returns>
        public HaulAnimationSettings ToSettings
            (
            )
        {
            return new HaulAnimationSettings
            {
                IsThreeD = IsThreeD,
                UseAtlasColors = UseAtlasColors,
                CameraDirectionDeg = CameraDirectionDeg,
                CameraHeightDeg = CameraHeightDeg,
                IsRotating = IsRotating,
                RotationDegPerSecond = RotationSpeed,
                LightDirectionDeg = LightDirectionDeg,
                LightHeightDeg = LightHeightDeg,
                LightIntensity = LightIntensity / PERCENT,
                LightColor = ToSkia(LightColor),
                HeightExaggeration = HeightExaggeration,
                BlockDepth = BlockDepth / PERCENT,
                IsTransparent = IsTransparent,
                BackgroundColor = ToSkia(BackgroundColor),
                ShowSatellite = ShowSatellite,
                ShowHaulNumber = ShowHaulNumber,
                ShowTime = ShowTime,
                ShowCut = ShowCut,
                ShowNorthArrow = ShowNorthArrow,
                ShowLogo = ShowLogo,
                OmitLandplane = OmitLandplane,
                LengthSeconds = UsedLengthSeconds,
                HoldFinalFrame = HoldFinalFrame
            };
        }

        /// <summary>
        /// Stops all work and deletes the generated animation.
        /// </summary>
        public void Close
            (
            )
        {
            _Closed = true;
            IsPlaying = false;
            _WorkCts?.Cancel();
            _ImageryCts.Cancel();
            ReleaseWhenIdle();
        }

        /// <inheritdoc/>
        protected override void OnPropertyChanged
            (
            PropertyChangedEventArgs e
            )
        {
            base.OnPropertyChanged(e);
            if ((e.PropertyName == null) || !SettingNames.Contains(e.PropertyName))
                return;

            StatusText = string.Empty;
            NotifyClipChanged();
            RequestFrame();
            if ((e.PropertyName == nameof(ShowSatellite)) && ShowSatellite)
                _ = ShowImageryAsync();
        }

        /// <summary>
        /// Shows the frame at the new position.
        /// </summary>
        /// <param name="value">Part of the animation gone by.</param>
        partial void OnPositionChanged
            (
            double value
            )
        {
            RequestFrame();
        }

        /// <summary>
        /// Starts or stops the playback clock.
        /// </summary>
        /// <param name="value">Whether to play.</param>
        partial void OnIsPlayingChanged
            (
            bool value
            )
        {
            if (value)
            {
                _PlayClock.Restart();
                _PlayTimer.Start();
            }
            else
            {
                _PlayTimer.Stop();
            }
        }

        /// <summary>
        /// Plays or pauses.
        /// </summary>
        [RelayCommand]
        private void TogglePlay
            (
            )
        {
            IsPlaying = !IsPlaying;
        }

        /// <summary>
        /// Draws every frame of the animation, then plays it.
        /// </summary>
        [RelayCommand(CanExecute = nameof(IsIdle))]
        private async Task GenerateAsync
            (
            )
        {
            HaulAnimationSettings Settings = ToSettings();
            IsPlaying = false;
            if (Settings.ShowSatellite && (_Imagery == null))
                _ = ShowImageryAsync();
            Task<HaulAnimationImagery>? Loading = Settings.ShowSatellite ? LoadImageryAsync() : null;
            bool Finished = await RunWorkAsync("Generating", (Progress, Token) =>
            {
                // Without its imagery the video would not be what was asked for, so a failed download stops here.
                HaulAnimationImagery? Imagery = Loading?.WaitAsync(Token).GetAwaiter().GetResult();
                HaulAnimationClip Made = HaulAnimationGenerator.Generate(_Data, Settings, _Units, Imagery, Logo.Value, Progress, Token);
                _Clip?.Dispose();
                _Clip = Made;
            });
            if (!Finished)
                return;

            NotifyClipChanged();
            Position = 0.0;
            RequestFrame();
            IsPlaying = true;
        }

        /// <summary>
        /// Saves the generated animation as a video.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanExport))]
        private async Task ExportAsync
            (
            )
        {
            if ((_Clip is not HaulAnimationClip Clip) || (PickSavePath == null))
                return;

            string? Picked = await PickSavePath(HaulAnimationExporter.ExtensionsFor(Clip.Settings));
            if (Picked == null)
                return;

            string SavePath = HaulAnimationExporter.ResolvePath(Picked, Clip.Settings);
            IsPlaying = false;
            if (await RunWorkAsync("Saving", (Progress, Token) => HaulAnimationExporter.Save(Clip, SavePath, Progress, Token)))
                StatusText = $"Saved {Path.GetFileName(SavePath)}";
        }

        /// <summary>
        /// Tells whether there is an animation to save.
        /// </summary>
        /// <returns>True when the export button can be used.</returns>
        private bool CanExport
            (
            )
        {
            return IsIdle && HasCurrentClip;
        }

        /// <summary>
        /// Stops the generation or export under way.
        /// </summary>
        [RelayCommand]
        private void CancelWork
            (
            )
        {
            _WorkCts?.Cancel();
        }

        /// <summary>
        /// Runs long work in the background with progress, cancel and error display.
        /// </summary>
        /// <param name="Name">What the work does, for the status line.</param>
        /// <param name="Work">Work to run.</param>
        /// <returns>True when it finished.</returns>
        private async Task<bool> RunWorkAsync
            (
            string Name,
            Action<IProgress<double>, CancellationToken> Work
            )
        {
            using CancellationTokenSource Cts = new CancellationTokenSource();
            _WorkCts = Cts;
            WorkPercent = 0.0;
            StatusText = Name + "…";
            IsBusy = true;
            // Frames finish out of order, so an older report must not move the bar back.
            Progress<double> Progress = new Progress<double>(Done => WorkPercent = Math.Max(WorkPercent, Done * PERCENT));
            try
            {
                await Task.Run(() => Work(Progress, Cts.Token), Cts.Token);
                StatusText = string.Empty;
                return !_Closed;
            }
            catch (OperationCanceledException)
            {
                StatusText = "Cancelled";
                return false;
            }
            catch (Exception Error)
            {
                StatusText = Error.Message;
                return false;
            }
            finally
            {
                _WorkCts = null;
                IsBusy = false;
                ReleaseWhenIdle();
            }
        }

        /// <summary>
        /// Moves the playback by the time gone by, and starts over at the end.
        /// </summary>
        private void AdvancePlayback
            (
            )
        {
            double Gone = _PlayClock.Elapsed.TotalSeconds / ToSettings().TotalSeconds;
            _PlayClock.Restart();
            Position = (Position + Gone) % 1.0;
        }

        /// <summary>
        /// Asks for the frame at the current position and settings.
        /// </summary>
        private void RequestFrame
            (
            )
        {
            _FrameWanted = true;
            if (!_FramePumpRunning)
                _ = PumpFramesAsync();
        }

        /// <summary>
        /// Makes frames until the newest one asked for is on display. Requests that arrive meanwhile become one.
        /// </summary>
        private async Task PumpFramesAsync
            (
            )
        {
            _FramePumpRunning = true;
            try
            {
                while (_FrameWanted && !_Closed)
                {
                    _FrameWanted = false;
                    HaulAnimationSettings Settings = ToSettings();
                    HaulAnimationClip? Clip = HasCurrentClip ? _Clip : null;
                    HaulAnimationImagery? Imagery = _Imagery;
                    double Fraction = Position;
                    using SKBitmap Drawn = await Task.Run(() => MakeFrame(Settings, Clip, Imagery, Fraction));
                    if (!_Closed)
                        ShowFrame(Drawn);
                }
            }
            catch (ObjectDisposedException)
            {
                // The animation was replaced while a frame was being read. The next request shows the new one.
            }
            catch (Exception Error)
            {
                IsPlaying = false;
                StatusText = Error.Message;
            }
            finally
            {
                _FramePumpRunning = false;
                ReleaseWhenIdle();
            }
        }

        /// <summary>
        /// Reads a frame of the generated animation, or draws a preview when there is none.
        /// </summary>
        /// <param name="Settings">Animation settings.</param>
        /// <param name="Clip">Generated animation, or null.</param>
        /// <param name="Imagery">Satellite imagery, or null while there is none.</param>
        /// <param name="Fraction">Part of the animation gone by.</param>
        /// <returns>The frame. The caller disposes it.</returns>
        private SKBitmap MakeFrame
            (
            HaulAnimationSettings Settings,
            HaulAnimationClip? Clip,
            HaulAnimationImagery? Imagery,
            double Fraction
            )
        {
            if (Clip != null)
                return Clip.ReadFrame((int)Math.Round(Fraction * (Clip.FrameCount - 1)));

            _PreviewGround ??= new HaulAnimationGround(_Data);
            _PreviewRenderer ??= new HaulAnimationRenderer(_PreviewGround, _Timeline) { Logo = Logo.Value };
            _PreviewRenderer.Imagery = Imagery;
            // During the hold everything stands still, the camera too.
            double Seconds = Math.Min(Fraction * Settings.TotalSeconds, Settings.LengthSeconds);
            int Step = _Timeline.StepAt(Seconds / Settings.LengthSeconds, Settings.OmitLandplane);
            return _PreviewRenderer.Render(
                Settings,
                _PreviewGround.HeightsAt(Step),
                Step,
                Seconds,
                PREVIEW_WIDTH,
                PREVIEW_HEIGHT);
        }

        /// <summary>
        /// Puts a frame on display.
        /// </summary>
        /// <param name="Drawn">Frame in BGRA order.</param>
        private void ShowFrame
            (
            SKBitmap Drawn
            )
        {
            WriteableBitmap Next = new WriteableBitmap(
                new PixelSize(Drawn.Width, Drawn.Height),
                new Vector(FRAME_DPI, FRAME_DPI),
                PixelFormat.Bgra8888,
                AlphaFormat.Premul);
            using (ILockedFramebuffer Target = Next.Lock())
            using (SKPixmap Pixels = Drawn.PeekPixels())
                Pixels.ReadPixels(new SKImageInfo(Drawn.Width, Drawn.Height, SKColorType.Bgra8888, SKAlphaType.Premul), Target.Address, Target.RowBytes);

            WriteableBitmap? Previous = Frame;
            Frame = Next;
            Previous?.Dispose();
        }

        /// <summary>
        /// Refreshes what depends on the generated animation matching the settings.
        /// </summary>
        private void NotifyClipChanged
            (
            )
        {
            OnPropertyChanged(nameof(HasCurrentClip));
            OnPropertyChanged(nameof(ViewTitle));
            ExportCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// Starts the download of the satellite imagery, unless it is under way or done. A failed one is tried again.
        /// </summary>
        /// <returns>The download.</returns>
        private Task<HaulAnimationImagery> LoadImageryAsync
            (
            )
        {
            if ((_ImageryTask == null) || _ImageryTask.IsFaulted || _ImageryTask.IsCanceled)
                _ImageryTask = HaulAnimationImagery.LoadAsync(_Data, SatelliteTiles, _ImageryCts.Token);

            return _ImageryTask;
        }

        /// <summary>
        /// Puts the satellite imagery in the preview once it has been downloaded.
        /// </summary>
        private async Task ShowImageryAsync
            (
            )
        {
            const string LOADING = "Downloading satellite imagery…";
            if (_Imagery != null)
                return;

            StatusText = LOADING;
            try
            {
                HaulAnimationImagery Loaded = await LoadImageryAsync();
                if (_Closed)
                {
                    Loaded.Dispose();
                    return;
                }

                _Imagery = Loaded;
                if (StatusText == LOADING)
                    StatusText = string.Empty;
                RequestFrame();
            }
            catch (OperationCanceledException)
            {
                // The dialog has closed.
            }
            catch (Exception Error)
            {
                StatusText = Error.Message;
            }
        }

        /// <summary>
        /// Releases the generated animation and the imagery once the dialog has closed and nothing reads them any more.
        /// </summary>
        private void ReleaseWhenIdle
            (
            )
        {
            if (!_Closed || IsBusy || _FramePumpRunning)
                return;

            DropClip();
            _Imagery?.Dispose();
            _Imagery = null;
        }

        /// <summary>
        /// Deletes the generated animation.
        /// </summary>
        private void DropClip
            (
            )
        {
            _Clip?.Dispose();
            _Clip = null;
        }

        /// <summary>
        /// Words an angle.
        /// </summary>
        /// <param name="Degrees">Angle in degrees.</param>
        /// <returns>Whole degrees.</returns>
        private static string FormatDegrees
            (
            double Degrees
            )
        {
            return Degrees.ToString("0", CultureInfo.InvariantCulture) + "°";
        }

        /// <summary>
        /// Words a time in the animation.
        /// </summary>
        /// <param name="Seconds">Time in seconds.</param>
        /// <returns>Minutes and seconds.</returns>
        private static string FormatClock
            (
            double Seconds
            )
        {
            return TimeSpan.FromSeconds(Seconds).ToString(@"m\:ss", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Converts a color for the color pickers.
        /// </summary>
        /// <param name="Value">Color of the animation settings.</param>
        /// <returns>The same color.</returns>
        private static Color ToAvalonia
            (
            SKColor Value
            )
        {
            return Color.FromRgb(Value.Red, Value.Green, Value.Blue);
        }

        /// <summary>
        /// Converts a color from the color pickers.
        /// </summary>
        /// <param name="Value">Picked color.</param>
        /// <returns>The same color, solid.</returns>
        private static SKColor ToSkia
            (
            Color Value
            )
        {
            return new SKColor(Value.R, Value.G, Value.B);
        }
    }
}
