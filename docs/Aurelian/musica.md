# Aurelian Musica · M0 through M8

Write music in ordinary C#, inspect the musical intermediate representation (MIR), then export a Standard MIDI File or render a part into an Aurelian audio resource. The .NET compiler handles C# syntax. Running the authoring code builds a score. Musica takes an immutable snapshot, checks it and resolves the notes.

## M8 · Hybrid production

The Willowmere Suite combines four original C# scores with [four generated solo recordings](../../Games/TinyFarm/TinyFarm/Assets/Music/Willowmere/README.md). TinyFarm and the Conductor’s Desk both load the WAVs locally. The same [edit lists](../../Games/TinyFarm/TinyFarm/WillowmereRecordings.cs) place the recordings on the score grid. The written ensemble gets the middle eight bars to itself.

```powershell
dotnet run -c Release --project tools/Musica.Studio -- --render-hybrid artifacts/local/musica/m8/concert
dotnet run -c Release --project tools/Musica.Studio -- --render artifacts/local/musica/m8/written
```

The hybrid command renders four movement loops, MIDI, MIR, mix and edit sheets (`.takes.json`), and two listening copies. **Willowmere.wav** gives each movement a short closing fade and a one-second rest between movements. **Willowmere-AB.wav** plays the same opening four bars twice per season, first with the recording muted and then at the session level. **Willowmere.tsv** lists all three start times per movement in seconds. The second command exports the original written versions. MIDI and MIR stay identical between renders.

In the Desk, the orange **REC** row shows the waveform. Click its name for the recording credit, source, tempo, cuts and fades. Mute, solo, gain and pan work just as they do on the written parts. Export saves the current mix. The source WAVs and edit sheets stay separate from the note data.

### Place a recording

```csharp
var audio = PcmWavDecoder.Decode(new AudioAssetId("willowmere.Harp"), File.ReadAllBytes(path));
var harp = new Recording("Harp", audio, "Lever harp · OpenAI Sound",
    Key.DMajor, new Meter(6, 8), 99, [
        new RecordingRegion(1, 8, Gain: .78f, FadeOutMs: 160),
        new RecordingRegion(17, 5, Gain: .84f)
    ]);
var movement = new PreparedMovement(compiledSpring, recordings: [harp]);
var water = new MusicArrangement("Water", movement, track => track == "Harp" ? 1f : .7f);
```

[Recording.Prepare](../../src/Aurelian/Aurelian.Musica/Recordings.cs) validates distinct part names, declared key (null for unpitched), meter, quarter tempo and resident mono or stereo PCM at the output rate. These declarations describe a curated session. Check the actual pitch and timing by ear before authoring cuts. Musica performs no automatic tempo detection, stretching or transposition.

Use one-based destination bars and zero-based source frames. Regions are ordered and disjoint on each track. The compiler rounds absolute boundaries independently and requires enough source frames for the whole cut. Gain is linear and fades in milliseconds must each cover at least two frames without overlapping. MUS1601–1606 report naming, grid, asset, region, cut and sample errors. A prepared track spans the complete movement, including silence. Recorded room sound bypasses the written-part processing callback. All tracks share one LiveMixer clock for seeking, looping, adaptive entrances and gain changes.

## M6 · The Conductor’s Desk

Run [Musica Studio](../../tools/Musica.Studio) on Windows with .NET 10. The score stays in C#. The desktop tool inspects and auditions compiled takes. Machina owns the controls, layout, typed actions, hit testing and presentation frame. Avalonia hosts the window and draws the operations. NAudio pulls stereo samples from the [Aurelian.Audio.Live mixer](../../src/Aurelian/Aurelian.Audio.Live/README.md). Its 48 kHz transport accepts complete mix snapshots, ramps live gain changes over 2 ms and keeps UI state off the audio thread.

```powershell
dotnet run -c Release --project tools/Musica.Studio
```

