using System.Text;

namespace Windowfull.Native.Windowing;

internal readonly record struct ChromeInsets(int Left, int Top, int Right, int Bottom);

internal static class ChromeContentLocator
{
    private const int SmCyCaption = 4;
    private const int SmCySizeFrame = 33;
    private const int SmCyPaddedBorder = 92;

    internal static ChromeInsets FindInsets(nint root, NativeMethods.Rect rootBounds)
    {
        var insets = new List<ChromeInsets>();
        NativeMethods.EnumChildWindows(root, (child, _) =>
        {
            if (!NativeMethods.IsWindowVisible(child))
            {
                return true;
            }

            var className = new StringBuilder(128);
            if (NativeMethods.GetClassName(child, className, className.Capacity) == 0
                || !string.Equals(className.ToString(), "Chrome_RenderWidgetHostHWND", StringComparison.Ordinal))
            {
                return true;
            }

            if (NativeMethods.GetWindowRect(child, out var childBounds))
            {
                var candidate = new ChromeInsets(
                    childBounds.Left - rootBounds.Left,
                    childBounds.Top - rootBounds.Top,
                    rootBounds.Right - childBounds.Right,
                    rootBounds.Bottom - childBounds.Bottom);
                if (candidate.Left is >= 0 and <= 50
                    && candidate.Top is >= 20 and <= 200
                    && candidate.Right is >= 0 and <= 50
                    && candidate.Bottom is >= 0 and <= 50
                    && childBounds.Width >= rootBounds.Width / 2)
                {
                    insets.Add(candidate);
                }
            }

            return true;
        }, 0);

        if (insets.Count > 0)
        {
            return insets.OrderBy(candidate => candidate.Top).First();
        }

        var dpi = NativeMethods.GetDpiForWindow(root);
        if (dpi == 0)
        {
            dpi = 96;
        }

        var edge = NativeMethods.GetSystemMetricsForDpi(SmCySizeFrame, dpi)
            + NativeMethods.GetSystemMetricsForDpi(SmCyPaddedBorder, dpi);
        return new ChromeInsets(
            edge,
            NativeMethods.GetSystemMetricsForDpi(SmCyCaption, dpi) + edge,
            edge,
            edge);
    }
}
