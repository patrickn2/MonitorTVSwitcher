using MonitorTVSwitcher.Services;
using Xunit;

namespace MonitorTVSwitcher.Tests;

public class JoystickWatcherTests
{
    private static bool[] Buttons(params int[] pressed)
    {
        var buttons = new bool[32];
        foreach (int index in pressed)
        {
            buttons[index] = true;
        }

        return buttons;
    }

    [Fact]
    public void IsChordPressed_matches_exact_combination_regardless_of_order_or_duplicates()
    {
        Assert.True(JoystickWatcher.IsChordPressed([6, 4, 5], Buttons(4, 5, 6)));
        Assert.True(JoystickWatcher.IsChordPressed([5, 5, 6, 4], Buttons(4, 5, 6)));
    }

    [Fact]
    public void IsChordPressed_rejects_extra_buttons()
    {
        Assert.False(JoystickWatcher.IsChordPressed([6, 4, 5], Buttons(4, 5, 6, 7)));
    }

    [Fact]
    public void IsChordPressed_rejects_missing_buttons()
    {
        Assert.False(JoystickWatcher.IsChordPressed([6, 4, 5], Buttons(4, 5)));
        Assert.False(JoystickWatcher.IsChordPressed([6, 4, 5], Buttons(4, 5, 7)));
    }

    [Fact]
    public void IsChordPressed_rejects_empty_bindings()
    {
        Assert.False(JoystickWatcher.IsChordPressed([], Buttons()));
        Assert.False(JoystickWatcher.IsChordPressed([], Buttons(4)));
    }
}
