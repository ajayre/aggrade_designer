using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;

namespace AgGradeDesigner.Core.Lidar
{
    /// <summary>
    /// Downloads bare-earth elevations from the USGS 3DEP image service. The service picks the best
    /// data it has for each spot, which is 1 m lidar for most US farmland.
    /// </summary>
    public class UsgsElevationClient
    {
        /// <summary>Address of the 3DEP image service.</summary>
        private const string SERVICE_URL = "https://elevation.nationalmap.gov/arcgis/rest/services/3DEPElevation/ImageServer";

        /// <summary>Ground size of a requested pixel in metres, matching the best data available.</summary>
        private const double TARGET_PIXEL_M = 1.0;

        /// <summary>Most pixels requested in either direction. The service itself allows 8000.</summary>
        private const int MAX_PIXELS = 4000;

        /// <summary>Extra pixels around the field so points on the outline can still be interpolated.</summary>
        private const int MARGIN_PIXELS = 4;

        /// <summary>Bytes in one 32-bit elevation.</summary>
        private const int BYTES_PER_ELEVATION = sizeof(float);

        /// <summary>Pixels described by one byte of the validity bitmap.</summary>
        private const int BITS_PER_BYTE = 8;

        /// <summary>Most spots checked when finding out which datasets cover the field.</summary>
        private const int MAX_SOURCE_SAMPLES = 25;

        /// <summary>Resolutions below this are in degrees, because no USGS dataset is finer than 1 cm.</summary>
        private const double DEGREE_RESOLUTION_LIMIT = 0.01;

        /// <summary>Metres in one degree of latitude, used to convert resolutions given in degrees.</summary>
        private const double METERS_PER_DEGREE = 111320.0;

        /// <summary>Dates are stored as yyyymmdd, so this divisor leaves the year.</summary>
        private const int DATE_YEAR_DIVISOR = 10000;

        /// <summary>Attempts made before giving up on a request.</summary>
        private const int MAX_ATTEMPTS = 3;

        /// <summary>Pause between attempts.</summary>
        static private readonly TimeSpan RETRY_DELAY = TimeSpan.FromSeconds(2);

        /// <summary>Connection used for all requests.</summary>
        private readonly HttpClient _Http;

        /// <summary>
        /// Creates a client
        /// </summary>
        /// <param name="Http">Connection to use. The caller owns it</param>
        public UsgsElevationClient
            (
            HttpClient Http
            )
        {
            _Http = Http;
        }

        /// <summary>
        /// Downloads the elevations covering a field
        /// </summary>
        /// <param name="Boundary">Field to cover</param>
        /// <param name="Cancellation">Cancels the download</param>
        /// <returns>Elevation grid that covers the whole field</returns>
        /// <exception cref="FieldException">The service could not be reached or returned something unusable</exception>
        public async Task<ElevationGrid> DownloadGridAsync
            (
            FieldBoundary Boundary,
            CancellationToken Cancellation = default
            )
        {
            double West = LidarMercator.ToX(Boundary.Vertices.Min(Vertex => Vertex.Longitude));
            double East = LidarMercator.ToX(Boundary.Vertices.Max(Vertex => Vertex.Longitude));
            double South = LidarMercator.ToY(Boundary.Vertices.Min(Vertex => Vertex.Latitude));
            double North = LidarMercator.ToY(Boundary.Vertices.Max(Vertex => Vertex.Latitude));

            // Web Mercator stretches distances away from the equator, so stretch the pixel by the same amount.
            double Stretch = 1 / Math.Cos(Boundary.Vertices[0].Latitude * LidarUnits.RADIANS_PER_DEGREE);
            double PixelSize = Math.Max(TARGET_PIXEL_M * Stretch, Math.Max(East - West, North - South) / MAX_PIXELS);

            // The size is derived from whole pixels because the service silently shifts a box that does not fit.
            int Width = (int)Math.Ceiling((East - West) / PixelSize) + (2 * MARGIN_PIXELS);
            int Height = (int)Math.Ceiling((North - South) / PixelSize) + (2 * MARGIN_PIXELS);
            double MinX = West - (MARGIN_PIXELS * PixelSize);
            double MaxY = North + (MARGIN_PIXELS * PixelSize);
            double MaxX = MinX + (Width * PixelSize);
            double MinY = MaxY - (Height * PixelSize);

            string Url = string.Create(
                CultureInfo.InvariantCulture,
                $"{SERVICE_URL}/exportImage?bbox={MinX},{MinY},{MaxX},{MaxY}&bboxSR=3857&imageSR=3857&size={Width},{Height}&format=bsq&pixelType=F32&interpolation=RSP_BilinearInterpolation&f=image");
            byte[] Raw = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, Url), Cancellation);

