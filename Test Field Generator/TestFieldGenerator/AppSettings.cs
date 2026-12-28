using System.Text.Json;

namespace TestFieldGenerator
{
    /// <summary>
    /// Choices remembered between runs, stored in the user's local application data.
    /// </summary>
    internal class AppSettings
    {
        /// <summary>Folder name used under local application data.</summary>
        private const string DATA_FOLDER_NAME = "AgGrade Test Field Generator";

        /// <summary>Starting map latitude, the middle of the US.</summary>
        private const double DEFAULT_LATITUDE = 38.5;

        /// <summary>Starting map longitude, the middle of the US.</summary>
        private const double DEFAULT_LONGITUDE = -96.0;

        /// <summary>Starting map zoom, which shows the whole country.</summary>
        private const double DEFAULT_ZOOM = 5;

        /// <summary>Folder that holds this application's private files.</summary>
        static public string DataFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), DATA_FOLDER_NAME); }
        }

        /// <summary>Folder chosen for the last survey, offered first the next time.</summary>
        public string OutputFolder { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        /// <summary>Latitude at the centre of the map.</summary>
        public double Latitude { get; set; } = DEFAULT_LATITUDE;

        /// <summary>Longitude at the centre of the map.</summary>
        public double Longitude { get; set; } = DEFAULT_LONGITUDE;

        /// <summary>Map zoom level.</summary>
        public double Zoom { get; set; } = DEFAULT_ZOOM;

        /// <summary>Full path of the settings file.</summary>
        static private string FileName
        {
            get { return Path.Combine(DataFolder, "settings.json"); }
        }

        /// <summary>
        /// Loads the remembered choices
        /// </summary>
        /// <returns>Saved choices, or defaults when there are none or they cannot be read</returns>
        static public AppSettings Load
            (
            )
        {
            try
            {
                if (File.Exists(FileName)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FileName)) ?? new AppSettings();
            }
            catch (Exception Failure) when ((Failure is IOException) || (Failure is JsonException) || (Failure is UnauthorizedAccessException))
            {
                // Remembered choices are a convenience, so a damaged file must not stop the application.
            }

            return new AppSettings();
        }

        /// <summary>
        /// Saves the choices
        /// </summary>
        public void Save
            (
            )
        {
            try
            {
                Directory.CreateDirectory(DataFolder);
                File.WriteAllText(FileName, JsonSerializer.Serialize(this));
            }
            catch (Exception Failure) when ((Failure is IOException) || (Failure is UnauthorizedAccessException))
            {
                // Losing the last map position is harmless, so this is not reported.
            }
        }
    }
}
