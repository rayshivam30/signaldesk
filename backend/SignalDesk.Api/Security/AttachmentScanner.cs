using System.Buffers.Binary;
using System.Net.Sockets;

namespace SignalDesk.Api.Security;

internal static class AttachmentScanner
{
    // ClamAV INSTREAM over a private connection. Only an explicit clean verdict permits storage.
    internal static async Task<bool> IsCleanAsync(byte[] bytes, string host, int port, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var token = timeout.Token;
        using var client = new TcpClient();
        await client.ConnectAsync(host, port, token);
        await using var stream = client.GetStream();
        await stream.WriteAsync("zINSTREAM\0"u8.ToArray(), token);
        var size = new byte[4];
        for (var offset = 0; offset < bytes.Length; offset += 65536)
        {
            var chunk = bytes.AsMemory(offset, Math.Min(65536, bytes.Length - offset));
            BinaryPrimitives.WriteInt32BigEndian(size, chunk.Length);
            await stream.WriteAsync(size, token);
            await stream.WriteAsync(chunk, token);
        }
        await stream.WriteAsync(new byte[4], token);
        var reply = new byte[1024];
        for (var i = 0; i < reply.Length; i++)
        {
            await stream.ReadExactlyAsync(reply.AsMemory(i, 1), token);
            if (reply[i] == 0)
            {
                var verdict = System.Text.Encoding.ASCII.GetString(reply, 0, i);
                if (verdict == "stream: OK") return true;
                if (verdict.EndsWith(" FOUND", StringComparison.Ordinal)) return false;
                break;
            }
        }
        throw new IOException("Unexpected scanner response.");
    }
}
