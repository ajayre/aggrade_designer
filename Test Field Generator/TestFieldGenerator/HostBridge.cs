using System.Globalization;
using System.Text.Json;

using Microsoft.Web.WebView2.Core;

using TestFieldGenerator.Core;

namespace TestFieldGenerator
{
    /// <summary>
    /// Answers requests from the page. Each request is a JSON message with an id, an action name and data.
    /// Each answer repeats the id and carries either a result or an error message to show the user.
    /// All requests start and finish on the window's thread, and slow work runs in the background.
    /// </summary>
    internal class HostBridge : IDisposable
    {
        /// <summary>Identifies this program to public map services, as their usage policies require.</summary>
        private const string USER_AGENT = "AgGradeTestFieldGenerator/1.0";

        /// <summary>Longest wait for a service. Large elevation downloads can take a minute.</summary>
        static private readonly TimeSpan REQUEST_TIMEOUT = TimeSpan.FromSeconds(120);

        /// <summary>Data coarser than this, in metres, is not lidar quality and earns a warning.</summary>
        private const double LIDAR_RESOLUTION_M = 1.5;

        /// <summary>Most points sent back for drawing. A larger survey is thinned on the map but not in the file.</summary>
        private const int MAX_DRAWN_POINTS = 15000;

        /// <summary>JSON layout shared with the page.</summary>
        static private readonly JsonSerializerOptions JSON_OPTIONS = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        /// <summary>Window that owns any dialogs.</summary>
        private readonly Form _Owner;

        /// <summary>Browser showing the page.</summary>
        private readonly CoreWebView2 _Browser;

        /// <summary>Connection shared by all services.</summary>
        private readonly HttpClient _Http;

        /// <summary>Source of elevations.</summary>
        private readonly UsgsElevationClient _Elevations;

        /// <summary>Finds places by name.</summary>
        private readonly PlaceSearch _Places;

        /// <summary>Remembered choices.</summary>
        private readonly AppSettings _Settings;

        /// <summary>Outline that <see cref="_CachedGrid"/> was downloaded for.</summary>
        private string? _CachedOutline;

        /// <summary>Last download, kept so generating after a check does not download again.</summary>
        private ElevationGrid? _CachedGrid;

        /// <summary>
        /// Creates the bridge and starts listening to the page
        /// </summary>
        /// <param name="Owner">Window that owns any dialogs</param>
        /// <param name="Browser">Browser showing the page</param>
        public HostBridge
            (
            Form Owner,
            CoreWebView2 Browser
            )
        {
            _Owner = Owner;
            _Browser = Browser;
            _Settings = AppSettings.Load();
            _Http = new HttpClient { Timeout = REQUEST_TIMEOUT };
            _Http.DefaultRequestHeaders.UserAgent.ParseAdd(USER_AGENT);
            _Elevations = new UsgsElevationClient(_Http);
            _Places = new PlaceSearch(_Http);
            _Browser.WebMessageReceived += OnWebMessageReceived;
        }

        /// <summary>
        /// Closes the network connection
        /// </summary>
        public void Dispose
            (
            )
        {
            _Http.Dispose();
        }

        /// <summary>
        /// Handles one request from the page
        /// </summary>
        /// <param name="sender">Browser that raised the event</param>
        /// <param name="e">Message details</param>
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
                // An unhandled exception in an async void handler would end the program and lose the drawing.
                Answer = new { Id, Ok = false, Error = $"Something went wrong: {Failure.Message}" };
            }

