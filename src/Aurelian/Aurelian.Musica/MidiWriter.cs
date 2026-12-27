using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Aurelian.Audio;

namespace Aurelian.Musica;

/// <summary>Standard MIDI file, format 1. One conductor track and one track per authored part.</summary>
internal static class MidiWriter
{
    // Hundredths of a beat and ordinary triplets both land exactly on the grid.
    private const ushort Resolution = 9600;

    public static byte[] Write(CompiledScore music)
    {
        using var file = new MemoryStream();
        using var writer = new BinaryWriter(file);
        writer.Write("MThd"u8);
        writer.Write(BinaryPrimitives.ReverseEndianness(6));
        writer.Write(BinaryPrimitives.ReverseEndianness((ushort)1));
        writer.Write(BinaryPrimitives.ReverseEndianness(checked((ushort)(music.Score.Parts.Length + 1))));
        writer.Write(BinaryPrimitives.ReverseEndianness(Resolution));

        int end = Tick(music.Length);
        var conductor = new Track(music.Score.Title);
        int tempo = (int)Math.Round(60_000_000d / music.Score.Bpm);
        conductor.Meta(0x51, [(byte)(tempo >> 16), (byte)(tempo >> 8), (byte)tempo]);
        Meter meter = music.Score.Meter;
        conductor.Meta(0x58, [(byte)meter.Count, (byte)BitOperations.Log2((uint)meter.Unit), 24, 8]);
        conductor.Meta(0x59, [unchecked((byte)music.Score.Key.Fifths), (byte)music.Score.Key.Mode]);
        foreach (Section section in music.Score.Sections ?? [])
        {
            int start = Tick(meter.BarLength * (section.FirstBar - 1));
            conductor.Meta(0x06, Encoding.UTF8.GetBytes(section.Name), start);
        }
        conductor.Finish(writer, end);

        var tracks = music.Score.Parts.ToDictionary(part => part.Name, part => new Track(part.Name));
        var channels = new List<Channel>();
        Channel? kit = null;
        var active = new Dictionary<int, Channel>();
        foreach (NoteEvent item in music.Events)
        {
            PerformedNote note = music.Performance[item.NoteId];
            Track track = tracks[note.Part];
            byte pitch = (byte)note.Pitch.Midi;
            // MIDI is a linear excerpt. Release ringing tails at the loop boundary.
            int tick = item.Time >= music.Length ? end : Tick(item.Time);
            if (item.Action == NoteAction.Off)
            {
                Channel channel = active[item.NoteId];
                active.Remove(item.NoteId);
                channel.Pitches.Remove(pitch);
                track.Message(tick, (byte)(0x80 | channel.Number), pitch, 0);
                continue;
            }
            if (tick == end || Tick(note.Start + note.Gate) == tick)
            {
                throw new MusicDiagnosticException("MUS2001", "Note collapses on the MIDI tick grid.",
                    note.Part, note.Position.Bar);
            }

            byte pan = (byte)Math.Round((note.Pan + 1) * 63.5);
            Channel voice;
            if (note.Tone == MusicTone.Percussion)
            {
                // GM channel ten has fixed note-to-drum mapping and one shared pan.
                kit ??= new Channel(track, 9);
                if (kit.Track != track || kit.Pitches.Contains(pitch)
                    || (kit.Pitches.Count > 0 && kit.Pan != pan))
                {
                    throw new MusicDiagnosticException("MUS2004",
                        "Percussion needs one kit track, compatible pan and distinct simultaneous keys.",
                        note.Part, note.Position.Bar);
                }
                if (kit.Pitches.Count == 0)
                {
                    kit.Pan = pan;
                    track.Message(tick, 0xb9, 10, pan);
                }
                voice = kit;
            }
            else
            {
                voice = AcquireChannel(channels, track, note, pan, tick);
            }
            active.Add(note.Id, voice);
            voice.Pitches.Add(pitch);
            byte velocity = (byte)Math.Max(1, Math.Round(note.Velocity * 127));
            track.Message(tick, (byte)(0x90 | voice.Number), pitch, velocity);
        }
        foreach (PartMir part in music.Score.Parts)
        {
            tracks[part.Name].Finish(writer, end);
        }
        return file.ToArray();
    }

