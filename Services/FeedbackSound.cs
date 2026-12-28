using System.Media;

namespace MonitorTVSwitcher.Services;

internal static class FeedbackSound
{
    private const int SampleRate = 44100;
    private const int Channels = 2;
    private const int BitsPerSample = 16;

    private static readonly object Gate = new();
    private static readonly Lazy<byte[]> EnableChime = new(() => BuildMouseModeChime(enabled: true));
    private static readonly Lazy<byte[]> DisableChime = new(() => BuildMouseModeChime(enabled: false));

    private static SoundPlayer? _player;
    private static MemoryStream? _stream;

    public static void PlayMouseMode(bool enabled)
    {
        byte[] wav = enabled ? EnableChime.Value : DisableChime.Value;
        try
        {
            lock (Gate)
            {
                _player?.Stop();
                _player?.Dispose();
                _stream?.Dispose();

                _stream = new MemoryStream(wav, writable: false);
                _player = new SoundPlayer(_stream);
                _player.Play();
            }
        }
        catch (Exception ex)
        {
            AppLog.Write($"Mouse feedback chime failed: {ex.Message}");
            try
            {
                SystemSounds.Asterisk.Play();
            }
            catch
            {
                // Sound is optional feedback; never let it break mouse control.
            }
        }
    }

    internal static byte[] BuildMouseModeChime(bool enabled)
    {
        // A soft major arpeggio rising when mouse mode turns on and falling when it
        // turns off. Each note is panned slightly and gets a gentle echo tail.
        Note[] notes = enabled
            ?
            [
                new(523.25f, 0.00f, 0.55f, 0.52f, -0.30f),
                new(659.25f, 0.085f, 0.55f, 0.52f, -0.10f),
                new(783.99f, 0.170f, 0.62f, 0.54f, 0.12f),
                new(1046.50f, 0.255f, 0.80f, 0.58f, 0.34f),
                new(261.63f, 0.255f, 0.80f, 0.20f, 0.00f)
            ]
            :
            [
                new(783.99f, 0.00f, 0.52f, 0.50f, 0.30f),
                new(659.25f, 0.085f, 0.52f, 0.50f, 0.10f),
                new(523.25f, 0.170f, 0.62f, 0.54f, -0.12f),
                new(392.00f, 0.255f, 0.82f, 0.56f, -0.34f),
                new(261.63f, 0.255f, 0.82f, 0.20f, 0.00f)
            ];

        const float tailSeconds = 0.30f;
        float totalSeconds = notes.Max(n => n.Start + n.Duration) + tailSeconds;
        int frames = (int)MathF.Ceiling(totalSeconds * SampleRate);
        var left = new float[frames];
        var right = new float[frames];

        foreach (var note in notes)
        {
            int startFrame = (int)MathF.Round(note.Start * SampleRate);
            int noteFrames = (int)MathF.Round(note.Duration * SampleRate);
            float leftPan = MathF.Cos((note.Pan + 1f) * MathF.PI / 4f);
            float rightPan = MathF.Sin((note.Pan + 1f) * MathF.PI / 4f);

            for (int i = 0; i < noteFrames && startFrame + i < frames; i++)
            {
                float t = i / (float)SampleRate;
                float envelope = NoteEnvelope(t, note.Duration);
                if (envelope <= 0f)
                {
                    continue;
                }

                float phase = 2f * MathF.PI * note.Frequency * t;
                float tone = (0.62f * MathF.Sin(phase))
                    + (0.24f * MathF.Sin(phase * 2f))
                    + (0.09f * MathF.Sin(phase * 3f))
                    + (0.04f * MathF.Sin(phase * 4f));
                float sample = tone * envelope * note.Amplitude;
                left[startFrame + i] += sample * leftPan;
                right[startFrame + i] += sample * rightPan;
            }
        }

        AddEcho(left);
        AddEcho(right);
        Normalize(left, right, 0.86f);

        return EncodePcm16Wav(left, right);
    }

    private static float NoteEnvelope(float t, float duration)
    {
        const float attack = 0.006f;
        const float release = 0.16f;
        if (t < 0f || t > duration)
        {
            return 0f;
        }

        float rampIn = t < attack ? t / attack : 1f;
        float remaining = duration - t;
        float rampOut = remaining < release ? MathF.Max(0f, remaining / release) : 1f;
        // Smooth the release edge so the tail fades without clicks.
        rampOut *= rampOut;
        float decay = MathF.Exp(-t / 0.28f);
        return rampIn * rampOut * decay;
    }

    private static void AddEcho(float[] samples)
    {
        const int delayFrames = 4630; // ~105 ms
        const float feedback = 0.26f;
        for (int i = delayFrames; i < samples.Length; i++)
        {
            samples[i] += samples[i - delayFrames] * feedback;
        }
    }

    private static void Normalize(float[] left, float[] right, float peakTarget)
    {
        float peak = 0f;
        for (int i = 0; i < left.Length; i++)
        {
            peak = MathF.Max(peak, MathF.Abs(left[i]));
            peak = MathF.Max(peak, MathF.Abs(right[i]));
        }

        if (peak <= 0.0001f)
        {
            return;
        }

        float scale = peakTarget / peak;
        for (int i = 0; i < left.Length; i++)
        {
            left[i] *= scale;
            right[i] *= scale;
        }
    }

    private static byte[] EncodePcm16Wav(float[] left, float[] right)
    {
        int frames = left.Length;
        int blockAlign = Channels * (BitsPerSample / 8);
        int dataSize = frames * blockAlign;

        using var memory = new MemoryStream(44 + dataSize);
        using var writer = new BinaryWriter(memory, System.Text.Encoding.ASCII, leaveOpen: true);

        writer.Write("RIFF"u8);
        writer.Write(36 + dataSize);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)Channels);
        writer.Write(SampleRate);
        writer.Write(SampleRate * blockAlign);
        writer.Write((short)blockAlign);
        writer.Write((short)BitsPerSample);
        writer.Write("data"u8);
        writer.Write(dataSize);

        for (int i = 0; i < frames; i++)
        {
            writer.Write(ToPcm16(left[i]));
            writer.Write(ToPcm16(right[i]));
        }

        writer.Flush();
        return memory.ToArray();
    }

    private static short ToPcm16(float sample)
    {
        // Soft saturation keeps the peaks warm instead of harsh.
        float shaped = MathF.Tanh(sample * 1.05f);
        shaped = Math.Clamp(shaped, -1f, 1f);
        return (short)MathF.Round(shaped * short.MaxValue);
    }

    private readonly record struct Note(float Frequency, float Start, float Duration, float Amplitude, float Pan);
}
