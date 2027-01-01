using MonitorTVSwitcher.Models;

namespace MonitorTVSwitcher.Services;

internal sealed class DisplaySwitchService
{
    private int _busy;
    private readonly JoystickWatcher _joystick;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;

    public DisplaySwitchService(JoystickWatcher joystick)
    {
        _joystick = joystick;
    }

    public event Action? BusyChanged;
    public event Action<string>? StatusChanged;
    public event Action<DisplayRole>? ExclusiveRoleChanged;

    public bool IsBusy => Volatile.Read(ref _busy) != 0;
    public string LastStatus { get; private set; } = "Ready.";

    public void ToggleFromJoystick(string targetDevicePath)
    {
        var displays = DisplayService.Enumerate();
        var current = DisplayService.GetCurrent(displays);
        var settings = SettingsStore.Load();
        var decision = DisplaySwitchPlanner.Resolve(displays, current, settings, targetDevicePath);
        if (decision.Kind == SwitchDecisionKind.Switch && decision.Target is not null)
        {
            AppLog.Write($"Joystick display toggle → {DisplayLabels.Resolve(decision.Target, settings)}");
            SwitchTo(decision.Target.DevicePath);
            return;
        }

        AppLog.Write($"Joystick display toggle ignored: {decision.Status}");
        SetStatus(decision.Status);
    }