1. Play with Space. Click a section to jump or the chord ruler to seek. **↻ Section** or L repeats the current section. Home stops at the start of the loop or piece. Left and Right page through the score. The zoom buttons show 2 to 16 bars.
2. Click a track name for a chromatic piano roll. Select an attack to see its source, expressive timing, velocity, articulation and chosen sample. The overview fits each part to its own register. **Performed** switches to written timing for comparison. Audio always plays the performance.
3. M and S control mute and solo. Mute wins. Adjust gain and stereo balance in the overview. **Export** writes one full pass of the current mix to WAV and the unchanged compiled take to MIDI and MIR JSON under `artifacts/local/musica/desk`. Opening a score resets the audition controls.
4. The lower tabs follow the selected note. Select a piano attack to trace its accompaniment pattern, chord and voice. Open **Rooks**, select a Reed or Rook attack and choose **Agents** for the winning Dominatus utility and up to three rejected alternatives.

### Willowmere Suite · A Year in Four Movements

[WillowmereSuite.cs](../../Games/TinyFarm/TinyFarm/WillowmereSuite.cs) shares the same five-note phrase across all four movements. Each movement has three eight-bar sections. The ensemble uses the [Village bank](../../Games/TinyFarm/TinyFarm/Assets/Music/Village/README.md) and renders through the same part preparation, room and mixer for playback and export. TinyFarm uses the M7 arrangements below. The desk adds the M8 solo tracks to the concert versions by default.

| Season | Movement | Meter | Quarter BPM | Listen for |
| --- | --- | --- | ---: | --- |
| Spring | Rain on the Footbridge | 6/8 | 99 | Flute over rolling piano, answered by clarinet |
| Summer | Market Day Reel | 4/4 | 138 | The same first six eighths lead into a fiddle turn over accordion and hand percussion |
| Autumn | Orchard at Dusk | 3/4 | 86 | The theme in D minor and a cello taking the middle verse |
| Winter | Snow in the Bell Tower | 4/4 | 78 | Celesta doubles the note lengths, reverses the phrase, then returns over a final major chord |

`MusicTone.Percussion` reserves General MIDI channel 10. Write absolute MIDI pitches for kit keys. One kit track can sound multiple keys together at the same pan. Conflicting simultaneous pan, repeated overlapping keys or another kit track produce MUS2004. Melodic parts retain the other 15 channels.

```powershell
dotnet run -c Release --project tools/Musica.Studio -- --render artifacts/local/musica/suite
dotnet run -c Release --project tools/Musica.Studio -- --smoke artifacts/local/musica/desk-check
```

The first command exports four sets of WAV, MIDI and MIR files without a sound device. The second opens a native window, checks actions through Machina, compares a solo export to the mixer, saves screenshots, exercises Windows audio playback and closes. It requires an output device.

## M7 · Adaptive arrangements

TinyFarm plays the Willowmere Suite by default. To hear the [director](../../Games/TinyFarm/TinyFarm/WillowmereMusic.cs) respond to a scripted walk, run the following command from the repository root.

```powershell
dotnet run -c Release --project Games/TinyFarm/TinyFarm -- --render-willowmere artifacts/local/musica/m7
```

The 92-second WAV goes through the game Music bus. The accompanying TSV records request times and exact entry frames. The preview waits for each requested season to finish preparing before it resumes rendering. In play, the old movement continues until the new one is ready.

| Request | Listen for |
| --- | --- |
| 0–17 s | Spring on the farm, celesta in the rain by the water, then village bustle |
| 17–25 s | The fair enters at bar 17 with an accordion accompaniment |
| 25–47 s | Summer in the square, a quieter room, then the fair |
| 47–69 s | Autumn in the woods, evening in the cellar and the burrow entrance |
| 69–92 s | Winter snowfall and a quiet homecoming |

### Within Earshot

```powershell
dotnet run -c Release --project Games/TinyFarm/TinyFarm -- --render-neighbours artifacts/local/musica/neighbours
```

**Six-Greetings.wav** repeats bars 9–12 of spring in the square. The first pass has no visitors.
Each subsequent pass features one close friend beside you. Listen for the call slightly left and
the answer slightly right.

