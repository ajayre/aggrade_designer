using Avalonia;
using Avalonia.Input;
using Avalonia.Media;

using AgGradeDesigner.Core.Design;
using AgGradeDesigner.Core.Slices;

namespace AgGradeDesigner.Controls
{
    /// <summary>
    /// Drawing an arrow on the map to choose a slope direction, in 2D and 3D.
    /// </summary>
    public partial class FieldViewerControl
    {
        private static readonly IPen DirectionArrowPen = new Pen(RidgeBrush, 3.5);

        private bool _IsDirectionPress;

        /// <summary>Arrow shared with the Design panel. Null until the main window sets it.</summary>
        public SlopeDirectionSession? DirectionArrow { get; set; }

        /// <summary>
        /// Takes a press while an arrow is being drawn. The first one is its tail.
        /// </summary>
        /// <param name="Position">Pointer position.</param>
        /// <returns>True when the press must not move the map.</returns>
        private bool TryBeginDirectionPress
            (
            Point Position
            )
        {
            _IsDirectionPress = DirectionArrow is { IsDrawing: true } && Project != null && Project.HasSurvey;
            if (!_IsDirectionPress)
                return false;

            _SlicePressPoint = Position;
            if (DirectionArrow!.Tail == null && TryPickSliceGround(Position, out double Latitude, out double Longitude))
                DirectionArrow.PickPoint(Latitude, Longitude);
            return true;
        }

        /// <summary>
        /// Points the arrow at the pointer.
        /// </summary>
        /// <param name="Position">Pointer position.</param>
        /// <param name="IsMine">True when the move belongs to the arrow, so the map stays where it is.</param>
        /// <returns>True while an arrow is being drawn.</returns>
        private bool TryMoveDirectionArrow
            (
            Point Position,
            out bool IsMine
            )
        {
            IsMine = _IsDirectionPress;
            if (DirectionArrow is not { IsDrawing: true })
                return false;

            if (!_IsDragging && !_IsRightDragging)
            {
                SetSliceCursor(StandardCursorType.Cross);
                if (TryPickSliceGround(Position, out double Latitude, out double Longitude))
                    DirectionArrow.HoverPoint(Latitude, Longitude);
            }

            return true;
        }

        /// <summary>
        /// Picks the tip of the arrow when the button comes up at the end of a drag, or at a second click.
        /// </summary>
        /// <param name="Position">Pointer position.</param>
        /// <returns>True when the release belongs to the arrow.</returns>
        private bool TryCompleteDirectionPress
            (
            Point Position
            )
        {
            if (!_IsDirectionPress)
                return false;

            _IsDirectionPress = false;
            // The release of the press that picked the tail only counts when the arrow was drawn in one stroke.
            if (DirectionArrow is { IsDrawing: true, Tail: (double TailLatitude, double TailLongitude) } &&
                TryPickSliceGround(Position, out double Latitude, out double Longitude) &&
                (Distance(Position, _SlicePressPoint) > FEATURE_CLICK_DRAG_THRESHOLD_PX || !IsSliceFirstPointAt(TailLatitude, TailLongitude)))
                DirectionArrow.PickPoint(Latitude, Longitude);

            if (DirectionArrow is not { IsDrawing: true })
                SetSliceCursor(null);
            return true;
        }

        /// <summary>
        /// Draws the arrow while the user is drawing it.
        /// </summary>
        /// <param name="Context">Drawing context.</param>
        private void DrawDirectionArrow
            (
            DrawingContext Context
            )
        {
            if (DirectionArrow is not { IsDrawing: true, Tail: (double Latitude, double Longitude) })
                return;

            if (DirectionArrow.Arrow is SliceEnds Arrow)
                DrawArrow(Context, Arrow, RidgeBrush, DirectionArrowPen, null, StopsAtEdge: false);
            if (TryProjectSlicePlace(Latitude, Longitude, out Point Tail))
                Context.DrawEllipse(RidgeBrush, FeatureOutlinePen, Tail, SLICE_POINT_RADIUS_PX, SLICE_POINT_RADIUS_PX);
        }
    }
}
