using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;

namespace MangaReader.UI.Common;

/// <summary>
/// Permite arrastrar horizontalmente un ScrollViewer con el botón izquierdo del ratón (grab & drag)
/// y deslizar con la rueda del ratón, manteniendo los clics normales en botones y tarjetas.
/// </summary>
public static class MouseDragScrollHelper
{
    public static readonly DependencyProperty EnableMouseDragProperty =
        DependencyProperty.RegisterAttached(
            "EnableMouseDrag",
            typeof(bool),
            typeof(MouseDragScrollHelper),
            new PropertyMetadata(false, OnEnableMouseDragChanged));

    public static bool GetEnableMouseDrag(DependencyObject obj) => (bool)obj.GetValue(EnableMouseDragProperty);
    public static void SetEnableMouseDrag(DependencyObject obj, bool value) => obj.SetValue(EnableMouseDragProperty, value);

    private static void OnEnableMouseDragChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ScrollViewer sv && e.NewValue is bool enabled && enabled)
        {
            Attach(sv);
        }
    }

    public static void Attach(ScrollViewer sv)
    {
        var handler = new DragState(sv);
        sv.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(handler.OnPointerPressed), true);
        sv.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(handler.OnPointerMoved), true);
        sv.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(handler.OnPointerReleased), true);
        sv.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(handler.OnPointerCanceled), true);
        sv.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(handler.OnPointerCaptureLost), true);
        sv.AddHandler(UIElement.PointerWheelChangedEvent, new PointerEventHandler(handler.OnPointerWheelChanged), true);
    }

    private class DragState
    {
        private readonly ScrollViewer _sv;
        private bool _isPressed;
        private bool _hasDragged;
        private Point _startPoint;
        private double _startOffset;
        private const double DragThreshold = 6.0;

        public DragState(ScrollViewer sv)
        {
            _sv = sv;
        }

        public void OnPointerPressed(object sender, PointerRoutedEventArgs e)
        {
            var pt = e.GetCurrentPoint(_sv);
            if (!pt.Properties.IsLeftButtonPressed) return;
            if (e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Touch) return;

            _isPressed = true;
            _hasDragged = false;
            _startPoint = pt.Position;
            _startOffset = _sv.HorizontalOffset;
        }

        public void OnPointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (!_isPressed) return;

            var pt = e.GetCurrentPoint(_sv);
            double deltaX = pt.Position.X - _startPoint.X;
            double deltaY = pt.Position.Y - _startPoint.Y;

            if (!_hasDragged)
            {
                if (Math.Abs(deltaX) > DragThreshold && Math.Abs(deltaX) > Math.Abs(deltaY))
                {
                    _hasDragged = true;
                    _sv.CapturePointer(e.Pointer);
                }
            }

            if (_hasDragged)
            {
                double target = _startOffset - deltaX;
                double max = _sv.ScrollableWidth;
                double clamped = Math.Clamp(target, 0, max);
                _sv.ChangeView(clamped, null, null, disableAnimation: true);
                e.Handled = true;
            }
        }

        public void OnPointerReleased(object sender, PointerRoutedEventArgs e) => Finish(e);
        public void OnPointerCanceled(object sender, PointerRoutedEventArgs e) => Finish(e);

        public void OnPointerCaptureLost(object sender, PointerRoutedEventArgs e)
        {
            _isPressed = false;
            _hasDragged = false;
        }

        public void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
        {
            // Solo desplazar horizontalmente con la rueda si se mantiene Shift presionado,
            // para no secuestrar el scroll vertical normal de la página al pasar el cursor por encima.
            if (!e.KeyModifiers.HasFlag(Windows.System.VirtualKeyModifiers.Shift)) return;

            var pt = e.GetCurrentPoint(_sv);
            int mouseDelta = pt.Properties.MouseWheelDelta;
            if (mouseDelta != 0 && _sv.ScrollableWidth > 0)
            {
                double target = _sv.HorizontalOffset - mouseDelta;
                double clamped = Math.Clamp(target, 0, _sv.ScrollableWidth);
                _sv.ChangeView(clamped, null, null, disableAnimation: false);
                e.Handled = true;
            }
        }

        private void Finish(PointerRoutedEventArgs e)
        {
            if (_isPressed)
            {
                if (_hasDragged)
                {
                    try { _sv.ReleasePointerCapture(e.Pointer); } catch { }
                    e.Handled = true;
                }
                _isPressed = false;
                _hasDragged = false;
            }
        }
    }
}
