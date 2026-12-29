using System.Text.Json;

using AgGradeDesigner.Core.Lidar;

using Avalonia.Controls;
using Avalonia.Platform.Storage;

using Microsoft.Web.WebView2.Core;

namespace AgGradeDesigner.Services
{
    /// <summary>
    /// Answers requests from the USGS LiDAR page. Each request is a JSON message with an id, an action name and
    /// data. Each answer repeats the id and carries either a result or an error message to show the user.
    /// All requests start and finish on the UI thread, and slow work runs in the background.
    /// </summary>
    internal sealed class LidarPageBridge : IDisposable
    {
        /// <summary>Identifies this program to public map services, as their usage policies require.</summary>
        private const string USER_AGENT = "AgGradeDesigner/1.0";

        /// <summary>Longest wait for a service. Large elevation downloads can take a minute.</summary>
        static private readonly TimeSpan REQUEST_TIMEOUT = TimeSpan.FromSeconds(120);

        /// <summary>Data coarser than this, in metres, is not lidar quality and earns a warning.</summary>
        private const double LIDAR_RESOLUTION_M = 1.5;

        /// <summary>JSON layout shared with the page.</summary>
        static private readonly JsonSerializerOptions JSON_OPTIONS = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        /// <summary>Window that owns the file picker.</summary>
        private readonly Window _Owner;

        /// <summary>Browser showing the page.</summary>
        private readonly CoreWebView2 _Browser;

        /// <summary>Receives the finished survey.</summary>
        private readonly Action<GeneratedSurvey> _OnGenerated;

        /// <summary>Cancelled when the window closes.</summary>
        private readonly CancellationTokenSource _Closing = new CancellationTokenSource();

        /// <summary>Connection shared by all services.</summary>
        private readonly HttpClient _Http;

        /// <summary>Source of elevations.</summary>
        private readonly UsgsElevationClient _Elevations;

        /// <summary>Finds places by name.</summary>
        private readonly PlaceSearch _Places;

        /// <summary>Where the map is looking.</summary>
        private readonly LidarMapView _MapView;

        /// <summary>Outline that <see cref="_CachedGrid"/> was downloaded for.</summary>
        private string? _CachedOutline;

        /// <summary>Last download, kept so generating after a check does not download again.</summary>
        private ElevationGrid? _CachedGrid;

        /// <summary>
        /// Creates the bridge and starts listening to the page.
        /// </summary>
        /// <param name="Owner">Window that owns the file picker.</param>
        /// <param name="Browser">Browser showing the page.</param>
        /// <param name="OnGenerated">Receives the finished survey, on the UI thread.</param>
        public LidarPageBridge
            (
            Window Owner,
            CoreWebView2 Browser,
            Action<GeneratedSurvey> OnGenerated
            )
        {
            _Owner = Owner;
            _Browser = Browser;
            _OnGenerated = OnGenerated;
            _MapView = UserSettingsService.Instance.LoadLidarMapView();
            _Http = new HttpClient { Timeout = REQUEST_TIMEOUT };
            _Http.DefaultRequestHeaders.UserAgent.ParseAdd(USER_AGENT);
            _Elevations = new UsgsElevationClient(_Http);
            _Places = new PlaceSearch(_Http);
            _Browser.WebMessageReceived += OnWebMessageReceived;
        }

        /// <summary>
        /// Remembers the map position and stops any work in progress.
        /// </summary>
        public void Dispose
            (
            )
        {
            _Closing.Cancel();
            _Http.Dispose();

            try
            {
                UserSettingsService.Instance.SaveLidarMapView(_MapView);
            }
            catch (Exception Failure) when ((Failure is IOException) || (Failure is UnauthorizedAccessException))
            {
                // Losing the last map position is harmless, so this is not reported.
            }
        }

        /// <summary>
        /// Handles one request from the page.
        /// </summary>
        /// <param name="sender">Browser that raised the event.</param>
        /// <param name="e">Message details.</param>
        private async void OnWebMessageReceived
            (
            object? sender,
            CoreWebView2WebMessageReceivedEventArgs e
            )
        {
            using JsonDocument Message = JsonDocument.Parse(e.WebMessageAsJson);
            int Id = Message.RootElement.GetProperty("id").GetInt32();
            object Answer;

            try
            {
                string Action = Message.RootElement.GetProperty("action").GetString() ?? string.Empty;
                object? Result = await RunAsync(Action, Message.RootElement.GetProperty("data"));
                Answer = new { Id, Ok = true, Result };
            }
            catch (Exception Failure) when ((Failure is FieldException) || (Failure is IOException) || (Failure is UnauthorizedAccessException))
            {
                // These messages already make sense to the user.
                Answer = new { Id, Ok = false, Error = Failure.Message };
            }
            catch (Exception Failure)
            {
                // An unhandled exception in an async void handler would end the program and lose the project.
                Answer = new { Id, Ok = false, Error = $"Something went wrong: {Failure.Message}" };
            }

            // The browser is gone if the window closed while the request was running.
            if (!_Closing.IsCancellationRequested) _Browser.PostWebMessageAsJson(JsonSerializer.Serialize(Answer, JSON_OPTIONS));
        }

