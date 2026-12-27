# Village

The [Willowmere Suite](../../../WillowmereSuite.cs) plays eleven patches from a single 24 kHz mono PCM16 atlas. The 111 regions in [Village.json](Village.json) identify the individual recordings by filename stem or the generated instrument and MIDI root. Each attack uses one velocity layer. Sustains decay or end naturally within three seconds.

## Sources

* [VSCO 2 Community Edition](https://github.com/sgossner/VSCO-2-CE/tree/52ceb8232052f43e60090dbdccc6eff7d0252ac2) provides the winds, bowed strings, pizzicato and kit. Sam Gossner and Simon Dalzell recorded the samples and Elan Hickler of Soundemote cut them. See [VSCO-LICENSE.txt](VSCO-LICENSE.txt).
* The piano uses the second velocity layer of [Meta Open Sound piano v1.0.1](https://github.com/facebookincubator/Meta-open-sound/releases/tag/meta-piano-v1.0.1). See [Piano-LICENSE.txt](Piano-LICENSE.txt).
* The [cooker](../../../../Tools/build_village.py) generates accordion, celesta and bells from detuned reeds and decaying partials.

## Rebuild

The checked-in atlas runs offline. To recook, prepare a directory with the extracted piano OGG files under `meta-piano/ogg`. For each other recorded patch, put the WAVs named in its manifest regions under a folder named exactly like the patch. Use the VSCO folders below to disambiguate filenames.

| Patch | VSCO path fragment |
| --- | --- |
| Flute | Flute/susNV |
| Clarinet | Clarinet/susLong |
| Fiddle | Solo Violin/Arco Vib |
| Cello | Cello Section/susvib |
| Pizzicato | Cello Section/pizzT |
| Violas | Viola Section/susvib |
| Drums | VSCO 1 Percussion |

Run `python Games/TinyFarm/Tools/build_village.py <directory>` from the repository root with NumPy and FFmpeg installed. The cooker adjusts the source octave convention, trims leading silence and slow attacks, levels the recordings, tapers the tails and assigns nearest-root ranges. The kit maps GM keys 36, 54, 60, 61 and 82 directly, alternating tambourine and shaker takes.
