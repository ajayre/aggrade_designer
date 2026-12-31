using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Haul;

namespace AgGradeDesigner.Core.Water
{
    /// <summary>
    /// Water a storm would leave at one moment in the haul.
    /// </summary>
    /// <param name="Hauls">Hauls done by then.</param>
    /// <param name="VolumeM3">Water left on the field, in cubic metres.</param>
    /// <param name="AreaM2">Ground covered, in square metres.</param>
    public sealed record RainCheck(int Hauls, double VolumeM3, double AreaM2);

    /// <summary>
    /// The most water a storm would leave during some of the hauls.
    /// </summary>
    /// <param name="FirstHaul">First haul, from 1.</param>
    /// <param name="LastHaul">Last haul.</param>
    /// <param name="Worst">The moment with the most water.</param>
    public sealed record RainRange(int FirstHaul, int LastHaul, RainCheck Worst);

    /// <summary>
    /// What a storm would leave on the field all through a haul plan.
    /// </summary>
    public sealed class RainRisk
    {
        /// <summary>Most lines in the list.</summary>
        private const int MOST_RANGES = 14;

        /// <summary>Checks for each line in the list.</summary>
        private const int CHECKS_PER_RANGE = 5;

        /// <summary>Grid cells worked on at the same time. It keeps the memory in bounds on a large field.</summary>
        private const long CELLS_AT_ONCE = 8_000_000;

        /// <summary>Numbers of hauls that make a tidy line in the list.</summary>
        private static readonly int[] RangeSizes = [10, 25, 50, 100, 250, 500, 1000, 2500, 5000];

        private readonly HaulGrid _Ground;
        private readonly HaulPersistedPayload _Plan;
        private readonly WaterSettings _Settings;
        private readonly FieldExits _Exits;

        private RainRisk
            (
            HaulData Data,
            WaterSettings Settings,
            FieldExits Exits,
            IReadOnlyList<RainCheck> Checks
            )
        {
            _Ground = Data.Grid;
            _Plan = Data.Payload;
            _Settings = Settings;
            _Exits = Exits;
            this.Checks = Checks;
            Ranges = Split(Checks, Data.Payload.OrderedPasses.Count);
            Worst = Ranges.MaxBy(Range => Range.Worst.VolumeM3);
        }

        /// <summary>Every moment checked, in order.</summary>
        public IReadOnlyList<RainCheck> Checks { get; }

        /// <summary>The hauls in tidy groups, in order.</summary>
        public IReadOnlyList<RainRange> Ranges { get; }

        /// <summary>The group with the most water, or null when there are no hauls.</summary>
        public RainRange? Worst { get; }

        /// <summary>
        /// Tells whether this still answers for a plan, a storm and the field exits.
        /// </summary>
        /// <param name="Data">Haul plan.</param>
        /// <param name="Settings">Storm.</param>
        /// <param name="Exits">Where water can leave the field.</param>
        /// <returns>False when any of it has changed.</returns>
        public bool IsCurrent
            (
            HaulData Data,
            WaterSettings Settings,
            FieldExits Exits
            )
        {
            return _Exits.Equals(Exits) &&
                ReferenceEquals(_Plan, Data.Payload) &&
                ReferenceEquals(_Ground, Data.Grid) &&
                _Settings.MatchesHydrologySettings(Settings) &&
                _Settings.MatchesDisplaySettings(Settings);
        }

