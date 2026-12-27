# Aurelian Musica · M0 through M2

Write music in ordinary C#, inspect the musical intermediate representation (MIR), then export a Standard MIDI File or render a part into an Aurelian audio resource. The .NET compiler handles C# syntax. Running the authoring code builds a score. Musica takes an immutable snapshot, checks it and resolves the notes.

## Hear the example

From the repository root, run the [First Ferry](first-ferry.md) preview.

```powershell
dotnet run -c Release --project Games/TinyFarm/TinyFarm -- --render-first-ferry artifacts/local/musica
```

[FirstFerryComposition.cs](../../Games/TinyFarm/TinyFarm/FirstFerryComposition.cs) writes a twelve-bar D-major waltz in three parts. The melody counts written note values, the strings take their voicings from diatonic triads, and the mallet answers place individual attacks between phrases.

| Output | What to check |
| --- | --- |
| `First-Ferry.mir.json` | Score, performance, and event data for 171 attacks and 171 releases |
| `First-Ferry.mid` | Four tracks including the conductor, 3/4, 90 BPM, 36 quarter beats |
| `Farm.wav` | The three synthesized parts mixed by Aurelian over one 24-second loop |
| `Riverside.wav` | The existing recorded performance at its game gain |
| `First-Ferry.wav` | Two complete loops with scene changes and the recording |

The MIDI file contains the three authored parts. General MIDI timbres depend on the player. The recording and game mix automation stay in TinyFarm.

## Write two bars

Reference [Aurelian.Musica](../../src/Aurelian/Aurelian.Musica/Aurelian.Musica.csproj) and use the following in a console app.

```csharp
using Aurelian.Audio;
using Aurelian.Musica;

var score = new Score("Arrival", Key.DMajor, Meter.ThreeFour, bpm: 90, bars: 2);
var pipe = score.Part("Pipe", MusicTone.Pipe);

var call = pipe.Bar(1);
call.Play(new Degree(3), Duration.Quarter.Dotted());
call.Play(new Degree(5), Duration.Eighth);
call.Play(new Degree(6), Duration.Quarter, gate: Duration.Eighth);

var reply = pipe.Bar(2);
reply.Rest(Duration.Quarter);
reply.Play(new Degree(1), Duration.Half);

var guitar = score.Part("Guitar", MusicTone.Pluck);
Chord home = score.Key.Triad(1);
guitar.Bar(1).At(0, home.Root, Duration.Half, .6f);
guitar.Bar(1).At(0, home.Third, Duration.Half, .4f);
guitar.Bar(1).At(0, home.Fifth, Duration.Half, .4f);

CompiledScore music = MusicCompiler.Compile(score);
File.WriteAllBytes("Arrival.mid", music.ToMidi());
File.WriteAllText("Arrival.mir.json", music.Inspect());

using var resources = new AudioResourceScope();
resources.Add(music.PreparePart("Pipe", new("arrival.pipe")));
resources.Add(music.PreparePart("Guitar", new("arrival.guitar")));
```

Use the game's existing resource scope when playing through [LayeredMusic](../../src/Aurelian/Aurelian.Audio/LayeredMusic.cs). Compile and render at load time. A later edit to the builder only takes effect on the next compilation.

## M0 · Musical values

- Bars start at one. Each bar starts at offset zero. `Duration` counts quarter notes as reduced fractions, with checked 64-bit arithmetic. Three `Duration.Eighth.Triplet()` values add to exactly one beat. The denominator of the meter affects bar length. A 3/8 bar lasts 3/2 quarter beats.
- `Pitch` is chromatic. C4 is MIDI 60. An `Interval` counts semitones. `Degree(1, 4)` is the tonic in octave four. In D major, degrees 3 and 8 give F♯4 and D5. Keys support major and natural minor. Enharmonic spellings share a pitch class.
- `Key.Triad` stacks diatonic thirds. In D major, `Triad(6)` produces B minor. Voicing and octave choices belong to the author at M1.
- `Play` advances the bar cursor by its written value. The optional gate controls how long the note sounds. `Rest` advances silently. Bars using this cursor must fill their meter exactly. `At` places an attack without advancing the cursor. Sparse bars and missing bars leave room for silence. A gate may ring across a bar line for up to one full loop.

