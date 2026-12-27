# Aurelian.Audio.Live

A small .NET 10 library for device-driven playback of aligned stereo stems. It has no package or device dependencies. Musica Studio uses it for both the live desk and WAV export. Aurelian's game runtime continues to own game voices, buses and cues.

## A two-track performance

```csharp
using Aurelian.Audio.Live;

// The caller keeps both interleaved stereo float buffers alive and immutable.
var player = new LiveMixer(48000, [piano, flute], capacity: 64);
TrackMix[] levels = [default, new(Muted: true)];
player.TryMix(levels);
player.TryPlay();

// Bring up the flute at the two-second mark, over exactly half a second.
levels[1] = new TrackMix(GainDb: -3, Balance: .25f);
if (!player.TryMix(levels, rampFrames: 24000, atFrame: 96000))
{
    throw new InvalidOperationException("Control queue full.");
}

// Inside the audio callback, using the device's destination span
player.Render(stereoOutput);
```

Prepare decoded, finite, equal-length stereo PCM at the device rate before starting. The player retains references to the input memory. Use ordinary arrays and never alias the destination. Keep decoding, logging, file access and UI work outside the callback.

## Timing and ownership

* One producer posts controls. One consumer renders. The constructor preallocates a bounded ring with one stereo gain pair per track per slot. Posting a mix copies the calculated gains into the ring, so the producer can immediately reuse the settings. No mixer locks, waits or per-callback allocations are required.
* `TryPlay`, `TryLocate` and `TryMix` return false when the queue is full. Invalid inputs and out-of-order timestamps throw before publication. Submit in ascending output-frame order. Simultaneous commands preserve insertion order. Untimed commands take effect at the next callback and cannot jump ahead of queued future controls.
* `RenderedFrames` advances through silence. `SourceFrame` stops on pause and wraps at the exclusive loop end. Ramps advance in source playback frames, continuing across loop boundaries. A command scheduled inside a buffer splits rendering at that frame. The callback snapshots the queue tail on entry. A late command takes effect at the first available frame and increments `LateCommands`. Leave the producer some lookahead.
* Gains range from −120 to +24 dB. Stereo balance runs from −1 to +1. Mute takes priority over solo. The output saturates at ±1. Optional edge fades taper both sides of the loop. Rendering never resamples or changes source data.

## Verification

```powershell
dotnet test tests/Aurelian/Aurelian.Audio.Live.Tests -c Release
dotnet run --project tools/Musica.Studio -c Release -- --live-check
```

The tests cover queue wraparound between two threads, full queues, invalid inputs, non-aligned automation, retargeting, pause, clipping and allocation counts. They compare identical performances across different buffer sizes.

The Windows probe plays *Market Day Reel* twice through WaveOut, once with normal GC and once with a bounded 16 MiB no-GC region. It warms the renderer and the device before measurement. A control thread posts a new mix every musical eighth note while the device renders. The probe records managed bytes around each mixer call, whole-process allocations, generation counts, total GC pause time, callback duration, start gaps and device progress. It checks wall time against the score and reports a failure if the runtime declines or breaks the guarded region.

The library leaves GC policy to the host. The controlled probe runs separately from the allocating desktop UI. Zero bytes in a mixer callback does not prevent collections elsewhere in the process. A successful run only covers the measured window. Driver buffering, OS scheduling and physical output latency require separate checks.

### Observed Windows run

On this machine, three 960-frame WaveOut buffers at 48 kHz sustained a 41.739 s movement. Each run delivered 2,087 callbacks with 191 scheduled mix changes, zero late commands, zero collections in every generation and zero reported GC pause time.

| Mode | Wall time | Mixer allocation | Process allocation | Render p99 | Render max | Max start gap |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Ordinary GC | 41.747 s | 0 B | 1,696 B | 24.4 µs | 1,285.9 µs | 29.29 ms |
| No-GC region | 41.730 s | 0 B | 0 B | 11.3 µs | 52.7 µs | 20.36 ms |

Both renders stayed inside the 20 ms buffer budget. Start gaps measure how the driver requested buffers. They don't measure speaker latency. A separate 240-frame attempt exceeded the 60 s timeout. A 480-frame run delivered the expected frames but showed gaps of about 40 ms, which motivated the wall-time check. These measurements establish the 960-frame case only. The guarded run followed the ordinary run, so timing differences cannot be attributed to GC policy.
