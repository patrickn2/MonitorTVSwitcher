using MonitorTVSwitcher.Services;
using Xunit;

namespace MonitorTVSwitcher.Tests;

public class AltTabServiceTests
{
    [Fact]
    public void Open_sends_alt_tab_and_marks_active()
    {
        int opens = 0;
        var service = new AltTabService(() => opens++, () => { });

        service.Open();

        Assert.True(service.IsActive);
        Assert.Equal(1, opens);
    }

    [Fact]
    public void Open_while_active_does_not_send_again()
    {
        int opens = 0;
        var service = new AltTabService(() => opens++, () => { });

        service.Open();
        service.Open();

        Assert.True(service.IsActive);
        Assert.Equal(1, opens);
    }

    [Fact]
    public void Close_sends_alt_up_and_marks_inactive()
    {
        int opens = 0;
        int closes = 0;
        var service = new AltTabService(() => opens++, () => closes++);

        service.Open();
        service.Close();

        Assert.False(service.IsActive);
        Assert.Equal(1, opens);
        Assert.Equal(1, closes);
    }

    [Fact]
    public void Close_when_inactive_does_nothing()
    {
        int closes = 0;
        var service = new AltTabService(() => { }, () => closes++);

        service.Close();

        Assert.False(service.IsActive);
        Assert.Equal(0, closes);
    }
}
