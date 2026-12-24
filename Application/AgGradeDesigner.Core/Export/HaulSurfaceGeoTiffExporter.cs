using System.Text;

using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;

namespace AgGradeDesigner.Core.Export
{
    /// <summary>
    /// Writes the ground surface shown by the haul display to a GeoTIFF elevation raster for QGIS and other GIS software.
    /// Each cell is one pixel holding its elevation in metres, placed in the project's WGS 84 UTM zone.
    /// </summary>
    static public class HaulSurfaceGeoTiffExporter
    {
        /// <summary>File extension including the leading dot.</summary>
        public const string FILE_EXTENSION = ".tif";

        /// <summary>Pixel value that marks a cell outside the field.</summary>
        internal const float NODATA_VALUE = -9999.0f;

        /// <summary>EPSG code of WGS 84 / UTM north zone 0. The zone number is added to it.</summary>
        private const int EPSG_UTM_NORTH_BASE = 32600;

        /// <summary>EPSG code of WGS 84 / UTM south zone 0. The zone number is added to it.</summary>
        private const int EPSG_UTM_SOUTH_BASE = 32700;

        /// <summary>Bytes in one pixel.</summary>
        private const int BYTES_PER_PIXEL = sizeof(float);

        /// <summary>Bits in one pixel.</summary>
        private const ushort BITS_PER_PIXEL = 32;

        /// <summary>Compression value for uncompressed pixels.</summary>
        private const ushort COMPRESSION_NONE = 1;

        /// <summary>Photometric value for a single band where larger is brighter.</summary>
        private const ushort PHOTOMETRIC_BLACK_IS_ZERO = 1;

        /// <summary>Sample format value for floating-point pixels.</summary>
        private const ushort SAMPLE_FORMAT_FLOAT = 3;

        /// <summary>GeoTIFF key for the kind of coordinate system.</summary>
        private const ushort KEY_MODEL_TYPE = 1024;

        /// <summary>Model type value for projected coordinates.</summary>
        private const ushort MODEL_TYPE_PROJECTED = 1;

        /// <summary>GeoTIFF key for how a pixel relates to its coordinate.</summary>
        private const ushort KEY_RASTER_TYPE = 1025;

        /// <summary>Raster type value for pixels that cover an area.</summary>
        private const ushort RASTER_TYPE_AREA = 1;

        /// <summary>GeoTIFF key for the EPSG code of the projected coordinate system.</summary>
        private const ushort KEY_PROJECTED_CRS = 3072;

        /// <summary>TIFF byte-order mark for little-endian files.</summary>
        private const string LITTLE_ENDIAN_MARK = "II";

        /// <summary>TIFF version number.</summary>
        private const ushort TIFF_VERSION = 42;

        /// <summary>Length of the TIFF header, where the tag directory starts.</summary>
        private const int HEADER_BYTES = 8;

        /// <summary>Length of one tag entry.</summary>
        private const int TAG_ENTRY_BYTES = 12;

        /// <summary>Length of the tag count before the entries.</summary>
        private const int TAG_COUNT_BYTES = sizeof(ushort);

        /// <summary>Length of the next-directory offset after the entries.</summary>
        private const int NEXT_DIRECTORY_BYTES = sizeof(uint);

        /// <summary>Largest tag value stored inside its entry.</summary>
        private const int INLINE_VALUE_BYTES = 4;

        /// <summary>Tag values start on an even byte.</summary>
        private const int VALUE_ALIGNMENT = 2;

        /// <summary>
        /// TIFF field types used by the writer.
        /// </summary>
        private enum FieldType : ushort
        {
            Ascii  = 2,
            Short  = 3,
            Long   = 4,
            Double = 12
        }

        /// <summary>
        /// TIFF, GeoTIFF and GDAL tags used by the writer, in the ascending order the file needs.
        /// </summary>
        private enum Tag : ushort
        {
            ImageWidth      = 256,
            ImageLength     = 257,
            BitsPerSample   = 258,
            Compression     = 259,
            Photometric     = 262,
            StripOffsets    = 273,
            SamplesPerPixel = 277,
            RowsPerStrip    = 278,
            StripByteCounts = 279,
            SampleFormat    = 339,
            ModelPixelScale = 33550,
            ModelTiepoint   = 33922,
            GeoKeyDirectory = 34735,
            GdalMetadata    = 42112,
            GdalNoData      = 42113
        }

