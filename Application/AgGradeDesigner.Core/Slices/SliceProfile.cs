namespace AgGradeDesigner.Core.Slices
{
    /// <summary>
    /// Ground heights along a slice. Distances start at the first ground on the line.
    /// A height is not a number where the line is outside the field.
    /// </summary>
    public sealed class SliceProfile
    {
        /// <summary>Distance of each sample in metres.</summary>
        public required double[] DistanceM { get; init; }

        /// <summary>Original ground in metres.</summary>
        public required double[] OriginalM { get; init; }

        /// <summary>Ground at the haul on the slider in metres, or null outside the haul view.</summary>
        public double[]? CurrentM { get; init; }

        /// <summary>Finished ground in metres, or null when it does not apply.</summary>
        public double[]? ProposedM { get; init; }

        /// <summary>Benchmarks and reference points.</summary>
        public IReadOnlyList<SliceMark> Marks { get; init; } = Array.Empty<SliceMark>();

        /// <summary>Compass point at the start.</summary>
        public required string StartLabel { get; init; }

        /// <summary>Compass point at the end.</summary>
        public required string EndLabel { get; init; }

        /// <summary>Length of the slice in metres.</summary>
        public double LengthM => DistanceM[^1];

        /// <summary>Distance from the start of the line to the first ground on it, in metres.</summary>
        public required double StartM { get; init; }

        /// <summary>Length of the whole line in metres. It reaches across the field at its longest, so dragging the line does not change it.</summary>
        public required double LineM { get; init; }

        /// <summary>Lowest and highest ground anywhere in the field, in metres.</summary>
        public required (double Low, double High) FieldRangeM { get; init; }

        /// <summary>
        /// Turns the cross section around, as seen from the opposite side. Distances then count from the other end.
        /// </summary>
        /// <returns>The same ground with its start and end swapped.</returns>
        public SliceProfile Flip
            (
            )
        {
            static double[] Reverse(double[] Values) => Enumerable.Reverse(Values).ToArray();
            return new SliceProfile
            {
                DistanceM = Reverse(DistanceM).Select(AtM => LengthM - AtM).ToArray(),
                OriginalM = Reverse(OriginalM),
                CurrentM = CurrentM == null ? null : Reverse(CurrentM),
                ProposedM = ProposedM == null ? null : Reverse(ProposedM),
                Marks = Marks.Select(Mark => Mark with { DistanceM = LengthM - Mark.DistanceM }).ToList(),
                StartM = LineM - StartM - LengthM,
                LineM = LineM,
                FieldRangeM = FieldRangeM,
                StartLabel = EndLabel,
                EndLabel = StartLabel
            };
        }

        /// <summary>
        /// Finds the lowest and highest height on any slice of the field, with the marks.
        /// </summary>
        /// <returns>Lowest and highest height in metres.</returns>
        public (double Low, double High) LockedHeightRange
            (
            )
        {
            (double Low, double High) = HeightRange();
            return (Math.Min(Low, FieldRangeM.Low), Math.Max(High, FieldRangeM.High));
        }

        /// <summary>
        /// Finds the lowest and highest of all the surfaces and marks.
        /// </summary>
        /// <returns>Lowest and highest height in metres.</returns>
        public (double Low, double High) HeightRange
            (
            )
        {
            double Low = double.PositiveInfinity;
            double High = double.NegativeInfinity;
            foreach (double[]? Heights in new[] { OriginalM, CurrentM, ProposedM })
            {
                foreach (double Height in Heights ?? Array.Empty<double>())
                {
                    if (double.IsNaN(Height))
                        continue;

                    Low = Math.Min(Low, Height);
                    High = Math.Max(High, Height);
                }
            }

            foreach (SliceMark Mark in Marks)
            {
                Low = Math.Min(Low, Mark.HeightM);
                High = Math.Max(High, Mark.HeightM);
            }

            return (Low, High);
        }
    }
}
