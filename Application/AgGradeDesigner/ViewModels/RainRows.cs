using AgGradeDesigner.Core.Water;

using Avalonia.Media;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// What a storm would leave during some of the hauls, in the statistics panel. Clicking it shows the water.
    /// </summary>
    public sealed partial class RainRangeRow : ObservableObject
    {
        /// <summary>Hauls it is about, with the most water a storm would leave during them.</summary>
        public required RainRange Range { get; init; }

        /// <summary>First and last haul.</summary>
        public required string Hauls { get; init; }

        /// <summary>Most water left, with its unit.</summary>
        public required string Volume { get; init; }

        /// <summary>Ground covered then, with its unit.</summary>
        public required string Area { get; init; }

        /// <summary>When that is.</summary>
        public required string Tip { get; init; }

        /// <summary>Darker the more water there is.</summary>
        public required IBrush Color { get; init; }

        /// <summary>Light yellow for the hauls with the most water of all.</summary>
        public required IBrush Background { get; init; }

        /// <summary>Goes to the haul with the most water and shows it on the map.</summary>
        public required IRelayCommand Show { get; init; }

        /// <summary>Bold while the slider is on these hauls.</summary>
        [ObservableProperty]
        private FontWeight _Weight = FontWeight.Normal;
    }

    /// <summary>
    /// One pond in the statistics panel.
    /// </summary>
    /// <param name="Number">Number on the map, or empty for all the small ones together.</param>
    /// <param name="Volume">Water in it, with its unit.</param>
    /// <param name="Depth">Deepest place, with its unit.</param>
    public sealed record PondRow
        (
        string Number,
        string Volume,
        string Depth
        );

    /// <summary>
    /// One ditch to cut before rain, in the statistics panel.
    /// </summary>
    /// <param name="Number">Number on the map.</param>
    /// <param name="Length">Length, with its unit.</param>
    /// <param name="Released">Water it lets out, with its unit.</param>
    /// <param name="Work">Depth, dirt, and scraper loads.</param>
    public sealed record DrainDitchRow
        (
        string Number,
        string Length,
        string Released,
        string Work
        );

    /// <summary>
    /// One place where one more exit would help, in the statistics panel.
    /// </summary>
    /// <param name="Letter">Letter on the map.</param>
    /// <param name="Text">What it does, and what it needs.</param>
    /// <param name="AddCommand">Marks it as a current exit.</param>
    public sealed record NewExitRow
        (
        string Letter,
        string Text,
        System.Windows.Input.ICommand AddCommand
        );

    /// <summary>
    /// Part of the colored strip beside the haul slider.
    /// </summary>
    /// <param name="FromStep">Slider step it starts at.</param>
    /// <param name="ToStep">Slider step it ends at.</param>
    /// <param name="Color">Darker the more water a storm would leave.</param>
    public sealed record RainStripPart
        (
        int FromStep,
        int ToStep,
        IBrush Color
        );
}
