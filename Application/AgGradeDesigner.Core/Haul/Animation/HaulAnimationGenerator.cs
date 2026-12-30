using System.Collections.Concurrent;

using AgGradeDesigner.Core.Units;

using SkiaSharp;

namespace AgGradeDesigner.Core.Haul.Animation
{
    /// <summary>
    /// Draws every frame of a haul animation.
    /// </summary>
    public static class HaulAnimationGenerator
    {
        /// <summary>Frame width in pixels.</summary>
        public const int FRAME_WIDTH = 1920;

        /// <summary>Frame height in pixels.</summary>
        public const int FRAME_HEIGHT = 1080;

        /// <summary>Most frames drawn at once. Each needs about 70 MB of memory.</summary>
        private const int MAX_WORKERS = 8;

        /// <summary>Processor cores left for the rest of the program.</summary>
        private const int SPARE_CORES = 2;

        /// <summary>Frames per worker between writes to the file.</summary>
        private const int FRAMES_PER_WORKER = 4;

        /// <summary>PNG compression level. Higher ones take much longer and save little.</summary>
        private const int PNG_LEVEL = 4;

        /// <summary>
        /// Draws the animation.
        /// </summary>
        /// <param name="Data">Haul plan.</param>
        /// <param name="Settings">Animation settings.</param>
        /// <param name="Units">Units of the volume label.</param>
        /// <param name="Imagery">Satellite imagery, or null when the settings do not show it.</param>
        /// <param name="Logo">Logo, or null when there is none.</param>
        /// <param name="Progress">Receives the part done, from 0 to 1.</param>
        /// <param name="Token">Stops the work.</param>
        /// <returns>The animation. The caller disposes it.</returns>
        public static HaulAnimationClip Generate
            (
            HaulData Data,
            HaulAnimationSettings Settings,
            DisplayUnitSystem Units,
            HaulAnimationImagery? Imagery,
            HaulAnimationLogo? Logo,
            IProgress<double>? Progress,
            CancellationToken Token
            )
        {
            HaulAnimationTimeline Timeline = new HaulAnimationTimeline(Data, Units);
            HaulAnimationGround Ground = new HaulAnimationGround(Data);
            ConcurrentBag<HaulAnimationRenderer> Renderers = new ConcurrentBag<HaulAnimationRenderer>();
            int FrameCount = HaulAnimationTimeline.FrameCount(Settings.LengthSeconds);
            int Workers = Math.Clamp(Environment.ProcessorCount - SPARE_CORES, 1, MAX_WORKERS);
            ParallelOptions Options = new ParallelOptions { MaxDegreeOfParallelism = Workers, CancellationToken = Token };

            HaulAnimationClip Clip = new HaulAnimationClip(Settings, FRAME_WIDTH, FRAME_HEIGHT);
            try
            {
                int Done = 0;
                foreach (int[] Batch in Enumerable.Range(0, FrameCount).Chunk(Workers * FRAMES_PER_WORKER))
                {
                    // The ground builds on the step before it, so it is worked out in order. The drawing is not.
                    (int Step, float[] Heights)[] Grounds = new (int Step, float[] Heights)[Batch.Length];
                    for (int Index = 0; Index < Batch.Length; Index++)
                    {
                        int Step = Timeline.StepAt(Batch[Index] / (double)(FrameCount - 1), Settings.OmitLandplane);
                        Grounds[Index] = (Index > 0) && (Grounds[Index - 1].Step == Step)
                            ? Grounds[Index - 1]
                            : (Step, Ground.HeightsAt(Step));
                    }

                    byte[][] Pngs = new byte[Batch.Length][];
                    Parallel.For(0, Batch.Length, Options, Index =>
                    {
                        if (!Renderers.TryTake(out HaulAnimationRenderer? Renderer))
                            Renderer = new HaulAnimationRenderer(Ground, Timeline) { Imagery = Imagery, Logo = Logo };

                        double Seconds = Batch[Index] / (double)HaulAnimationTimeline.FRAMES_PER_SECOND;
                        using (SKBitmap Frame = Renderer.Render(Settings, Grounds[Index].Heights, Grounds[Index].Step, Seconds, FRAME_WIDTH, FRAME_HEIGHT))
                            Pngs[Index] = EncodePng(Frame);
                        Renderers.Add(Renderer);
                        Progress?.Report(Interlocked.Increment(ref Done) / (double)FrameCount);
                    });

                    foreach (byte[] Png in Pngs)
                        Clip.Append(Png);
                }

                if (Settings.HoldFinalFrame)
                    Clip.RepeatLast((int)Math.Round(HaulAnimationSettings.HOLD_SECONDS * HaulAnimationTimeline.FRAMES_PER_SECOND));

                return Clip;
            }
            catch
            {
                Clip.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Packs a frame as a PNG picture.
        /// </summary>
        /// <param name="Frame">Frame to pack.</param>
        /// <returns>PNG picture.</returns>
        private static byte[] EncodePng
            (
            SKBitmap Frame
            )
        {
            using SKPixmap Pixels = Frame.PeekPixels();
            using SKData Png = Pixels.Encode(new SKPngEncoderOptions(SKPngEncoderFilterFlags.Sub, PNG_LEVEL))
                ?? throw new InvalidOperationException("An animation frame could not be packed.");
            return Png.ToArray();
        }
    }
}
