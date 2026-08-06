using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Windowfull.Native.Windowing;

internal sealed class ResizeFrameWindow : Window
{
    private const double LogicalEdge = 7;
    private const double LogicalCorner = 18;

    private readonly nint _target;
    private readonly ChromeInsets _insets;
    private readonly Grid _root;
    private nint _handle;

    internal ResizeFrameWindow(nint target, ChromeInsets insets)
    {
        _target = target;
        _insets = insets;

        Width = 1;
        Height = 1;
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
        Content = _root;
        _root.PreviewMouseMove += OnPointerMove;
        _root.PreviewMouseLeftButtonDown += OnPointerDown;
        SourceInitialized += OnSourceInitialized;
    }

    internal void Sync(bool enabled)
    {
        if (!enabled
            || !NativeMethods.IsWindow(_target)
            || !NativeMethods.IsWindowVisible(_target)
            || NativeMethods.IsIconic(_target))
        {
            Hide();
            return;
        }

        if (!IsVisible)
        {
            Show();
        }

        if (!NativeMethods.GetWindowRect(_target, out var bounds))
        {
            return;
        }

        var x = bounds.Left + _insets.Left;
        var y = bounds.Top + _insets.Top;
        var width = bounds.Width - _insets.Left - _insets.Right;
        var height = bounds.Height - _insets.Top - _insets.Bottom;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        NativeMethods.SetWindowPos(
            _handle,
            NativeMethods.HwndTop,
            x,
            y,
            width,
            height,
            NativeMethods.SwpNoActivate | NativeMethods.SwpShowWindow);

        var dpi = NativeMethods.GetDpiForWindow(_target);
        if (dpi == 0)
        {
            dpi = 96;
        }

        ApplyResizeRing(width, height, Math.Max(1, (int)Math.Round(LogicalEdge * dpi / 96d)));
    }

    internal void CloseFrame() => Close();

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

    private void ApplyResizeRing(int width, int height, int edge)
    {
        var outer = NativeMethods.CreateRectRgn(0, 0, width, height);
        var inner = NativeMethods.CreateRectRgn(edge, edge, width - edge, height - edge);
        if (outer == 0 || inner == 0)
        {
            if (outer != 0)
            {
                NativeMethods.DeleteObject(outer);
            }

            if (inner != 0)
            {
                NativeMethods.DeleteObject(inner);
            }

            throw new Win32Exception(Marshal.GetLastPInvokeError(), "The resize ring could not be created.");
        }

        try
        {
            if (NativeMethods.CombineRgn(outer, outer, inner, NativeMethods.RgnDiff) == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "The resize ring could not be shaped.");
            }

            if (NativeMethods.SetWindowRgn(_handle, outer, true) == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "The resize ring could not be applied.");
            }

            outer = 0;
        }
        finally
        {
            if (outer != 0)
            {
                NativeMethods.DeleteObject(outer);
            }

            NativeMethods.DeleteObject(inner);
        }
    }

    private void OnPointerMove(object sender, MouseEventArgs args)
    {
        Cursor = CursorFor(HitTest(args.GetPosition(this)));
    }

    private void OnPointerDown(object sender, MouseButtonEventArgs args)
    {
        var hit = HitTest(args.GetPosition(this));
        if (hit == 0)
        {
            return;
        }

        NativeMethods.ReleaseCapture();
        NativeMethods.SendMessage(_target, NativeMethods.WmNcLButtonDown, hit, 0);
        args.Handled = true;
    }

    private int HitTest(Point point)
    {
        var left = point.X <= LogicalCorner;
        var right = point.X >= ActualWidth - LogicalCorner;
        var top = point.Y <= LogicalCorner;
        var bottom = point.Y >= ActualHeight - LogicalCorner;

        if (top && left) return NativeMethods.HtTopLeft;
        if (top && right) return NativeMethods.HtTopRight;
        if (bottom && left) return NativeMethods.HtBottomLeft;
        if (bottom && right) return NativeMethods.HtBottomRight;
        if (point.X <= LogicalEdge) return NativeMethods.HtLeft;
        if (point.X >= ActualWidth - LogicalEdge) return NativeMethods.HtRight;
        if (point.Y <= LogicalEdge) return NativeMethods.HtTop;
        if (point.Y >= ActualHeight - LogicalEdge) return NativeMethods.HtBottom;
        return 0;
    }

    private static Cursor CursorFor(int hit) => hit switch
    {
        NativeMethods.HtLeft or NativeMethods.HtRight => Cursors.SizeWE,
        NativeMethods.HtTop or NativeMethods.HtBottom => Cursors.SizeNS,
        NativeMethods.HtTopLeft or NativeMethods.HtBottomRight => Cursors.SizeNWSE,
        NativeMethods.HtTopRight or NativeMethods.HtBottomLeft => Cursors.SizeNESW,
        _ => Cursors.Arrow
    };
}
