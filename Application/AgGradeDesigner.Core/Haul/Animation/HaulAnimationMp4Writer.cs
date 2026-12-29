using System.Runtime.InteropServices;

using SkiaSharp;

namespace AgGradeDesigner.Core.Haul.Animation
{
    /// <summary>
    /// Writes an animation as an H.264 video with the encoder that is part of Windows (Media Foundation),
    /// so no encoder has to be shipped with the program.
    /// </summary>
    internal static unsafe class HaulAnimationMp4Writer
    {
        /// <summary>Media Foundation version asked for.</summary>
        private const uint MF_VERSION = 0x00020070;

        /// <summary>Media Foundation time units per second.</summary>
        private const long TIME_UNITS_PER_SECOND = 10_000_000;

        /// <summary>Video bits per second.</summary>
        private const uint BITS_PER_SECOND = 16_000_000;

        /// <summary>H.264 High profile.</summary>
        private const uint PROFILE_HIGH = 100;

        /// <summary>Whole frames, not interlaced.</summary>
        private const uint PROGRESSIVE = 2;

        /// <summary>BT.709 color matrix.</summary>
        private const uint MATRIX_BT709 = 1;

        /// <summary>BT.709 color primaries.</summary>
        private const uint PRIMARIES_BT709 = 2;

        /// <summary>BT.709 brightness curve.</summary>
        private const uint TRANSFER_BT709 = 5;

        /// <summary>Brightness from 16 to 235.</summary>
        private const uint RANGE_16_TO_235 = 2;

        /// <summary>Bits in half of a 64-bit pair.</summary>
        private const int PAIR_SHIFT = 32;

        /// <summary>Bytes per pixel of a frame.</summary>
        private const int PIXEL_BYTES = 4;

        /// <summary>Pixels along each side that share one color in NV12.</summary>
        private const int CHROMA_SIZE = 2;

        // Places of the methods in the COM interfaces, from mfobjects.h and mfreadwrite.h.

        /// <summary>IUnknown::Release.</summary>
        private const int RELEASE = 2;

        /// <summary>IMFAttributes::SetUINT32.</summary>
        private const int SET_UINT32 = 21;

        /// <summary>IMFAttributes::SetUINT64.</summary>
        private const int SET_UINT64 = 22;

        /// <summary>IMFAttributes::SetGUID.</summary>
        private const int SET_GUID = 24;

        /// <summary>IMFSample::SetSampleTime.</summary>
        private const int SET_SAMPLE_TIME = 36;

        /// <summary>IMFSample::SetSampleDuration.</summary>
        private const int SET_SAMPLE_DURATION = 38;

        /// <summary>IMFSample::AddBuffer.</summary>
        private const int ADD_BUFFER = 42;

        /// <summary>IMFMediaBuffer::Lock.</summary>
        private const int BUFFER_LOCK = 3;

        /// <summary>IMFMediaBuffer::Unlock.</summary>
        private const int BUFFER_UNLOCK = 4;

        /// <summary>IMFMediaBuffer::SetCurrentLength.</summary>
        private const int BUFFER_SET_LENGTH = 6;

        /// <summary>IMFSinkWriter::AddStream.</summary>
        private const int WRITER_ADD_STREAM = 3;

        /// <summary>IMFSinkWriter::SetInputMediaType.</summary>
        private const int WRITER_SET_INPUT = 4;

        /// <summary>IMFSinkWriter::BeginWriting.</summary>
        private const int WRITER_BEGIN = 5;

        /// <summary>IMFSinkWriter::WriteSample.</summary>
        private const int WRITER_WRITE_SAMPLE = 6;

        /// <summary>IMFSinkWriter::Finalize.</summary>
        private const int WRITER_FINALIZE = 11;

        /// <summary>MF_MT_MAJOR_TYPE.</summary>
        private static readonly Guid MajorType = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");

        /// <summary>MF_MT_SUBTYPE.</summary>
        private static readonly Guid SubType = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");

        /// <summary>MF_MT_AVG_BITRATE.</summary>
        private static readonly Guid AverageBitrate = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e");

        /// <summary>MF_MT_INTERLACE_MODE.</summary>
        private static readonly Guid InterlaceMode = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");

        /// <summary>MF_MT_FRAME_SIZE.</summary>
        private static readonly Guid FrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");

        /// <summary>MF_MT_FRAME_RATE.</summary>
        private static readonly Guid FrameRate = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");

