using System.Collections.Immutable;
using Aurelian.Audio;

namespace Aurelian.Musica;

/// <summary>Place a passage on a one-based score bar. SourceFrame is zero-based, before interleaving.</summary>
public sealed record RecordingRegion(int Bar, int Bars, int SourceFrame = 0, float Gain = 1,
    int FadeInMs = 5, int FadeOutMs = 80);

public sealed record RecordingEdit(RecordingRegion Region, int StartFrame, int Frames,
    int FadeInFrames, int FadeOutFrames);

/// <summary>Reproducible edit list, independent of the note MIR and source PCM.</summary>
public sealed record RecordingSheet(string Track, string Asset, string ContentHash, string Credit,
    string Title, string Key, string Meter, int Bpm, int SampleRate, ImmutableArray<RecordingEdit> Edits);

public sealed record PreparedRecording(RecordingSheet Sheet, float[] Samples);

/// <summary>A single take on the score's clock. Edits are cuts, never implicit retuning or time stretching.</summary>
public sealed record Recording(string Track, AudioClipResource Source, string Credit,
    Key? Key, Meter Meter, int Bpm, ImmutableArray<RecordingRegion> Regions)
{
    public PreparedRecording Prepare(CompiledScore music, int sampleRate = 48000,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(music);
        ArgumentNullException.ThrowIfNull(Source);
        cancellationToken.ThrowIfCancellationRequested();
        var score = music.Score;
        if (string.IsNullOrWhiteSpace(Track) || score.Parts.Any(part => part.Name == Track))
        {
            throw new MusicDiagnosticException("MUS1601", "Expected a distinct recording track name.", Track);
        }
        if ((Key.HasValue && Key.Value != score.Key) || Meter != score.Meter || Bpm != score.Bpm)
        {
            throw new MusicDiagnosticException("MUS1602", "Take key, meter or tempo does not match the score.", Track);
        }
        if (sampleRate <= 0 || Source.SampleRateHz != sampleRate || Source.Channels is not (1 or 2) ||
            Source.FrameCount <= 0 || Source.Samples.LongLength % Source.Channels != 0 ||
            Source.Samples.LongLength / Source.Channels != Source.FrameCount ||
            string.IsNullOrWhiteSpace(Source.Id.Value) || string.IsNullOrWhiteSpace(Source.ContentHash) ||
            string.IsNullOrWhiteSpace(Credit))
        {
            throw new MusicDiagnosticException("MUS1603", "Expected credited mono or stereo PCM at the output rate.", Track);
        }
        if (Regions.IsDefaultOrEmpty)
        {
            throw new MusicDiagnosticException("MUS1604", "Expected at least one recording region.", Track);
        }

        int BarFrame(int index) => music.FrameAt(score.Meter.BarLength * index, sampleRate);
        var edits = ImmutableArray.CreateBuilder<RecordingEdit>(Regions.Length);
        int nextBar = 1;
        foreach (var region in Regions)
        {
            if (region.Bar < nextBar || region.Bar > score.Bars || region.Bars < 1 ||
                region.Bars > score.Bars - region.Bar + 1)
            {
                throw new MusicDiagnosticException("MUS1604",
                    "Regions must be ordered, disjoint and within the score.", Track, region.Bar);
            }
            nextBar = region.Bar + region.Bars;
            int start = BarFrame(region.Bar - 1);
            int frames = BarFrame(nextBar - 1) - start;
            long attack = (long)region.FadeInMs * sampleRate / 1000;
            long release = (long)region.FadeOutMs * sampleRate / 1000;
            if (region.SourceFrame < 0 || region.SourceFrame > Source.FrameCount - frames ||
                region.Gain is not (> 0 and <= 4) || attack < 2 || release < 2 || attack + release > frames)
            {
                throw new MusicDiagnosticException("MUS1605",
                    "Check source bounds, gain (0, 4] and two non-overlapping fades of at least two frames.", Track, region.Bar);
            }
            edits.Add(new RecordingEdit(region, start, frames, (int)attack, (int)release));
        }

        var sheet = new RecordingSheet(Track, Source.Id.Value, Source.ContentHash, Credit, score.Title,
            Key is { } key ? $"{key.Tonic} {key.Mode}" : "Unpitched", Meter.ToString(), Bpm, sampleRate, edits.MoveToImmutable());
        var samples = new float[checked(music.FrameAt(music.Length, sampleRate) * 2)];
        foreach (var edit in sheet.Edits)
        {
            Write(edit, samples, cancellationToken);
        }
        return new PreparedRecording(sheet, samples);
    }

    private void Write(RecordingEdit edit, float[] output, CancellationToken token)
    {
        int source = edit.Region.SourceFrame * Source.Channels;
        int target = edit.StartFrame * 2;
        for (int i = 0; i < edit.Frames; i++)
        {
            if ((i & 4095) == 0)
            {
                token.ThrowIfCancellationRequested();
            }
            float gain = edit.Region.Gain;
            if (i < edit.FadeInFrames)
            {
                gain *= i / (float)(edit.FadeInFrames - 1);
            }
            else if (i >= edit.Frames - edit.FadeOutFrames)
            {
                gain *= (edit.Frames - 1 - i) / (float)(edit.FadeOutFrames - 1);
            }
            float left = Source.Samples[source] * gain;
            float right = Source.Samples[source + Source.Channels - 1] * gain;
            if (!float.IsFinite(left) || !float.IsFinite(right))
            {
                throw new MusicDiagnosticException("MUS1606", "Non-finite audio sample.", Track, edit.Region.Bar);
            }
            output[target++] = left;
            output[target++] = right;
            source += Source.Channels;
        }
    }
}
