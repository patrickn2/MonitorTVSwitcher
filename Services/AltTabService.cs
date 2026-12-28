namespace MonitorTVSwitcher.Services;

internal sealed class AltTabService
{
    private readonly Action _open;
    private readonly Action _close;

    public AltTabService(Action open, Action close)
    {
        _open = open;
        _close = close;
    }

    public bool IsActive { get; private set; }

    public void Open()
    {
        if (IsActive)
        {
            return;
        }

        IsActive = true;
        _open();
    }

    public void Close()
    {
        if (!IsActive)
        {
            return;
        }

        IsActive = false;
        _close();
    }
}
