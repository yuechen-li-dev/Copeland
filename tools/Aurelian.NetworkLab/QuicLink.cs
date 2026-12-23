using System.Net.Quic;
using System.Runtime.Versioning;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Aurelian.NetworkLab;

// .NET 10 exposes streams. Separate input, snapshot and command ordering.
[SupportedOSPlatform("windows")]
[SupportedOSPlatform("linux")]
[SupportedOSPlatform("macos")]
internal sealed class QuicLink : ILink
{
    private static readonly SslApplicationProtocol Protocol = new("aurelian-lab");
    private readonly List<QuicStream> writers = [];
    private readonly List<Task> readers = [];
    private QuicConnection? client;
    private QuicConnection? server;
    private X509Certificate2? certificate;

    public async Task Open(Receive receive, Func<int, int> route)
    {
        if (!QuicListener.IsSupported) throw new PlatformNotSupportedException("MsQuic unavailable");
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var local = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddDays(1));
        certificate = X509CertificateLoader.LoadPkcs12(local.Export(X509ContentType.Pfx), null);
        var settings = new QuicServerConnectionOptions
        {
            DefaultCloseErrorCode = 1,
            DefaultStreamErrorCode = 1,
            MaxInboundUnidirectionalStreams = 3,
            ServerAuthenticationOptions = new SslServerAuthenticationOptions
            {
                ServerCertificate = certificate,
                ApplicationProtocols = [Protocol],
            }
        };
        await using var listener = await QuicListener.ListenAsync(new QuicListenerOptions
        {
            ListenEndPoint = Transport.Local(),
            ApplicationProtocols = [Protocol],
            ConnectionOptionsCallback = (_, _, _) => ValueTask.FromResult(settings),
        });
        var accept = listener.AcceptConnectionAsync();
        client = await QuicConnection.ConnectAsync(new QuicClientConnectionOptions
        {
            RemoteEndPoint = Transport.Local(route(listener.LocalEndPoint.Port)),
            DefaultCloseErrorCode = 1,
            DefaultStreamErrorCode = 1,
            ClientAuthenticationOptions = new SslClientAuthenticationOptions
            {
                TargetHost = "localhost",
                ApplicationProtocols = [Protocol],
                RemoteCertificateValidationCallback = (_, cert, _, _) => certificate.Equals(cert),
            }
        });
        server = await accept;
        foreach (var traffic in Enum.GetValues<Traffic>())
        {
            writers.Add(await client.OpenOutboundStreamAsync(QuicStreamType.Unidirectional));
            readers.Add(Accept(receive));
        }
    }

    private async Task Accept(Receive receive)
    {
        await using var stream = await server!.AcceptInboundStreamAsync();
        await Framing.Read(stream, receive);
    }

    public ValueTask Send(byte[] frame, Traffic traffic) => writers[(int)traffic].WriteAsync(frame.AsMemory());

    public async ValueTask DisposeAsync()
    {
        foreach (var writer in writers) writer.CompleteWrites();
        await Task.WhenAll(readers).WaitAsync(TimeSpan.FromSeconds(5));
        foreach (var writer in writers) await writer.DisposeAsync();
        if (client != null) await client.DisposeAsync();
        if (server != null) await server.DisposeAsync();
        certificate?.Dispose();
    }
}