| Start | Villager | Call | Friendship answer |
| --- | --- | --- | --- |
| 0:08 | Ada | Plucked low and high notes turn like the mill wheel | Piano fills the gaps |
| 0:16 | Bram | A low accordion pickup opens into a tavern tune | Clarinet settles back home |
| 0:23 | Nell | Three spaced ferry bells | Flute underneath the bells |
| 0:31 | Elias | Clarinet tumbling downriver | Piano climbing against the current |
| 0:39 | Mara | A flute turn that opens into a long note | Fiddle replies an octave below |
| 0:47 | Sela | Two short fiddle calls and a leap | Plucked strings on the offbeats |

**At-Brams-Table.wav** holds two bars constant so you can hear distance and friendship separately.
The first three passes move from distant to near to beside Bram, all at zero points. Stay beside
him for the last three passes at 8, 16 and 24 points. Listen for the clarinet at 0:12.

**Within-Earshot.wav** scripts encounters through the game director and Music bus. At 0:05 Ada
approaches. At 0:15 she becomes a friend and at 0:22 a close friend. Bram joins at 0:29.
At 0:36 both leave. Follow Sela into summer, Mara and Elias into autumn, then Nell into winter.
At 1:27 listen for Nell and Elias at the fair with both East Lane families. At 1:40 the visitors
move out of range while East Lane keeps playing. All three previews include TSV cue sheets.

[VillageCompany](../../Games/TinyFarm/TinyFarm/VillageCompany.cs) follows the scheduled actors in
the player's scene. The six-tile outer band carries a distant call. Within three tiles you can hear
the answer from 8 friendship points, stronger at 16 and at full strength at 24. The call is clearest
within interaction range. The two nearest play, with the conversation partner taking priority and
the second player at 48% gain. Changes enter on the next beat with an eighth-note fade, even at the
fair. The [native friendship tour](../../Games/TinyFarm/Playtests/friends-native.json) checks the
audible arrangement after conversation and gifts.

[WillowmereNeighbours](../../Games/TinyFarm/TinyFarm/WillowmereNeighbours.cs) resolves the two-bar
phrases against each seasonal chord chart. A separately compiled score gives the twelve parts their
own MIDI channels. PreparedMovement renders them dry up front and shares the transport with the suite
and recorded take. This trades memory for instant access to every voice without synthesis during playback.

### East Lane · Household counterpoint

```powershell
dotnet run -c Release --project Games/TinyFarm/TinyFarm -- --render-east-lane artifacts/local/musica/east-lane
```

**Four-Springs.wav** repeats the same eight bars in the square. Compare the original ensemble at 0:00, Iona at 0:15, Corin at 0:30 and both at 0:45. Each excerpt goes through the adaptive mixer at the same starting bar. **A-Year-on-East-Lane.wav** runs a continuous scripted journey through TinyFarm's Music bus. The accompanying TSV files give exact cue times.

| Time in the journey | Listen for |
| --- | --- |
| 0:00–0:29 | The original village, then Corin at bar 5 and Iona at bar 9 while the harp rests |
| 0:29–0:44 | The fair enters at bar 17 with both signatures and accordion |
| 0:44–0:58 | Summer in Iona's cottage, then the full square |
| 0:58–1:14 | Autumn in Corin's cottage, then rain by the river |
| 1:14–1:51 | Winter in the woods and a final fair in the snow season |

[EastLaneDuet](../../Games/TinyFarm/TinyFarm/EastLaneDuet.cs) writes two parts against the current season's harmonic chart. The celesta climbs 1–3–5 and folds back to 3. The cello falls a fifth from 5 to 1, then lifts to 3. Each plays its signature at bars 1 and 17. Between those statements, the Dominatus players choose pitches using their own melodic histories and each other's sounding notes. The duet is computed once during movement preparation. The game can bring either line into the mix at any bar, in either order, without changing the other player's notes.

[TinyFarmLane.MovedIn](../../Games/TinyFarm/TinyFarm.Core/TinyFarmLane.cs) determines which parts are available. Scaffolding is silent. Either project for a given house unlocks the same voice two dawns after payment. Loading an earlier save restores that stage's ensemble. Each cottage features its resident, the woods favour Iona, and the river favours Corin. The square and fair ease back some of the accompaniment when both play. The [native East Lane tour](../../Games/TinyFarm/Playtests/lane-native.json) checks these arrangement changes on the actual restoration route.

