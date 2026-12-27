using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace Musica.Studio;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args is ["--latency-check", ..])
        {
            if (!OperatingSystem.IsWindows())
            {
                throw new PlatformNotSupportedException("The latency check needs a Windows audio endpoint.");
            }
            if (args is not ["--latency-check", "shared" or "exclusive"])
            {
                throw new ArgumentException("Use --latency-check shared or --latency-check exclusive.");
            }
            LatencyCheck.Run(args[1] == "exclusive");
            return;
        }
        if (args is ["--live-check"])
        {
            LiveCheck.Run();
            return;
        }
        if (args is ["--spring-counterpoint", var studyDirectory])
        {
            Concert.Counterpoint(studyDirectory);
            return;
        }
        if (args is ["--render-hybrid", var hybridDirectory])
        {
            Concert.Export(hybridDirectory);
            return;
        }
        if (args is ["--render", var directory])
        {
            for (int i = 0; i < 4; i++)
            {
                Session.Load(i, hybrid: false).Export(directory);
            }
            return;
        }
        StudioApp.Exclusive = args is ["--exclusive"] or ["--smoke", _, "--exclusive"];
        if (args is ["--smoke", var destination, ..])
        {
            StudioApp.SmokeDirectory = Path.GetFullPath(destination);
        }
        AppBuilder.Configure<StudioApp>().UseWin32().UseSkia().StartWithClassicDesktopLifetime([]);
    }
}

internal sealed class StudioApp : Application
{
    internal static string? SmokeDirectory { get; set; }
    internal static bool Exclusive { get; set; }

    public override void OnFrameworkInitializationCompleted()
    {
        var desktop = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
        var surface = new StudioSurface();
        var window = new Window
        {
            Title = "Musica   /   The Conductor’s Desk",
            Width = DeskView.Width,
            Height = DeskView.Height,
            MinWidth = 980,
            MinHeight = 640,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = surface,
            Background = Avalonia.Media.Brushes.Black
        };
        window.Opened += (_, _) =>
        {
            surface.Focus();
            if (SmokeDirectory is { } directory)
            {
                Dispatcher.UIThread.Post(async () =>
                {
                    try
                    {
                        await surface.Smoke(directory);
                    }
                    catch (Exception e)
                    {
                        Console.Error.WriteLine(e);
                        Environment.ExitCode = 1;
                    }
                    finally
                    {
                        window.Close();
                    }
                }, DispatcherPriority.Background);
            }
        };
        window.Closed += (_, _) => surface.Shutdown();
        desktop.MainWindow = window;
        base.OnFrameworkInitializationCompleted();
    }
}
