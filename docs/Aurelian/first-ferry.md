# First Ferry · adaptive music in Aurelian

Walk from TinyFarm's farm to the riverside and into town with the experimental score enabled. Default launches use the [adaptive Willowmere Suite](musica.md#m7--adaptive-arrangements).

```powershell
dotnet run -c Release --project Games/TinyFarm/TinyFarm -- --first-ferry
```

To hear the same arrangement without a window or save, render the three 48 kHz stereo WAVs through the game mixer.

```powershell
dotnet run -c Release --project Games/TinyFarm/TinyFarm -- --render-first-ferry artifacts/local/willowmere-audio
```

**Farm.wav** plays the C# score. **Riverside.wav** plays the prepared OpenAI Sound recording at its in-game gain. **First-Ferry.wav** demonstrates the walk over two complete loops.

The same command exports `First-Ferry.mid` and `First-Ferry.mir.json` from [the C# composition](../../Games/TinyFarm/TinyFarm/FirstFerryComposition.cs). See [Musica](musica.md) to author parts using meters, scale degrees and written note values.

| Time | Scene | Listen for |
| --- | --- | --- |
| 0–8 s | Farm | A low pipe carries the tune over plucked chords and bass. |
| 8–16 s | Riverside | The recorded flute takes over an octave higher. |
| 16–32 s | Town | The mallet answers the flute. The plucked chords return under the recording. The shared clock wraps at 24 s. |
| 32–48 s | Farm | The flute gives way to the pipe and the melody resolves back to D. |

## Use the underlying renderer directly

[MusicScore](../../src/Aurelian/Aurelian.Audio/MusicScore.cs) renders notes into an ordinary stereo `AudioClipResource` at load time. Beat zero is the downbeat. Durations use quarter notes, pitch uses MIDI note numbers, velocity ranges from 0 to 1 and pan from −1 to +1. Chords are simultaneous notes. A note crossing the loop boundary rings through beat zero. This is a small synthesizer with four timbres. It has no MIDI file or device dependency.

```csharp
var score = new MusicScore(BeatsPerMinute: 90, Beats: 36);
var bells = score.Prepare(new("market.bells"),
[
    new(4.5, 1.85, 71, MusicTone.Mallet, .33f, .48f),
    new(5,   1.85, 74, MusicTone.Mallet, .48f, .48f),
    new(5.5, 1.85, 79, MusicTone.Mallet, .33f, .48f)
]);
context.AudioResources.Add(bells);
var river = context.AudioResources.LoadPcmWav(new("market.river"), path);
var music = context.Audio.PlayMusicLayers(new("market"),
[
    new(river.Id, .85f),
    new(bells.Id, 0)
]);
```

Keep the returned handle for the lifetime of the cue. On a scene change, call `music?.SetGains([.72f, 1], TimeSpan.FromSeconds(2))` once. Reissuing the command each frame would keep restarting the ramp. Dispose the handle when leaving the game. See [the four-part arrangement](../../Games/TinyFarm/TinyFarm/FirstFerry.cs) for the working example.

## Prepare the recording

1. Choose meter, tempo, key and a short chord chart first. First Ferry uses twelve bars of 3/4 at 90 BPM. The harmony is D G Bm A, D G A D, D G A D.
2. Generate an instrumental performance offline. For this take, OpenAI Sound was asked for a pastoral flute and fingerpicked guitar waltz with bass, a clear downbeat and no outro. Listen and check the actual chord changes and phrase lengths before writing the response. The flute leaves useful space after the opening figure in each four-bar group.
3. Use mono or stereo 16-bit PCM WAV for precise alignment. The shipped recording has a 4 dB cut around 860 Hz to soften the flute and 6 ms / 25 ms edge fades to smooth the join. All four parts have exactly 1,152,000 frames at 48 kHz. The mixer rejects mismatched lengths or rates. Matching lengths alone cannot correct tempo drift.
4. Leave headroom for overlap and sound effects. Audition the transitions and the seam while the recorded and synthesized parts play together. All four layers use one Music voice and about 35 MiB of resident float PCM. Prepare short loops outside the audio callback. No network or model runs in the game.

[The shell test](../../Games/TinyFarm/TinyFarm.Core.Tests/FirstFerryTests.cs) changes the player's scene, checks samples against the selected parts and verifies the first second repeats exactly after a complete circuit. [The score tests](../../tests/Aurelian/Aurelian.Audio.Synthesis.Tests/MusicScoreTests.cs) cover timing, pitch, pan, wrapping, resource identity and invalid input.
