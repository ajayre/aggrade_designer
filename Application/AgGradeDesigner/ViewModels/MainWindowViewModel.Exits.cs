using System.Globalization;

using AgGradeDesigner.Core.Export;
using AgGradeDesigner.Core.Features;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Core.Rendering;
using AgGradeDesigner.Core.Units;
using AgGradeDesigner.Core.Water;
using AgGradeDesigner.Diagnostics;
using AgGradeDesigner.Rendering;
using AgGradeDesigner.Services;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// Works out where water is held at the field edge, and which ditches to cut before rain.
    /// </summary>
    public sealed partial class MainWindowViewModel
    {
        /// <summary>Less water than this without a route is not mentioned, in cubic metres.</summary>
        private const double SHOWN_M3 = 10.0;

        /// <summary>Stops the running search for held water.</summary>
        private CancellationTokenSource? _OpeningsCts;

        /// <summary>Stops the running search for ditches.</summary>
        private CancellationTokenSource? _DrainCts;

        /// <summary>Slider step the ditches are for, or are being looked for.</summary>
        private int _DrainStep;

        /// <summary>The ditches to cut, in order.</summary>
        [ObservableProperty]
        private IReadOnlyList<DrainDitchRow> _DrainRows = Array.Empty<DrainDitchRow>();

        /// <summary>Which haul the ditches are for, how far the search is, or why there are none.</summary>
        [ObservableProperty]
        private string _DrainStatus = string.Empty;

        /// <summary>All the ditches together.</summary>
        [ObservableProperty]
        private string _DrainTotal = string.Empty;

        /// <summary>Places where one more exit would help, the best first.</summary>
        [ObservableProperty]
        private IReadOnlyList<NewExitRow> _NewExitRows = Array.Empty<NewExitRow>();

        /// <summary>Depth colors of the ditches in 3D.</summary>
        [ObservableProperty]
        private IReadOnlyList<DitchDepthKey> _DitchKeyRows = Array.Empty<DitchDepthKey>();

        /// <summary>True while ditches are on the map.</summary>
        [ObservableProperty]
        private bool _HasDrainPlan;

        /// <summary>True when no field exits are marked, so the water figures assume that every edge drains.</summary>
        [ObservableProperty]
        private bool _ShowNoExitsNote;

        /// <summary>
        /// Works the water out again after water got other ways out of the field.
        /// </summary>
        private void OnExitsMoved
            (
            )
        {
            WaterLayerInvalidation.DiscardExistingSurfaceCache(_Project);
            WaterLayerInvalidation.DiscardProposedSurfaceCache(_Project);
            WaterLayerInvalidation.DiscardHaulCaches(_Project);
            ClearDrainPlan();
            if (IsHaulActive)
                _ = RefreshRainRiskAsync();
            else if (WaterToggle && WaterLayerCalculator.CanComputeForActiveView(_Project, FieldContentView, GetActiveRouteScrubIndex()))
                _ = RunWaterLayerCalculationAsync();
            else
                RefreshWaterToggleAvailability();

            InvalidateViewerAfterWaterChange();
            InvalidateViewerVisual?.Invoke();
            RefreshOpenings();
        }

        /// <summary>
        /// Looks for places where water is held at the edge of the ground on the map, while the Field Exits tab is open.
        /// </summary>
        private void RefreshOpenings
            (
            )
        {
            _OpeningsCts?.Cancel();
            _OpeningsCts = null;
            ShowOpenings(Array.Empty<FieldOpening>(), string.Empty);
            // The panel tells about its tab while this window is still being built.
            if (Features != null && IsFeaturesPanelVisible && Features.IsExitTabOpen && _Project.Features.Exits.Any(Exit => !Exit.IsFinal))
                _ = FindOpeningsAsync();
        }

        private async Task FindOpeningsAsync
            (
            )
        {
            CancellationTokenSource Cts = new CancellationTokenSource();
            _OpeningsCts = Cts;
            ProjectDocument Project = _Project;
            WaterSettings Storm = Project.Water.Settings.Clone();
            WaterBasisSurfaceKind Kind = WaterLayerResolver.ResolveBasisSurfaceKind(FieldContentView) ?? WaterBasisSurfaceKind.Existing;
            int Step = GetActiveRouteScrubIndex();
            Features.ShowOpenings(Array.Empty<FieldOpening>(), "Looking for held water…");
            try
            {
                IReadOnlyList<FieldOpening> Found = await Task.Run(() =>
                {
                    WaterElevationGridBuilder.ElevationGrid? Grid = WaterElevationGridBuilder.TryBuild(Project, Kind, Step);
                    return Grid == null ? Array.Empty<FieldOpening>() : FieldOpening.Find(Grid, Storm, Cts.Token);
                }, Cts.Token).ConfigureAwait(true);
                if (!ReferenceEquals(_OpeningsCts, Cts))
                    return;

                string Ground = Kind switch
                {
                    WaterBasisSurfaceKind.Proposed => "on the finished field",
                    WaterBasisSurfaceKind.HaulCutFill => $"at haul {(Step + 1).ToString("N0", CultureInfo.InvariantCulture)}",
                    _ => "on the field as it is",
                };
                ShowOpenings(Found, Found.Count == 0
                    ? $"No water worth an opening is held at the edge {Ground}."
                    : $"Water is held here {Ground}. Is there a way out?");
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception Problem)
            {
                ImportDiagnosticsLog.WriteException("FindOpeningsAsync", Problem);
                if (ReferenceEquals(_OpeningsCts, Cts))
                    ShowOpenings(Array.Empty<FieldOpening>(), "Held water could not be looked for. " + Problem.Message);
            }
        }

        private void ShowOpenings
            (
            IReadOnlyList<FieldOpening> Found,
            string Status
            )
        {
            bool Redraw = (_Project.Water.Openings.Count > 0) || (Found.Count > 0);
            _Project.Water.Openings = Found;
            Features?.ShowOpenings(Found, Status);
            if (Redraw)
                InvalidateViewerVisual?.Invoke();
        }

        /// <summary>
        /// Plans the ditches to cut before rain at the haul the slider is on.
        /// </summary>
        [RelayCommand]
        private async Task DrainBeforeRainAsync
            (
            )
        {
            if (!IsHaulActive || (_Project.HaulData?.IsValid != true))
                return;

            ClearDrainPlan();
            CancellationTokenSource Cts = new CancellationTokenSource();
            _DrainCts = Cts;
            ProjectDocument Project = _Project;
            HaulPersistedPayload Plan = Project.HaulData.Payload;
            int Step = GetActiveRouteScrubIndex();
            _DrainStep = Step;
            DrainStatus = "Looking for the best ditches…";
            try
            {
                Progress<double> Progress = new Progress<double>(Share =>
                {
                    if (ReferenceEquals(_DrainCts, Cts))
                        DrainStatus = $"Looking for the best ditches, {Share.ToString("P0", CultureInfo.InvariantCulture)}";
                });
                DrainPlan Found = await Task.Run(() => DrainPlan.Make(Project, Step, Progress, Cts.Token), Cts.Token).ConfigureAwait(true);
                if (!ReferenceEquals(_DrainCts, Cts) || !ReferenceEquals(Project, _Project) || !ReferenceEquals(Project.HaulData?.Payload, Plan))
                    return;

                _DrainCts = null;
                ShowDrainPlan(Found);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception Problem) when (ReferenceEquals(_DrainCts, Cts))
            {
                ImportDiagnosticsLog.WriteException("DrainBeforeRainAsync", Problem);
                _DrainCts = null;
                DrainStatus = "The ditches could not be worked out. " + Problem.Message;
            }
        }

        /// <summary>
        /// Lists the ditches and puts them on the map.
        /// </summary>
        private void ShowDrainPlan
            (
            DrainPlan Found
            )
        {
            DisplayUnitSystem Units = UserSettingsService.Instance.ActiveDisplayUnitsSettings.System;
            string When = Found.HaulsDone == 0 ? "before the first haul" : $"after haul {Found.HaulsDone.ToString("N0", CultureInfo.InvariantCulture)}";
            HaulSettings Machine = _Project.HaulSettings;
            double LoadM3 = Machine.ScraperCapacityLcy / Machine.SwellFactor / Core.FieldConstants.CUBIC_YARDS_PER_CUBIC_METER;
            string Water(double VolumeM3) => WaterDisplayUnitConverter.FormatVolume(VolumeM3, Units);
            string Length(double Metres) => string.Create(
                CultureInfo.InvariantCulture,
                $"{FeatureLengthFormat.ToDisplay(Metres, Units):N0} {FeatureLengthFormat.UnitLabel(Units)}");
            string Dirt(double CutM3)
            {
                double Loads = Math.Max(1.0, Math.Round(CutM3 / LoadM3));
                string Volume = Units == DisplayUnitSystem.Imperial
                    ? string.Create(CultureInfo.InvariantCulture, $"{CutM3 * Core.FieldConstants.CUBIC_YARDS_PER_CUBIC_METER:N0} CY")
                    : string.Create(CultureInfo.InvariantCulture, $"{CutM3:N0} m³");
                return string.Create(CultureInfo.InvariantCulture, $"{Volume}, {Loads:N0} {(Loads == 1.0 ? "load" : "loads")}");
            }

            DrainRows = Found.Ditches.Select((Ditch, Index) => new DrainDitchRow(
                (Index + 1).ToString(CultureInfo.InvariantCulture),
                Length(Ditch.LengthM) + (Ditch.IsBranch ? " into a ditch" : ""),
                "−" + WaterDisplayUnitConverter.FormatVolume(Ditch.ReleasedM3, Units),
                $"{WaterDisplayUnitConverter.FormatDepth(Ditch.DeepestM, Units)} deep, {Dirt(Ditch.CutM3)}{(Ditch.RoadCutM > 0.0 ? $". Cuts through {Length(Ditch.RoadCutM)} of unfinished road" : "")}")).ToList();
            NewExitRows = Found.NewExits.Select((Each, Index) => new NewExitRow(
                ((char)('A' + Index)).ToString(),
                $"{Water(Each.LeftM3)} left, with {Dirt(Each.CutM3)} to cut and fill in again. The ground outside has to be below {DisplayUnitFormatter.FormatElevation(Each.BottomM, Units)}.",
                new AsyncRelayCommand(() => AddSuggestedExitAsync(Each)))).ToList();
            double Released = Found.Ditches.Sum(Ditch => Ditch.ReleasedM3);
            double Left = Found.BeforeM3 - Released;
            // No way out and not worth the work are different things.
            string NoRoute = Found.NoRouteM3 >= SHOWN_M3
                ? $"{Water(Found.NoRouteM3)} has no route to an exit: a finished road, a pad or the pivot arm is in the way, or the ditch would be too deep."
                : "";
            if (Found.Ditches.Count > 0)
            {
                DrainStatus = $"Ditches to cut {When}, best first";
                DrainTotal = $"{Length(Found.Ditches.Sum(Ditch => Ditch.LengthM))}, {Dirt(Found.Ditches.Sum(Ditch => Ditch.CutM3))} to cut, and to fill in again later. " +
                    $"Water goes from {Water(Found.BeforeM3)} to {Water(Left)}. {NoRoute}".TrimEnd();
            }
            else if (Found.BeforeM3 < SHOWN_M3)
            {
                DrainStatus = $"Hardly any water is held {When}, so no ditch is needed.";
            }
            else if (NoRoute.Length > 0)
            {
                DrainStatus = $"There is no route for a ditch {When}.";
                DrainTotal = NoRoute;
            }
            else
            {
                DrainStatus = $"A ditch could be cut {When}, but none lets out enough water for the work.";
            }

            _Project.Water.DrainPlan = Found;
            HasDrainPlan = true;
            DitchKeyRows = DitchDepthColors.KeyFor(Units);
            // Whoever asks for ditches wants to see them.
            DitchesToggle = true;
            NotifyDitchesToggle();
            InvalidateViewerVisual?.Invoke();
        }

        /// <summary>
        /// Asks for a file and writes the ditches on the map to it.
        /// </summary>
        /// <param name="Extension">File extension including the leading dot.</param>
        /// <param name="Write">Writes the ditches to a path.</param>
        private async Task ExportDitchesAsync
            (
            string Extension,
            Action<string, DrainPlan> Write
            )
        {
            if (_Project.Water.DrainPlan is not DrainPlan Plan)
                return;

            string? Path = await PickExportPathAsync(
                "Export Ditches",
                ViewImageExport.SuggestFileName(
                    _Project.DisplayName,
                    "ditches after haul " + Plan.HaulsDone.ToString(CultureInfo.InvariantCulture),
                    Extension),
                Extension);
            if (Path != null)
                Write(Path, Plan);
        }

        /// <summary>
        /// Marks a suggested exit as a current exit and plans the ditches again with it.
        /// </summary>
        private async Task AddSuggestedExitAsync
            (
            NewExit Suggested
            )
        {
            if (Features?.AddExitAt(Suggested.At.Latitude, Suggested.At.Longitude) == true)
                await DrainBeforeRainAsync().ConfigureAwait(true);
        }

        /// <summary>
        /// Takes the ditches away, or stops looking for them, when the slider is no longer on their haul.
        /// </summary>
        /// <param name="Step">Slider step, from 0.</param>
        private void ClearDrainPlanOfOtherHaul
            (
            int Step
            )
        {
            // The status is empty only when there are no ditches and none are being looked for.
            if ((Step != _DrainStep) && (DrainStatus.Length > 0))
                ClearDrainPlan();
        }

        /// <summary>
        /// Takes the ditches off the map and the list.
        /// </summary>
        [RelayCommand]
        private void ClearDrainPlan
            (
            )
        {
            _DrainCts?.Cancel();
            _DrainCts = null;
            HasDrainPlan = false;
            NotifyDitchesToggle();
            DrainRows = Array.Empty<DrainDitchRow>();
            NewExitRows = Array.Empty<NewExitRow>();
            DrainStatus = string.Empty;
            DrainTotal = string.Empty;
            if (_Project.Water.DrainPlan == null)
                return;

            _Project.Water.DrainPlan = null;
            InvalidateViewerVisual?.Invoke();
        }
    }
}
