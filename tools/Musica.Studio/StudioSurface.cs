using System.Globalization;
using Aurelian.Audio.Live;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Machina.Core.Styling;
using Machina.Presentation;
using PointerPoint = Machina.Runtime.Input.PointerPoint;
using NAudio.Wave;
using Rect = Avalonia.Rect;

namespace Musica.Studio;

/// <summary>Win32 host for the Machina tree. Only the sample clock and cursor animate between preparations.</summary>
internal sealed partial class StudioSurface : Control
{
    private Desk desk = new(Session.Load(0));
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Dictionary<uint, IBrush> brushes = [];
    private readonly Dictionary<PositionedTextOperation, FormattedText> labels = [];
    private IDisposable? device;
    private string outputName = "offline";
    private readonly Cursor hand = new(StandardCursorType.Hand);
    private bool busy;
    private bool closed;
    private int section;
    private double Scale => Math.Min(Bounds.Width / DeskView.Width, Bounds.Height / DeskView.Height);
    private double MarginX => (Bounds.Width - DeskView.Width * Scale) / 2;
    private double MarginY => (Bounds.Height - DeskView.Height * Scale) / 2;

    public StudioSurface()
    {
        Focusable = true;
        Refresh();
        timer.Tick += (_, _) =>
        {
            if (OperatingSystem.IsWindows() && device is WasapiOutput { Failure: { } failure })
            {
                device.Dispose();
                device = null;
                desk.Player.Playing = false;
                desk.Status = "Audio stopped    " + failure.Message;
                Refresh();
            }
            if (desk.Player.Playing)
            {
                if (desk.Follow() || desk.Section.FirstBar != section)
                {
                    Refresh();
                }
                InvalidateVisual();
            }
        };
        timer.Start();
        if (StudioApp.Exclusive && StudioApp.SmokeDirectory == null)
        {
            ArmExclusive();
        }
    }

    private void ArmExclusive()
    {
        try
        {
            OpenOutput();
            desk.Status = "WASAPI exclusive    48 kHz    −30 dB monitor    Close the desk to release the device";
        }
        catch (Exception error)
        {
            desk.Status = "Exclusive output unavailable    " + error.Message;
        }
        Refresh();
    }

    private void OpenOutput()
    {
        var transport = desk.Player;
        if (OperatingSystem.IsWindows())
        {
            try
            {
                if (StudioApp.Exclusive)
                {
                    // Exclusive playback may bypass the system mixer. Keep the monitor conservative.
                    device = new WasapiOutput(samples =>
                    {
                        transport.Render(samples);
                        for (int i = 0; i < samples.Length; i++)
                        {
                            samples[i] *= .03125f;
                        }
                    }, exclusive: true);
                    outputName = "exclusive WASAPI";
                }
                else
                {
                    device = new WasapiOutput(transport.Render);
                    outputName = "shared WASAPI";
                }
                Console.WriteLine("Audio output    " + outputName);
                return;
            }
            catch (Exception error) when (!StudioApp.Exclusive &&
                error is NotSupportedException or System.Runtime.InteropServices.COMException or
                    System.ComponentModel.Win32Exception or InvalidCastException)
            {
                Console.Error.WriteLine($"Shared WASAPI unavailable ({error.Message}). Using WaveOut.");
            }
        }
        if (StudioApp.Exclusive)
        {
            throw new PlatformNotSupportedException("Exclusive playback requires WASAPI.");
        }

        var fallback = new WaveOutEvent { DesiredLatency = 60, NumberOfBuffers = 3 };
        try
        {
            fallback.Init(transport.ToWaveProvider());
            fallback.Play();
            device = fallback;
            outputName = "WaveOut";
        }
        catch
        {
            fallback.Dispose();
            throw;
        }
    }

    private void Refresh()
    {
        labels.Clear();
        section = desk.Section.FirstBar;
        desk.Prepare();
        InvalidateVisual();
    }

    public void Shutdown()
    {
        closed = true;
        timer.Stop();
        hand.Dispose();
        device?.Dispose();
    }

