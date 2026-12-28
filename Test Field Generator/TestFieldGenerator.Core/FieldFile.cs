using System.Text.Json;

namespace TestFieldGenerator.Core
{
    /// <summary>
    /// The outline and settings behind a generated survey, saved beside it so the field can be reopened,
    /// adjusted and generated again.
    /// </summary>
    public class FieldFile
    {
        /// <summary>Extension of a saved field.</summary>
        public const string EXTENSION = ".field.json";

        /// <summary>JSON layout shared by reading and writing.</summary>
        static private readonly JsonSerializerOptions JSON_OPTIONS = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };

        /// <summary>Field name, also used as the file name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Corners of the outline in order.</summary>
        public List<GeoPoint> Outline { get; set; } = new List<GeoPoint>();

        /// <summary>How the survey was driven.</summary>
        public SurveySettings Settings { get; set; } = new SurveySettings();

        /// <summary>
        /// Saves the field
        /// </summary>
        /// <param name="FileName">Path and name of the file to write</param>
        public void Save
            (
            string FileName
            )
        {
            File.WriteAllText(FileName, JsonSerializer.Serialize(this, JSON_OPTIONS));
        }

        /// <summary>
        /// Loads a saved field
        /// </summary>
        /// <param name="FileName">Path and name of the file to read</param>
        /// <returns>The saved field</returns>
        /// <exception cref="FieldException">The file is not a saved field</exception>
        static public FieldFile Load
            (
            string FileName
            )
        {
            try
            {
                FieldFile? Loaded = JsonSerializer.Deserialize<FieldFile>(File.ReadAllText(FileName), JSON_OPTIONS);
                if ((Loaded != null) && (Loaded.Outline != null) && (Loaded.Outline.Count > 0) && (Loaded.Settings != null)) return Loaded;
            }
            catch (JsonException)
            {
                // Reported below with the same message as a file that parses but is not a field.
            }

            throw new FieldException("That file is not a saved field.");
        }
    }
}
