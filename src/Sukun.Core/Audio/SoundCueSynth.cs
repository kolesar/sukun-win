using System.Text;

namespace Sukun.Core.Audio;

public enum SoundCueKind
{
    [RawValue("nudge")] Nudge,
    [RawValue("eyeReset")] EyeReset,
    [RawValue("stretchStart")] StretchStart,
    [RawValue("phaseSwitch")] PhaseSwitch,
    [RawValue("stretchComplete")] StretchComplete,
    [RawValue("prayerPreReminder")] PrayerPreReminder,
    [RawValue("prayerEntered")] PrayerEntered,
}

/// <summary>
/// Synthesizes warm, gentle chimes as 16-bit PCM WAV in memory — no audio assets ship with the app.
/// The note tables and envelopes are ported one-to-one from the macOS <c>SoundCueService</c>.
/// </summary>
public static class SoundCueSynth
{
    private const double SampleRate = 44100.0;

    public static byte[]? Synthesize(SoundCueKind cue, SoundTheme theme, double gain = 0.55)
    {
        var notes = Table(cue, theme);
        if (notes is null) return null;

        var volume = Math.Clamp(gain, 0, 1);
        var totalDuration = (notes.Max(n => n.Start + n.Duration)) + 0.05;
        var frameCount = (int)(SampleRate * totalDuration);
        var pcm = new short[frameCount];
        var decayRate = theme == SoundTheme.SubtleTap ? 24.0 : 4.5;

        for (var i = 0; i < frameCount; i++)
        {
            var t = i / SampleRate;
            var sample = 0.0;
            foreach (var note in notes)
            {
                var localT = t - note.Start;
                if (localT < 0 || localT > note.Duration) continue;
                var attack = Math.Min(1.0, localT / 0.015);
                var decay = Math.Exp(-localT * decayRate);
                var fundamental = Math.Sin(2.0 * Math.PI * note.Frequency * localT);
                var harmonic = 0.22 * Math.Sin(2.0 * Math.PI * (note.Frequency * 2.0) * localT);
                sample += note.Amplitude * attack * decay * (fundamental + harmonic);
            }

            var clamped = Math.Clamp(sample * volume, -0.95, 0.95);
            pcm[i] = (short)(clamped * short.MaxValue);
        }

        return EncodeWav(pcm);
    }

    /// <summary>Peak-normalises an arbitrary PCM buffer (used for the prayer chime preview).</summary>
    public static byte[]? SynthesizePreview(SoundTheme theme, double gain = 0.55) =>
        Synthesize(SoundCueKind.Nudge, theme, gain);

    private static (double Frequency, double Start, double Duration, double Amplitude)[]? Table(
        SoundCueKind cue, SoundTheme theme)
    {
        switch (theme, cue)
        {
            case (SoundTheme.GentleChime, SoundCueKind.Nudge):
                return new[] { (523.25, 0.0, 0.45, 0.35), (659.25, 0.14, 0.55, 0.32) }; // C5 -> E5
            case (SoundTheme.GentleChime, SoundCueKind.EyeReset):
                return new[] { (659.25, 0.0, 0.32, 0.25), (783.99, 0.10, 0.38, 0.22) }; // E5 -> G5
            case (SoundTheme.GentleChime, SoundCueKind.StretchStart):
                return new[] { (440.0, 0.0, 0.40, 0.30), (554.37, 0.12, 0.45, 0.30), (659.25, 0.24, 0.65, 0.28) };
            case (SoundTheme.GentleChime, SoundCueKind.PhaseSwitch):
                return new[] { (587.33, 0.0, 0.26, 0.22), (739.99, 0.08, 0.32, 0.18) }; // D5 -> F#5
            case (SoundTheme.GentleChime, SoundCueKind.StretchComplete):
                return new[] { (587.33, 0.0, 0.35, 0.28), (880.0, 0.12, 0.65, 0.32) };
            case (SoundTheme.GentleChime, SoundCueKind.PrayerPreReminder):
                return new[] { (440.0, 0.0, 0.48, 0.26), (587.33, 0.16, 0.62, 0.26) }; // A4 -> D5
            case (SoundTheme.GentleChime, SoundCueKind.PrayerEntered):
                return new[] { (392.0, 0.0, 0.55, 0.28), (587.33, 0.18, 0.60, 0.26), (783.99, 0.36, 0.85, 0.24) };

            case (SoundTheme.GlassBell, SoundCueKind.Nudge):
            case (SoundTheme.GlassBell, SoundCueKind.StretchStart):
                return new[] { (587.33, 0.0, 0.85, 0.30), (1174.66, 0.0, 0.55, 0.10) };
            case (SoundTheme.GlassBell, SoundCueKind.EyeReset):
            case (SoundTheme.GlassBell, SoundCueKind.PhaseSwitch):
                return new[] { (783.99, 0.0, 0.42, 0.20) };
            case (SoundTheme.GlassBell, SoundCueKind.StretchComplete):
                return new[] { (659.25, 0.0, 0.60, 0.26), (987.77, 0.15, 0.75, 0.24) };
            case (SoundTheme.GlassBell, SoundCueKind.PrayerPreReminder):
                return new[] { (523.25, 0.0, 0.75, 0.24), (783.99, 0.14, 0.70, 0.18) };
            case (SoundTheme.GlassBell, SoundCueKind.PrayerEntered):
                return new[] { (440.0, 0.0, 0.85, 0.28), (659.25, 0.18, 0.85, 0.22), (880.0, 0.36, 0.95, 0.18) };

            case (SoundTheme.SubtleTap, _):
                return new[] { (480.0, 0.0, 0.14, 0.24) };

            case (SoundTheme.SystemGlass, SoundCueKind.Nudge):
            case (SoundTheme.SystemGlass, SoundCueKind.PrayerEntered):
                return new[] { (987.77, 0.0, 0.95, 0.16), (1318.51, 0.0, 0.80, 0.08) };
            case (SoundTheme.SystemGlass, _):
                return new[] { (1174.66, 0.0, 0.55, 0.14) };

            default:
                return null;
        }
    }

    private static byte[] EncodeWav(short[] samples)
    {
        var dataSize = samples.Length * sizeof(short);
        using var stream = new MemoryStream(44 + dataSize);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);

        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataSize);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);                       // PCM chunk size
        writer.Write((short)1);                 // PCM format
        writer.Write((short)1);                 // Mono
        writer.Write((int)SampleRate);
        writer.Write((int)(SampleRate * 2));    // Byte rate
        writer.Write((short)2);                 // Block align
        writer.Write((short)16);                // Bits per sample
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataSize);
        foreach (var sample in samples) writer.Write(sample);
        writer.Flush();
        return stream.ToArray();
    }
}
