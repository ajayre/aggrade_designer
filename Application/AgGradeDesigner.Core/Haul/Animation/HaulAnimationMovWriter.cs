using System.Buffers.Binary;
using System.Text;

namespace AgGradeDesigner.Core.Haul.Animation
{
    /// <summary>
    /// Writes an animation as a QuickTime video whose frames are PNG pictures. Nothing is lost and see-through
    /// backgrounds are kept. The layout follows Apple's QuickTime File Format Specification.
    /// </summary>
    internal static class HaulAnimationMovWriter
    {
        /// <summary>Position of the 64-bit size inside the header of the frame data.</summary>
        private const int LONG_SIZE_OFFSET = 8;

        /// <summary>Size value that says a 64-bit size follows.</summary>
        private const int LONG_SIZE_MARK = 1;

        /// <summary>The number 1 as a 16.16 fraction.</summary>
        private const int FIXED_ONE = 0x00010000;

        /// <summary>The number 1 as a 2.30 fraction, used in the last cell of a matrix.</summary>
        private const int MATRIX_ONE = 0x40000000;

        /// <summary>Resolution of 72 dots per inch as a 16.16 fraction.</summary>
        private const int DPI_72 = 0x00480000;

        /// <summary>Track is on, and used in the movie and its preview.</summary>
        private const int TRACK_FLAGS = 7;

        /// <summary>Quality value for lossless pictures.</summary>
        private const int LOSSLESS_QUALITY = 0x400;

        /// <summary>Bits per pixel with see-through pixels.</summary>
        private const short DEPTH_WITH_ALPHA = 32;

        /// <summary>Bits per pixel without see-through pixels.</summary>
        private const short DEPTH_WITHOUT_ALPHA = 24;

        /// <summary>Length of the compressor name field.</summary>
        private const int NAME_FIELD_BYTES = 32;

        /// <summary>
        /// Writes the video.
        /// </summary>
        /// <param name="Clip">Animation to save.</param>
        /// <param name="FilePath">Path of the video.</param>
        /// <param name="Progress">Receives the part done, from 0 to 1.</param>
        /// <param name="Token">Stops the work.</param>
        public static void Write
            (
            HaulAnimationClip Clip,
            string FilePath,
            IProgress<double>? Progress,
            CancellationToken Token
            )
        {
            int FrameCount = Clip.FrameCount;
            long[] Starts = new long[FrameCount];
            int[] Lengths = new int[FrameCount];

            using FileStream File = new FileStream(FilePath, FileMode.Create, FileAccess.Write);
            File.Write(Atom("ftyp", Text("qt  "), Int32(0), Text("qt  ")));

            // A long animation can pass 4 GB, so the frame data has a 64-bit size, filled in at the end.
            long DataStart = File.Position;
            File.Write(Join(Int32(LONG_SIZE_MARK), Text("mdat"), Int64(0)));
            for (int Frame = 0; Frame < FrameCount; Frame++)
            {
                Token.ThrowIfCancellationRequested();
                byte[] Png = Clip.ReadPng(Frame);
                Starts[Frame] = File.Position;
                Lengths[Frame] = Png.Length;
                File.Write(Png);
                Progress?.Report((Frame + 1) / (double)FrameCount);
            }

            long DataEnd = File.Position;
            File.Position = DataStart + LONG_SIZE_OFFSET;
            File.Write(Int64(DataEnd - DataStart));
            File.Position = DataEnd;
            File.Write(MovieAtom(Clip, Starts, Lengths));
        }

        /// <summary>
        /// Builds the part that describes the video.
        /// </summary>
        /// <param name="Clip">Animation being saved.</param>
        /// <param name="Starts">File position of each frame.</param>
        /// <param name="Lengths">Size of each frame in bytes.</param>
        /// <returns>The movie atom.</returns>
        private static byte[] MovieAtom
            (
            HaulAnimationClip Clip,
            long[] Starts,
            int[] Lengths
            )
        {
            int Rate = HaulAnimationTimeline.FRAMES_PER_SECOND;
            int Count = Starts.Length;
            byte[] Matrix = Join(
                Int32(FIXED_ONE), Int32(0), Int32(0),
                Int32(0), Int32(FIXED_ONE), Int32(0),
                Int32(0), Int32(0), Int32(MATRIX_ONE));

            // Version and flags, two dates, time units per second, length, speed, volume, 10 spare bytes, matrix, 6 preview times, next track.
            byte[] MovieHeader = Atom("mvhd", Int32(0), Int32(0), Int32(0), Int32(Rate), Int32(Count), Int32(FIXED_ONE), Int16(0), new byte[10], Matrix, new byte[24], Int32(2));

            // Flags, two dates, track number, spare, length, 8 spare bytes, layer, group, volume, spare, matrix, size.
            byte[] TrackHeader = Atom("tkhd", Int32(TRACK_FLAGS), Int32(0), Int32(0), Int32(1), Int32(0), Int32(Count), new byte[8], new byte[8], Matrix, Int32(Clip.Width * FIXED_ONE), Int32(Clip.Height * FIXED_ONE));

            byte[] MediaHeader = Atom("mdhd", Int32(0), Int32(0), Int32(0), Int32(Rate), Int32(Count), Int32(0));
            byte[] VideoHeader = Atom("vmhd", Int32(1), new byte[8]);
            byte[] DataPlace = Atom("dinf", Atom("dref", Int32(0), Int32(1), Atom("url ", Int32(1))));
            byte[] SampleTable = Atom(
                "stbl",
                Atom("stsd", Int32(0), Int32(1), PictureFormat(Clip)),
                Atom("stts", Int32(0), Int32(1), Int32(Count), Int32(1)),
                Atom("stsc", Int32(0), Int32(1), Int32(1), Int32(1), Int32(1)),
                Atom("stsz", Int32(0), Int32(0), Int32(Count), Join(Lengths.Select(Int32).ToArray())),
                Atom("co64", Int32(0), Int32(Count), Join(Starts.Select(Int64).ToArray())));
            byte[] Media = Atom(
                "mdia",
                MediaHeader,
                Handler("mhlr", "vide"),
                Atom("minf", VideoHeader, Handler("dhlr", "url "), DataPlace, SampleTable));
            return Atom("moov", MovieHeader, Atom("trak", TrackHeader, Media));
        }

