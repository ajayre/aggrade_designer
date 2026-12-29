namespace AgGradeDesigner.Core.Haul.Animation
{
    /// <summary>
    /// Saves a generated animation as a video file.
    /// </summary>
    public static class HaulAnimationExporter
    {
        /// <summary>Extension of an H.264 video, which plays almost anywhere but cannot be see-through.</summary>
        public const string MP4_EXTENSION = ".mp4";

        /// <summary>Extension of a lossless QuickTime video, which can be see-through.</summary>
        public const string MOV_EXTENSION = ".mov";

        /// <summary>
        /// Lists the formats an animation can be saved in, best first.
        /// </summary>
        /// <param name="Settings">Settings of the animation.</param>
        /// <returns>File extensions with their dot.</returns>
        public static IReadOnlyList<string> ExtensionsFor
            (
            HaulAnimationSettings Settings
            )
        {
            // The MP4 encoder is part of Windows, and H.264 has no see-through pixels.
            return Settings.IsTransparent || !OperatingSystem.IsWindows()
                ? new[] { MOV_EXTENSION }
                : new[] { MP4_EXTENSION, MOV_EXTENSION };
        }

        /// <summary>
        /// Gives a path one of the extensions the animation can be saved in.
        /// </summary>
        /// <param name="FilePath">Path the user chose.</param>
        /// <param name="Settings">Settings of the animation.</param>
        /// <returns>The same path, with the first usable extension if its own cannot be used.</returns>
        public static string ResolvePath
            (
            string FilePath,
            HaulAnimationSettings Settings
            )
        {
            IReadOnlyList<string> Extensions = ExtensionsFor(Settings);
            string Extension = Path.GetExtension(FilePath).ToLowerInvariant();
            if (Extensions.Contains(Extension))
                return FilePath;

            return Extension is MP4_EXTENSION or MOV_EXTENSION
                ? Path.ChangeExtension(FilePath, Extensions[0])
                : FilePath + Extensions[0];
        }

        /// <summary>
        /// Saves the animation. An older file at the path is only replaced once the new one is complete.
        /// </summary>
        /// <param name="Clip">Animation to save.</param>
        /// <param name="FilePath">Path of the video, from <see cref="ResolvePath"/>.</param>
        /// <param name="Progress">Receives the part done, from 0 to 1.</param>
        /// <param name="Token">Stops the work.</param>
        public static void Save
            (
            HaulAnimationClip Clip,
            string FilePath,
            IProgress<double>? Progress,
            CancellationToken Token
            )
        {
            string Extension = Path.GetExtension(FilePath).ToLowerInvariant();
            string PartPath = Path.ChangeExtension(FilePath, ".part" + Extension);
            try
            {
                if (Extension == MP4_EXTENSION)
                    HaulAnimationMp4Writer.Write(Clip, PartPath, Progress, Token);
                else
                    HaulAnimationMovWriter.Write(Clip, PartPath, Progress, Token);

                File.Move(PartPath, FilePath, overwrite: true);
            }
            catch
            {
                File.Delete(PartPath);
                throw;
            }
        }
    }
}
