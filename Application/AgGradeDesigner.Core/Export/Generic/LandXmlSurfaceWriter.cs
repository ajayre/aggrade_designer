using System.Globalization;
using System.Xml;

using AgGradeDesigner.Core.Export.CutSheet;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Export.Generic
{
    /// <summary>
    /// Writes one surface as a LandXML 1.2 file, in metres and UTM coordinates.
    /// </summary>
    static public class LandXmlSurfaceWriter
    {
        /// <summary>LandXML 1.2 namespace.</summary>
        public const string NAMESPACE = "http://www.landxml.org/schema/LandXML-1.2";

        /// <summary>LandXML version.</summary>
        private const string VERSION = "1.2";

        /// <summary>Format of coordinates and heights: tenths of a millimetre.</summary>
        private const string METRES = "0.0000";

        /// <summary>
        /// Writes a surface.
        /// </summary>
        /// <param name="Output">Stream to write to. It is left open.</param>
        /// <param name="Name">Surface name, which most software shows.</param>
        /// <param name="ProjectName">Project name.</param>
        /// <param name="Ground">Grid the mesh was made from, for its place on the map.</param>
        /// <param name="Heights">Heights in metres, by row and column.</param>
        /// <param name="Mesh">Triangles.</param>
        /// <param name="Date">Date and time to put in the file.</param>
        static public void Write
            (
            Stream Output,
            string Name,
            string ProjectName,
            CutSheetSurface Ground,
            double[,] Heights,
            TerrainMesh Mesh,
            DateTime Date
            )
        {
            XmlWriterSettings Settings = new XmlWriterSettings { Indent = true, IndentChars = " ", CloseOutput = false };
            using XmlWriter Writer = XmlWriter.Create(Output, Settings);
            Writer.WriteStartDocument();
            Writer.WriteStartElement("LandXML", NAMESPACE);
            Writer.WriteAttributeString("version", VERSION);
            Writer.WriteAttributeString("date", Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            Writer.WriteAttributeString("time", Date.ToString("HH:mm:ss", CultureInfo.InvariantCulture));

            Writer.WriteStartElement("Units");
            Writer.WriteStartElement("Metric");
            Writer.WriteAttributeString("areaUnit", "squareMeter");
            Writer.WriteAttributeString("linearUnit", "meter");
            Writer.WriteAttributeString("volumeUnit", "cubicMeter");
            Writer.WriteAttributeString("temperatureUnit", "celsius");
            Writer.WriteAttributeString("pressureUnit", "milliBars");
            Writer.WriteEndElement();
            Writer.WriteEndElement();

            Writer.WriteStartElement("CoordinateSystem");
            Writer.WriteAttributeString("name", GenericExporter.CoordinateSystemName(Ground));
            Writer.WriteAttributeString("epsgCode", GenericExporter.EpsgCode(Ground).ToString(CultureInfo.InvariantCulture));
            Writer.WriteEndElement();

            Writer.WriteStartElement("Project");
            Writer.WriteAttributeString("name", ProjectName);
            Writer.WriteEndElement();
            Writer.WriteStartElement("Application");
            Writer.WriteAttributeString("name", ProjectDocument.APPLICATION_NAME);
            Writer.WriteAttributeString("version", ProjectDocument.APPLICATION_VERSION);
            Writer.WriteEndElement();

            Writer.WriteStartElement("Surfaces");
            Writer.WriteStartElement("Surface");
            Writer.WriteAttributeString("name", Name);
            Writer.WriteStartElement("Definition");
            Writer.WriteAttributeString("surfType", "TIN");
            Writer.WriteStartElement("Pnts");
            for (int Index = 0; Index < Mesh.Vertices.Count; Index++)
            {
                (int Col, int Row) = Mesh.Vertices[Index];
                (double EastingM, double NorthingM) = GenericExporter.CellMiddle(Ground, Col, Row);
                Writer.WriteStartElement("P");
                Writer.WriteAttributeString("id", (Index + 1).ToString(CultureInfo.InvariantCulture));
                // LandXML puts northing before easting.
                Writer.WriteString(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{NorthingM.ToString(METRES, CultureInfo.InvariantCulture)} {EastingM.ToString(METRES, CultureInfo.InvariantCulture)} {Heights[Row, Col].ToString(METRES, CultureInfo.InvariantCulture)}"));
                Writer.WriteEndElement();
            }

            Writer.WriteEndElement();
            Writer.WriteStartElement("Faces");
            foreach ((int A, int B, int C) in Mesh.Triangles)
                Writer.WriteElementString("F", string.Create(CultureInfo.InvariantCulture, $"{A + 1} {B + 1} {C + 1}"));

            Writer.WriteEndElement();
            Writer.WriteEndElement();
            Writer.WriteEndElement();
            Writer.WriteEndElement();
            Writer.WriteEndElement();
            Writer.WriteEndDocument();
        }
    }
}
