using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

using AgGradeDesigner.Core.Geo;
using AgGradeDesigner.Core.Haul;
using AgGradeDesigner.Core.Models;
using AgGradeDesigner.Rendering;

namespace AgGradeDesigner.Controls
{
    /// <summary>
    /// Placing the center pivot with a right-click, and drawing it on the 2D map.
    /// </summary>
    public partial class FieldViewerControl
    {
        private const string PIVOT_ICON_URI = "avares://AgGradeDesigner/Assets/Icons/pivot_32px.png";
        private const double PIVOT_POINT_RADIUS_PX = 6.0;
        private const double SAME_PIVOT_M = 0.5;

        private static readonly IBrush PivotBrush = new SolidColorBrush(Color.FromRgb(245, 245, 245));
        private static readonly IPen PivotDarkPen = new Pen(new SolidColorBrush(Color.FromRgb(20, 20, 20)), 7.0);
        private static readonly IPen PivotLightPen = new Pen(PivotBrush, 3.0);
        private static readonly IPen PivotReachDarkPen = new Pen(new SolidColorBrush(Color.FromRgb(20, 20, 20)), 3.0);
        private static readonly IPen PivotReachLightPen = new Pen(PivotBrush, 1.5);
        private static readonly IPen PivotNextPen = new Pen(PivotBrush, 3.0, new DashStyle(new[] { 3.0, 3.0 }, 0.0));

        private ContextMenu? _PivotMenu;
        private MenuItem? _RemovePivotItem;
        private Point? _PivotPressPoint;
        private double _PivotPressLat;
        private double _PivotPressLon;

        /// <summary>Raised with the latitude and longitude when the user places the pivot.</summary>
        public event Action<double, double>? PivotSetRequested;

        /// <summary>Raised when the user removes the pivot.</summary>
        public event Action? PivotRemoveRequested;

        /// <summary>
        /// Remembers where the right button went down on the 2D map.
        /// </summary>
        /// <param name="Position">Pointer position.</param>
        private void BeginPivotMenuPress
            (
            Point Position
            )
        {
            _PivotPressPoint = null;
            if (ViewMode != ViewMode.TwoD || Project == null || !Project.HasSurvey || IsFieldFeatureEditActive())
                return;

            // The pivot is drawn without the height of the ground, so it is placed the same way.
            if (TryPickLatLon((float)Position.X, (float)Position.Y, out _PivotPressLat, out _PivotPressLon, OnGround: false))
                _PivotPressPoint = Position;
        }

        /// <summary>
        /// Opens the pivot menu when the right button comes up where it went down.
        /// </summary>
        /// <param name="Position">Pointer position.</param>
        /// <returns>True when the menu opened.</returns>
        private bool TryOpenPivotMenu
            (
            Point Position
            )
        {
            if (_PivotPressPoint is not Point Pressed || Project == null)
                return false;

            _PivotPressPoint = null;
            double Dx = Position.X - Pressed.X;
            double Dy = Position.Y - Pressed.Y;
            if ((Dx * Dx) + (Dy * Dy) > CLICK_MOVEMENT_PX * CLICK_MOVEMENT_PX)
                return false;

            _PivotMenu ??= BuildPivotMenu();
            _RemovePivotItem!.IsVisible = Project.HaulSettings.Pivot;
            _PivotMenu.Open(this);
            return true;
        }

        /// <summary>
        /// Builds the pivot menu.
        /// </summary>
        /// <returns>The menu.</returns>
        private ContextMenu BuildPivotMenu
            (
            )
        {
            MenuItem Set = new MenuItem
            {
                Header = "Set pivot here",
                Icon = new Image
                {
                    Classes = { "context-menu-icon" },
                    Source = new Bitmap(AssetLoader.Open(new Uri(PIVOT_ICON_URI)))
                }
            };
            // The place is where the button went down, not where the menu is clicked.
            Set.Click += (_, _) => PivotSetRequested?.Invoke(_PivotPressLat, _PivotPressLon);
            _RemovePivotItem = new MenuItem { Header = "Remove pivot" };
            _RemovePivotItem.Click += (_, _) => PivotRemoveRequested?.Invoke();

            ContextMenu Menu = new ContextMenu { Classes = { "context-menu" } };
            Menu.Items.Add(Set);
            Menu.Items.Add(_RemovePivotItem);
            return Menu;
        }

        /// <summary>
        /// Draws the pivot on the 2D map. The haul view also shows how far the arm reaches and where it is parked,
        /// and before a move, where it goes next.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Width">Map width in pixels.</param>
        /// <param name="Height">Map height in pixels.</param>
        private void DrawPivot
            (
            DrawingContext Context,
            int Width,
            int Height
            )
        {
            if (ViewMode != ViewMode.TwoD || Project == null)
                return;

            bool IsHaul = ResolveContentView() == FieldContentView.Haul;
            if (IsHaul && !Project.ViewerState.Display.Pivot)
                return;

            HaulPivotDto? Planned = IsHaul ? Project.HaulData?.Payload.Pivot : null;
            if (Planned != null)
                DrawPlannedPivot(Context, Planned, Width, Height);

            HaulSettings Settings = Project.HaulSettings;
            if (!Settings.Pivot)
                return;

            // A pivot moved since the haul was planned shows in its new place too, without an arm.
            if (Planned != null && MetresBetween(Planned.Latitude, Planned.Longitude, Settings.PivotLatitudeDeg, Settings.PivotLongitudeDeg) < SAME_PIVOT_M)
                return;

            DrawPivotPoint(Context, PivotToScreen(Settings.PivotLatitudeDeg, Settings.PivotLongitudeDeg, 0.0, 0.0, Width, Height));
        }

