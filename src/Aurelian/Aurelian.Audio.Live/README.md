# Aurelian.Audio.Live

A small .NET 10 library for device-driven playback of aligned stereo stems. The mixer is portable and has no package dependencies. An optional Windows output drives it directly from WASAPI. Musica Studio uses the mixer for both the live desk and WAV export. Aurelian's game runtime continues to own game voices, buses and cues.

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

## Low-latency playback on Windows

```powershell
dotnet run --project tools/Musica.Studio -c Release
dotnet run --project tools/Musica.Studio -c Release -- --exclusive
```

The desk opens shared WASAPI on first play. It requests the minimum engine period on the default multimedia endpoint and renders one period ahead. This path needs stereo float at 48 kHz. The desk falls back to WaveOut if the endpoint cannot open in that format.

**Exclusive mode interrupts other apps on the same endpoint.** The desk opens it ahead of the first Play and keeps it open across pauses. Close the desk to release it. The device must support exclusive stereo PCM32 at 48 kHz. Studio attenuates its exclusive monitor by about 30 dB because Windows software volume controls may be bypassed. Exports keep the original levels. A failed exclusive open reports an error.

```csharp
// Windows only. The caller owns the output and the source levels.
using var output = new WasapiOutput(player.Render, exclusive: true);
player.TryPlay();
// Keep output alive while posting controls. Check output.Failure on the control thread.
```

The exclusive path uses a dedicated MMCSS Pro Audio thread. A one-shot high-resolution timer requests a wake after 750 µs. At each wake it asks the driver for actual queue padding and renders only the deficit to 224 frames (4.67 ms). The driver can grant a larger buffer without forcing a full buffer of latency. The output copies from preallocated scratch memory and keeps the stream running through silence. No spin loop, global timer changes or process-wide GC settings are needed by the device. The caller must fill every sample, keep work bounded and dispose from outside the render thread.

### Reproduce the 5 ms experiment

```powershell
dotnet run --project tools/Musica.Studio -c Release -- --latency-check shared
dotnet run --project tools/Musica.Studio -c Release -- --latency-check exclusive
```

Each command plays two quiet 10-second excerpts of the six-stem *Market Day Reel*. The isolated process first uses ordinary GC, then a bounded 16 MiB no-GC region. Each pass warms up for 750 ms. The producer posts unscheduled mix, pause and resume commands. The observer associates each applied command with its first submitted packet. A resume must follow silence and actually produce a signal. Test attenuation is about 36 dB.

The estimate starts immediately before posting the command. After release, WASAPI supplies a paired stream position and performance-counter timestamp. Add the unplayed frame duration to that timestamp and subtract the command time. Convert position using the reported clock frequency, which can differ from the source sample rate. For Play, add the offset to the first frame above 0.00001 before attenuation. See [IAudioClock.GetPosition](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudioclock-getposition) and [IAudioClient.GetCurrentPadding](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudioclient-getcurrentpadding).

The exclusive check fails on any response over 5 ms or an observed empty queue. Both modes check clock progress against wall time, packet budgets, control delivery and managed render allocations. Shared mode consumes a period at a time, so zero padding on a shared wake is normal. These checks cannot detect every downstream glitch.

### Observed results

Windows 11 Pro build 26300, Ryzen 7 7700X, .NET 10 Release, Headphones (High Definition Audio Device), 48 kHz stereo. The exclusive driver granted 512 frames. The shared engine granted a 128-frame period and 280-frame capacity. Times below are in milliseconds.

| Output | GC | Controls | Control p50 | Control p99 | Control max | Resumes | First signal max | Render + submit p99 |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Shared | Ordinary | 632 | 7.0740 | 8.5966 | 8.6394 | 79 | 8.5906 | 0.0103 |
| Shared | Guarded | 631 | 7.0927 | 8.5986 | 8.6113 | 79 | 8.5343 | 0.0101 |
| Exclusive | Ordinary | 643 | 3.8668 | 4.6748 | 4.6814 | 80 | 4.6767 | 0.0165 |
| Exclusive | Guarded | 640 | 3.6421 | 4.6734 | 4.6820 | 80 | 4.6750 | 0.0168 |

An initial 168-frame exclusive trial failed. A 4.51 ms scheduling gap drained its 3.5 ms queue. Raising the target to 224 frames and using high MMCSS task priority left the queue nonempty across 19,702 measured refills, including a 4.513 ms wake gap. The smallest observed remaining lead at submission was just 0.126 ms. Both exclusive windows reported zero process allocations and zero GC pause time. All four runs reported zero managed render allocations.

These are **warm control-to-output-clock estimates**. They exclude device opening, input scanning, UI delivery, converter and acoustic delay. A physical loopback or external measurement is needed for end-to-end latency. The short runs do not establish a worst-case scheduling bound, performance under GC pressure or a benefit from disabling GC.

## Mixer and historical WaveOut verification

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
