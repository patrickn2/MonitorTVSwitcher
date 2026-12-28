using System.Text;
using MonitorTVSwitcher.Services;
using Xunit;

namespace MonitorTVSwitcher.Tests;

public class FeedbackSoundTests
{
    [Fact]
    public void BuildMouseModeChime_returns_valid_stereo_pcm_wav()
    {
        byte[] wav = FeedbackSound.BuildMouseModeChime(enabled: true);

        Assert.True(wav.Length > 44);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal("fmt ", Encoding.ASCII.GetString(wav, 12, 4));
        Assert.Equal(1, BitConverter.ToInt16(wav, 20)); // PCM
        Assert.Equal(2, BitConverter.ToInt16(wav, 22)); // stereo
        Assert.Equal(44100, BitConverter.ToInt32(wav, 24));
        Assert.Equal(16, BitConverter.ToInt16(wav, 34));
        Assert.Equal("data", Encoding.ASCII.GetString(wav, 36, 4));
        Assert.Equal(wav.Length - 44, BitConverter.ToInt32(wav, 40));
    }

    [Fact]
    public void BuildMouseModeChime_contains_audio_for_both_states()
    {
        byte[] enable = FeedbackSound.BuildMouseModeChime(enabled: true);
        byte[] disable = FeedbackSound.BuildMouseModeChime(enabled: false);

        Assert.Contains(enable.Skip(44), b => b != 0);
        Assert.Contains(disable.Skip(44), b => b != 0);
        Assert.NotEqual(enable, disable);
    }

    [Fact]
    public void BuildMouseModeChime_stays_clipped_within_pcm_range()
    {
        byte[] wav = FeedbackSound.BuildMouseModeChime(enabled: true);
        int max = 0;
        for (int i = 44; i + 1 < wav.Length; i += 2)
        {
            max = Math.Max(max, Math.Abs((int)BitConverter.ToInt16(wav, i)));
        }

        Assert.InRange(max, 8000, short.MaxValue);
    }
}