        /// <summary>
        /// Exports the surface the haul display shows at a route slider position.
        /// </summary>
        /// <param name="FilePath">Destination path.</param>
        /// <param name="Project">Project that holds the haul plan.</param>
        /// <param name="RouteScrubIndex">Zero-based route slider position.</param>
        /// <exception cref="InvalidOperationException">The project has no haul plan or the surface is empty.</exception>
        static public void Export
            (
            string FilePath,
            ProjectDocument Project,
            int RouteScrubIndex
            )
        {
            HaulGrid Grid = HaulSurfaceExport.ResolveDisplayedGrid(Project, RouteScrubIndex);

            // Build the whole image first so a failure leaves any existing file untouched.
            byte[] Image = BuildImage(Grid);
            File.WriteAllBytes(FilePath, Image);
        }

        /// <summary>
        /// Builds a single-band 32-bit float GeoTIFF from a haul grid.
        /// </summary>
        /// <param name="Grid">Haul grid holding the surface in its existing elevations.</param>
        /// <returns>GeoTIFF file bytes.</returns>
        /// <exception cref="InvalidOperationException">The grid has no elevations.</exception>
        static internal byte[] BuildImage
            (
            HaulGrid Grid
            )
        {
            byte[] Pixels = BuildPixels(Grid);
            double NorthEdge = Grid.MinY + (Grid.Height * Grid.GridSizeM);
            int Epsg = (Grid.IsNorthern ? EPSG_UTM_NORTH_BASE : EPSG_UTM_SOUTH_BASE) + Grid.Zone;

            // The first row is the GeoTIFF version (1.1.0) and the key count.
            // Each key row is the key, zero for "value stored here", one value, and the value.
            ushort[] GeoKeys =
            {
                1, 1, 0, 3,
                KEY_MODEL_TYPE, 0, 1, MODEL_TYPE_PROJECTED,
                KEY_RASTER_TYPE, 0, 1, RASTER_TYPE_AREA,
                KEY_PROJECTED_CRS, 0, 1, (ushort)Epsg
            };

            List<(Tag Tag, FieldType Type, int Count, byte[] Value)> Tags = new List<(Tag Tag, FieldType Type, int Count, byte[] Value)>
            {
                LongTag(Tag.ImageWidth, Grid.Width),
                LongTag(Tag.ImageLength, Grid.Height),
                ShortTag(Tag.BitsPerSample, BITS_PER_PIXEL),
                ShortTag(Tag.Compression, COMPRESSION_NONE),
                ShortTag(Tag.Photometric, PHOTOMETRIC_BLACK_IS_ZERO),
                LongTag(Tag.StripOffsets, 0),
                ShortTag(Tag.SamplesPerPixel, 1),
                LongTag(Tag.RowsPerStrip, Grid.Height),
                LongTag(Tag.StripByteCounts, Pixels.Length),
                ShortTag(Tag.SampleFormat, SAMPLE_FORMAT_FLOAT),
                DoubleTag(Tag.ModelPixelScale, Grid.GridSizeM, Grid.GridSizeM, 0.0),
                // The tie point is the outer corner of the north-west pixel.
                DoubleTag(Tag.ModelTiepoint, 0.0, 0.0, 0.0, Grid.MinX, NorthEdge, 0.0),
                ShortTag(Tag.GeoKeyDirectory, GeoKeys),
                AsciiTag(Tag.GdalMetadata, "<GDALMetadata><Item name=\"UNITTYPE\" sample=\"0\" role=\"unittype\">m</Item></GDALMetadata>"),
                AsciiTag(Tag.GdalNoData, NODATA_VALUE.ToString("F0", System.Globalization.CultureInfo.InvariantCulture))
            };

            // Values too long for their entry follow the directory, and the pixels follow those.
            int ValuesStart = HEADER_BYTES + TAG_COUNT_BYTES + (Tags.Count * TAG_ENTRY_BYTES) + NEXT_DIRECTORY_BYTES;
            int PixelsStart = ValuesStart + Tags.Where(Entry => Entry.Value.Length > INLINE_VALUE_BYTES).Sum(Entry => Align(Entry.Value.Length));
            int OffsetsIndex = Tags.FindIndex(Entry => Entry.Tag == Tag.StripOffsets);
            Tags[OffsetsIndex] = LongTag(Tag.StripOffsets, PixelsStart);

            using MemoryStream Stream = new MemoryStream(PixelsStart + Pixels.Length);
            using BinaryWriter Writer = new BinaryWriter(Stream);
            Writer.Write(Encoding.ASCII.GetBytes(LITTLE_ENDIAN_MARK));
            Writer.Write(TIFF_VERSION);
            Writer.Write((uint)HEADER_BYTES);
            Writer.Write((ushort)Tags.Count);

            int ValueOffset = ValuesStart;
            foreach ((Tag Tag, FieldType Type, int Count, byte[] Value) Entry in Tags)
            {
                Writer.Write((ushort)Entry.Tag);
                Writer.Write((ushort)Entry.Type);
                Writer.Write((uint)Entry.Count);
                if (Entry.Value.Length > INLINE_VALUE_BYTES)
                {
                    Writer.Write((uint)ValueOffset);
                    ValueOffset += Align(Entry.Value.Length);
                }
                else
                {
                    Writer.Write(Pad(Entry.Value, INLINE_VALUE_BYTES));
                }
            }

            // Zero means there is no second image.
            Writer.Write(0u);
            foreach ((Tag Tag, FieldType Type, int Count, byte[] Value) Entry in Tags)
            {
                if (Entry.Value.Length > INLINE_VALUE_BYTES)
                    Writer.Write(Pad(Entry.Value, Align(Entry.Value.Length)));
            }

            Writer.Write(Pixels);
            Writer.Flush();
            return Stream.ToArray();
        }

