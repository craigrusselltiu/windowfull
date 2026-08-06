using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Windowfull.Native.Windowing;

internal enum OverlayAction
{
    Minimize,
    ToggleMaximize,
    Close
}

internal sealed class OverlayWindow : Window
{
    private const double LogicalWidth = 120;
    private const double LogicalHeight = 36;
    private const double IdleOpacity = 0.25;
    private const double HoverOpacity = 0.85;

    private readonly nint _target;
    private readonly ChromeInsets _insets;
    private readonly Action<OverlayAction> _onAction;
    private readonly Func<bool> _isMaximized;
    private readonly Grid _root;
    private readonly Border _maximizeTarget;
    private Point _pointerDown;
    private bool _dragging;
    private bool _controlsVisible = true;
    private nint _handle;

    internal OverlayWindow(
        nint target,
        ChromeInsets insets,
        Action<OverlayAction> onAction,
        Func<bool> isMaximized)
    {
        _target = target;
        _insets = insets;
        _onAction = onAction;
        _isMaximized = isMaximized;

        Width = LogicalWidth;
        Height = LogicalHeight;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Topmost = false;

        _root = new Grid
        {
            Background = Brushes.Transparent
        };
        _root.ColumnDefinitions.Add(new ColumnDefinition());
        _root.ColumnDefinitions.Add(new ColumnDefinition());
        _root.ColumnDefinitions.Add(new ColumnDefinition());

        var minimize = CreateTarget(OverlayAction.Minimize);
        _maximizeTarget = CreateTarget(OverlayAction.ToggleMaximize);
        var close = CreateTarget(OverlayAction.Close);

        Grid.SetColumn(minimize, 0);
        Grid.SetColumn(_maximizeTarget, 1);
        Grid.SetColumn(close, 2);
        _root.Children.Add(minimize);
        _root.Children.Add(_maximizeTarget);
        _root.Children.Add(close);
        Content = _root;

        _root.PreviewMouseLeftButtonDown += OnPointerDown;
        _root.PreviewMouseMove += OnPointerMove;
        _root.PreviewMouseLeftButtonUp += OnPointerUp;
        SourceInitialized += OnSourceInitialized;
    }

    internal void Sync()
    {
        if (!_controlsVisible
            || !NativeMethods.IsWindow(_target)
            || !NativeMethods.IsWindowVisible(_target)
            || NativeMethods.IsIconic(_target))
        {
            Hide();
            return;
        }

        UpdateMaximizeGlyph();
        if (!IsVisible)
        {
            Show();
        }

        if (!NativeMethods.GetWindowRect(_target, out var bounds))
        {
            return;
        }

        var dpi = NativeMethods.GetDpiForWindow(_target);
        if (dpi == 0)
        {
            dpi = 96;
        }

        var scale = dpi / 96d;
        var width = (int)Math.Round(LogicalWidth * scale);
        var height = (int)Math.Round(LogicalHeight * scale);
        var margin = (int)Math.Round(8 * scale);
        var x = bounds.Right - _insets.Right - width - margin;
        var y = bounds.Top + _insets.Top + margin;

        NativeMethods.SetWindowPos(
            _handle,
            NativeMethods.HwndTop,
            x,
            y,
            width,
            height,
            NativeMethods.SwpNoActivate | NativeMethods.SwpShowWindow);
    }

    internal bool ToggleControls()
    {
        _controlsVisible = !_controlsVisible;
        Sync();
        return _controlsVisible;
    }

    internal void CloseOverlay()
    {
        _controlsVisible = false;
        Close();
    }

    private void OnSourceInitialized(object? sender, EventArgs args)
    {
        var helper = new WindowInteropHelper(this)
        {
            Owner = _target
        };
        _handle = helper.Handle;

        var extendedStyle = NativeMethods.GetWindowLongPtr(_handle, NativeMethods.GwlExStyle).ToInt64();
        extendedStyle |= NativeMethods.WsExNoActivate | NativeMethods.WsExToolWindow;
        NativeMethods.SetWindowLongPtr(_handle, NativeMethods.GwlExStyle, (nint)extendedStyle);
    }

