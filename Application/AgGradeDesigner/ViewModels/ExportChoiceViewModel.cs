using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgGradeDesigner.ViewModels
{
    /// <summary>
    /// Choice of what to export, on tabs by what it is about (§7.3.3).
    /// </summary>
    public sealed partial class ExportChoiceViewModel : ViewModelBase
    {
        /// <summary>
        /// Supported export formats selected from the dialog.
        /// </summary>
        public enum ExportKind
        {
            None,
            SurveyAgs,
            SurveyMultiplane,
            DesignAgd,
            AgControl,
            Generic,
            CutSheet,
            HaulSurfaceObj,
            HaulSurfaceGeoTiff,
            ViewPng,
            ViewJpeg,
            SlicePng,
            SliceJpeg,
            SliceCsv,
            DitchCsv,
            DitchSqlite
        }

        /// <summary>
        /// Export format chosen by the user, or none when cancelled.
        /// </summary>
        [ObservableProperty]
        private ExportKind _SelectedKind = ExportKind.None;

        /// <summary>
        /// Tab that was open last, so the dialog opens there again until the application closes.
        /// </summary>
        private static int _LastTab;

        /// <summary>
        /// Open tab, counted from 0.
        /// </summary>
        [ObservableProperty]
        private int _SelectedTab = _LastTab;

        partial void OnSelectedTabChanged
            (
            int Value
            )
        {
            _LastTab = Math.Max(0, Value);
        }

        /// <summary>
        /// Whether survey data is available for export options.
        /// </summary>
        [ObservableProperty]
        private bool _HasSurvey;

        /// <summary>
        /// Whether design data is available for export options.
        /// </summary>
        [ObservableProperty]
        private bool _HasDesign;

        /// <summary>
        /// Whether the haul display is active, which offers its surface as a 3D model or GeoTIFF.
        /// </summary>
        [ObservableProperty]
        private bool _IsHaulDisplayed;

        /// <summary>
        /// Whether the field viewer shows the 3D view. The picture buttons name the view they export.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ViewPngLabel))]
        [NotifyPropertyChangedFor(nameof(ViewJpegLabel))]
        private bool _IsThreeD;

        /// <summary>
        /// Whether a cross section is open, which offers it as a picture or a table.
        /// </summary>
        [ObservableProperty]
        private bool _HasSlice;

        /// <summary>
        /// Whether ditches to cut before rain are on the map, which offers them as a table.
        /// </summary>
        [ObservableProperty]
        private bool _HasDitches;

        /// <summary>
        /// Caption of the button that exports the field view as a PNG picture.
        /// </summary>
        public string ViewPngLabel => IsThreeD ? "3D view as .png" : "2D view as .png";

        /// <summary>
        /// Caption of the button that exports the field view as a JPEG picture.
        /// </summary>
        public string ViewJpegLabel => IsThreeD ? "3D view as .jpg" : "2D view as .jpg";

        /// <summary>
        /// Whether the user confirmed an export kind selection.
        /// </summary>
        [ObservableProperty]
        private bool _Confirmed;

        /// <summary>
        /// Incremented to signal the view to close the dialog.
        /// </summary>
        [ObservableProperty]
        private int _CloseToken;

        /// <summary>
        /// Selects AGS survey export and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportSurveyAgs
            (
            )
        {
            // Select AGS survey export and close the chooser.
            SelectedKind = ExportKind.SurveyAgs;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Selects multiplane text survey export and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportSurveyTxt
            (
            )
        {
            // Select multiplane text export and close the chooser.
            SelectedKind = ExportKind.SurveyMultiplane;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Selects AGD design export and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportDesign
            (
            )
        {
            // Select AGD design export and close the chooser.
            SelectedKind = ExportKind.DesignAgd;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Selects AgGrade Field <c>.agfield</c> export and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportAgControl
            (
            )
        {
            // Select AgGrade Field SQLite export; enabled only when a proposed surface exists (§7.1).
            SelectedKind = ExportKind.AgControl;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Selects the generic files for other systems and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportGeneric
            (
            )
        {
            SelectedKind = ExportKind.Generic;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Selects the PDF cut sheet and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportCutSheet
            (
            )
        {
            SelectedKind = ExportKind.CutSheet;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Selects 3D model export of the displayed haul surface and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportHaulSurfaceObj
            (
            )
        {
            SelectedKind = ExportKind.HaulSurfaceObj;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Selects GeoTIFF export of the displayed haul surface and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportHaulSurfaceGeoTiff
            (
            )
        {
            SelectedKind = ExportKind.HaulSurfaceGeoTiff;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Selects PNG export of the field view and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportViewPng
            (
            )
        {
            SelectedKind = ExportKind.ViewPng;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Selects JPEG export of the field view and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportViewJpeg
            (
            )
        {
            SelectedKind = ExportKind.ViewJpeg;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Selects PNG export of the cross section and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportSlicePng
            (
            )
        {
            SelectedKind = ExportKind.SlicePng;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Selects JPEG export of the cross section and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportSliceJpeg
            (
            )
        {
            SelectedKind = ExportKind.SliceJpeg;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Selects CSV export of the cross section and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportSliceCsv
            (
            )
        {
            SelectedKind = ExportKind.SliceCsv;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Selects CSV export of the ditches and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportDitchCsv
            (
            )
        {
            SelectedKind = ExportKind.DitchCsv;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Selects the ditch file for machine control and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void ExportDitchSqlite
            (
            )
        {
            SelectedKind = ExportKind.DitchSqlite;
            Confirmed = true;
            CloseToken++;
        }

        /// <summary>
        /// Cancels export selection and closes the dialog.
        /// </summary>
        [RelayCommand]
        private void Cancel
            (
            )
        {
            // Clear selection so callers treat the dialog as cancelled.
            SelectedKind = ExportKind.None;
            Confirmed = false;
            CloseToken++;
        }
    }
}