        /// <summary>MF_MT_PIXEL_ASPECT_RATIO.</summary>
        private static readonly Guid PixelAspect = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");

        /// <summary>MF_MT_MPEG2_PROFILE.</summary>
        private static readonly Guid Profile = new Guid("ad76a80b-2d5c-4e0b-b375-64e520137036");

        /// <summary>MF_MT_YUV_MATRIX.</summary>
        private static readonly Guid YuvMatrix = new Guid("3e23d450-2c75-4d25-a00e-b91670d12327");

        /// <summary>MF_MT_VIDEO_PRIMARIES.</summary>
        private static readonly Guid Primaries = new Guid("dbfbe4d7-0740-4ee0-8192-850ab0e21935");

        /// <summary>MF_MT_TRANSFER_FUNCTION.</summary>
        private static readonly Guid Transfer = new Guid("5fb0fce9-be5c-4935-a811-ec838f8eed93");

        /// <summary>MF_MT_VIDEO_NOMINAL_RANGE.</summary>
        private static readonly Guid NominalRange = new Guid("c21b8ee5-b956-4071-8daf-325edf5cab11");

        /// <summary>MFMediaType_Video.</summary>
        private static readonly Guid Video = new Guid("73646976-0000-0010-8000-00aa00389b71");

        /// <summary>MFVideoFormat_H264.</summary>
        private static readonly Guid H264 = new Guid("34363248-0000-0010-8000-00aa00389b71");

        /// <summary>MFVideoFormat_NV12.</summary>
        private static readonly Guid Nv12 = new Guid("3231564e-0000-0010-8000-00aa00389b71");

        /// <summary>Starts Media Foundation.</summary>
        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFStartup(uint Version, uint Flags);

        /// <summary>Stops Media Foundation.</summary>
        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFShutdown();

        /// <summary>Makes an empty media type.</summary>
        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFCreateMediaType(out nint MediaType);

        /// <summary>Makes a memory buffer.</summary>
        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFCreateMemoryBuffer(uint MaxLength, out nint Buffer);

        /// <summary>Makes an empty sample.</summary>
        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFCreateSample(out nint Sample);

        /// <summary>Opens a video file for writing.</summary>
        [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int MFCreateSinkWriterFromURL(string OutputUrl, nint ByteStream, nint Attributes, out nint Writer);

        /// <summary>
        /// Writes the video.
        /// </summary>
        /// <param name="Clip">Animation to save.</param>
        /// <param name="FilePath">Path of the video. It must end in .mp4.</param>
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
            try
            {
                Check(MFStartup(MF_VERSION, 0));
            }
            catch (DllNotFoundException Missing)
            {
                throw new NotSupportedException("This copy of Windows has no MP4 encoder. Save the animation as .mov instead.", Missing);
            }

            nint Writer = 0;
            try
            {
                Check(MFCreateSinkWriterFromURL(FilePath, 0, 0, out Writer));
                uint Stream = AddVideoStream(Writer, Clip);
                Check(((delegate* unmanaged[Stdcall]<nint, int>)Method(Writer, WRITER_BEGIN))(Writer));

                int FrameCount = Clip.FrameCount;
                for (int Frame = 0; Frame < FrameCount; Frame++)
                {
                    Token.ThrowIfCancellationRequested();
                    using (SKBitmap Pixels = Clip.ReadFrame(Frame))
                        WriteFrame(Writer, Stream, Pixels, Frame);
                    Progress?.Report((Frame + 1) / (double)FrameCount);
                }

                Check(((delegate* unmanaged[Stdcall]<nint, int>)Method(Writer, WRITER_FINALIZE))(Writer));
            }
            finally
            {
                Release(Writer);
                MFShutdown();
            }
        }

