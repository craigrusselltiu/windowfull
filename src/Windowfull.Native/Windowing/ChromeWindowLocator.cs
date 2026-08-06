using System.Diagnostics;
using System.Text;

namespace Windowfull.Native.Windowing;

internal sealed class ChromeWindowLocator
{
    internal IReadOnlyList<WindowCandidate> Capture()
    {
        var foreground = NativeMethods.GetForegroundWindow();
        var results = new List<WindowCandidate>();

        NativeMethods.EnumWindows((handle, _) =>
        {
            if (!NativeMethods.IsWindowVisible(handle) || !IsChromeWindow(handle))
            {
                return true;
            }

            if (NativeMethods.GetWindowRect(handle, out var rect) && rect.Width > 0 && rect.Height > 0)
            {
                results.Add(new WindowCandidate(
                    handle,
                    rect.Left,
                    rect.Top,
                    rect.Width,
                    rect.Height,
                    handle == foreground));
            }

            return true;
        }, 0);

        return results;
    }

    private static bool IsChromeWindow(nint handle)
    {
        var className = new StringBuilder(128);
        if (NativeMethods.GetClassName(handle, className, className.Capacity) == 0
            || !className.ToString().StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal))
        {
            return false;
        }

        NativeMethods.GetWindowThreadProcessId(handle, out var processId);
        try
        {
            using var process = Process.GetProcessById((int)processId);
            return string.Equals(process.ProcessName, "chrome", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
