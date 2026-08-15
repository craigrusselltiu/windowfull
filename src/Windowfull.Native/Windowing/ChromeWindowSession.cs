using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Windowfull.Native.Windowing;

internal sealed class ChromeWindowSession : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly long _originalStyle;
    private readonly NativeMethods.Rect _originalBounds;
    private readonly ChromeInsets _insets;
    private ResizeFrameWindow? _resizeFrame;
    private OverlayWindow? _overlay;
    private WindowEventTracker? _events;
    private NativeMethods.Rect? _restoreBounds;
    private bool _disposed;
    private bool _isMaximized;

    internal ChromeWindowSession(
        Dispatcher dispatcher,
        nint handle,
        int browserWindowId,
        string? initialState)
    {
        _dispatcher = dispatcher;
        Handle = handle;
        BrowserWindowId = browserWindowId;
        _originalStyle = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GwlStyle).ToInt64();
        if (_originalStyle == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "The browser window style could not be read.");
        }

        if (!NativeMethods.GetWindowRect(handle, out _originalBounds))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "The browser's initial window bounds could not be read.");
        }

        _insets = ChromeContentLocator.FindInsets(handle, _originalBounds);

        try
        {
            ApplyFramelessStyle();

            _resizeFrame = new ResizeFrameWindow(handle, _insets);
            _resizeFrame.Show();
            _resizeFrame.Sync(enabled: true);

            _overlay = new OverlayWindow(handle, _insets, HandleAction, () => _isMaximized);
            _overlay.Show();
            _overlay.Sync();

            _events = new WindowEventTracker(
                handle,
                () => _dispatcher.BeginInvoke(SyncOverlay),
                () => _dispatcher.BeginInvoke(() => TargetClosed?.Invoke(this, EventArgs.Empty)));

            if (string.Equals(initialState, "maximized", StringComparison.OrdinalIgnoreCase))
            {
                ToggleMaximizedState();
            }
        }
        catch
        {
            _events?.Dispose();
            _overlay?.CloseOverlay();
            _resizeFrame?.CloseFrame();
            RestoreNativeWindow();
            throw;
        }
    }

    internal event EventHandler? TargetClosed;

    internal nint Handle { get; }
    internal int BrowserWindowId { get; }

    internal bool ToggleControls()
    {
        ThrowIfDisposed();
        return _overlay!.ToggleControls();
    }

    internal void ToggleMaximize()
    {
        ThrowIfDisposed();
        ToggleMaximizedState();
        _overlay!.Sync();
    }

    internal void Focus()
    {
        ThrowIfDisposed();
        if (NativeMethods.IsIconic(Handle))
        {
            NativeMethods.ShowWindow(Handle, NativeMethods.SwRestore);
        }

        NativeMethods.SetForegroundWindow(Handle);
        _overlay!.Sync();
    }

    internal void Dispose(bool restoreStyle)
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _events?.Dispose();
        _overlay?.CloseOverlay();
        _resizeFrame?.CloseFrame();

        if (restoreStyle && NativeMethods.IsWindow(Handle))
        {
            RestoreNativeWindow();
        }
    }

    public void Dispose() => Dispose(true);

    private void ApplyFramelessStyle()
    {
        var framelessStyle = _originalStyle & ~NativeMethods.WsCaption;
        Marshal.SetLastPInvokeError(0);
        var previous = NativeMethods.SetWindowLongPtr(Handle, NativeMethods.GwlStyle, (nint)framelessStyle);
        var error = Marshal.GetLastPInvokeError();
        if (previous == 0 && error != 0)
        {
            throw new Win32Exception(error, "The browser caption could not be removed. Ensure the browser is not running as administrator.");
        }

        if (!NativeMethods.SetWindowPos(
                Handle,
                0,
                _originalBounds.Left - _insets.Left,
                _originalBounds.Top - _insets.Top,
                _originalBounds.Width + _insets.Left + _insets.Right,
                _originalBounds.Height + _insets.Top + _insets.Bottom,
                NativeMethods.SwpNoZOrder
                | NativeMethods.SwpNoActivate
                | NativeMethods.SwpFrameChanged))
        {
            NativeMethods.SetWindowLongPtr(Handle, NativeMethods.GwlStyle, (nint)_originalStyle);
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows did not apply the frameless style.");
        }

        UpdateCropRegion();
    }

    private void HandleAction(OverlayAction action)
    {
        if (_disposed || !NativeMethods.IsWindow(Handle))
        {
            return;
        }

        switch (action)
        {
            case OverlayAction.Minimize:
                NativeMethods.ShowWindow(Handle, NativeMethods.SwMinimize);
                break;
            case OverlayAction.ToggleMaximize:
                ToggleMaximizedState();
                break;
            case OverlayAction.Close:
                NativeMethods.PostMessage(Handle, NativeMethods.WmClose, 0, 0);
                break;
        }

        _overlay!.Sync();
    }

    private void SyncOverlay()
    {
        if (!_disposed)
        {
            UpdateCropRegion();
            _resizeFrame!.Sync(enabled: !_isMaximized);
            _overlay!.Sync();
        }
    }

    private void UpdateCropRegion()
    {
        if (!NativeMethods.GetWindowRect(Handle, out var bounds))
        {
            return;
        }

        var region = NativeMethods.CreateRectRgn(
            _insets.Left,
            _insets.Top,
            bounds.Width - _insets.Right,
            bounds.Height - _insets.Bottom);
        if (region == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "The frameless crop region could not be created.");
        }

        if (NativeMethods.SetWindowRgn(Handle, region, true) == 0)
        {
            NativeMethods.DeleteObject(region);
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "The frameless crop region could not be applied.");
        }
    }

    private void ToggleMaximizedState()
    {
        if (_isMaximized)
        {
            if (_restoreBounds is { } restore)
            {
                SetRootBounds(restore);
            }

            _restoreBounds = null;
            _isMaximized = false;
            _resizeFrame!.Sync(enabled: true);
            return;
        }

        if (!NativeMethods.GetWindowRect(Handle, out var current))
        {
            return;
        }

        var monitor = NativeMethods.MonitorFromWindow(Handle, NativeMethods.MonitorDefaultToNearest);
        var monitorInfo = new NativeMethods.MonitorInfo
        {
            Size = Marshal.SizeOf<NativeMethods.MonitorInfo>()
        };
        if (monitor == 0 || !NativeMethods.GetMonitorInfo(monitor, ref monitorInfo))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "The monitor work area could not be read.");
        }

        _restoreBounds = current;
        SetRootBounds(new NativeMethods.Rect(
            monitorInfo.Work.Left - _insets.Left,
            monitorInfo.Work.Top - _insets.Top,
            monitorInfo.Work.Right + _insets.Right,
            monitorInfo.Work.Bottom + _insets.Bottom));
        _isMaximized = true;
        _resizeFrame!.Sync(enabled: false);
    }

    private void SetRootBounds(NativeMethods.Rect bounds)
    {
        if (!NativeMethods.SetWindowPos(
                Handle,
                0,
                bounds.Left,
                bounds.Top,
                bounds.Width,
                bounds.Height,
                NativeMethods.SwpNoZOrder | NativeMethods.SwpNoActivate))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "The Windowfull bounds could not be updated.");
        }

        UpdateCropRegion();
    }

    private void RestoreNativeWindow()
    {
        if (!NativeMethods.IsWindow(Handle))
        {
            return;
        }

        NativeMethods.SetWindowRgn(Handle, 0, true);
        NativeMethods.SetWindowLongPtr(Handle, NativeMethods.GwlStyle, (nint)_originalStyle);
        NativeMethods.SetWindowPos(
            Handle,
            0,
            _originalBounds.Left,
            _originalBounds.Top,
            _originalBounds.Width,
            _originalBounds.Height,
            NativeMethods.SwpNoZOrder
            | NativeMethods.SwpNoActivate
            | NativeMethods.SwpFrameChanged);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