    private Border CreateTarget(OverlayAction action)
    {
        var target = new Border
        {
            Background = Brushes.Transparent,
            Tag = action,
            Opacity = IdleOpacity,
            Child = CreateGlyph(action, false)
        };

        target.MouseEnter += (_, _) => AnimateOpacity(target, HoverOpacity);
        target.MouseLeave += (_, _) => AnimateOpacity(target, IdleOpacity);
        return target;
    }

    private static FrameworkElement CreateGlyph(OverlayAction action, bool restored)
    {
        var canvas = new Canvas
        {
            Width = 20,
            Height = 20,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 3,
                ShadowDepth = 0,
                Opacity = 0.9
            }
        };

        var stroke = Brushes.White;
        switch (action)
        {
            case OverlayAction.Minimize:
                canvas.Children.Add(Line(5, 14, 15, 14, stroke));
                break;
            case OverlayAction.ToggleMaximize when restored:
                canvas.Children.Add(Rectangle(5, 7, 9, 9, stroke));
                canvas.Children.Add(Rectangle(8, 4, 9, 9, stroke));
                break;
            case OverlayAction.ToggleMaximize:
                canvas.Children.Add(Rectangle(5, 5, 11, 11, stroke));
                break;
            case OverlayAction.Close:
                canvas.Children.Add(Line(5, 5, 15, 15, stroke));
                canvas.Children.Add(Line(15, 5, 5, 15, stroke));
                break;
        }

        return canvas;
    }

    private static Line Line(double x1, double y1, double x2, double y2, Brush stroke) => new()
    {
        X1 = x1,
        Y1 = y1,
        X2 = x2,
        Y2 = y2,
        Stroke = stroke,
        StrokeThickness = 1.6,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round
    };

    private static System.Windows.Shapes.Rectangle Rectangle(
        double left,
        double top,
        double width,
        double height,
        Brush stroke)
    {
        var rectangle = new System.Windows.Shapes.Rectangle
        {
            Width = width,
            Height = height,
            Stroke = stroke,
            StrokeThickness = 1.4
        };
        Canvas.SetLeft(rectangle, left);
        Canvas.SetTop(rectangle, top);
        return rectangle;
    }

    private static void AnimateOpacity(UIElement element, double opacity)
    {
        element.BeginAnimation(
            OpacityProperty,
            new DoubleAnimation(opacity, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = new QuadraticEase()
            });
    }

    private void UpdateMaximizeGlyph()
    {
        _maximizeTarget.Child = CreateGlyph(OverlayAction.ToggleMaximize, _isMaximized());
    }

    private void OnPointerDown(object sender, MouseButtonEventArgs args)
    {
        _pointerDown = args.GetPosition(this);
        _dragging = false;
        Mouse.Capture(_root);
    }

    private void OnPointerMove(object sender, MouseEventArgs args)
    {
        if (args.LeftButton != MouseButtonState.Pressed || _dragging)
        {
            return;
        }

        var current = args.GetPosition(this);
        if (Math.Abs(current.X - _pointerDown.X) < 4 && Math.Abs(current.Y - _pointerDown.Y) < 4)
        {
            return;
        }

        _dragging = true;
        Mouse.Capture(null);
        NativeMethods.ReleaseCapture();
        NativeMethods.SendMessage(_target, NativeMethods.WmNcLButtonDown, NativeMethods.HtCaption, 0);
    }

    private void OnPointerUp(object sender, MouseButtonEventArgs args)
    {
        Mouse.Capture(null);
        if (_dragging)
        {
            args.Handled = true;
            return;
        }

        var element = args.OriginalSource as DependencyObject;
        while (element is not null && element != _root)
        {
            if (element is Border { Tag: OverlayAction action })
            {
                _onAction(action);
                args.Handled = true;
                return;
            }

            element = VisualTreeHelper.GetParent(element);
        }
    }
}