        /// <summary>
        /// Describes the frames as PNG pictures.
        /// </summary>
        /// <param name="Clip">Animation being saved.</param>
        /// <returns>The picture description.</returns>
        private static byte[] PictureFormat
            (
            HaulAnimationClip Clip
            )
        {
            byte[] Name = new byte[NAME_FIELD_BYTES];
            Name[0] = (byte)Encoding.ASCII.GetBytes("PNG", 0, 3, Name, 1);

            // 6 spare bytes, data place number, version, maker, two qualities, size, two resolutions, data size, pictures per frame, name, depth, no color table.
            return Atom(
                "png ",
                new byte[6], Int16(1), Int32(0), Int32(0), Int32(0), Int32(LOSSLESS_QUALITY),
                Int16((short)Clip.Width), Int16((short)Clip.Height), Int32(DPI_72), Int32(DPI_72), Int32(0), Int16(1), Name,
                Int16(Clip.Settings.IsTransparent ? DEPTH_WITH_ALPHA : DEPTH_WITHOUT_ALPHA), Int16(-1));
        }

        /// <summary>
        /// Builds a handler atom.
        /// </summary>
        /// <param name="Type">Handler type.</param>
        /// <param name="SubType">Kind of data it handles.</param>
        /// <returns>The handler atom, with an empty name.</returns>
        private static byte[] Handler
            (
            string Type,
            string SubType
            )
        {
            return Atom("hdlr", Int32(0), Text(Type), Text(SubType), new byte[12], new byte[1]);
        }

        /// <summary>
        /// Builds an atom: its size, its type and its content.
        /// </summary>
        /// <param name="Type">Four letter type.</param>
        /// <param name="Parts">Content.</param>
        /// <returns>The atom.</returns>
        private static byte[] Atom
            (
            string Type,
            params byte[][] Parts
            )
        {
            byte[] Content = Join(Parts);
            return Join(Int32(Content.Length + sizeof(int) + Type.Length), Text(Type), Content);
        }

        /// <summary>
        /// Puts byte arrays one after another.
        /// </summary>
        /// <param name="Parts">Arrays to join.</param>
        /// <returns>All the bytes.</returns>
        private static byte[] Join
            (
            params byte[][] Parts
            )
        {
            using MemoryStream Joined = new MemoryStream();
            foreach (byte[] Part in Parts)
                Joined.Write(Part);
            return Joined.ToArray();
        }

        /// <summary>
        /// Gives the bytes of a text.
        /// </summary>
        /// <param name="Value">ASCII text.</param>
        /// <returns>One byte per letter.</returns>
        private static byte[] Text
            (
            string Value
            )
        {
            return Encoding.ASCII.GetBytes(Value);
        }

        /// <summary>
        /// Gives the bytes of a 16-bit number, high byte first.
        /// </summary>
        /// <param name="Value">Number.</param>
        /// <returns>2 bytes.</returns>
        private static byte[] Int16
            (
            short Value
            )
        {
            byte[] Bytes = new byte[sizeof(short)];
            BinaryPrimitives.WriteInt16BigEndian(Bytes, Value);
            return Bytes;
        }

        /// <summary>
        /// Gives the bytes of a 32-bit number, high byte first.
        /// </summary>
        /// <param name="Value">Number.</param>
        /// <returns>4 bytes.</returns>
        private static byte[] Int32
            (
            int Value
            )
        {
            byte[] Bytes = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32BigEndian(Bytes, Value);
            return Bytes;
        }

        /// <summary>
        /// Gives the bytes of a 64-bit number, high byte first.
        /// </summary>
        /// <param name="Value">Number.</param>
        /// <returns>8 bytes.</returns>
        private static byte[] Int64
            (
            long Value
            )
        {
            byte[] Bytes = new byte[sizeof(long)];
            BinaryPrimitives.WriteInt64BigEndian(Bytes, Value);
            return Bytes;
        }
    }
}