### Author an adaptive cue

```csharp
var movement = new PreparedMovement(compiled);
var village = new MusicArrangement("Square", movement, _ => .85f);
var home = new MusicArrangement("Home", movement, part => part == "Piano" ? .8f : .3f);
var player = new AdaptiveMusic(village);
var voice = context.Audio.PlayMusicSource(new("visit"), new("village"), player);

// On entering a house, preserve the playhead and fade for a quarter note.
player.Request(home, MusicBoundary.Bar, fade: Duration.Quarter);

// On leaving, jump to a named section at the next bar.
var reprise = compiled.Score.Sections!.Value[^1];
player.Request(village, MusicBoundary.Bar, entryBar: reprise.FirstBar);
```

[PreparedMovement](../../src/Aurelian/Aurelian.Musica/AdaptiveMusic.cs) renders immutable stereo stems at load time. A processing callback can add a room to each written stem while preserving frame counts. A movement retains the score structure and PCM. Its beat, bar and section grids use absolute rounded frame positions, with compound eighth-note meters grouped in threes. Prepare new movements on a worker if rendering would interrupt play. All movements in one player must share an output rate.

Issue requests on the same update thread that pulls the audio. The most recent pending request wins, and requesting the current arrangement again cancels a pending exit. An arrangement change normally preserves phase and ramps the named parts. An explicit entry bar or new movement starts a new playhead and overlaps the outgoing audio for 125 ms. Stop the returned voice to detach the player. Music volume, master volume, mute and bus pause still apply. [LiveMixer](../../src/Aurelian/Aurelian.Audio.Live/README.md) supplies the sample transport. The game owns its usual output backend.

The game reads the farm calendar at dawn, the player's venue, precipitation, evening from 18:00 and the actual fair programme. Entering the burrow uses the next beat. Other venue changes use the bar. The fair enters the final eight-bar section. Both extra parts follow the movement's harmonic changes. Droplets adds high celesta outdoors in rain or snow. Bunting adds accordion on festival days. No music state is serialized in the save.

The shell exposes `tinyfarm.music`, `tinyfarm.arrangement`, `tinyfarm.music-bar` and `tinyfarm.music-next` for [playtests](../../Games/TinyFarm/Playtests/willowmere-native.json). The shell's automated playtests use a null output backend. The standalone walk makes the bus output audible. Use `--first-ferry` to play the earlier recording experiment.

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

## M3 · The Accompanist

Write the changes once. Parts can share them while choosing their own registers, patterns and inversions within the constraints of the chart.

```csharp
using Aurelian.Audio;
using Aurelian.Musica;

var score = new Score("Frost", new Key(PitchClass.E, Mode.NaturalMinor), Meter.FourFour, 100, 4);
score.Section("Call", 2);
var answer = score.Section("Answer", 2);
score.SetHarmony(1, 6, new Change(4, 2), new Change(5, 2, ChordQuality.Major), 1);

var strings = score.Part("Strings", MusicTone.SteelString);
var range = new Voicing(43, 67).Pin(0, 47, 52, 55);
strings.Accompany(new Accompaniment(Pattern.Arpeggio, range, .55f, -.25f)
    .During(answer, Pattern.Block));
score.Part("Bass", MusicTone.Bass).Accompany(
    new Accompaniment(Pattern.Bass, new Voicing(31, 54), .45f));
var music = MusicCompiler.Compile(score);
File.WriteAllBytes("Frost.mid", music.ToMidi());
```

