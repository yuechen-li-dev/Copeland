using System.Buffers;
using System.IO.Pipelines;

namespace Aurelian.NetworkLab;

internal sealed class UdpLink : ILink
{
    private readonly Socket server = Transport.Datagram();
    private readonly Socket client = Transport.Datagram();
    private readonly CancellationTokenSource stop = new();
    private Task? reader;

    public Task Open(Receive receive, Func<int, int> route)
    {
        client.Connect(Transport.Local(route(Transport.Port(server))));
        reader = Read(receive);
        return Task.CompletedTask;
    }

    private async Task Read(Receive receive)
    {
        var buffer = new byte[2048];
        try
        {
            while (true)
            {
                int length = await server.ReceiveAsync(buffer, SocketFlags.None, stop.Token);
                receive(buffer.AsSpan(0, length));
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    public ValueTask Send(byte[] frame, Traffic traffic)
    {
        if (client.Send(frame) != frame.Length) throw new IOException("Short UDP send");
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        client.Dispose();
        if (reader != null) await reader;
        server.Dispose();
        stop.Dispose();
    }
}

internal sealed class TcpLink : ILink
{
    private readonly TcpClient client = new(AddressFamily.InterNetwork) { NoDelay = true };
    private TcpClient? server;
    private Task? reader;

    public async Task Open(Receive receive, Func<int, int> route)
    {
        using var listener = new TcpListener(Transport.Local());
        listener.Start();
        var accept = listener.AcceptTcpClientAsync();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        server = await accept;
        reader = Framing.Read(server.GetStream(), receive);
    }

    public ValueTask Send(byte[] frame, Traffic traffic) => client.GetStream().WriteAsync(frame.AsMemory());

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        if (reader != null) await reader;
        server?.Dispose();
    }
}

internal static class Framing
{
    public static async Task Read(Stream stream, Receive receive)
    {
        var pipe = PipeReader.Create(stream, new StreamPipeReaderOptions(leaveOpen: true));
        try
        {
            while (true)
            {
                var result = await pipe.ReadAsync();
                var remaining = result.Buffer;
                while (TryRead(ref remaining, receive)) { }
                pipe.AdvanceTo(remaining.Start, remaining.End);
                if (!result.IsCompleted) continue;
                if (!remaining.IsEmpty) throw new InvalidDataException("Truncated frame");
                return;
            }
        }
        finally
        {
            await pipe.CompleteAsync();
        }
    }

    internal static bool TryRead(ref ReadOnlySequence<byte> buffer, Receive receive)
    {
        var reader = new SequenceReader<byte>(buffer);
        if (!reader.TryReadLittleEndian(out int length)) return false;
        if (length is < 12 or > 1200) throw new InvalidDataException($"Bad size {length}");
        if (buffer.Length < length) return false;
        var frame = buffer.Slice(0, length);
        if (frame.IsSingleSegment) receive(frame.FirstSpan);
        else receive(frame.ToArray());
        buffer = buffer.Slice(length);
        return true;
    }
}
