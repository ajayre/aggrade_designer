using System.Text.Json;

namespace AgGradeDesigner.Core.Export.Generic
{
    /// <summary>
    /// Writes a GeoJSON feature collection one feature at a time.
    /// </summary>
    public sealed class GeoJsonWriter : IDisposable
    {
        /// <summary>Decimals of a degree, which is about a millimetre.</summary>
        private const int DEGREE_DECIMALS = 8;

        /// <summary>Decimals of every other number.</summary>
        private const int VALUE_DECIMALS = 3;

        /// <summary>JSON output.</summary>
        private readonly Utf8JsonWriter _Json;

        /// <summary>
        /// Starts a collection.
        /// </summary>
        /// <param name="Output">Stream to write to. It is left open.</param>
        /// <param name="Name">Name of the collection.</param>
        public GeoJsonWriter
            (
            Stream Output,
            string Name
            )
        {
            _Json = new Utf8JsonWriter(Output);
            _Json.WriteStartObject();
            _Json.WriteString("type", "FeatureCollection");
            _Json.WriteString("name", Name);
            _Json.WriteNumber("format_version", GenericExporter.FORMAT_VERSION);
            _Json.WriteStartArray("features");
        }

        /// <summary>
        /// Writes a feature at one place.
        /// </summary>
        /// <param name="Place">WGS-84 position in degrees.</param>
        /// <param name="Properties">Names and values. A null value is left out.</param>
        public void WritePoint
            (
            (double Lat, double Lon) Place,
            params (string Name, object? Value)[] Properties
            )
        {
            StartFeature("Point");
            WritePosition(Place);
            EndFeature(Properties);
        }

        /// <summary>
        /// Writes a line feature.
        /// </summary>
        /// <param name="Line">WGS-84 positions in degrees, in order.</param>
        /// <param name="Properties">Names and values. A null value is left out.</param>
        public void WriteLine
            (
            IEnumerable<(double Lat, double Lon)> Line,
            params (string Name, object? Value)[] Properties
            )
        {
            StartFeature("LineString");
            _Json.WriteStartArray();
            foreach ((double Lat, double Lon) Place in Line)
                WritePosition(Place);
            _Json.WriteEndArray();
            EndFeature(Properties);
        }

        /// <summary>
        /// Writes an area feature.
        /// </summary>
        /// <param name="Ring">WGS-84 corners in degrees, in either direction. The first need not be repeated.</param>
        /// <param name="Properties">Names and values. A null value is left out.</param>
        public void WritePolygon
            (
            IEnumerable<(double Lat, double Lon)> Ring,
            params (string Name, object? Value)[] Properties
            )
        {
            List<(double Lat, double Lon)> Corners = Ring.ToList();
            if (Corners.Count > 1 && Corners[0] == Corners[Corners.Count - 1])
                Corners.RemoveAt(Corners.Count - 1);

            // GeoJSON wants the outside edge counterclockwise and closed.
            double TwiceArea = 0.0;
            for (int Index = 0; Index < Corners.Count; Index++)
            {
                (double Lat, double Lon) From = Corners[Index];
                (double Lat, double Lon) To = Corners[(Index + 1) % Corners.Count];
                TwiceArea += ((From.Lon - Corners[0].Lon) * (To.Lat - Corners[0].Lat)) - ((To.Lon - Corners[0].Lon) * (From.Lat - Corners[0].Lat));
            }

            if (TwiceArea < 0.0)
                Corners.Reverse();

            StartFeature("Polygon");
            _Json.WriteStartArray();
            _Json.WriteStartArray();
            foreach ((double Lat, double Lon) Corner in Corners.Append(Corners[0]))
                WritePosition(Corner);
            _Json.WriteEndArray();
            _Json.WriteEndArray();
            EndFeature(Properties);
        }

        /// <summary>
        /// Ends the collection.
        /// </summary>
        public void Dispose
            (
            )
        {
            _Json.WriteEndArray();
            _Json.WriteEndObject();
            _Json.Dispose();
        }

        /// <summary>
        /// Starts a feature up to its coordinates.
        /// </summary>
        /// <param name="Geometry">GeoJSON geometry type.</param>
        private void StartFeature
            (
            string Geometry
            )
        {
            _Json.WriteStartObject();
            _Json.WriteString("type", "Feature");
            _Json.WriteStartObject("geometry");
            _Json.WriteString("type", Geometry);
            _Json.WritePropertyName("coordinates");
        }

        /// <summary>
        /// Writes one position. GeoJSON puts longitude first.
        /// </summary>
        /// <param name="Place">WGS-84 position in degrees.</param>
        private void WritePosition
            (
            (double Lat, double Lon) Place
            )
        {
            _Json.WriteStartArray();
            _Json.WriteNumberValue(Math.Round(Place.Lon, DEGREE_DECIMALS));
            _Json.WriteNumberValue(Math.Round(Place.Lat, DEGREE_DECIMALS));
            _Json.WriteEndArray();
        }

        /// <summary>
        /// Writes the properties and ends the feature.
        /// </summary>
        /// <param name="Properties">Names and values. A null value is left out.</param>
        private void EndFeature
            (
            (string Name, object? Value)[] Properties
            )
        {
            _Json.WriteEndObject();
            _Json.WriteStartObject("properties");
            foreach ((string Name, object? Value) in Properties)
            {
                switch (Value)
                {
                    case null:
                        break;
                    case string Text:
                        _Json.WriteString(Name, Text);
                        break;
                    case bool Flag:
                        _Json.WriteBoolean(Name, Flag);
                        break;
                    case int Number:
                        _Json.WriteNumber(Name, Number);
                        break;
                    case double Number:
                        _Json.WriteNumber(Name, Math.Round(Number, VALUE_DECIMALS));
                        break;
                    case IEnumerable<double> Numbers:
                        _Json.WriteStartArray(Name);
                        foreach (double Number in Numbers)
                            _Json.WriteNumberValue(Math.Round(Number, VALUE_DECIMALS));
                        _Json.WriteEndArray();
                        break;
                    default:
                        throw new ArgumentException($"{Name} has a type GeoJSON export does not write.", nameof(Properties));
                }
            }

            _Json.WriteEndObject();
            _Json.WriteEndObject();
        }
    }
}
