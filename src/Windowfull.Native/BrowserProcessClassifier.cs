namespace Windowfull.Native.Windowing;

internal static class BrowserProcessClassifier
{
    internal static bool IsSupported(string processName) =>
        string.Equals(processName, "chrome", StringComparison.OrdinalIgnoreCase)
        || string.Equals(processName, "brave", StringComparison.OrdinalIgnoreCase);
}