    private async Task Execute(Command command, double x = 0)
    {
        if (busy || closed)
        {
            return;
        }
        busy = true;
        try
        {
            if (command.Action == Act.Open)
            {
                device?.Dispose();
                device = null;
                desk.Player.Playing = false;
                desk.Status = "Rendering " + Session.Titles[command.Index] + "…";
                Refresh();
                var next = await Task.Run(() => Session.Load(command.Index));
                desk = new Desk(next);
                if (StudioApp.Exclusive && StudioApp.SmokeDirectory == null && !closed)
                {
                    ArmExclusive();
                }
            }
            else if (command.Action == Act.Export)
            {
                string root = StudioApp.SmokeDirectory ?? Path.Combine("artifacts", "local", "musica", "desk");
                string path = Path.GetFullPath(Path.Combine(root, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")));
                desk.Status = "Exporting current mix and compiled score…";
                Refresh();
                await Task.Run(() => desk.Session.Export(path));
                desk.Status = "Saved    " + path;
            }
            else
            {
                if (command.Action == Act.Play && device == null)
                {
                    OpenOutput();
                }
                desk.Apply(command, x);
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            desk.Status = e.Message;
        }
        finally
        {
            busy = false;
            if (!closed)
            {
                Refresh();
            }
        }
    }

    private PointerPoint Local(Point p) => new((p.X - MarginX) / Scale, (p.Y - MarginY) / Scale);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Cursor = desk.Hit(Local(e.GetPosition(this))) == null ? Cursor.Default : hand;
    }

    protected override async void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var local = Local(e.GetPosition(this));
        if (desk.Hit(local) is { } command)
        {
            e.Handled = true;
            await Execute(command, local.X);
        }
    }

    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        Command? command = e.Key switch
        {
            Key.Space => new(Act.Play),
            Key.Home => new(Act.Stop),
            Key.Left => new(Act.Page, Delta: -1),
            Key.Right => new(Act.Page, Delta: 1),
            Key.L => new(Act.Loop),
            _ => null
        };
        if (command.HasValue)
        {
            e.Handled = true;
            await Execute(command.Value);
        }
    }

    private IBrush Brush(ColorToken token)
    {
        uint rgba = token.Rgba;
        if (!brushes.TryGetValue(rgba, out var brush))
        {
            brush = new SolidColorBrush(Color.FromUInt32(rgba >> 8 | rgba << 24));
            brushes.Add(rgba, brush);
        }
        return brush;
    }

    private static Rect BoundsOf(Machina.Layout.Geometry.Rect r) => new(r.X, r.Y, r.Width, r.Height);

    private void DrawLabel(DrawingContext context, PositionedTextOperation op)
    {
        if (!labels.TryGetValue(op, out var label))
        {
            int size = op.Style.Size switch
            {
                TextSize.Xs => 12,
                TextSize.Sm => 13,
                TextSize.Lg => 16,
                TextSize.H2 => 22,
                TextSize.H1 => 25,
                _ => 14
            };
            var weight = op.Style.Size == TextSize.Md ? FontWeight.Normal : FontWeight.SemiBold;
            label = new FormattedText(op.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI", weight: weight), size, Brush(op.Color));
            labels.Add(op, label);
        }
        var rect = BoundsOf(op.Rect);
        double x = op.Style.AlignX switch
        {
            TextAlignX.Center => rect.Center.X - label.Width / 2,
            TextAlignX.Right => rect.Right - label.Width,
            _ => rect.X
        };
        using (context.PushClip(rect))
        {
            context.DrawText(label, new Point(x, rect.Center.Y - label.Height / 2));
        }
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brush(new(0x0b1017ff)), new Rect(Bounds.Size));
        var matrix = Matrix.CreateScale(Scale, Scale) * Matrix.CreateTranslation(MarginX, MarginY);
        using var transform = context.PushTransform(matrix);
        foreach (var op in desk.View.PresentationFrame.Operations)
        {
            switch (op)
            {
                case FillRectangleOperation fill:
                    context.FillRectangle(Brush(fill.Color), BoundsOf(fill.Rect));
                    break;
                case MachinaAnalyticShapePrimitive shape:
                    context.DrawRectangle(Brush(shape.FillColor), null, BoundsOf(shape.DestinationRect),
                        shape.Radius, shape.Radius);
                    break;
                case PositionedTextOperation text:
                    DrawLabel(context, text);
                    break;
                default:
                    throw new NotSupportedException(op.GetType().Name);
            }
        }
        var ink = Brush(new(0xfaf3d9ff));
        double position = (desk.Beat / desk.Session.BeatsPerBar - desk.LeftBar) / desk.Bars;
        double x = DeskView.RollX + Math.Clamp(position, 0, 1) * DeskView.RollWidth;
        context.FillRectangle(ink, new Rect(x, 187, 1.5, 517));
        context.FillRectangle(ink, new Rect(x - 3, 187, 7, 7), 2);
        var elapsed = TimeSpan.FromSeconds(desk.Player.Frame / (double)Session.Rate);
        var total = TimeSpan.FromSeconds(desk.Session.Frames / (double)Session.Rate);
        var counter = new FormattedText($@"{elapsed:mm\:ss} / {total:mm\:ss}", CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, new Typeface("Consolas"), 20, ink);
        context.DrawText(counter, new Point(831 - counter.Width / 2, 104 - counter.Height / 2));
    }
}