            float[] Elevations = ParseElevations(Raw, Width * Height);
            return new ElevationGrid(MinX, MaxY, PixelSize, Width, Height, Elevations);
        }

        /// <summary>
        /// Finds which USGS datasets supply the elevations for a field
        /// </summary>
        /// <param name="Boundary">Field to look up</param>
        /// <param name="Cancellation">Cancels the lookup</param>
        /// <returns>Distinct datasets, coarsest first. Empty when there is no data</returns>
        /// <exception cref="FieldException">The service could not be reached</exception>
        public async Task<IReadOnlyList<ElevationSource>> GetSourcesAsync
            (
            FieldBoundary Boundary,
            CancellationToken Cancellation = default
            )
        {
            // Corners are the spots most likely to fall in a neighbouring dataset, so they make good samples.
            int Stride = (Boundary.Vertices.Count + MAX_SOURCE_SAMPLES - 1) / MAX_SOURCE_SAMPLES;
            double[][] Samples = Boundary.Vertices
                .Where((Vertex, Index) => Index % Stride == 0)
                .Select(Vertex => new double[] { Vertex.Longitude, Vertex.Latitude })
                .ToArray();
            string Geometry = JsonSerializer.Serialize(new { points = Samples, spatialReference = new { wkid = 4326 } });
            Dictionary<string, string> Form = new Dictionary<string, string>
            {
                ["geometry"] = Geometry,
                ["geometryType"] = "esriGeometryMultipoint",
                ["returnFirstValueOnly"] = "true",
                ["outFields"] = "*",
                ["f"] = "json"
            };

            byte[] Raw = await SendAsync(
                () => new HttpRequestMessage(HttpMethod.Post, $"{SERVICE_URL}/getSamples") { Content = new FormUrlEncodedContent(Form) },
                Cancellation);
            return ParseSources(Raw);
        }

        /// <summary>
        /// Reads the raw picture format, which is every elevation followed by one validity bit per pixel
        /// </summary>
        /// <param name="Raw">Response body</param>
        /// <param name="PixelCount">Number of pixels requested</param>
        /// <returns>Elevations in metres, with NaN where USGS has no data</returns>
        /// <exception cref="FieldException">The response is not a complete picture</exception>
        static internal float[] ParseElevations
            (
            byte[] Raw,
            int PixelCount
            )
        {
            // Service errors arrive as a short text body with a success status, so the length check catches them.
            int ElevationBytes = PixelCount * BYTES_PER_ELEVATION;
            int ValidityBytes = (PixelCount + BITS_PER_BYTE - 1) / BITS_PER_BYTE;
            if (Raw.Length < ElevationBytes + ValidityBytes) throw new FieldException("The USGS elevation service returned an error instead of elevations. Try again in a few minutes.");

            float[] Elevations = new float[PixelCount];
            for (int Pixel = 0; Pixel < PixelCount; Pixel++)
            {
                // Missing ground is sent as zero, which would pass for a flat field at sea level, so the
                // validity bit decides. Bits run from the high end of each byte without row padding.
                int Validity = Raw[ElevationBytes + (Pixel / BITS_PER_BYTE)] >> (BITS_PER_BYTE - 1 - (Pixel % BITS_PER_BYTE));
                bool IsValid = (Validity & 1) != 0;
                Elevations[Pixel] = IsValid
                    ? BinaryPrimitives.ReadSingleLittleEndian(Raw.AsSpan(Pixel * BYTES_PER_ELEVATION, BYTES_PER_ELEVATION))
                    : float.NaN;
            }

            return Elevations;
        }

        /// <summary>
        /// Reads the datasets out of a sample response
        /// </summary>
        /// <param name="Raw">JSON returned by the service</param>
        /// <returns>Distinct datasets, coarsest first</returns>
        static internal IReadOnlyList<ElevationSource> ParseSources
            (
            byte[] Raw
            )
        {
            try
            {
                using JsonDocument Document = JsonDocument.Parse(Raw);
                List<ElevationSource> Sources = new List<ElevationSource>();
                if (!Document.RootElement.TryGetProperty("samples", out JsonElement Samples)) return Sources;

                foreach (JsonElement Sample in Samples.EnumerateArray())
                {
                    if (!Sample.TryGetProperty("attributes", out JsonElement Attributes)) continue;

                    double Resolution = Sample.TryGetProperty("resolution", out JsonElement Value) ? ReadNumber(Value) ?? 0 : 0;
                    if (Resolution < DEGREE_RESOLUTION_LIMIT) Resolution *= METERS_PER_DEGREE;

                    string Name = Attributes.TryGetProperty("Name", out JsonElement NameValue) ? NameValue.ToString() : "Unknown";
                    double? StartDate = Attributes.TryGetProperty("StartDate", out JsonElement DateValue) ? ReadNumber(DateValue) : null;
                    int? Year = StartDate.HasValue ? (int)StartDate.Value / DATE_YEAR_DIVISOR : null;
                    Sources.Add(new ElevationSource(Name, Resolution, Year));
                }

                return Sources.Distinct().OrderByDescending(Source => Source.ResolutionM).ToList();
            }
            catch (JsonException Failure)
            {
                throw new FieldException("The USGS elevation service returned an unexpected answer. Try again in a few minutes.", Failure);
            }
        }

        /// <summary>
        /// Reads a number that the service may send either as a number or as text
        /// </summary>
        /// <param name="Value">JSON value to read</param>
        /// <returns>The number, or null when it is not one</returns>
        static private double? ReadNumber
            (
            JsonElement Value
            )
        {
            return double.TryParse(Value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double Number) ? Number : null;
        }

        /// <summary>
        /// Sends a request, retrying brief failures
        /// </summary>
        /// <param name="CreateRequest">Builds the request. Called once per attempt because a request cannot be reused</param>
        /// <param name="Cancellation">Cancels the request</param>
        /// <returns>Response body</returns>
        private async Task<byte[]> SendAsync
            (
            Func<HttpRequestMessage> CreateRequest,
            CancellationToken Cancellation
            )
        {
            for (int Attempt = 1; ; Attempt++)
            {
                try
                {
                    using HttpRequestMessage Request = CreateRequest();
                    using HttpResponseMessage Response = await _Http.SendAsync(Request, Cancellation);
                    Response.EnsureSuccessStatusCode();
                    return await Response.Content.ReadAsByteArrayAsync(Cancellation);
                }
                catch (Exception Failure) when ((Failure is HttpRequestException) || ((Failure is TaskCanceledException) && (!Cancellation.IsCancellationRequested)))
                {
                    // A timeout surfaces as TaskCanceledException, so it is told apart from a real cancel above.
                    if (Attempt >= MAX_ATTEMPTS)
                    {
                        // A status code means the service was reached, so the user's connection is not the problem.
                        bool WasReached = (Failure is HttpRequestException Rejected) && (Rejected.StatusCode != null);
                        throw new FieldException(
                            WasReached
                                ? "The USGS elevation service could not supply this area. It may be busy, or it may have no data here. Try again in a few minutes."
                                : "Could not reach the USGS elevation service. Check the internet connection and try again.",
                            Failure);
                    }

                    await Task.Delay(RETRY_DELAY, Cancellation);
                }
            }
        }
    }
}