        /// <summary>
        /// Adds the H.264 stream and says what frames it will be given.
        /// </summary>
        /// <param name="Writer">Sink writer.</param>
        /// <param name="Clip">Animation being saved.</param>
        /// <returns>Stream number.</returns>
        private static uint AddVideoStream
            (
            nint Writer,
            HaulAnimationClip Clip
            )
        {
            nint Output = 0;
            nint Input = 0;
            try
            {
                Output = CreateVideoType(H264, Clip);
                SetUInt32(Output, AverageBitrate, BITS_PER_SECOND);
                SetUInt32(Output, Profile, PROFILE_HIGH);
                uint Stream;
                Check(((delegate* unmanaged[Stdcall]<nint, nint, uint*, int>)Method(Writer, WRITER_ADD_STREAM))(Writer, Output, &Stream));

                Input = CreateVideoType(Nv12, Clip);
                Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, nint, int>)Method(Writer, WRITER_SET_INPUT))(Writer, Stream, Input, 0));
                return Stream;
            }
            finally
            {
                Release(Input);
                Release(Output);
            }
        }

        /// <summary>
        /// Describes video of the animation's size, speed and colors.
        /// </summary>
        /// <param name="Format">Video format.</param>
        /// <param name="Clip">Animation being saved.</param>
        /// <returns>Media type. The caller releases it.</returns>
        private static nint CreateVideoType
            (
            Guid Format,
            HaulAnimationClip Clip
            )
        {
            Check(MFCreateMediaType(out nint MediaType));
            SetGuid(MediaType, MajorType, Video);
            SetGuid(MediaType, SubType, Format);
            SetPair(MediaType, FrameSize, (uint)Clip.Width, (uint)Clip.Height);
            SetPair(MediaType, FrameRate, HaulAnimationTimeline.FRAMES_PER_SECOND, 1);
            SetPair(MediaType, PixelAspect, 1, 1);
            SetUInt32(MediaType, InterlaceMode, PROGRESSIVE);
            SetUInt32(MediaType, YuvMatrix, MATRIX_BT709);
            SetUInt32(MediaType, Primaries, PRIMARIES_BT709);
            SetUInt32(MediaType, Transfer, TRANSFER_BT709);
            SetUInt32(MediaType, NominalRange, RANGE_16_TO_235);
            return MediaType;
        }

        /// <summary>
        /// Gives one frame to the encoder.
        /// </summary>
        /// <param name="Writer">Sink writer.</param>
        /// <param name="Stream">Stream number.</param>
        /// <param name="Pixels">Frame in BGRA order.</param>
        /// <param name="Frame">Frame, from 0.</param>
        private static void WriteFrame
            (
            nint Writer,
            uint Stream,
            SKBitmap Pixels,
            int Frame
            )
        {
            // NV12 is a full brightness plane and a quarter size plane of color pairs.
            uint Length = (uint)(Pixels.Width * Pixels.Height * 3 / 2);
            nint Buffer = 0;
            nint Sample = 0;
            try
            {
                Check(MFCreateMemoryBuffer(Length, out Buffer));
                byte* Bytes;
                Check(((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)Method(Buffer, BUFFER_LOCK))(Buffer, &Bytes, null, null));
                ConvertToNv12((byte*)Pixels.GetPixels(), Pixels.RowBytes, Pixels.Width, Pixels.Height, Bytes);
                Check(((delegate* unmanaged[Stdcall]<nint, int>)Method(Buffer, BUFFER_UNLOCK))(Buffer));
                Check(((delegate* unmanaged[Stdcall]<nint, uint, int>)Method(Buffer, BUFFER_SET_LENGTH))(Buffer, Length));

                // Each end is worked out from the start of the video, so rounding does not add up.
                long Start = Frame * TIME_UNITS_PER_SECOND / HaulAnimationTimeline.FRAMES_PER_SECOND;
                long End = (Frame + 1) * TIME_UNITS_PER_SECOND / HaulAnimationTimeline.FRAMES_PER_SECOND;
                Check(MFCreateSample(out Sample));
                Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)Method(Sample, ADD_BUFFER))(Sample, Buffer));
                Check(((delegate* unmanaged[Stdcall]<nint, long, int>)Method(Sample, SET_SAMPLE_TIME))(Sample, Start));
                Check(((delegate* unmanaged[Stdcall]<nint, long, int>)Method(Sample, SET_SAMPLE_DURATION))(Sample, End - Start));
                Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, int>)Method(Writer, WRITER_WRITE_SAMPLE))(Writer, Stream, Sample));
            }
            finally
            {
                Release(Sample);
                Release(Buffer);
            }
        }

        /// <summary>
        /// Converts a frame to BT.709 NV12. The factors are the standard ones, times 65536.
        /// </summary>
        /// <param name="Source">Frame in BGRA order.</param>
        /// <param name="SourceStride">Bytes per frame line.</param>
        /// <param name="Width">Width in pixels, an even number.</param>
        /// <param name="Height">Height in pixels, an even number.</param>
        /// <param name="Nv12Bytes">Receives the converted frame.</param>
        private static void ConvertToNv12
            (
            byte* Source,
            int SourceStride,
            int Width,
            int Height,
            byte* Nv12Bytes
            )
        {
            const int SHIFT = 16;
            const int HALF = 1 << (SHIFT - 1);
            const int BLACK = (16 << SHIFT) + HALF;
            const int NO_COLOR = (128 << SHIFT) + HALF;
            byte* Chroma = Nv12Bytes + (Width * Height);
            for (int Y = 0; Y < Height; Y++)
            {
                byte* Pixel = Source + ((long)Y * SourceStride);
                for (int X = 0; X < Width; X++, Pixel += PIXEL_BYTES)
                    *Nv12Bytes++ = (byte)(((11966 * Pixel[2]) + (40254 * Pixel[1]) + (4064 * Pixel[0]) + BLACK) >> SHIFT);
            }

            for (int Y = 0; Y < Height; Y += CHROMA_SIZE)
            {
                byte* Upper = Source + ((long)Y * SourceStride);
                byte* Lower = Upper + SourceStride;
                for (int X = 0; X < Width; X += CHROMA_SIZE, Upper += CHROMA_SIZE * PIXEL_BYTES, Lower += CHROMA_SIZE * PIXEL_BYTES)
                {
                    int Blue = (Upper[0] + Upper[4] + Lower[0] + Lower[4]) / 4;
                    int Green = (Upper[1] + Upper[5] + Lower[1] + Lower[5]) / 4;
                    int Red = (Upper[2] + Upper[6] + Lower[2] + Lower[6]) / 4;
                    *Chroma++ = (byte)(((-6596 * Red) - (22189 * Green) + (28784 * Blue) + NO_COLOR) >> SHIFT);
                    *Chroma++ = (byte)(((28784 * Red) - (26145 * Green) - (2639 * Blue) + NO_COLOR) >> SHIFT);
                }
            }
        }

        /// <summary>
        /// Sets a number of a media type.
        /// </summary>
        /// <param name="MediaType">Media type.</param>
        /// <param name="Key">Attribute.</param>
        /// <param name="Value">Number.</param>
        private static void SetUInt32
            (
            nint MediaType,
            Guid Key,
            uint Value
            )
        {
            Check(((delegate* unmanaged[Stdcall]<nint, Guid*, uint, int>)Method(MediaType, SET_UINT32))(MediaType, &Key, Value));
        }

        /// <summary>
        /// Sets a pair of numbers of a media type, such as a size or a ratio.
        /// </summary>
        /// <param name="MediaType">Media type.</param>
        /// <param name="Key">Attribute.</param>
        /// <param name="First">First number.</param>
        /// <param name="Second">Second number.</param>
        private static void SetPair
            (
            nint MediaType,
            Guid Key,
            uint First,
            uint Second
            )
        {
            ulong Pair = ((ulong)First << PAIR_SHIFT) | Second;
            Check(((delegate* unmanaged[Stdcall]<nint, Guid*, ulong, int>)Method(MediaType, SET_UINT64))(MediaType, &Key, Pair));
        }

        /// <summary>
        /// Sets an identifier of a media type.
        /// </summary>
        /// <param name="MediaType">Media type.</param>
        /// <param name="Key">Attribute.</param>
        /// <param name="Value">Identifier.</param>
        private static void SetGuid
            (
            nint MediaType,
            Guid Key,
            Guid Value
            )
        {
            Check(((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)Method(MediaType, SET_GUID))(MediaType, &Key, &Value));
        }

        /// <summary>
        /// Finds a method of a COM object.
        /// </summary>
        /// <param name="Instance">COM object.</param>
        /// <param name="Slot">Place of the method in its interface.</param>
        /// <returns>Address of the method.</returns>
        private static void* Method
            (
            nint Instance,
            int Slot
            )
        {
            return (*(void***)Instance)[Slot];
        }

        /// <summary>
        /// Releases a COM object.
        /// </summary>
        /// <param name="Instance">COM object, or 0 for none.</param>
        private static void Release
            (
            nint Instance
            )
        {
            if (Instance != 0)
                ((delegate* unmanaged[Stdcall]<nint, uint>)Method(Instance, RELEASE))(Instance);
        }

        /// <summary>
        /// Stops with an error when a Windows call failed.
        /// </summary>
        /// <param name="Result">Result code of the call.</param>
        private static void Check
            (
            int Result
            )
        {
            if (Result < 0)
                throw new IOException($"Windows could not write the video (error 0x{Result:X8}). Try saving it as .mov.", Marshal.GetExceptionForHR(Result));
        }
    }
}
