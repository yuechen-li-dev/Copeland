using Aurelian.Musica;
using Machina.Core.Actions;
using Machina.Pipeline;
using Machina.Runtime.Input;

namespace Musica.Studio;

internal enum Act
{
    Open, Play, Stop, Loop, Section, Seek, Zoom, Page, Select, Mute, Solo, Gain, Pan,
    Reset, Focus, Written, Inspect, Export
}

internal readonly record struct Command(Act Action, int Index = 0, int Delta = 0)
{
    public UiActionId Id => new($"{Action}.{Index}.{Delta}");
}

/// <summary>All time on the desk is in quarter beats, converted to frames only at the transport.</summary>
internal sealed class Desk
{
    public Desk(Session session)
    {
        Session = session;
        Player = new Transport(session);
        SelectFirst(0);
    }

    public Session Session { get; }
    public Transport Player { get; }
    public ScoreMir Score => Session.Music.Score;
    public PerformedNote Selected { get; private set; } = null!;
    public int Tab { get; private set; }
    public int Bars { get; private set; } = 8;
    public int LeftBar { get; private set; }
    public bool Loop { get; private set; }
    public int FocusTrack { get; private set; } = -1;
    public bool Written { get; private set; }
    public string Status { get; set; } = "Click a part for piano roll or REC for take details.    Select a note to inspect.    Space   Play / pause       Home   Stop";
    public double Beat => Player.Frame * Session.BeatsPerSecond / Session.Rate;
    public int Bar => Math.Min(Score.Bars - 1, (int)((Beat + .5 * Session.BeatsPerSecond / Session.Rate) / Session.BeatsPerBar));
    public Section Section => Score.Sections!.Value.Last(s => s.FirstBar <= Bar + 1);
    public MachinaPreparedPresentation View { get; private set; } = null!;

    public void Prepare() => View = new DeskView(this).Build();

    public Command? Hit(PointerPoint point)
    {
        var hit = View.HitTest.HitTest(point);
        return hit != null && hit.Action.TryGetMessage<Command>(out var command) ? command : null;
    }

    public bool Follow()
    {
        int current = Bar;
        if (current >= LeftBar && current < LeftBar + Bars)
        {
            return false;
        }
        LeftBar = Math.Min(current / Bars * Bars, Score.Bars - Bars);
        return true;
    }

    private void SelectFirst(int bar)
    {
        var notes = Session.Music.Performance.AsEnumerable();
        if (FocusTrack >= 0)
        {
            notes = notes.Where(n => n.Part == Session.Tracks[FocusTrack].Name);
        }
        Selected = notes.OrderBy(n => n.Position.Bar < bar + 1).ThenBy(n => n.Position.Bar)
            .ThenBy(n => n.Position.Offset).ThenBy(n => n.Id).First();
    }

    private void Seek(double beat)
    {
        beat = Math.Clamp(beat, 0, Session.Music.Length.ToBeats() - .001);
        int target = Session.Frame(beat);
        var section = Score.Sections!.Value.Last(s =>
            Session.Frame((s.FirstBar - 1) * Session.BeatsPerBar) <= target);
        double start = (section.FirstBar - 1) * Session.BeatsPerBar;
        int first = Loop ? Session.Frame(start) : 0;
        int end = Loop ? Session.Frame(start + section.Bars * Session.BeatsPerBar) : Session.Frames;
        Player.Locate(target, first, end);
        Follow();
    }

    public void Apply(Command command, double pointerX = 0)
    {
        var tracks = Session.Tracks;
        int i = command.Index;
        switch (command.Action)
        {
            case Act.Play:
                Player.Playing = !Player.Playing;
                break;
            case Act.Stop:
                Player.Playing = false;
                Seek(Loop ? (Section.FirstBar - 1) * Session.BeatsPerBar : 0);
                break;
            case Act.Loop:
                Loop = !Loop;
                Seek(Beat);
                break;
            case Act.Section:
                int bar = Score.Sections!.Value[i].FirstBar - 1;
                Seek(bar * Session.BeatsPerBar);
                SelectFirst(bar);
                break;
            case Act.Seek:
                double fraction = (pointerX - DeskView.RollX) / DeskView.RollWidth;
                Seek((LeftBar + fraction * Bars) * Session.BeatsPerBar);
                break;
            case Act.Zoom:
                Bars = Math.Clamp(command.Delta > 0 ? Bars / 2 : Bars * 2, 2, 16);
                LeftBar = Math.Min(Bar / Bars * Bars, Score.Bars - Bars);
                break;
            case Act.Page:
                int page = Math.Clamp(LeftBar + command.Delta * Bars, 0, Score.Bars - Bars);
                LeftBar = page;
                Seek(page * Session.BeatsPerBar);
                SelectFirst(page);
                break;
            case Act.Select:
                Selected = Session.Music.Performance[i];
                break;
            case Act.Focus:
                if (i >= 0 && tracks[i].Recording != null)
                {
                    FocusTrack = -1;
                    Tab = 5;
                    break;
                }
                FocusTrack = i == FocusTrack ? -1 : i;
                if (FocusTrack >= 0)
                {
                    SelectFirst(LeftBar);
                }
                break;
            case Act.Mute:
                tracks[i].Muted = !tracks[i].Muted;
                break;
            case Act.Solo:
                tracks[i].Solo = !tracks[i].Solo;
                break;
            case Act.Gain:
                tracks[i].GainDb = Math.Clamp(tracks[i].GainDb + command.Delta, -30, 6);
                break;
            case Act.Pan:
                tracks[i].Pan = Math.Clamp(tracks[i].Pan + command.Delta, -100, 100);
                break;
            case Act.Reset:
                foreach (var track in tracks)
                {
                    track.GainDb = track.Pan = 0;
                    track.Solo = track.Muted = false;
                }
                break;
            case Act.Written:
                Written = !Written;
                break;
            case Act.Inspect:
                Tab = i;
                break;
            default:
                throw new ArgumentException($"Unhandled desk action {command}");
        }
        if (command.Action is Act.Mute or Act.Solo or Act.Gain or Act.Pan or Act.Reset)
        {
            Player.PublishMix();
        }
    }
}
