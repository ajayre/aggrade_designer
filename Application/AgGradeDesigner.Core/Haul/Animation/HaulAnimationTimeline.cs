namespace AgGradeDesigner.Core.Haul.Animation
{
    /// <summary>
    /// Spreads the hauls of a plan over the frames of an animation, and words the labels.
    /// </summary>
    public sealed class HaulAnimationTimeline
    {
        /// <summary>Frames shown each second.</summary>
        public const int FRAMES_PER_SECOND = 30;

        /// <summary>Fewest frames, so that the first and last haul both show.</summary>
        private const int MIN_FRAMES = 2;

        /// <summary>Haul plan being animated.</summary>
        private readonly HaulData _Data;

        /// <summary>Working time before each haul, then the time after the last one, in seconds.</summary>
        private readonly double[] _TimeBefore;

        /// <summary>
        /// Adds up the working times of the plan.
        /// </summary>
        /// <param name="Data">Haul plan.</param>
        public HaulAnimationTimeline
            (
            HaulData Data
            )
        {
            _Data = Data;
            List<HaulCutFillPairDto> Pairs = Data.Payload.CutFillPairs;
            _TimeBefore = new double[Pairs.Count + 1];
            for (int Haul = 0; Haul < Pairs.Count; Haul++)
                _TimeBefore[Haul + 1] = _TimeBefore[Haul] + Pairs[Haul].RouteTimeSeconds;
        }

        /// <summary>Last step of the plan, from 0.</summary>
        public int LastStep => Math.Max(0, _Data.RouteStepCount - 1);

        /// <summary>Last haul before any landplane passes, as a step from 0.</summary>
        public int LastHaulStep => Math.Max(0, _Data.Payload.OrderedPasses.Count - 1);

        /// <summary>Whether the plan has times to show.</summary>
        public bool HasTime => _TimeBefore.Length > 1;

        /// <summary>
        /// Gives the number of frames in an animation.
        /// </summary>
        /// <param name="LengthSeconds">Animation length in seconds.</param>
        /// <returns>Frame count.</returns>
        public static int FrameCount
            (
            double LengthSeconds
            )
        {
            return Math.Max(MIN_FRAMES, (int)Math.Round(LengthSeconds * FRAMES_PER_SECOND));
        }

        /// <summary>
        /// Gives the plan step shown at a moment.
        /// </summary>
        /// <param name="Fraction">Part of the animation gone by, from 0 to 1.</param>
        /// <returns>Step, from 0.</returns>
        public int StepAt
            (
            double Fraction
            )
        {
            return (int)Math.Round(Math.Clamp(Fraction, 0.0, 1.0) * LastStep);
        }

        /// <summary>
        /// Words the haul number of a step.
        /// </summary>
        /// <param name="Step">Step, from 0.</param>
        /// <returns>Haul number and count, or landplane pass and count.</returns>
        public string HaulLabel
            (
            int Step
            )
        {
            string Label = _Data.StepLabel(Step);
            return _Data.LandplanePassAt(Step) == null ? "Haul " + Label : Label;
        }

        /// <summary>
        /// Words the working time gone by at a step.
        /// </summary>
        /// <param name="Step">Step, from 0.</param>
        /// <returns>Time in hours.</returns>
        public string TimeLabel
            (
            int Step
            )
        {
            // The last haul step shows the ground with every haul done, so its time counts them all.
            int Done = Step >= LastHaulStep ? _TimeBefore.Length - 1 : Math.Min(Step, _TimeBefore.Length - 1);
            return "Time " + HaulPlanStatistics.FormatHours(_TimeBefore[Done]);
        }
    }
}