        /// <summary>
        /// Runs the requested action.
        /// </summary>
        /// <param name="Action">Action name.</param>
        /// <param name="Data">Action data.</param>
        /// <returns>Result to send to the page, or null when there is none.</returns>
        private async Task<object?> RunAsync
            (
            string Action,
            JsonElement Data
            )
        {
            // Some actions open a picker or close the window. Yielding first lets the browser finish delivering its
            // message, because it cannot process anything else while its event handler is held open.
            await Task.Yield();

            switch (Action)
            {
                case "start":
                    return new { _MapView.Latitude, _MapView.Longitude, _MapView.Zoom, Survey = new SurveySettings() };
                case "saveView":
                    _MapView.Latitude = Data.GetProperty("latitude").GetDouble();
                    _MapView.Longitude = Data.GetProperty("longitude").GetDouble();
                    _MapView.Zoom = Data.GetProperty("zoom").GetDouble();
                    return null;
                case "search":
                    return await _Places.FindAsync(Data.GetProperty("text").GetString() ?? string.Empty, _Closing.Token);
                case "check":
                    return await CheckAsync(ReadBoundary(Data));
                case "generate":
                    await GenerateAsync(Data);
                    return null;
                case "openField":
                    return await OpenFieldAsync();
                default:
                    throw new InvalidOperationException($"Unknown action '{Action}'.");
            }
        }

        /// <summary>
        /// Reads and validates the outline in a request.
        /// </summary>
        /// <param name="Data">Action data.</param>
        /// <returns>Validated outline.</returns>
        static private FieldBoundary ReadBoundary
            (
            JsonElement Data
            )
        {
            return new FieldBoundary(Data.GetProperty("outline").Deserialize<List<GeoPoint>>(JSON_OPTIONS)!);
        }

        /// <summary>
        /// Gets elevations for a field, downloading only when the outline has changed.
        /// </summary>
        /// <param name="Boundary">Field outline.</param>
        /// <returns>Elevations covering the field.</returns>
        private async Task<ElevationGrid> GetGridAsync
            (
            FieldBoundary Boundary
            )
        {
            string Outline = JsonSerializer.Serialize(Boundary.Vertices);
            if ((_CachedGrid != null) && (_CachedOutline == Outline)) return _CachedGrid;

            ElevationGrid Grid = await _Elevations.DownloadGridAsync(Boundary, _Closing.Token);
            _CachedOutline = Outline;
            _CachedGrid = Grid;
            return Grid;
        }

        /// <summary>
        /// Measures a field and draws its relief.
        /// </summary>
        /// <param name="Boundary">Field outline.</param>
        /// <returns>Statistics, data sources and relief picture for the page.</returns>
        private async Task<object> CheckAsync
            (
            FieldBoundary Boundary
            )
        {
            Task<IReadOnlyList<ElevationSource>> SourcesTask = _Elevations.GetSourcesAsync(Boundary, _Closing.Token);
            ElevationGrid Grid = await GetGridAsync(Boundary);

            // The source lookup only informs the user, so its failure must not block a good download.
            IReadOnlyList<ElevationSource> Sources;
            try
            {
                Sources = await SourcesTask;
            }
            catch (FieldException)
            {
                Sources = Array.Empty<ElevationSource>();
            }

            (FieldAnalysis Analysis, byte[] Picture) = await Task.Run(() =>
            {
                FieldAnalysis Measured = FieldAnalyzer.Analyze(Boundary, Grid);
                return (Measured, LidarReliefRenderer.DrawPng(Boundary, Grid, Measured));
            });

            GeoPoint NorthWest = LidarMercator.ToGeo(Grid.MinX, Grid.MaxY);
            GeoPoint SouthEast = LidarMercator.ToGeo(Grid.MinX + (Grid.Width * Grid.PixelSize), Grid.MaxY - (Grid.Height * Grid.PixelSize));
            return new
            {
                Analysis,
                Sources,
                IsCoarse = Sources.Any(Source => Source.ResolutionM > LIDAR_RESOLUTION_M),
                Picture = "data:image/png;base64," + Convert.ToBase64String(Picture),
                NorthWest,
                SouthEast
            };
        }

        /// <summary>
        /// Generates the survey and hands it over, which closes the window.
        /// </summary>
        /// <param name="Data">Action data.</param>
        private async Task GenerateAsync
            (
            JsonElement Data
            )
        {
            FieldBoundary Boundary = ReadBoundary(Data);
            SurveySettings Settings = Data.GetProperty("settings").Deserialize<SurveySettings>(JSON_OPTIONS)!;
            Settings.Validate();

            // The name becomes the project's suggested file name, so it has to be a valid one.
            string Name = (Data.GetProperty("name").GetString() ?? string.Empty).Trim();
            if (Name.Length == 0) throw new FieldException("Type a name for the field.");
            if (Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new FieldException("The field name cannot contain any of these: \\ / : * ? \" < > |");

            ElevationGrid Grid = await GetGridAsync(Boundary);
            GeneratedSurvey Generated = await Task.Run(() =>
                new GeneratedSurvey(Name, LidarSurveyConverter.ToSurveyModel(SurveyGenerator.Generate(Boundary, Grid, Settings))));

            // Closing the window while this ran means the user changed their mind.
            if (!_Closing.IsCancellationRequested) _OnGenerated(Generated);
        }

        /// <summary>
        /// Lets the user open an outline saved by the Test Field Generator.
        /// </summary>
        /// <returns>The saved field, or null when cancelled.</returns>
        private async Task<FieldFile?> OpenFieldAsync
            (
            )
        {
            IReadOnlyList<IStorageFile> Files = await _Owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open a saved field",
                AllowMultiple = false,
                FileTypeFilter = new List<FilePickerFileType>
                {
                    new FilePickerFileType("Saved fields") { Patterns = new List<string> { "*" + FieldFile.EXTENSION } }
                }
            });

            return (Files.Count > 0) ? FieldFile.Load(Files[0].Path.LocalPath) : null;
        }
    }
}