        /// <summary>
        /// Draws the pivot the hauls were planned around.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="Pivot">Pivot of the plan.</param>
        /// <param name="Width">Map width in pixels.</param>
        /// <param name="Height">Map height in pixels.</param>
        private void DrawPlannedPivot
            (
            DrawingContext Context,
            HaulPivotDto Pivot,
            int Width,
            int Height
            )
        {
            Point Middle = PivotToScreen(Pivot.Latitude, Pivot.Longitude, 0.0, 0.0, Width, Height);
            Point Tip(double BearingDeg) => PivotToScreen(Pivot.Latitude, Pivot.Longitude, Pivot.ArmM, BearingDeg, Width, Height);

            Point North = Tip(0.0);
            double ReachPx = Math.Sqrt(((North.X - Middle.X) * (North.X - Middle.X)) + ((North.Y - Middle.Y) * (North.Y - Middle.Y)));
            Context.DrawEllipse(null, PivotReachDarkPen, Middle, ReachPx, ReachPx);
            Context.DrawEllipse(null, PivotReachLightPen, Middle, ReachPx, ReachPx);

            int Haul = HaulRouteScrubIndex + 1;
            int Stop = Pivot.StopOf(Haul);
            if (Stop >= 0)
            {
                if (Haul == Pivot.Stops[Stop].LastHaul && Stop + 1 < Pivot.Stops.Count)
                    Context.DrawLine(PivotNextPen, Middle, Tip(Pivot.Stops[Stop + 1].BearingDeg));

                Point End = Tip(Pivot.Stops[Stop].BearingDeg);
                Context.DrawLine(PivotDarkPen, Middle, End);
                Context.DrawLine(PivotLightPen, Middle, End);
            }

            DrawPivotPoint(Context, Middle);
        }

        /// <summary>
        /// Draws the pivot point.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        /// <param name="At">Screen position.</param>
        private static void DrawPivotPoint
            (
            DrawingContext Context,
            Point At
            )
        {
            Context.DrawEllipse(PivotBrush, PivotReachDarkPen, At, PIVOT_POINT_RADIUS_PX, PIVOT_POINT_RADIUS_PX);
        }

        /// <summary>
        /// Finds a place on the screen from the pivot point.
        /// </summary>
        /// <param name="Latitude">Latitude of the pivot point.</param>
        /// <param name="Longitude">Longitude of the pivot point.</param>
        /// <param name="DistanceM">Distance from the pivot point in metres.</param>
        /// <param name="BearingDeg">Compass direction from the pivot point in degrees.</param>
        /// <param name="Width">Map width in pixels.</param>
        /// <param name="Height">Map height in pixels.</param>
        /// <returns>Screen position. It can be off the screen.</returns>
        private Point PivotToScreen
            (
            double Latitude,
            double Longitude,
            double DistanceM,
            double BearingDeg,
            int Width,
            int Height
            )
        {
            if (DistanceM > 0.0)
            {
                UTM.UTMCoordinate Middle = UTM.FromLatLon(Latitude, Longitude);
                (double Sin, double Cos) = Math.SinCos(BearingDeg * Math.PI / 180.0);
                UTM.ToLatLon(
                    Middle.Zone,
                    Middle.IsNorthernHemisphere,
                    Middle.Easting + (DistanceM * Sin),
                    Middle.Northing + (DistanceM * Cos),
                    out Latitude,
                    out Longitude);
            }

            MapProjection.LatLonToScreen(
                Latitude,
                Longitude,
                CentreLatitude,
                CentreLongitude,
                FieldRenderer.EstimateMetresPerPixel(CentreLatitude, ZoomFactor),
                new MapViewport { Width = Width, Height = Height },
                out float X,
                out float Y);
            return new Point(X, Y);
        }

        /// <summary>
        /// Measures between two places.
        /// </summary>
        /// <param name="LatA">First latitude.</param>
        /// <param name="LonA">First longitude.</param>
        /// <param name="LatB">Second latitude.</param>
        /// <param name="LonB">Second longitude.</param>
        /// <returns>Metres.</returns>
        private static double MetresBetween
            (
            double LatA,
            double LonA,
            double LatB,
            double LonB
            )
        {
            UTM.UTMCoordinate A = UTM.FromLatLon(LatA, LonA);
            UTM.UTMCoordinate B = UTM.FromLatLon(LatB, LonB);
            return Math.Sqrt(((A.Easting - B.Easting) * (A.Easting - B.Easting)) + ((A.Northing - B.Northing) * (A.Northing - B.Northing)));
        }
    }
}
