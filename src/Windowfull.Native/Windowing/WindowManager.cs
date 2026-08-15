using System.Reflection;
using System.Windows.Threading;
using Windowfull.Native.Diagnostics;
using Windowfull.Native.Messaging;

namespace Windowfull.Native.Windowing;

internal sealed class WindowManager(Dispatcher dispatcher) : IDisposable
{
    private readonly ChromeWindowLocator _locator = new();
    private readonly Dictionary<string, HashSet<nint>> _snapshots = [];
    private ChromeWindowSession? _session;

    internal async Task<HostResponse> HandleAsync(HostRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RequestId))
        {
            return HostResponse.Failure(request, "Every native message requires a requestId.");
        }

        try
        {
            return request.Type switch
            {
                "ping" => Ping(request),
                "prepare" => Prepare(request),
                "cancel" => Cancel(request),
                "attach" => await AttachAsync(request),
                "detach" => Detach(request),
                "toggleControls" => ToggleControls(request),
                "toggleMaximize" => ToggleMaximize(request),
                "focus" => Focus(request),
                _ => HostResponse.Failure(request, $"Unknown native request type '{request.Type}'.")
            };
        }
        catch (Exception error)
        {
            DiagnosticLog.Error(request.Type, error);
            return HostResponse.Failure(request, error.Message);
        }
    }

    public void Dispose()
    {
        _session?.Dispose();
        _session = null;
        _snapshots.Clear();
    }

    private static HostResponse Ping(HostRequest request)
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.1.1";
        return new HostResponse
        {
            Type = "pingResult",
            RequestId = request.RequestId,
            Ok = true,
            Version = version
        };
    }

    private HostResponse Prepare(HostRequest request)
    {
        if (_session is not null)
        {
            return HostResponse.Failure(request, "Only one Windowfull window can be active at a time.");
        }

        _snapshots[request.RequestId] = _locator.Capture().Select(candidate => candidate.Handle).ToHashSet();
        return HostResponse.Success(request, "ready");
    }

    private HostResponse Cancel(HostRequest request)
    {
        _snapshots.Remove(request.RequestId);
        return HostResponse.Success(request);
    }

    private async Task<HostResponse> AttachAsync(HostRequest request)
    {
        if (_session is not null)
        {
            return HostResponse.Failure(request, "Only one Windowfull window can be active at a time.");
        }

        if (request.BrowserWindowId is null || request.ExpectedBounds is null)
        {
            return HostResponse.Failure(request, "Attach requires browserWindowId and expectedBounds.");
        }

        if (!_snapshots.Remove(request.RequestId, out var snapshot))
        {
            return HostResponse.Failure(request, "Attach did not match a prepared Windowfull operation.");
        }

        WindowCandidate? candidate = null;
        for (var attempt = 0; attempt < 30 && candidate is null; attempt++)
        {
            candidate = WindowCandidateMatcher.Select(_locator.Capture(), snapshot, request.ExpectedBounds);
            if (candidate is null)
            {
                await Task.Delay(50);
            }
        }

        if (candidate is null)
        {
            return HostResponse.Failure(request, "The new browser popup could not be matched to a native window.");
        }

        _session = new ChromeWindowSession(
            dispatcher,
            candidate.Handle,
            request.BrowserWindowId.Value,
            request.InitialState);
        _session.TargetClosed += OnTargetClosed;
        return HostResponse.Success(request, "attached");
    }

    private HostResponse Detach(HostRequest request)
    {
        if (_session is null)
        {
            return HostResponse.Success(request, "detached");
        }

        EnsureSessionMatches(request);
        _session.TargetClosed -= OnTargetClosed;
        _session.Dispose();
        _session = null;
        return HostResponse.Success(request, "detached");
    }

    private HostResponse ToggleControls(HostRequest request)
    {
        EnsureSessionMatches(request);
        var visible = _session!.ToggleControls();
        return new HostResponse
        {
            Type = "toggleControlsResult",
            RequestId = request.RequestId,
            Ok = true,
            ControlsVisible = visible
        };
    }

    private HostResponse Focus(HostRequest request)
    {
        EnsureSessionMatches(request);
        _session!.Focus();
        return HostResponse.Success(request, "focused");
    }

    private HostResponse ToggleMaximize(HostRequest request)
    {
        EnsureSessionMatches(request);
        _session!.ToggleMaximize();
        return HostResponse.Success(request, "maximized state toggled");
    }

    private void EnsureSessionMatches(HostRequest request)
    {
        if (_session is null)
        {
            throw new InvalidOperationException("There is no active Windowfull window.");
        }

        if (request.BrowserWindowId is not null && request.BrowserWindowId != _session.BrowserWindowId)
        {
            throw new InvalidOperationException("The request targeted a different browser window.");
        }
    }

    private void OnTargetClosed(object? sender, EventArgs args)
    {
        if (_session is null)
        {
            return;
        }

        _session.TargetClosed -= OnTargetClosed;
        _session.Dispose(restoreStyle: false);
        _session = null;
    }
}