- `SetHarmony` resolves scale degrees 1–7 immediately. Each change defaults to one bar and a diatonic triad. A length in quarter beats may cross a bar line. Cover the entire score. Use `Quality` for suspensions, sevenths or borrowed chords, `Alteration` to move the root by a semitone and `Inversion` to require a particular lowest chord member (zero is the root).
- [VoiceLeading.Plan](../../src/Aurelian/Aurelian.Musica/VoiceLeading.cs) searches complete, strictly ascending voicings in the inclusive MIDI range. Choose three or four voices, using four for seventh chords. A fourth voice doubles a triad member. Pin a whole chord by zero-based change index. Dynamic programming minimizes motion, parallel perfect intervals and distance from the register center over the whole chart. It can anticipate a later pin. There is no cost for the transition from the end back to bar one.
- [Patterns](../../src/Aurelian/Aurelian.Musica/Accompaniment.cs) run once per change. The section at its attack selects the pattern. A custom `new Pattern("Echo", 4, [new Hit(0, 0, 3), new Hit(3, 2, 1, .7f)])` divides a change into four equal steps. Hit arguments give onset step, voice from the bottom, gate in steps and velocity. `Hit.All`, `Hit.Root` and `Hit.Fifth` select the full chord or a particular member regardless of inversion. The bass pattern plays root and fifth. Use voice 0 for the realized bass instead.
- A part may also play authored notes or phrases. Follow a performed note's `Harmony.Slot` to `Score.Harmony` and the part's `Voicings`. `Hit` and `Voice` identify the pattern attack and realized pitch. Diagnostics `MUS1300–1304` cover chart duration, symbols, register settings, infeasible voicings and pattern errors.

### Spring II · Two Banks

In the Conductor’s Desk, open **Spring II** and select **Agents**. Click a cyan cello note to see which wind pitch the agent heard, the chosen note and its alternatives. Mute the cello to hear the original Spring arrangement, including the recorded harp. This study leaves the game soundtrack unchanged.

```powershell
dotnet run -c Release --project tools/Musica.Studio -- --spring-counterpoint artifacts/local/musica/counterpoint
```

The command exports the complete 24-bar mix, MIDI, MIR, recording edits and a decision trace. In `Two-Banks.wav`, hear the original opening at 0:00, cello alone at 0:15, flute and cello at 0:30 and the full study at 0:45. Only the mixer controls change between the excerpts.

[SpringCounterpoint](../../Games/TinyFarm/TinyFarm/WillowmereSuite.cs) gives the cello an independent rhythm, register targets, dynamics and a few required chord members. Listen for three even bows against two dotted beats in the bridge. [Duet.Answer](../../src/Integrations/Aurelian.Musica.Dominatus/Duet.cs) compiles the existing score, follows a single line selected from its written notes and asks the same Dominatus player as Rooks to choose pitches for the reply. The clarinet carries the tune in bars 9–12 and the flute leads elsewhere. Only the cello line is generated.

The player hears the lead at each attack, including non-chord tones, simultaneous entries and rests. It does not look ahead for changes under a held note. Audition sustained intervals and adjust the rhythm or targets before applying expressive timing. Select a monophonic passage, since overlapping lead notes would leave the partner pitch ambiguous.

### The Rooks of February · an experiment in counterpoint

```powershell
dotnet run -c Release --project Games/TinyFarm/TinyFarm -- --render-rooks artifacts/local/musica/m3
```

[FebruaryRooks.cs](../../Games/TinyFarm/TinyFarm/FebruaryRooks.cs) writes 40 bars in E minor at 100 BPM. The two leads have separate rhythms, rests, register curves and a fixed final chord member. The compiler supplies a bass and third guitar. Listen at 38.4 seconds for eight bars of unaccompanied duet, then at 57.6 for the return of the bass and rolling chords. Each take exports WAV, MIDI, MIR and four aligned WAV stems in the order Reed, Rook, Ground and Lattice.

[Duet.Generate](../../src/Integrations/Aurelian.Musica.Dominatus/Duet.cs) is an optional offline integration. Core Musica has no Dominatus dependency. The integration needs the sibling Dominatus checkout used by TinyFarm. Generate against the final chart before placing the returned decisions into ordinary bars. Changing the harmony later requires regenerating those notes.

Each [Dominatus player](../../src/Integrations/Aurelian.Musica.Dominatus/VoiceBrain.cs) scores up to eight candidates per cue. The two ranges are disjoint. The lower voice chooses first on simultaneous attacks. Permitted ornaments must approach and leave a scale tone by step, with a feasible chord tone at the following attack. The agent weighs melodic motion, recovery after leaps, the partner's sounding pitch and contrary motion. The decisions JSON records each observation's cue, partner pitch, candidate scores and winner.

