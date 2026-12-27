# Orchard

This bank contains 84 recordings derived from the CC0 instrument collections in [Meta Open Sound](https://github.com/facebookincubator/Meta-open-sound). The original dedication accompanies the audio in [LICENSE.txt](LICENSE.txt). The source archives are the OGG releases for these three instruments.

| Patch | Source release | MIDI keys | Layers | Regions |
| --- | --- | --- | --- | ---: |
| Steel | [Meta Steel Guitar v1.0.1](https://github.com/facebookincubator/Meta-open-sound/releases/tag/meta-steel-guitar-v1.0.1) | 38–84 | Soft, medium, hard | 56 |
| Cedar | [Meta Nylon Guitar v1.0.1](https://github.com/facebookincubator/Meta-open-sound/releases/tag/meta-nylon-guitar-v1.0.1) | 38–83 | Finger, pick | 20 |
| FingerBass | [Meta Electric Bass v1.0.0](https://github.com/facebookincubator/Meta-open-sound/releases/tag/meta-electric-bass-v1.0.0) | 28–55 | Finger | 8 |

The three 32 kHz mono PCM16 WAVs concatenate individual attacks. Each region in [Orchard.json](Orchard.json) keeps the source filename stem. The bank uses a subset of recorded keys, trims the start and tail, adjusts level and estimates a pitch correction. The lowest guitar notes extend the E2 recording down to D2. Some medium steel notes alternate between string positions. All regions use natural decay.

## Rebuild

The game and preview use the included files directly. To rebuild, place the three original OGG ZIPs in `artifacts/local/musica/m5/source` and run this from the repository root.

```powershell
python Games/TinyFarm/Tools/build_orchard.py artifacts/local/musica/m5/source artifacts/local/musica/m5/rebuilt
```

The [builder](../../../../Tools/build_orchard.py) verifies the archive digests and uses Python, NumPy and FFmpeg. These assets were generated with NumPy 1.24.2 and FFmpeg 7.1.1. Other decoder or resampler versions can change the bytes.
