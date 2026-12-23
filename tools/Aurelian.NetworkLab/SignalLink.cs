using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurelian.NetworkLab;

public sealed class LabHub(Action<byte[]> sink) : Hub
{
    public void Deliver(byte[] frame) => sink(frame);
}

internal sealed class SignalLink : ILink
{
    private WebApplication? app;
    private HubConnection? client;

    public async Task Open(Receive receive, Func<int, int> route)
    {
        var host = WebApplication.CreateSlimBuilder();
        host.Logging.ClearProviders();
        host.WebHost.UseUrls("http://127.0.0.1:0");
        host.Services.AddSingleton<Action<byte[]>>(frame => receive(frame));
        host.Services.AddSignalR().AddMessagePackProtocol();
        app = host.Build();
        app.MapHub<LabHub>("/bench");
        await app.StartAsync();
        client = new HubConnectionBuilder()
            .WithUrl(app.Urls.Single() + "/bench", options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
            })
            .AddMessagePackProtocol()
            .Build();
        await client.StartAsync();
    }

    public ValueTask Send(byte[] frame, Traffic traffic) => new(client!.SendAsync("Deliver", frame));

    public async ValueTask DisposeAsync()
    {
        if (client != null) await client.DisposeAsync();
        if (app != null)
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
