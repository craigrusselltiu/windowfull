using System.Text.Json.Serialization;

namespace Windowfull.Native.Messaging;

public sealed class HostRequest
{
    public string Type { get; init; } = string.Empty;
    public string RequestId { get; init; } = string.Empty;
    public int? BrowserWindowId { get; init; }
    public WindowBounds? ExpectedBounds { get; init; }
    public string? InitialState { get; init; }
}

public sealed record WindowBounds(int Left, int Top, int Width, int Height);

public sealed class HostResponse
{
    public required string Type { get; init; }
    public required string RequestId { get; init; }
    public required bool Ok { get; init; }
    public string? Error { get; init; }
    public string? Version { get; init; }
    public bool? ControlsVisible { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public object? Data { get; init; }

    public static HostResponse Success(HostRequest request, string? type = null) => new()
    {
        Type = type ?? $"{request.Type}Result",
        RequestId = request.RequestId,
        Ok = true
    };

    public static HostResponse Failure(HostRequest request, string error) => new()
    {
        Type = $"{request.Type}Result",
        RequestId = request.RequestId,
        Ok = false,
        Error = error
    };
}
