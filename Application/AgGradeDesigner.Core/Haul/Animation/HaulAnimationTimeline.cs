using System.Globalization;

using AgGradeDesigner.Core.Units;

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

        /// <summary>Volume cut before each haul, then the volume after the last one, in bank cubic yards.</summary>
        private readonly double[] _CutBefore;

        /// <summary>Units of the volume label.</summary>
        private readonly DisplayUnitSystem _Units;

        /// <summary>
        /// Adds up the working times and volumes of the plan.
        /// </summary>
        /// <param name="Data">Haul plan.</param>
        /// <param name="Units">Units of the volume label.</param>
        public HaulAnimationTimeline
            (
            HaulData Data,
            DisplayUnitSystem Units = DisplayUnitSystem.Imperial
            )
        {
            _Data = Data;
            _Units = Units;
            List<HaulCutFillPairDto> Pairs = Data.Payload.CutFillPairs;
            _TimeBefore = new double[Pairs.Count + 1];
            _CutBefore = new double[Pairs.Count + 1];
            for (int Haul = 0; Haul < Pairs.Count; Haul++)
            {
                _TimeBefore[Haul + 1] = _TimeBefore[Haul] + Pairs[Haul].RouteTimeSeconds;
                _CutBefore[Haul + 1] = _CutBefore[Haul] + Pairs[Haul].LoadBcy;
            }
        }

        /// <summary>Last haul before any landplane passes, as a step from 0.</summary>
        public int LastHaulStep => Math.Max(0, _Data.Payload.OrderedPasses.Count - 1);

        /// <summary>Whether the plan has landplane passes after its hauls.</summary>
        public bool HasLandplane => _Data.RouteStepCount > _Data.Payload.OrderedPasses.Count;

        /// <summary>Whether the plan has times and volumes to show.</summary>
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
        /// Gives the last step of an animation.
        /// </summary>
        /// <param name="OmitLandplane">Whether to end at the last haul.</param>
        /// <returns>Step, from 0.</returns>
        public int LastStep
            (
            bool OmitLandplane
            )
        {
            return OmitLandplane ? LastHaulStep : Math.Max(0, _Data.RouteStepCount - 1);
        }

        /// <summary>
        /// Gives the plan step shown at a moment.
        /// </summary>
        /// <param name="Fraction">Part of the animation gone by, from 0 to 1.</param>
        /// <param name="OmitLandplane">Whether to end at the last haul.</param>
        /// <returns>Step, from 0.</returns>
        public int StepAt
            (
            double Fraction,
            bool OmitLandplane
            )
        {
            return (int)Math.Round(Math.Clamp(Fraction, 0.0, 1.0) * LastStep(OmitLandplane));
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
            return "Time " + HaulPlanStatistics.FormatHours(_TimeBefore[HaulsDone(Step)]);
        }

        /// <summary>
        /// Words the volume cut at a step.
        /// </summary>
        /// <param name="Step">Step, from 0.</param>
        /// <returns>Volume in whole bank cubic yards, or cubic meters.</returns>
        public string CutLabel
            (
            int Step
            )
        {
            double Volume = HaulDisplayUnits.BankVolumeBcyToDisplay(_CutBefore[HaulsDone(Step)], _Units);
            string Unit = _Units == DisplayUnitSystem.Metric ? "m³" : "CY";
            return string.Format(CultureInfo.InvariantCulture, "Cut {0:N0} {1}", Volume, Unit);
        }

        /// <summary>
        /// Counts the hauls behind the ground of a step.
        /// </summary>
        /// <param name="Step">Step, from 0.</param>
        /// <returns>Number of hauls.</returns>
        private int HaulsDone
            (
            int Step
            )
        {
            // The last haul step shows the ground with every haul done, so it counts them all.
            int Last = _TimeBefore.Length - 1;
            return Step >= LastHaulStep ? Last : Math.Min(Step, Last);
        }
    }
}