## M1 · Compilation and boundaries

1. **Score MIR** retains the meter, key, named parts, one-based bars, exact offsets, written lengths, gates, and absolute or key-relative pitches.
2. **Performance MIR** assigns note IDs, resolves degrees, fills in the instrument and records absolute musical time. The PCM backend converts this representation into `MusicNote` values for the existing [MusicScore renderer](../../src/Aurelian/Aurelian.Audio/MusicScore.cs). Renderer limits apply, including the 120-second resident loop limit.
3. **Event MIR** pairs attacks and releases by note ID. Sorting uses exact time, releases before attacks, and then author order. Both events refer back to the same performance note.
4. **MIDI export** rounds absolute times to 9,600 ticks per quarter note. The conductor carries tempo, meter and key signature. Each part gets one track. The writer allocates independent channels for overlapping copies of the same pitch, different programs or different pans. Channel ten stays reserved for drums. Each track owns its channels for the whole piece.

The game wraps sounding tails through beat zero. MIDI export closes all remaining notes at the loop boundary, including five tails in First Ferry. The MIDI tempo field stores whole microseconds per quarter note. At 90 BPM this rounds to 666,667.

Compilation stops on the first error. `MusicDiagnosticException` carries a code and, where available, a part and bar. `MUS1000–1001` cover the header and part names. `MUS1100–1104` cover bar bounds, written meter, timing, performance controls and pitch. `MUS2001–2003` cover collapsed MIDI notes, channel exhaustion and time range. A MIDI export error leaves the compiled score available to the PCM renderer.

## M2 · Themes and variations

[Where the Willow Bends](../../Games/TinyFarm/TinyFarm/WillowOverture.cs) is a 64-bar overture in 6/8. Its six parts use the four built-in Musica timbres. Run the following command for a 48 kHz stereo WAV, format 1 MIDI file and MIR dump. The render runs offline and leaves the game's soundtrack unchanged.

```powershell
dotnet run -c Release --project Games/TinyFarm/TinyFarm -- --render-willow-overture artifacts/local/musica/m2
```

The MIDI conductor track marks each eight-bar section. The opening F♯–A–B–A comes from First Ferry.

| Start | Section | Listen for |
| --- | --- | --- |
| 0:00.0 | First light | Bells play the first half of Crossing. The lute finishes it. |
| 0:14.4 | Ferry steps | The whistle presents Crossing in full and the bells play it at twice the speed. |
| 0:28.8 | Waterwheels | The melody turns upside down around scale degree five. The lute plays the shortened phrase backwards. |
| 0:43.2 | Lantern song | A second theme rises from the low reed into the whistle. |
| 0:57.6 | Under the bridge | Stretching Crossing doubles its written rhythm and sounding lengths. |
| 1:12.0 | Market round | Four pairs of instruments trade the same fragment at different scale steps. |
| 1:26.4 | Homecoming | The original call returns with parallel harmonies and a higher answer. |
| 1:40.8 | At the willow | Fragments of the two themes give way to a bell over an empty final bar. |

### Compose a variation

A [Phrase](../../src/Aurelian/Aurelian.Musica/Phrase.cs) is an immutable record. Use a short one for a motif. A C# `with` expression shares the original steps and replaces only the specified settings.

```csharp
using Aurelian.Audio;
using Aurelian.Musica;
using static Aurelian.Musica.PhraseStep;
using static Aurelian.Musica.Duration;

var score = new Score("Reflections", Key.DMajor, new Meter(6, 8), bpm: 100, bars: 4);
var bank = score.Section("Bank", 2);
var water = score.Section("Water", 2);
var bells = score.Part("Bells", MusicTone.Mallet);

var call = new Phrase("Call",
    Note(3, Quarter), Note(5, Eighth), Note(6, Eighth), Note(5, Eighth), Rest(Eighth));

var reflection = call with
{
    Variation = "Reflection",
    InvertAround = new Degree(5),
    Retrograde = true,
    Stretch = new Duration(1, 2),
    Gain = .72f
};

bells.Play(bank, call);
bells.Play(bank, call with { DiatonicSteps = -2 }, bar: 2);
bells.Play(water, reflection, repeat: 4);

var music = MusicCompiler.Compile(score);
File.WriteAllBytes("Reflections.mid", music.ToMidi());
```

