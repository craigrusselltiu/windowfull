using Windowfull.Native.Messaging;

namespace Windowfull.Native.Windowing;

public sealed record WindowCandidate(
    nint Handle,
    int Left,
    int Top,
    int Width,
    int Height,
    bool IsForeground);

public static class WindowCandidateMatcher
{
    public static WindowCandidate? Select(
        IEnumerable<WindowCandidate> candidates,
        IReadOnlySet<nint> excludedHandles,
        WindowBounds expectedBounds)
    {
        return candidates
            .Where(candidate => !excludedHandles.Contains(candidate.Handle))
            .Select(candidate => new
            {
                Candidate = candidate,
                Score = Distance(candidate, expectedBounds) + (candidate.IsForeground ? 0 : 500)
            })
            .OrderBy(item => item.Score)
            .Where(item => item.Score <= 900)
            .Select(item => item.Candidate)
            .FirstOrDefault();
    }

    private static int Distance(WindowCandidate candidate, WindowBounds expected) =>
        Math.Abs(candidate.Left - expected.Left)
        + Math.Abs(candidate.Top - expected.Top)
        + Math.Abs(candidate.Width - expected.Width)
        + Math.Abs(candidate.Height - expected.Height);
}