        /// <summary>
        /// Lets it rain on the half-done field at even steps through the haul.
        /// </summary>
        /// <param name="Data">Haul plan.</param>
        /// <param name="Settings">Storm.</param>
        /// <param name="Exits">Where water can leave the field.</param>
        /// <param name="Progress">Receives how much is done, 0 to 1.</param>
        /// <param name="CancellationToken">Stops the work.</param>
        /// <returns>The water at each step.</returns>
        public static RainRisk Check
            (
            HaulData Data,
            WaterSettings Settings,
            FieldExits Exits,
            IProgress<double>? Progress = null,
            CancellationToken CancellationToken = default
            )
        {
            WaterSettings Storm = Settings.Clone();
            List<HaulPassDto> Hauls = Data.Payload.OrderedPasses;
            int Every = Math.Max(1, RangeSize(Hauls.Count) / CHECKS_PER_RANGE);
            int[] Moments = Enumerable.Range(1, Hauls.Count).Where(Haul => (Haul % Every == 0) || (Haul == Hauls.Count)).ToArray();
            RainCheck[] Checks = new RainCheck[Moments.Length];

            // The hauls are driven one after the other over the same ground. Each check gets a copy and runs beside the others.
            HaulGrid Ground = Data.Grid.WithOwnGround();
            ExclusionRings Ignored = Data.Ignored;
            long Cells = Math.Max(1L, (long)Ground.Width * Ground.Height);
            int AtOnce = (int)Math.Clamp(CELLS_AT_ONCE / Cells, 1, Math.Max(1, Environment.ProcessorCount / 2));
            int Done = 0;
            using SemaphoreSlim Room = new SemaphoreSlim(AtOnce);
            List<Task> Running = new List<Task>();
            try
            {
                int Driven = 0;
                for (int Index = 0; Index < Moments.Length; Index++)
                {
                    Room.Wait(CancellationToken);
                    HaulGridLeveling.Drive(Ground, Hauls, Driven, Moments[Index]);
                    Driven = Moments[Index];
                    WaterElevationGridBuilder.ElevationGrid? Grid = WaterElevationGridBuilder.TryBuildFromLeveledHaulGrid(Ground, Ignored, Exits);
                    int Slot = Index;
                    Running.Add(Task.Run(() =>
                    {
                        try
                        {
                            PondSummary Water = Grid == null
                                ? PondSummary.Dry
                                : PondSummary.Find(PondingAnalysisEngine.ComputeDepths(Grid, Storm), Storm.MinimumPondDepthMm);
                            Checks[Slot] = new RainCheck(Moments[Slot], Water.VolumeM3, Water.AreaM2);
                            Progress?.Report(Interlocked.Increment(ref Done) / (double)Moments.Length);
                        }
                        finally
                        {
                            Room.Release();
                        }
                    }, CancellationToken));
                }
            }
            finally
            {
                // Nothing may still use the semaphore when it is disposed of.
                Task.WhenAll(Running).ContinueWith(_ => { }, TaskScheduler.Default).Wait();
            }

            Task.WhenAll(Running).GetAwaiter().GetResult();
            CancellationToken.ThrowIfCancellationRequested();
            return new RainRisk(Data, Storm, Exits, Checks);
        }

        /// <summary>
        /// Picks how many hauls go on one line of the list.
        /// </summary>
        /// <param name="Hauls">Hauls in the plan.</param>
        /// <returns>Hauls on each line.</returns>
        internal static int RangeSize
            (
            int Hauls
            )
        {
            return RangeSizes.FirstOrDefault(Size => Hauls < (MOST_RANGES + 0.5) * Size, RangeSizes[^1]);
        }

        /// <summary>
        /// Groups the checks. A few hauls left over at the end go with the group before them.
        /// </summary>
        /// <param name="Checks">Checks, in order.</param>
        /// <param name="Hauls">Hauls in the plan.</param>
        /// <returns>The groups, in order.</returns>
        internal static IReadOnlyList<RainRange> Split
            (
            IReadOnlyList<RainCheck> Checks,
            int Hauls
            )
        {
            int Size = RangeSize(Hauls);
            int Count = Math.Max(1, (int)Math.Round(Hauls / (double)Size, MidpointRounding.AwayFromZero));
            return Checks
                .GroupBy(Each => Math.Min((Each.Hauls - 1) / Size, Count - 1))
                .Select(Group => new RainRange(
                    (Group.Key * Size) + 1,
                    Group.Key == Count - 1 ? Hauls : (Group.Key + 1) * Size,
                    Group.MaxBy(Each => Each.VolumeM3)!))
                .ToList();
        }
    }
}
