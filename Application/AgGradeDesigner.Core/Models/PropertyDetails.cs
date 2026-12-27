namespace AgGradeDesigner.Core.Models
{
    /// <summary>
    /// Whose land the project is on, as a contractor or a USDA office identifies it. Every part is optional.
    /// </summary>
    public sealed class PropertyDetails
    {
        private string _Landowner = string.Empty;
        private string _County = string.Empty;
        private string _FarmNumber = string.Empty;
        private string _TractNumber = string.Empty;

        /// <summary>Landowner's name.</summary>
        public string Landowner
        {
            get => _Landowner;
            set => _Landowner = Clean(value);
        }

        /// <summary>County and state.</summary>
        public string County
        {
            get => _County;
            set => _County = Clean(value);
        }

        /// <summary>USDA farm number. It is text, so leading zeros are kept.</summary>
        public string FarmNumber
        {
            get => _FarmNumber;
            set => _FarmNumber = Clean(value);
        }

        /// <summary>USDA tract number.</summary>
        public string TractNumber
        {
            get => _TractNumber;
            set => _TractNumber = Clean(value);
        }

        /// <summary>Whether nothing has been filled in.</summary>
        public bool IsEmpty => (Landowner.Length == 0) && (County.Length == 0) && (FarmNumber.Length == 0) && (TractNumber.Length == 0);

        /// <summary>
        /// Trims text and drops control characters. Pasted text can have them, and a project file cannot hold them.
        /// </summary>
        /// <param name="Value">Text, or null.</param>
        /// <returns>Text on one line.</returns>
        static private string Clean
            (
            string? Value
            )
        {
            return string.Concat((Value ?? string.Empty).Where(Letter => !char.IsControl(Letter))).Trim();
        }
    }
}
