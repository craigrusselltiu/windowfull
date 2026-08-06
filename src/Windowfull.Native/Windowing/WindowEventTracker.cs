namespace Windowfull.Native.Windowing;

internal sealed class WindowEventTracker : IDisposable
{
    private readonly nint _target;
    private readonly Action _onChanged;
    private readonly Action _onDestroyed;
    private readonly NativeMethods.WinEventDelegate _callback;
    private readonly List<nint> _hooks = [];

    internal WindowEventTracker(nint target, Action onChanged, Action onDestroyed)
    {
        _target = target;
        _onChanged = onChanged;
        _onDestroyed = onDestroyed;
        _callback = OnWindowEvent;

        AddHook(NativeMethods.EventSystemForeground, NativeMethods.EventSystemForeground);
        AddHook(NativeMethods.EventSystemMinimizeStart, NativeMethods.EventSystemMinimizeEnd);
        AddHook(NativeMethods.EventObjectDestroy, NativeMethods.EventObjectDestroy);
        AddHook(NativeMethods.EventObjectLocationChange, NativeMethods.EventObjectLocationChange);
    }

    public void Dispose()
    {
        foreach (var hook in _hooks)
        {
            NativeMethods.UnhookWinEvent(hook);
        }

        _hooks.Clear();
    }

    private void AddHook(uint eventMinimum, uint eventMaximum)
    {
        var hook = NativeMethods.SetWinEventHook(
            eventMinimum,
            eventMaximum,
            0,
            _callback,
            0,
            0,
            NativeMethods.WineventOutOfContext | NativeMethods.WineventSkipOwnProcess);
        if (hook != 0)
        {
            _hooks.Add(hook);
        }
    }

    private void OnWindowEvent(
        nint hook,
        uint eventType,
        nint handle,
        int objectId,
        int childId,
        uint eventThread,
        uint eventTime)
    {
        if (handle != _target)
        {
            return;
        }

        if (eventType == NativeMethods.EventObjectDestroy)
        {
            _onDestroyed();
        }
        else
        {
            _onChanged();
        }
    }
}
