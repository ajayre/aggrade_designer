using System.Globalization;

using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Core.Water;
using AgGradeDesigner.Diagnostics;
using AgGradeDesigner.Services;

using Avalonia.Media;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// Shows when during the haul a storm would trap water, how much, and where.
    /// </summary>
    public sealed partial class MainWindowViewModel
    {
        /// <summary>Colors of the least and the most water in the plan.</summary>
        private static readonly Color LeastRainColor = Color.Parse("#D6E6F5");
        private static readonly Color MostRainColor = Color.Parse("#08519C");

        private static readonly IBrush WorstRainBackground = new SolidColorBrush(Color.Parse("#FFF3CD"));

        /// <summary>Last finished check of the plan, or null.</summary>
        private RainRisk? _RainRisk;

        /// <summary>Stops the check that is running.</summary>
        private CancellationTokenSource? _RainRiskCts;

        /// <summary>What the running check is about.</summary>
        private (HaulPersistedPayload Plan, HaulGrid Ground, WaterSettings Storm, FieldExits Exits)? _RainRiskRunning;

        /// <summary>Slider step the water is being worked out for, and what stops it.</summary>
        private (int Step, CancellationTokenSource Cts)? _HaulWaterRunning;

        /// <summary>Ponds in the list now.</summary>
        private PondSummary? _ListedPonds;

        /// <summary>Whether the statistics panel has anything to say about rain.</summary>
        [ObservableProperty]
        private bool _ShowRainRisk;

        /// <summary>The storm the list is about.</summary>
        [ObservableProperty]
        private string _RainRiskTitle = string.Empty;

        /// <summary>How far the check is, or why there is none. Empty when it is done.</summary>
        [ObservableProperty]
        private string _RainRiskStatus = string.Empty;

        /// <summary>Water trapped during the hauls, in order.</summary>
        [ObservableProperty]
        private IReadOnlyList<RainRangeRow> _RainRangeRows = Array.Empty<RainRangeRow>();

        /// <summary>The same, in finer steps, for the strip beside the slider.</summary>
        [ObservableProperty]
        private IReadOnlyList<RainStripPart> _RainStrip = Array.Empty<RainStripPart>();

        /// <summary>Whether the panel lists the ponds on the map.</summary>
        [ObservableProperty]
        private bool _ShowPondList;

        /// <summary>All the water on the map together.</summary>
        [ObservableProperty]
        private string _PondListTitle = string.Empty;

        /// <summary>Ponds on the map, the largest first.</summary>
        [ObservableProperty]
        private IReadOnlyList<PondRow> _PondRows = Array.Empty<PondRow>();

        /// <summary>How long the slider has to rest on a haul before its water is worked out.</summary>
        private static readonly TimeSpan HaulWaterRest = TimeSpan.FromMilliseconds(250);

        /// <summary>
        /// Checks the plan for trapped water in the background, unless that has been done for this plan and storm.
        /// </summary>
        private async Task RefreshRainRiskAsync
            (
            )
        {
            HaulData? Data = _Project.HaulData;
            if (Data == null || !Data.IsValid)
            {
                ClearRainRisk();
                return;
            }

            WaterSettings Storm = _Project.Water.Settings.Clone();
            FieldExits Exits = FieldExits.FromFeatures(_Project.Features);
            ShowNoExitsNote = !Exits.AreMarked;
            if (_RainRisk?.IsCurrent(Data, Storm, Exits) == true)
            {
                // The units can have changed.
                ShowFinishedRainRisk(_RainRisk, Storm);
                return;
            }

            if (_RainRiskRunning is var (Plan, Ground, Running, RunningExits) &&
                RunningExits.Equals(Exits) &&
                ReferenceEquals(Plan, Data.Payload) &&
                ReferenceEquals(Ground, Data.Grid) &&
                Running.MatchesHydrologySettings(Storm) &&
                Running.MatchesDisplaySettings(Storm))
            {
                return;
            }

            ClearRainRisk();
            ClearDrainPlan();
            using CancellationTokenSource Cts = new CancellationTokenSource();
            CancellationToken Token = Cts.Token;
            _RainRiskCts = Cts;
            _RainRiskRunning = (Data.Payload, Data.Grid, Storm, Exits);
            RainRiskTitle = DescribeStorm(Storm);
            RainRiskStatus = "Checking the hauls for trapped water…";
            ShowRainRisk = true;
            try
            {
                Progress<double> Progress = new Progress<double>(Share =>
                {
                    if (ReferenceEquals(_RainRiskCts, Cts))
                        RainRiskStatus = $"Checking the hauls for trapped water, {Share.ToString("P0", CultureInfo.InvariantCulture)}";
                });
                RainRisk Risk = await Task.Run(() => RainRisk.Check(Data, Storm, Exits, Progress, Token)).ConfigureAwait(true);
                if (!ReferenceEquals(_RainRiskCts, Cts))
                    return;

                _RainRiskCts = null;
                _RainRiskRunning = null;
                _RainRisk = Risk;
                ShowFinishedRainRisk(Risk, Storm);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception Problem) when (ReferenceEquals(_RainRiskCts, Cts))
            {
                _RainRiskCts = null;
                _RainRiskRunning = null;
                RainRiskStatus = "The hauls could not be checked for trapped water. " + Problem.Message;
            }
        }

        /// <summary>
        /// Lists what a finished check found.
        /// </summary>
        private void ShowFinishedRainRisk
            (
            RainRisk Risk,
            WaterSettings Storm
            )
        {
            DisplayUnitSystem Units = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;
            double Most = Risk.Worst?.Worst.VolumeM3 ?? 0.0;
            RainRiskTitle = DescribeStorm(Storm);
            RainRiskStatus = Most > 0.0 ? string.Empty : "No water is trapped at any time.";
            ShowRainRisk = true;
            RainRangeRows = Most <= 0.0
                ? Array.Empty<RainRangeRow>()
                : Risk.Ranges.Select(Range => new RainRangeRow
                {
                    Range = Range,
                    Hauls = string.Create(CultureInfo.InvariantCulture, $"{Range.FirstHaul:N0}–{Range.LastHaul:N0}"),
                    Volume = WaterDisplayUnitConverter.FormatVolume(Range.Worst.VolumeM3, Units),
                    Area = WaterDisplayUnitConverter.FormatArea(Range.Worst.AreaM2, Units),
                    Tip = string.Create(CultureInfo.InvariantCulture, $"Most water when it rains after haul {Range.Worst.Hauls:N0}. Click to show it on the map."),
                    Color = RainBrush(Range.Worst.VolumeM3 / Most),
                    Background = ReferenceEquals(Range, Risk.Worst) ? WorstRainBackground : Brushes.Transparent,
                    Show = new RelayCommand(() => ShowRainWater(Range.Worst.Hauls)),
                }).ToList();

            List<RainStripPart> Strip = new List<RainStripPart>();
            foreach (RainCheck Check in Most <= 0.0 ? Array.Empty<RainCheck>() : Risk.Checks)
                Strip.Add(new RainStripPart(Strip.Count == 0 ? 0 : Strip[^1].ToStep, Check.Hauls, RainBrush(Check.VolumeM3 / Most)));
            RainStrip = Strip;
            RefreshRainStep(RouteScrubIndex);
        }

        /// <summary>
        /// Stops a running check and empties the lists.
        /// </summary>
        private void ClearRainRisk
            (
            )
        {
            // Its own method disposes of it once the work has stopped.
            _RainRiskCts?.Cancel();
            _RainRiskCts = null;
            _RainRiskRunning = null;
            _RainRisk = null;
            ShowRainRisk = false;
            RainRiskStatus = string.Empty;
            RainRangeRows = Array.Empty<RainRangeRow>();
            RainStrip = Array.Empty<RainStripPart>();
            RefreshPondList();
        }

        /// <summary>
        /// Goes to where some of the hauls are done and shows the water a storm would leave then.
        /// </summary>
        /// <param name="HaulsDone">Hauls done.</param>
        private void ShowRainWater
            (
            int HaulsDone
            )
        {
            if (!ShowHaulRouteSection || IsViewerBusy || (_Project.HaulData is not HaulData Data))
                return;

            // A step shows the ground its own haul starts from, except the last haul's.
            int Step = Math.Min(HaulsDone, Data.Payload.OrderedPasses.Count - 1);
            StepHaulRouteScrub(Step - _HaulScrubController.RouteScrubIndex);
            RefreshWaterToggleAvailability();
            WaterToggle = true;
            InvalidateViewerAfterWaterChange();
        }

        /// <summary>
        /// Works out the water for the haul the slider rests on, when the water is turned on and that has not been done.
        /// </summary>
        private void FollowHaulWithWater
            (
            )
        {
            int Step = GetActiveRouteScrubIndex();
            bool Needed = IsHaulActive && WaterToggle && (_Project.HaulData?.IsValid == true) &&
                !WaterLayerResolver.HasWaterLayerToShow(_Project, FieldContentView.Haul, Step);
            if (Needed && (_HaulWaterRunning?.Step == Step))
                return;

            _HaulWaterRunning?.Cts.Cancel();
            _HaulWaterRunning = null;
            if (Needed)
                _ = ShowHaulWaterAsync(Step);
        }

        /// <summary>
        /// Works out the water at a slider step in the background and shows it, unless the slider moves on first.
        /// </summary>
        /// <param name="Step">Slider step, from 0.</param>
        private async Task ShowHaulWaterAsync
            (
            int Step
            )
        {
            CancellationTokenSource Cts = new CancellationTokenSource();
            _HaulWaterRunning = (Step, Cts);
            try
            {
                await Task.Delay(HaulWaterRest, Cts.Token).ConfigureAwait(true);
                await WaterLayerCalculator.ComputeAsync(_Project, FieldContentView.Haul, Step, null, Cts.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception Problem)
            {
                // Trying again at every redraw would not help. Moving the slider tries again.
                ImportDiagnosticsLog.WriteException("ShowHaulWaterAsync", Problem);
                return;
            }

            if (_HaulWaterRunning?.Cts != Cts)
                return;

            _HaulWaterRunning = null;
            InvalidateViewerAfterWaterChange();
        }

        /// <summary>
        /// Marks the line in the list that the slider is on, and lists the ponds shown there.
        /// </summary>
        /// <param name="StepIndex">Slider step, from 0.</param>
        private void RefreshRainStep
            (
            int StepIndex
            )
        {
            int HaulsDone = Math.Max(1, StepIndex);
            foreach (RainRangeRow Row in RainRangeRows)
                Row.Weight = (HaulsDone >= Row.Range.FirstHaul) && (HaulsDone <= Row.Range.LastHaul) ? FontWeight.Bold : FontWeight.Normal;

            RefreshPondList(StepIndex);
        }

        /// <summary>
        /// Lists the ponds on the map, with the numbers they have there.
        /// </summary>
        /// <param name="StepIndex">Slider step, or null for the one the slider is on.</param>
        private void RefreshPondList
            (
            int? StepIndex = null
            )
        {
            FollowHaulWithWater();
            PondSummary? Ponds = IsHaulActive && WaterToggle
                ? WaterLayerResolver.TryResolveCacheEntry(_Project, FieldContentView.Haul, StepIndex ?? GetActiveRouteScrubIndex())?.Ponds
                : null;
            ShowPondList = Ponds != null;
            // This runs on every step of the slider.
            if (Ponds == null || ReferenceEquals(Ponds, _ListedPonds))
                return;

            _ListedPonds = Ponds;
            DisplayUnitSystem Units = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;
            PondListTitle = $"{WaterDisplayUnitConverter.FormatVolume(Ponds.VolumeM3, Units)} on {WaterDisplayUnitConverter.FormatArea(Ponds.AreaM2, Units)}";
            List<PondRow> Rows = Ponds.Numbered
                .Select((Pond, Index) => new PondRow(
                    (Index + 1).ToString(CultureInfo.InvariantCulture),
                    WaterDisplayUnitConverter.FormatVolume(Pond.VolumeM3, Units),
                    WaterDisplayUnitConverter.FormatDepth(Pond.DepthM, Units) + " deep"))
                .ToList();
            double Rest = Ponds.VolumeM3 - Ponds.Numbered.Sum(Pond => Pond.VolumeM3);
            if ((Rest > 0.0) && (Ponds.Ponds.Count > Ponds.Numbered.Count))
                Rows.Add(new PondRow(string.Empty, WaterDisplayUnitConverter.FormatVolume(Rest, Units), "in smaller ones"));
            PondRows = Rows;
        }

        /// <summary>
        /// Names the storm in the water settings.
        /// </summary>
        private static string DescribeStorm
            (
            WaterSettings Storm
            )
        {
            DisplayUnitSystem Units = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;
            return $"Water trapped by {WaterDisplayUnitConverter.FormatRainfall(Storm.PondingRainfallMm, Units)} {WaterDisplayUnitConverter.RainfallUnitSuffix(Units)} of rain";
        }

        /// <summary>
        /// Picks the color for an amount of water.
        /// </summary>
        /// <param name="Share">Share of the most water in the plan, 0 to 1.</param>
        private static IBrush RainBrush
            (
            double Share
            )
        {
            byte Mix(byte Least, byte Most) => (byte)Math.Round(Least + ((Most - Least) * Math.Clamp(Share, 0.0, 1.0)));
            return new SolidColorBrush(Color.FromRgb(
                Mix(LeastRainColor.R, MostRainColor.R),
                Mix(LeastRainColor.G, MostRainColor.G),
                Mix(LeastRainColor.B, MostRainColor.B)));
        }
    }
}