            // The window may have closed while a download was running.
            if (!_Owner.IsDisposed) _Browser.PostWebMessageAsJson(JsonSerializer.Serialize(Answer, JSON_OPTIONS));
        }

        /// <summary>
        /// Runs the requested action
        /// </summary>
        /// <param name="Action">Action name</param>
        /// <param name="Data">Action data</param>
        /// <returns>Result to send to the page, or null when there is none</returns>
        private async Task<object?> RunAsync
            (
            string Action,
            JsonElement Data
            )
        {
            // Some actions open a dialog. Yielding first lets the browser finish delivering its message, because
            // it cannot process anything else while its event handler is held open.
            await Task.Yield();

            switch (Action)
            {
                case "start":
                    return new { _Settings.Latitude, _Settings.Longitude, _Settings.Zoom, Survey = new SurveySettings() };
                case "saveView":
                    SaveView(Data);
                    return null;
                case "search":
                    return await _Places.FindAsync(Data.GetProperty("text").GetString() ?? string.Empty);
                case "check":
                    return await CheckAsync(ReadBoundary(Data));
                case "generate":
                    return await GenerateAsync(Data);
                case "openFolder":
                    ShellLauncher.Open(_Settings.OutputFolder);
                    return null;
                case "openField":
                    return OpenField();
                default:
                    throw new InvalidOperationException($"Unknown action '{Action}'.");
            }
        }

        /// <summary>
        /// Reads and validates the outline in a request
        /// </summary>
        /// <param name="Data">Action data</param>
        /// <returns>Validated outline</returns>
        static private FieldBoundary ReadBoundary
            (
            JsonElement Data
            )
        {
            return new FieldBoundary(Data.GetProperty("outline").Deserialize<List<GeoPoint>>(JSON_OPTIONS)!);
        }

        /// <summary>
        /// Remembers where the map is looking
        /// </summary>
        /// <param name="Data">Action data</param>
        private void SaveView
            (
            JsonElement Data
            )
        {
            _Settings.Latitude = Data.GetProperty("latitude").GetDouble();
            _Settings.Longitude = Data.GetProperty("longitude").GetDouble();
            _Settings.Zoom = Data.GetProperty("zoom").GetDouble();
            _Settings.Save();
        }

        /// <summary>
        /// Gets elevations for a field, downloading only when the outline has changed
        /// </summary>
        /// <param name="Boundary">Field outline</param>
        /// <returns>Elevations covering the field</returns>
        private async Task<ElevationGrid> GetGridAsync
            (
            FieldBoundary Boundary
            )
        {
            string Outline = JsonSerializer.Serialize(Boundary.Vertices);
            if ((_CachedGrid != null) && (_CachedOutline == Outline)) return _CachedGrid;

            ElevationGrid Grid = await _Elevations.DownloadGridAsync(Boundary);
            _CachedOutline = Outline;
            _CachedGrid = Grid;
            return Grid;
        }

        /// <summary>
        /// Measures a field and draws its relief
        /// </summary>
        /// <param name="Boundary">Field outline</param>
        /// <returns>Statistics, data sources and relief picture for the page</returns>
        private async Task<object> CheckAsync
            (
            FieldBoundary Boundary
            )
        {
            Task<IReadOnlyList<ElevationSource>> SourcesTask = _Elevations.GetSourcesAsync(Boundary);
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
                return (Measured, ReliefRenderer.DrawPng(Boundary, Grid, Measured));
            });

            GeoPoint NorthWest = WebMercator.ToGeo(Grid.MinX, Grid.MaxY);
            GeoPoint SouthEast = WebMercator.ToGeo(Grid.MinX + (Grid.Width * Grid.PixelSize), Grid.MaxY - (Grid.Height * Grid.PixelSize));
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
        /// Asks where to save, then generates the survey and writes the AGS file and the reopenable field file
        /// </summary>
        /// <param name="Data">Action data</param>
        /// <returns>Outcome for the page. Nothing is written when the user cancels, or when the file
        /// exists and overwriting was not agreed</returns>
        private async Task<object> GenerateAsync
            (
            JsonElement Data
            )
        {
            FieldBoundary Boundary = ReadBoundary(Data);
            SurveySettings Survey = Data.GetProperty("settings").Deserialize<SurveySettings>(JSON_OPTIONS)!;
            Survey.Validate();

            string Name = (Data.GetProperty("name").GetString() ?? string.Empty).Trim();
            if (Name.Length == 0) throw new FieldException("Type a name for the field.");
            if (Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new FieldException("The field name cannot contain any of these: \\ / : * ? \" < > |");

            // The page repeats the request with overwrite set after the user agrees to replace a file. The folder
            // was chosen the first time, so it is not asked for again.
            bool MayOverwrite = Data.GetProperty("overwrite").GetBoolean();
            if ((!MayOverwrite) && (!ChooseFolder())) return new { Cancelled = true };

            string AgsFileName = Path.Combine(_Settings.OutputFolder, Name + ".ags");
            string FieldFileName = Path.Combine(_Settings.OutputFolder, Name + FieldFile.EXTENSION);

            if ((!MayOverwrite) && (File.Exists(AgsFileName) || File.Exists(FieldFileName))) return new { Exists = true };

            ElevationGrid Grid = await GetGridAsync(Boundary);
            IReadOnlyList<SurveyPoint> Points = await Task.Run(() => SurveyGenerator.Generate(Boundary, Grid, Survey));

            using (StreamWriter Output = new StreamWriter(AgsFileName))
            {
                AgsWriter.Write(Output, Points);
            }

            new FieldFile { Name = Name, Outline = Boundary.Vertices.ToList(), Settings = Survey }.Save(FieldFileName);

            int Stride = (Points.Count + MAX_DRAWN_POINTS - 1) / MAX_DRAWN_POINTS;
            return new
            {
                Exists = false,
                FileName = AgsFileName,
                PointCount = Points.Count,
                Drawn = Points
                    .Where((Point, Index) => (Point.Kind != SurveyPointKind.MasterBenchmark) && (Index % Stride == 0))
                    .Select(Point => new object[] { Point.Location.Latitude, Point.Location.Longitude, Point.Kind == SurveyPointKind.Boundary })
            };
        }

        /// <summary>
        /// Asks the user where to save, starting in the folder used last time
        /// </summary>
        /// <returns>True when a folder was chosen, false when cancelled</returns>
        private bool ChooseFolder
            (
            )
        {
            using FolderBrowserDialog Dialog = new FolderBrowserDialog
            {
                Description = "Choose the folder to save the AGS file in",
                UseDescriptionForTitle = true,
                InitialDirectory = GetStartFolder()
            };

            if (Dialog.ShowDialog(_Owner) != DialogResult.OK) return false;

            _Settings.OutputFolder = Dialog.SelectedPath;
            _Settings.Save();
            return true;
        }

        /// <summary>
        /// Finds the folder a dialog should open in
        /// </summary>
        /// <returns>The folder used last time, or Documents when it no longer exists</returns>
        private string GetStartFolder
            (
            )
        {
            return Directory.Exists(_Settings.OutputFolder)
                ? _Settings.OutputFolder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        /// <summary>
        /// Lets the user reopen a saved field
        /// </summary>
        /// <returns>The saved field, or null when cancelled</returns>
        private FieldFile? OpenField
            (
            )
        {
            using OpenFileDialog Dialog = new OpenFileDialog
            {
                Title = "Open a saved field",
                Filter = string.Format(CultureInfo.InvariantCulture, "Saved fields (*{0})|*{0}", FieldFile.EXTENSION),
                InitialDirectory = GetStartFolder()
            };

            return (Dialog.ShowDialog(_Owner) == DialogResult.OK) ? FieldFile.Load(Dialog.FileName) : null;
        }
    }
}
