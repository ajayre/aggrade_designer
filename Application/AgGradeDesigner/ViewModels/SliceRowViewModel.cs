using CommunityToolkit.Mvvm.ComponentModel;

using AgGradeDesigner.Core.Slices;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// One slice line in the Slice panel.
    /// </summary>
    public sealed partial class SliceRowViewModel : ViewModelBase
    {
        private readonly SliceEditSession _Session;
        private readonly SliceLine _Line;

        /// <summary>
        /// Creates a row.
        /// </summary>
        /// <param name="Session">Slice session that keeps the name.</param>
        /// <param name="Line">Slice line.</param>
        public SliceRowViewModel
            (
            SliceEditSession Session,
            SliceLine Line
            )
        {
            _Session = Session;
            _Line = Line;
            _Name = Line.Name;
            RefreshDirection();
        }

        /// <summary>Line identifier.</summary>
        public string Id => _Line.Id;

        /// <summary>Name of the line. It can be typed over at any time.</summary>
        [ObservableProperty]
        private string _Name;

        /// <summary>Which way the line runs.</summary>
        [ObservableProperty]
        private string _DirectionText = string.Empty;

        /// <summary>
        /// Tells whether the row shows a line.
        /// </summary>
        /// <param name="Line">Slice line.</param>
        /// <returns>True when it does.</returns>
        public bool IsFor
            (
            SliceLine Line
            )
        {
            return ReferenceEquals(_Line, Line);
        }

        /// <summary>
        /// Shows the direction after the line has moved.
        /// </summary>
        public void RefreshDirection
            (
            )
        {
            DirectionText = _Line.Kind switch
            {
                SliceKind.NorthSouth => "N-S",
                SliceKind.EastWest => "E-W",
                _ => "Custom, " + SliceGeometry.BearingDeg(_Line.Ends).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "°"
            };
        }

        /// <summary>
        /// Puts the saved name back when the box was left blank.
        /// </summary>
        public void RestoreBlankName
            (
            )
        {
            if (string.IsNullOrWhiteSpace(Name))
                Name = _Line.Name;
        }

        /// <summary>
        /// Saves a typed name.
        /// </summary>
        /// <param name="value">New name.</param>
        partial void OnNameChanged
            (
            string value
            )
        {
            _Session.Rename(Id, value ?? string.Empty);
        }
    }
}
