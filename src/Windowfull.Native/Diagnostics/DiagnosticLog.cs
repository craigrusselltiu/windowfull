using System.IO;

namespace Windowfull.Native.Diagnostics;

internal static class DiagnosticLog
{
    private static readonly object Gate = new();
    private static readonly string LogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Windowfull",
        "logs");
    private static readonly string LogPath = Path.Combine(LogDirectory, "windowfull.log");

    internal static void Error(string operation, Exception error)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(LogDirectory);
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 1_000_000)
                {
                    File.Delete(LogPath);
                }

                File.AppendAllText(
                    LogPath,
                    $"{DateTimeOffset.UtcNow:O} {operation}: {error}\n");
            }
        }
        catch
        {
            // Diagnostics must never interfere with the native messaging protocol.
        }
    }
}
