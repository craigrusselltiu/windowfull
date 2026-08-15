using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Windowfull.Native.Messaging;
using Windowfull.Native.Windowing;

var tests = new (string Name, Func<Task> Run)[]
{
    ("native transport round-trips a request", TransportRoundTrip),
    ("native transport rejects oversized messages", TransportRejectsOversizedMessage),
    ("browser classifier accepts Chrome and Brave", BrowserClassifierAcceptsSupportedBrowsers),
    ("browser classifier rejects unsupported Chromium browsers", BrowserClassifierRejectsUnsupportedBrowsers),
    ("window matcher excludes the prepared snapshot", MatcherExcludesSnapshot),
    ("window matcher prefers the foreground candidate", MatcherPrefersForeground),
    ("window matcher rejects implausible bounds", MatcherRejectsDistantWindow)
};

var failures = 0;
foreach (var test in tests)
{
    try
    {
        await test.Run();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception error)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {test.Name}: {error.Message}");
    }
}

Console.WriteLine($"{tests.Length - failures}/{tests.Length} tests passed");
return failures == 0 ? 0 : 1;

static async Task TransportRoundTrip()
{
    var requestJson = JsonSerializer.SerializeToUtf8Bytes(new
    {
        type = "prepare",
        requestId = "request-1",
        expectedBounds = new { left = 10, top = 20, width = 900, height = 600 }
    });
    var inputBytes = new byte[sizeof(int) + requestJson.Length];
    BinaryPrimitives.WriteInt32LittleEndian(inputBytes, requestJson.Length);
    requestJson.CopyTo(inputBytes.AsSpan(sizeof(int)));

    await using var input = new MemoryStream(inputBytes);
    await using var output = new MemoryStream();
    var transport = new NativeMessageTransport(input, output);
    var request = await transport.ReadAsync();

    Equal("prepare", request?.Type);
    Equal("request-1", request?.RequestId);
    Equal(900, request?.ExpectedBounds?.Width);

    await transport.WriteAsync(HostResponse.Success(request!));
    output.Position = sizeof(int);
    using var response = await JsonDocument.ParseAsync(output);
    True(response.RootElement.GetProperty("ok").GetBoolean(), "Response should be successful.");
}

static async Task TransportRejectsOversizedMessage()
{
    var bytes = new byte[sizeof(int)];
    BinaryPrimitives.WriteInt32LittleEndian(bytes, NativeMessageTransport.MaximumMessageBytes + 1);
    await using var input = new MemoryStream(bytes);
    await using var output = new MemoryStream();
    var transport = new NativeMessageTransport(input, output);

    await ThrowsAsync<InvalidDataException>(() => transport.ReadAsync());
}

static Task BrowserClassifierAcceptsSupportedBrowsers()
{
    True(BrowserProcessClassifier.IsSupported("chrome"), "Chrome should be supported.");
    True(BrowserProcessClassifier.IsSupported("CHROME"), "Chrome matching should ignore casing.");
    True(BrowserProcessClassifier.IsSupported("brave"), "Brave should be supported.");
    True(BrowserProcessClassifier.IsSupported("BRAVE"), "Brave matching should ignore casing.");
    return Task.CompletedTask;
}

static Task BrowserClassifierRejectsUnsupportedBrowsers()
{
    True(!BrowserProcessClassifier.IsSupported("msedge"), "Edge should remain unsupported.");
    True(!BrowserProcessClassifier.IsSupported("vivaldi"), "Vivaldi should remain unsupported.");
    True(!BrowserProcessClassifier.IsSupported("chromium"), "Generic Chromium should remain unsupported.");
    True(!BrowserProcessClassifier.IsSupported("not-a-browser"), "Arbitrary processes must be rejected.");
    return Task.CompletedTask;
}

static Task MatcherExcludesSnapshot()
{
    var candidates = new[]
    {
        new WindowCandidate(1, 10, 10, 900, 600, true),
        new WindowCandidate(2, 12, 12, 900, 600, false)
    };
    var result = WindowCandidateMatcher.Select(
        candidates,
        new HashSet<nint> { 1 },
        new WindowBounds(10, 10, 900, 600));

    Equal((nint)2, result?.Handle);
    return Task.CompletedTask;
}

static Task MatcherPrefersForeground()
{
    var candidates = new[]
    {
        new WindowCandidate(1, 10, 10, 900, 600, false),
        new WindowCandidate(2, 30, 30, 900, 600, true)
    };
    var result = WindowCandidateMatcher.Select(
        candidates,
        new HashSet<nint>(),
        new WindowBounds(10, 10, 900, 600));

    Equal((nint)2, result?.Handle);
    return Task.CompletedTask;
}

static Task MatcherRejectsDistantWindow()
{
    var result = WindowCandidateMatcher.Select(
        [new WindowCandidate(1, 3000, 3000, 400, 300, false)],
        new HashSet<nint>(),
        new WindowBounds(10, 10, 900, 600));

    True(result is null, "A distant existing window must not be attached.");
    return Task.CompletedTask;
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"Expected '{expected}', received '{actual}'.");
    }
}

static void True(bool value, string message)
{
    if (!value)
    {
        throw new InvalidOperationException(message);
    }
}

static async Task ThrowsAsync<TException>(Func<Task> action) where TException : Exception
{
    try
    {
        await action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}