        /// <summary>
        /// Builds the pixel block, with the northern row first as rasters expect.
        /// </summary>
        /// <param name="Grid">Haul grid, whose first row is the southern one.</param>
        /// <returns>Little-endian 32-bit float pixels.</returns>
        /// <exception cref="InvalidOperationException">The grid has no elevations.</exception>
        static private byte[] BuildPixels
            (
            HaulGrid Grid
            )
        {
            bool HasElevation = false;
            using MemoryStream Stream = new MemoryStream(Grid.Width * Grid.Height * BYTES_PER_PIXEL);
            using BinaryWriter Writer = new BinaryWriter(Stream);
            for (int Row = Grid.Height - 1; Row >= 0; Row--)
            {
                for (int Col = 0; Col < Grid.Width; Col++)
                {
                    bool OnSurface = HaulSurfaceExport.IsOnSurface(Grid, Row, Col);
                    HasElevation |= OnSurface;
                    Writer.Write(OnSurface ? (float)Grid.Existing[Row, Col] : NODATA_VALUE);
                }
            }

            if (!HasElevation)
                throw new InvalidOperationException("The haul surface has no elevations to export.");

            Writer.Flush();
            return Stream.ToArray();
        }

        /// <summary>
        /// Builds a tag holding 16-bit values.
        /// </summary>
        /// <param name="Tag">Tag number.</param>
        /// <param name="Values">Tag values.</param>
        /// <returns>Tag entry.</returns>
        static private (Tag Tag, FieldType Type, int Count, byte[] Value) ShortTag
            (
            Tag Tag,
            params ushort[] Values
            )
        {
            return (Tag, FieldType.Short, Values.Length, Values.SelectMany(BitConverter.GetBytes).ToArray());
        }

        /// <summary>
        /// Builds a tag holding one 32-bit value.
        /// </summary>
        /// <param name="Tag">Tag number.</param>
        /// <param name="Value">Tag value.</param>
        /// <returns>Tag entry.</returns>
        static private (Tag Tag, FieldType Type, int Count, byte[] Value) LongTag
            (
            Tag Tag,
            int Value
            )
        {
            return (Tag, FieldType.Long, 1, BitConverter.GetBytes((uint)Value));
        }

        /// <summary>
        /// Builds a tag holding 64-bit float values.
        /// </summary>
        /// <param name="Tag">Tag number.</param>
        /// <param name="Values">Tag values.</param>
        /// <returns>Tag entry.</returns>
        static private (Tag Tag, FieldType Type, int Count, byte[] Value) DoubleTag
            (
            Tag Tag,
            params double[] Values
            )
        {
            return (Tag, FieldType.Double, Values.Length, Values.SelectMany(BitConverter.GetBytes).ToArray());
        }

        /// <summary>
        /// Builds a tag holding zero-terminated text.
        /// </summary>
        /// <param name="Tag">Tag number.</param>
        /// <param name="Text">Tag text.</param>
        /// <returns>Tag entry.</returns>
        static private (Tag Tag, FieldType Type, int Count, byte[] Value) AsciiTag
            (
            Tag Tag,
            string Text
            )
        {
            byte[] Value = Encoding.ASCII.GetBytes(Text + '\0');
            return (Tag, FieldType.Ascii, Value.Length, Value);
        }

        /// <summary>
        /// Rounds a value length up to the next even byte.
        /// </summary>
        /// <param name="Length">Length in bytes.</param>
        /// <returns>Aligned length in bytes.</returns>
        static private int Align
            (
            int Length
            )
        {
            return Length + (Length % VALUE_ALIGNMENT);
        }

        /// <summary>
        /// Copies a value into a longer zero-filled array.
        /// </summary>
        /// <param name="Value">Value bytes.</param>
        /// <param name="Length">Length of the result.</param>
        /// <returns>Padded value.</returns>
        static private byte[] Pad
            (
            byte[] Value,
            int Length
            )
        {
            byte[] Padded = new byte[Length];
            Value.CopyTo(Padded, 0);
            return Padded;
        }
    }
}