    private static Channel AcquireChannel(List<Channel> channels, Track track, PerformedNote note, byte pan, int tick)
    {
        byte program = note.Instrument?.MidiProgram ?? DefaultProgram(note.Tone);

        static byte DefaultProgram(MusicTone tone) => tone switch
        {
            MusicTone.Pluck => 24, // Nylon guitar
            MusicTone.SteelString => 25, // Steel-string acoustic guitar
            MusicTone.Bass => 32,  // Acoustic bass
            MusicTone.Mallet => 12, // Marimba
            MusicTone.Pipe => 73,  // Flute
            _ => throw new ArgumentOutOfRangeException(nameof(note))
        };

        // Program and pan apply to a whole channel. Two simultaneous instances of
        // the same pitch also need independent note-offs. Never borrow across tracks.
        var matching = channels.Find(channel => channel.Track == track && channel.Program == program
            && channel.Pan == pan && !channel.Pitches.Contains((byte)note.Pitch.Midi));
        if (matching is not null)
        {
            return matching;
        }
        Channel? free = channels.Find(channel => channel.Track == track && channel.Pitches.Count == 0);
        if (free is null)
        {
            if (channels.Count == 15)
            {
                throw new MusicDiagnosticException("MUS2002", "Exhausted 15 melodic MIDI channels.",
                    note.Part, note.Position.Bar);
            }
            int number = channels.Count;
            if (number >= 9)
            {
                number++; // Reserve channel ten for percussion.
            }
            free = new Channel(track, number);
            channels.Add(free);
        }
        free.Program = program;
        free.Pan = pan;
        track.Message(tick, (byte)(0xc0 | free.Number), program);
        track.Message(tick, (byte)(0xb0 | free.Number), 10, pan);
        return free;
    }

    private static int Tick(Duration time)
    {
        Int128 ticks = ((Int128)time.Numerator * Resolution + time.Denominator / 2) / time.Denominator;
        if (ticks > int.MaxValue)
        {
            throw new MusicDiagnosticException("MUS2003", "Score exceeds MIDI writer time range.");
        }
        return (int)ticks;
    }

    private sealed class Channel(Track track, int number)
    {
        public Track Track { get; } = track;
        public int Number { get; } = number;
        public byte Program { get; set; }
        public byte Pan { get; set; }
        public HashSet<byte> Pitches { get; } = [];
    }

    private sealed class Track
    {
        private readonly MemoryStream data = new();
        private int lastTick;

        public Track(string name)
        {
            Meta(0x03, Encoding.UTF8.GetBytes(name));
        }

        public void Meta(byte type, ReadOnlySpan<byte> payload, int tick = 0)
        {
            VariableLength(tick - lastTick);
            lastTick = tick;
            data.Write([0xff, type]);
            VariableLength(payload.Length);
            data.Write(payload);
        }

        public void Message(int tick, params ReadOnlySpan<byte> message)
        {
            VariableLength(tick - lastTick);
            data.Write(message);
            lastTick = tick;
        }

        public void Finish(BinaryWriter writer, int end)
        {
            Message(end, 0xff, 0x2f, 0);
            writer.Write("MTrk"u8);
            writer.Write(BinaryPrimitives.ReverseEndianness(checked((int)data.Length)));
            writer.Write(data.GetBuffer(), 0, (int)data.Length);
        }

        private void VariableLength(int value)
        {
            if (value is < 0 or > 0x0fffffff)
            {
                throw new MusicDiagnosticException("MUS2003", "MIDI delta is outside the four-byte range.");
            }
            for (int shift = 21; shift > 0; shift -= 7)
            {
                if (value >= (1 << shift))
                {
                    data.WriteByte((byte)(0x80 | (value >> shift)));
                }
            }
            data.WriteByte((byte)(value & 0x7f));
        }
    }
}