| Take | Pitch policy | Immediate repeats | Eighths in thirds or sixths |
| --- | --- | ---: | ---: |
| Unsuffixed | Players hear one another | 11 | 152 |
| `-soloists` | Same agents, partner hidden | 3 | 100 |
| `-control` | Nearest chord member to the contour | 119 | 107 |

Counts use the two lead lines only. Compare consecutive attacks within each line for repeats. Of 320 eighths, both leads sound for 287. Count intervals of 3, 4, 8 or 9 semitones modulo the octave. Hearing the partner changed 108 of 307 choices compared with isolated players. All 307 decisions agree with picking the first maximum from their recorded scores. This tests a local utility policy. The author still supplies form and rhythm, and the players cannot revise earlier choices to improve a later cadence.

## M4 · Expressive performance

Interpret a compiled score as many times as you like. The same pitches, note IDs, authored offsets, phrase origins, harmony and part assignments survive each take.

```csharp
var plan = new PerformancePlan(Seed: 941, Gain: .95f, VelocityKnee: .86f)
    .Conduct(
        new Gesture(1, Gain: .8f),
        new Gesture(2, Gain: 1.1f, DelayMs: -40),
        new Gesture(4, Gain: .82f, DelayMs: 115, Gate: .9f))
    .ForPart("Strings", new Feel(
        DelayMs: 12, TimingMs: 7, Dynamics: .06f, Accent: .08f,
        Swing: .52f, StrumMs: 24, Guitar: new GuitarStyle(Warmth: .6f)));

var take = music.Perform(plan); // Uses the four-bar Frost example above.
File.WriteAllBytes("Frost-live.mid", take.ToMidi());
var stringsClip = take.PreparePart("Strings", new("frost.live.strings"));
```

- `Conduct` controls the ensemble. `ForPart` takes a player feel and an optional second set of gestures. Give points in increasing order. The bar starts at one and the optional offset counts quarter notes from zero. Values ease between points and hold outside their span. Delays add, gain and gate multipliers multiply. A rising delay slows a passage. A constant delay places it behind the beat.
- `TimingMs` bounds seeded jitter per attack group. `Dynamics` sets fractional velocity variation. The stream belongs to the named part. `Accent` favors the downbeat and then quarter beats. `Swing` places the offbeat within each quarter, with .5 straight. `StrumMs` spreads a chord from bottom to top, or in reverse for negative values. Dense passages limit jitter and strum to protect attack order.
- `Gate` changes how long a note rings. Existing loop tails can wrap. An ordinary gate stays inside the piece. The total duration stays fixed. `VelocityKnee` defaults to 1. Lower it to ease strong accents toward the ceiling.
- [ExpressionPass](../../src/Aurelian/Aurelian.Musica/ExpressionPass.cs) keeps `Position` in written time. Interpretations change `Start`, `Gate` and `Velocity` in performance MIR and rebuild the events. Moved times use 96,000 units per quarter. The MIDI file bakes timing into note ticks at the original tempo, keeping section markers on the written grid. `Expression` stores the original gate and velocity. Reapplying a plan starts from the written material. An empty plan restores it.
- `GuitarStyle` supplies renderer-specific touch. Connected steps can use a softer attack. A change of position can put a quiet scrape just before the note. Long upper notes can take delayed vibrato. These timbral details are audible in PCM and inspectable in MIR. General MIDI receives the performance timing and dynamics. Diagnostics `MUS1400–1402` cover player settings, curves and collapsed or reversed attacks.

### Listen to the same score twice

```powershell
dotnet run -c Release --project Games/TinyFarm/TinyFarm -- --render-performances artifacts/local/musica/m4
```

[GuitarPerformances.cs](../../Games/TinyFarm/TinyFarm/GuitarPerformances.cs) interprets both studies. Each pair uses the same compiled notes and room. Compare the unsuffixed WAV to `-original.wav`, or listen to individual numbered stems. Each version also exports MIDI and MIR. The original takes reproduce the M2 duet and M3 listening agents. These are offline previews and leave the game's soundtrack unchanged.

