using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// One field exit in the Features palette.
    /// </summary>
    public sealed partial class FieldExitRowViewModel : ViewModelBase
    {
        /// <summary>Exit identifier, or a token for the one being marked.</summary>
        public required string Id { get; init; }

        /// <summary>True when the row can be edited or deleted.</summary>
        public bool ShowEditButton { get; init; }

        /// <summary>True for the exit being marked or edited.</summary>
        public bool IsLiveEdit { get; init; }

        /// <summary>True for every other row, which is shaded.</summary>
        public bool IsAlternate { get; init; }

        /// <summary>Starts editing the exit.</summary>
        public IRelayCommand? EditCommand { get; init; }

        /// <summary>Asks, then deletes the exit.</summary>
        public IAsyncRelayCommand? DeleteCommand { get; init; }

        /// <summary>Name of the exit.</summary>
        [ObservableProperty]
        private string _NameText = "";

        /// <summary>Heights to lay the pipe of a final exit at. Empty for a current exit.</summary>
        [ObservableProperty]
        private string _LevelText = "";

        /// <summary>How long it is, how deep, and whether there is a pipe under a road.</summary>
        [ObservableProperty]
        private string _SizeText = "";
    }

    /// <summary>
    /// A place where water is held at the field edge, in the Features palette.
    /// </summary>
    /// <param name="Number">Number on the map.</param>
    /// <param name="Text">What an opening there would release.</param>
    /// <param name="AddCommand">Marks a field exit there.</param>
    public sealed record FieldOpeningRow
        (
        string Number,
        string Text,
        IRelayCommand AddCommand
        );
}