    public void SwitchTo(string devicePath)
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            AppLog.Write("Switch ignored: already busy.");
            return;
        }

        _joystick.IsBusy = true;
        _joystick.ResetSequence();
        BusyChanged?.Invoke();
        SetStatus("Switching display…");
        AppLog.Write($"SwitchTo start {devicePath}");

        Task.Run(() =>
        {
            try
            {
                PerformSwitch(devicePath);
            }
            catch (Exception ex)
            {
                AppLog.Write($"Switch failed: {ex}");
                SetStatus($"Switch failed: {ex.Message}");
            }
            finally
            {
                EndBusy();
            }
        });
    }

    private void EndBusy()
    {
        Interlocked.Exchange(ref _busy, 0);
        _joystick.IsBusy = false;
        _joystick.ResetSequence();
        PostToUi(() => BusyChanged?.Invoke());
        AppLog.Write("Switch pipeline finished; commands accepted again.");
    }

    private void PerformSwitch(string devicePath)
    {
        var settings = SettingsStore.Load();
        var displays = DisplayService.Enumerate();
        var current = DisplayService.GetCurrent(displays);
        var target = displays.FirstOrDefault(d =>
            string.Equals(d.DevicePath, devicePath, StringComparison.OrdinalIgnoreCase));

        if (target is null)
        {
            SetStatus("The selected display is not connected.");
            return;
        }

        string targetLabel = DisplayLabels.Resolve(target, settings);
        if (current is not null
            && string.Equals(current.DevicePath, target.DevicePath, StringComparison.OrdinalIgnoreCase)
            && displays.Count(d => d.IsActive) == 1)
        {
            AppLog.Write($"Already exclusive on {targetLabel}; not re-applying mode/HDR.");
            SetStatus($"Already on {targetLabel}.");
            return;
        }

        bool leavingMonitor = current is not null
            && DisplayClassifier.Resolve(current, settings) == DisplayRole.Monitor;

        if (leavingMonitor)
        {
            settings.LastMonitorPlaybackDeviceId = AudioService.GetDefaultPlaybackId();
        }

        // Persist every exclusive topology. Toggling HDR through DisplayConfig
        // makes Windows re-apply the saved display database; if the TV topology
        // was only applied temporarily, that re-apply brings back the monitor.
        DisplayService.SetExclusive(target, persist: true);
        AppLog.Write("Waiting for the display to settle.");
        Thread.Sleep(1500);

        var refreshed = DisplayService.Enumerate().FirstOrDefault(d =>
            string.Equals(d.DevicePath, target.DevicePath, StringComparison.OrdinalIgnoreCase)) ?? target;

        ApplyModeHdrAndAudio(refreshed, settings);
        SettingsStore.Save(settings);
        PostToUi(() => ExclusiveRoleChanged?.Invoke(DisplayClassifier.Resolve(refreshed, settings)));
        SetStatus($"Switched to {DisplayLabels.Resolve(refreshed, settings)}.");
    }

    private static void ApplyModeHdrAndAudio(DisplayInfo target, AppSettings settings)
    {
        try
        {
            DisplayService.ApplyBestMode(target);
            Thread.Sleep(1000);
        }
        catch (Exception ex)
        {
            AppLog.Write($"ApplyBestMode failed: {ex.Message}");
        }

        try
        {
            DisplayService.EnableHdr(target);
        }
        catch (Exception ex)
        {
            AppLog.Write($"EnableHdr failed: {ex.Message}");
        }

        try
        {
            ApplyAudio(target, settings);
        }
        catch (Exception ex)
        {
            AppLog.Write($"Audio switch failed: {ex.Message}");
        }
    }

    private static void ApplyAudio(DisplayInfo target, AppSettings settings)
    {
        var role = DisplayClassifier.Resolve(target, settings);
        var devices = WaitForPlaybackDevices(target, settings, role);
        var mapping = settings.GetOrCreateOverride(target.DevicePath);
        AppLog.Write($"Audio role={role} devices={devices.Count} [{string.Join("; ", devices.Select(d => d.Name))}]");

        if (role == DisplayRole.Tv)
        {
            string? audioId = mapping.PlaybackDeviceId
                ?? AudioService.GuessPlaybackDeviceId(target, devices);
            if (!string.IsNullOrWhiteSpace(audioId))
            {
                string? name = devices.FirstOrDefault(d => d.Id == audioId)?.Name ?? audioId;
                AudioService.SetDefaultPlayback(audioId);
                AppLog.Write($"Default playback set to {name} now={AudioService.GetDefaultPlaybackId()}");
            }
            else
            {
                AppLog.Write("No TV playback device was found.");
            }

            return;
        }

        if (!string.IsNullOrWhiteSpace(settings.LastMonitorPlaybackDeviceId))
        {
            AudioService.SetDefaultPlayback(settings.LastMonitorPlaybackDeviceId);
            AppLog.Write($"Default playback restored to {settings.LastMonitorPlaybackDeviceId} now={AudioService.GetDefaultPlaybackId()}");
        }
        else if (!string.IsNullOrWhiteSpace(mapping.PlaybackDeviceId))
        {
            AudioService.SetDefaultPlayback(mapping.PlaybackDeviceId);
            AppLog.Write($"Default playback set to mapped {mapping.PlaybackDeviceId} now={AudioService.GetDefaultPlaybackId()}");
        }
    }

    private static IReadOnlyList<AudioDeviceInfo> WaitForPlaybackDevices(DisplayInfo target, AppSettings settings, DisplayRole role)
    {
        var mapping = settings.GetOrCreateOverride(target.DevicePath);
        for (int attempt = 0; attempt < 8; attempt++)
        {
            var devices = AudioService.GetPlaybackDevices();
            if (role != DisplayRole.Tv)
            {
                return devices;
            }

            string? audioId = mapping.PlaybackDeviceId
                ?? AudioService.GuessPlaybackDeviceId(target, devices);
            if (!string.IsNullOrWhiteSpace(audioId))
            {
                return devices;
            }

            Thread.Sleep(250);
        }

        return AudioService.GetPlaybackDevices();
    }

    private void PostToUi(Action action)
    {
        if (_ui is null)
        {
            action();
            return;
        }

        _ui.Post(_ => action(), null);
    }

    private void SetStatus(string status)
    {
        LastStatus = status;
        PostToUi(() => StatusChanged?.Invoke(status));
    }
}
