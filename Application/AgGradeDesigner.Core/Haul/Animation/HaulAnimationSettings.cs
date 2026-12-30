using SkiaSharp;

namespace AgGradeDesigner.Core.Haul.Animation
{
    /// <summary>
    /// How a haul animation looks and how long it lasts (HAUL-SPEC §7.4.48).
    /// </summary>
    public sealed record HaulAnimationSettings
    {
        /// <summary>Lowest camera height above the horizon, in degrees.</summary>
        public const double MIN_CAMERA_HEIGHT_DEG = 5.0;

        /// <summary>Camera height that looks straight down, in degrees.</summary>
        public const double MAX_CAMERA_HEIGHT_DEG = 90.0;

        /// <summary>Shortest animation, in seconds.</summary>
        public const double MIN_LENGTH_SECONDS = 1.0;

        /// <summary>Longest animation, in seconds. Its frames can take 25 MB of disk space per second, or 80 MB with satellite imagery.</summary>
        public const double MAX_LENGTH_SECONDS = 300.0;

        /// <summary>How long the last frame can be held, in seconds.</summary>
        public const double HOLD_SECONDS = 3.0;

        /// <summary>True for the 3D view, false for the plan view.</summary>
        public bool IsThreeD { get; init; } = true;

        /// <summary>True to color the ground by its elevation like an atlas, false for cut and fill colors.</summary>
        public bool UseAtlasColors { get; init; }

        /// <summary>Compass direction the camera stands in from the field center, in degrees.</summary>
        public double CameraDirectionDeg { get; init; } = 180.0;

        /// <summary>Camera height above the horizon, in degrees.</summary>
        public double CameraHeightDeg { get; init; } = 35.0;

        /// <summary>Whether the camera goes around the field.</summary>
        public bool IsRotating { get; init; }

        /// <summary>Speed of the camera around the field, in degrees per second. Negative goes counterclockwise.</summary>
        public double RotationDegPerSecond { get; init; } = 12.0;

        /// <summary>Compass direction the light comes from, in degrees.</summary>
        public double LightDirectionDeg { get; init; } = 315.0;

        /// <summary>Light height above the horizon, in degrees.</summary>
        public double LightHeightDeg { get; init; } = 45.0;

        /// <summary>Light strength, where 1 is normal.</summary>
        public double LightIntensity { get; init; } = 1.0;

        /// <summary>Light color.</summary>
        public SKColor LightColor { get; init; } = SKColors.White;

        /// <summary>Height exaggeration, on the same scale as the 3D view.</summary>
        public double HeightExaggeration { get; init; } = 1.0;

        /// <summary>Solid ground added below the lowest elevation of the field, as a part of the field length.</summary>
        public double BlockDepth { get; init; }

        /// <summary>Whether the background is see-through.</summary>
        public bool IsTransparent { get; init; }

        /// <summary>Background color when it is not see-through.</summary>
        public SKColor BackgroundColor { get; init; } = SKColors.White;

        /// <summary>Whether to show satellite imagery on the ground around the field, over the background.</summary>
        public bool ShowSatellite { get; init; }

        /// <summary>Whether to show the haul number.</summary>
        public bool ShowHaulNumber { get; init; } = true;

        /// <summary>Whether to show the working time so far.</summary>
        public bool ShowTime { get; init; } = true;

        /// <summary>Whether to show the volume cut so far.</summary>
        public bool ShowCut { get; init; }

        /// <summary>Whether to show which way is north.</summary>
        public bool ShowNorthArrow { get; init; }

        /// <summary>Whether to show the AgGrade logo.</summary>
        public bool ShowLogo { get; init; }

        /// <summary>Whether to end the animation at the last haul, without the landplane passes.</summary>
        public bool OmitLandplane { get; init; }

        /// <summary>Length of the animation from the first haul to the last, in seconds.</summary>
        public double LengthSeconds { get; init; } = 30.0;

        /// <summary>Whether to hold the last frame at the end.</summary>
        public bool HoldFinalFrame { get; init; } = true;

        /// <summary>Length of the video with the hold, in seconds.</summary>
        public double TotalSeconds => LengthSeconds + (HoldFinalFrame ? HOLD_SECONDS : 0.0);
    }
}
