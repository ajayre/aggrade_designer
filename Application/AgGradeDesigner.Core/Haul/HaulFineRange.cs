namespace AgGradeDesigner.Core.Haul
{
    /// <summary>
    /// Picks which steps the fine haul slider covers, so one haul gets several pixels on a long plan.
    /// </summary>
    static public class HaulFineRange
    {
        /// <summary>Steps between the bottom and the top of the fine slider.</summary>
        public const int SPAN_STEPS = 100;

        /// <summary>Steps kept free at each end of the fine slider, so there is always room to drag on.</summary>
        public const int EDGE_STEPS = 10;

        /// <summary>
        /// Tells whether a plan is long enough to need the fine slider.
        /// </summary>
        /// <param name="MaximumIndex">Last step on the main slider, from 0.</param>
        /// <returns>True when the main slider covers more steps than the fine one would.</returns>
        static public bool IsNeeded
            (
            int MaximumIndex
            )
        {
            return MaximumIndex > SPAN_STEPS;
        }

        /// <summary>
        /// Works out the first step on the fine slider.
        /// The range stays put while the current step is well inside it, and centers on the step otherwise.
        /// </summary>
        /// <param name="CurrentStart">First step the fine slider covers now.</param>
        /// <param name="Index">Current step, from 0.</param>
        /// <param name="MaximumIndex">Last step on the main slider, from 0.</param>
        /// <returns>First step to cover, from 0.</returns>
        static public int ResolveStart
            (
            int CurrentStart,
            int Index,
            int MaximumIndex
            )
        {
            int LastStart = Math.Max(0, MaximumIndex - SPAN_STEPS);
            int Start = Math.Clamp(CurrentStart, 0, LastStart);

            // At either end of the plan there is nothing further to drag to, so the edge needs no free steps.
            bool RoomBelow = (Start == 0) || (Index >= Start + EDGE_STEPS);
            bool RoomAbove = (Start == LastStart) || (Index <= Start + SPAN_STEPS - EDGE_STEPS);
            bool Inside = (Index >= Start) && (Index <= Start + SPAN_STEPS);
            if (Inside && RoomBelow && RoomAbove)
                return Start;

            return Math.Clamp(Index - (SPAN_STEPS / 2), 0, LastStart);
        }
    }
}
