using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// Finds a place on the map from a typed latitude and longitude, a town or an address.
    /// </summary>
    public class PlaceSearch
    {
        /// <summary>
        /// OpenStreetMap search service. Its usage policy allows light use triggered by a person, one request
        /// at a time, so this must not be called on every keystroke.
        /// </summary>
        private const string SEARCH_URL = "https://nominatim.openstreetmap.org/search?format=jsonv2&limit=1&countrycodes=us&q=";

        /// <summary>Largest valid latitude in degrees.</summary>
        private const double MAX_LATITUDE = 90.0;

        /// <summary>Two signed decimal numbers separated by a comma or space.</summary>
        static private readonly Regex COORDINATE_PATTERN = new Regex(@"^\s*(-?\d+(?:\.\d+)?)°?\s*[, ]\s*(-?\d+(?:\.\d+)?)°?\s*$");

        /// <summary>Connection used for searches.</summary>
        private readonly HttpClient _Http;

        /// <summary>
        /// Creates a search
        /// </summary>
        /// <param name="Http">Connection to use. The caller owns it and must set a User-Agent</param>
        public PlaceSearch
            (
            HttpClient Http
            )
        {
            _Http = Http;
        }

        /// <summary>
        /// Finds a place
        /// </summary>
        /// <param name="Text">Latitude and longitude, town or address</param>
        /// <param name="Cancellation">Cancels the search</param>
        /// <returns>Position of the best match, or null when nothing matches</returns>
        /// <exception cref="FieldException">The search service could not be reached</exception>
        public async Task<GeoPoint?> FindAsync
            (
            string Text,
            CancellationToken Cancellation = default
            )
        {
            if (TryParseCoordinates(Text, out GeoPoint Typed)) return Typed;

            try
            {
                string Json = await _Http.GetStringAsync(SEARCH_URL + Uri.EscapeDataString(Text), Cancellation);
                using JsonDocument Document = JsonDocument.Parse(Json);
                foreach (JsonElement Match in Document.RootElement.EnumerateArray())
                {
                    return new GeoPoint(
                        double.Parse(Match.GetProperty("lat").GetString()!, CultureInfo.InvariantCulture),
                        double.Parse(Match.GetProperty("lon").GetString()!, CultureInfo.InvariantCulture));
                }

                return null;
            }
            catch (Exception Failure) when ((Failure is HttpRequestException) || (Failure is TaskCanceledException) || (Failure is JsonException))
            {
                throw new FieldException("Place search is not available right now. You can still pan the map or type a latitude and longitude.", Failure);
            }
        }

        /// <summary>
        /// Reads a typed latitude and longitude
        /// </summary>
        /// <param name="Text">Text to read</param>
        /// <param name="Point">Position when the text is a valid coordinate</param>
        /// <returns>True when the text is a coordinate</returns>
        static public bool TryParseCoordinates
            (
            string Text,
            out GeoPoint Point
            )
        {
            Point = default;
            Match Parsed = COORDINATE_PATTERN.Match(Text);
            if (!Parsed.Success) return false;

            double Latitude = double.Parse(Parsed.Groups[1].Value, CultureInfo.InvariantCulture);
            double Longitude = double.Parse(Parsed.Groups[2].Value, CultureInfo.InvariantCulture);
            if ((Math.Abs(Latitude) > MAX_LATITUDE) || (Math.Abs(Longitude) > LidarUnits.DEGREES_IN_HALF_CIRCLE)) return false;

            Point = new GeoPoint(Latitude, Longitude);
            return true;
        }
    }
}