- In *The Rooks of February*, try 0:38–0:58. Listen for the emphasis moving between the two exposed lines. At 1:17, the returning accompaniment rolls its block chords.
- In *The Ash Beneath the Mere*, listen through 1:16–1:40. The thumb pushes the sixteenths forward and the pair waits before the half-speed reprise.

## M5 · Instrument banks

Load the [Orchard bank](../../Games/TinyFarm/TinyFarm/Assets/Music/Orchard/README.md) once. Bind sounds to a compiled take by tone, then override individual parts by name. This example continues the M4 Frost score.

```csharp
var bank = InstrumentBank.Load("Games/TinyFarm/TinyFarm/Assets/Music/Orchard/Orchard.json");
var arranged = take.WithInstruments(bank,
    new InstrumentBinding(MusicTone.SteelString, "Steel"),
    new InstrumentBinding(MusicTone.SteelString, "Cedar", Part: "Strings", Gain: .95f),
    new InstrumentBinding(MusicTone.Bass, "FingerBass"));

var guitar = arranged.PreparePart("Strings", new("frost.nylon"));
File.WriteAllBytes("Frost-nylon.mid", arranged.ToMidi());
File.WriteAllText("Frost-nylon.mir.json", arranged.Inspect());
```

Unassigned tones keep the original synthesis. Each call to `WithInstruments` replaces the assignments. Passing the bank without bindings clears them. Applying a new performance to an arranged score reselects the recordings using the new velocities and attack order. The original score stays unchanged.

- [InstrumentBank](../../src/Aurelian/Aurelian.Audio/InstrumentBank.cs) accepts a JSON manifest and sibling mono or stereo 16-bit PCM WAVs. Alternatively pass a typed `BankDefinition` and WAV byte resolver to `InstrumentBank.Create`. Decoding is eager and shared by filename within a bank. Keep the bank alive for reuse. No file reads occur during playback.
- A patch has a name, source file, zero-based General MIDI program, attack and release times in milliseconds, gain and regions. A region names a slice with a zero-based start and length in source frames. The root key plays at recorded pitch plus the cents correction. Key and velocity limits are inclusive. Velocity uses the same 1–127 conversion as MIDI export.
- Identical key and velocity windows alternate in manifest order per player, key and layer. Partial overlaps are rejected. Invalid routes raise `MUS1500`. A missing region for a bound note raises `MUS1501` with the part and bar. Invalid bank data fails during loading.
- [Sample playback](../../src/Aurelian/Aurelian.Audio/SamplePlayback.cs) uses cubic interpolation and the existing fixed-duration stereo renderer. Use nearby roots and a suitable output rate to limit aliasing. Gate release fades inside the note. A one-shot can decay before the gate ends. Optional loop points are region-relative, with an exclusive end. Choose a seamless loop in the source waveform.
- Performance MIR includes the patch, source hash, region, variation, gain and program per bound note. MIDI carries program changes and the performed notes. The exact recorded sound requires the WAV render or the bank in Aurelian.

### Compare the instruments

```powershell
dotnet run -c Release --project Games/TinyFarm/TinyFarm -- --render-orchard artifacts/local/musica/m5
```

[The preview](../../Games/TinyFarm/TinyFarm/OrchardBank.cs) keeps M4 timing, expression and room fixed for both studies. The `-m4` mix uses the synthesizer. The unsuffixed mix uses sampled steel strings with fingered electric bass where present. The `-cedar` mix switches the lower guitar to nylon. Each take exports WAV, aligned stems, MIDI and MIR. Instrument gains are balanced for comparison. The game soundtrack is unchanged.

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

[Recording tests](../../tests/Aurelian/Aurelian.Musica.Tests/RecordingTests.cs) cover cut boundaries, muting, malformed assets and callback allocation. [Willowmere tests](../../Games/TinyFarm/TinyFarm.Core.Tests/WillowmereMusicTests.cs) exercise the actual seasonal assets, festival entries, room changes, saves and reloads.
