using System.Buffers.Binary;
using System.IO;
using System.Text.Json;

namespace Windowfull.Native.Messaging;

public sealed class NativeMessageTransport(Stream input, Stream output)
{
    public const int MaximumMessageBytes = 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<HostRequest?> ReadAsync(CancellationToken cancellationToken = default)
    {
        var lengthBuffer = new byte[sizeof(int)];
        var firstRead = await input.ReadAsync(lengthBuffer.AsMemory(), cancellationToken);
        if (firstRead == 0)
        {
            return null;
        }

        await ReadRemainderAsync(input, lengthBuffer.AsMemory(firstRead), cancellationToken);
        var length = BinaryPrimitives.ReadInt32LittleEndian(lengthBuffer);
        if (length <= 0 || length > MaximumMessageBytes)
        {
            throw new InvalidDataException($"Native message length {length} is outside the allowed range.");
        }

        var payload = new byte[length];
        await ReadRemainderAsync(input, payload, cancellationToken);
        return JsonSerializer.Deserialize<HostRequest>(payload, JsonOptions)
            ?? throw new InvalidDataException("The native message did not contain a JSON object.");
    }

    public async Task WriteAsync(HostResponse response, CancellationToken cancellationToken = default)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(response, JsonOptions);
        var lengthBuffer = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(lengthBuffer, payload.Length);

        await output.WriteAsync(lengthBuffer, cancellationToken);
        await output.WriteAsync(payload, cancellationToken);
        await output.FlushAsync(cancellationToken);
    }

    private static async Task ReadRemainderAsync(
        Stream stream,
        Memory<byte> destination,
        CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < destination.Length)
        {
            var read = await stream.ReadAsync(destination[offset..], cancellationToken);
            if (read == 0)
            {
                throw new EndOfStreamException("The native message ended before its declared length.");
            }

            offset += read;
        }
    }
}