- `Fragment(start, count)` slices the original written steps, including rests, from index zero. Retrograde reverses those steps with their values and gates. It preserves the shape of each individual sound.
- `InvertAround` mirrors degrees in scale space or absolute pitches in semitones. Match the pivot to the notes. `DiatonicSteps` then moves degrees within the key. Finally `Transpose` shifts the resolved pitch by a chromatic interval. For a sequence, use a C# loop and vary `DiatonicSteps` on each copy.
- `Stretch` is an exact multiplier. Use `2` for augmentation or `new Duration(1, 2)` for diminution. `Gain` scales the written velocity and `Pan` sets the stereo position. Setting a property on another copy replaces the old value. Use `Gain = reflection.Gain * .5f` to halve an existing variation's gain.
- `Part.Play(section, phrase, bar, repeat, offset)` counts bars from one inside the section. `Part.Play(bar, phrase)` uses an absolute bar. Repeats follow the written length. A held note crossing a bar line has one attack. Written steps must fit their section, but gates can ring beyond it. Placements can overlap, including with existing bar-authored notes.
- Named sections append in score order and must cover the declared length exactly. A section belongs to the score that created it. Diagnostics `MUS1200–1203` cover section layout, placement, variation settings and pitch compatibility.

### Trace a note

In the MIR, follow an event's `NoteId` into `Performance`. Find that note's named part in `Score.Parts`. Its `Origin.Placement` indexes the part's `Phrases`, giving the theme, section and variation settings. `Origin.Repetition` and `Origin.Step` are zero-based. Subtract `Phrase.FirstStep` from the source step to index a fragment's local `Steps`. [The overture test](../../Games/TinyFarm/TinyFarm.Core.Tests/WillowOvertureTests.cs) checks all 841 attacks and their source references against an independently decoded MIDI file.

## Qualification and next milestones

### Two-guitar study · The Ash Beneath the Mere

[The score](../../Games/TinyFarm/TinyFarm/AshDuet.cs) uses M2 phrases to write two independent lines in D minor. The meter stays in 4/4. In *Cleft stone* the west guitar groups sixteen eighths into seven and nine. In *Two shadows* the answer starts one bar later and a fifth lower. In *Flood mark*, 117 attacks in the west part run against 45 in the east part.

```powershell
dotnet run -c Release --project Games/TinyFarm/TinyFarm -- --render-ash-duet artifacts/local/musica/duet
```

Listen to the WAVs ending in `-1` (West) and `-2` (East), then sum them at unity from frame zero. The unsuffixed WAV contains the duet. Each file includes the same linear stereo room treatment. The [steel-string voice](../../src/Aurelian/Aurelian.Audio/SteelStringVoice.cs) synthesizes damped partials, pick transients and body resonances at load time. The MIDI file uses General MIDI program 25 (zero-based) for both parts. Its sound depends on the receiving instrument. The MIR preserves the written attacks, gates and phrase origins.

### Run the tests

```powershell
dotnet test tests/Aurelian/Aurelian.Musica.Tests -c Release -m:1
dotnet test TinyFarm.slnx -c Release -m:1
```

[Compiler tests](../../tests/Aurelian/Aurelian.Musica.Tests) include an independent NAudio MIDI reader. [First Ferry tests](../../Games/TinyFarm/TinyFarm.Core.Tests/FirstFerryTests.cs) check the exported notes against performance MIR and exercise the shell mix across scene changes and a full loop.

M0 through M2 cover musical values, compilation, themes and variations. Planned work starts with accompaniment and voice leading (M3), then expressive performance (M4), instrument banks (M5), visual inspection (M6), adaptive arrangements (M7) and hybrid production (M8).
