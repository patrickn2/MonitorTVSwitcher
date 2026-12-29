using MonitorTVSwitcher.Models;
using Vortice.DirectInput;

namespace MonitorTVSwitcher.Services;

internal sealed class JoystickWatcher : IDisposable
{
    public const int SequenceTimeoutMs = 800;
    public const int ChordReleaseGraceMs = 300;
    private const int AcquireRetryMs = 250;
    private const int RescanIntervalMs = 2000;
    private const int LossRescanCooldownMs = 1000;

    private readonly IntPtr _hwnd;
    private readonly System.Windows.Forms.Timer _pollTimer;
    private readonly System.Windows.Forms.Timer _rescanTimer;
    private readonly object _gate = new();

    private IDirectInput8? _directInput;
    private readonly List<TrackedDevice> _devices = [];
    private readonly Dictionary<Guid, bool[]> _previousButtons = [];
    private readonly Dictionary<Guid, int> _xInputSlots = [];
    private readonly XInputPadState[] _xInputPads = new XInputPadState[4];
    private readonly HashSet<Guid> _reportedXInput = [];

    private SynchronizationContext? _ui;
    private int _scanInProgress;
    private volatile bool _rescanPending;
    private DateTime _nextLossRescanAt = DateTime.MinValue;

    private bool _disposed;
    private readonly ChordWatchState _mouseChord = new();
    private int _mouseSequenceIndex;
    private DateTime _lastMouseSequenceAt = DateTime.MinValue;
    private readonly ChordWatchState _altTabChord = new();
    private int _altTabSequenceIndex;
    private DateTime _altTabLastSequenceAt = DateTime.MinValue;
    private bool _altTabActive;
    private AltTabCloseWatchState _altTabCloseState = new();
    private DateTime _chordLastDownAt = DateTime.MinValue;
    private DateTime _recordLastSequenceAt = DateTime.MinValue;
    private readonly Dictionary<string, ShortcutState> _shortcutStates = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<int> _recordButtons = [];

    public JoystickWatcher(IntPtr hwnd)
    {
        _hwnd = hwnd;
        // 10 ms instead of 20 ms so short taps are not skipped between ticks.
        _pollTimer = new System.Windows.Forms.Timer { Interval = 10 };
        _pollTimer.Tick += (_, _) => Poll();
        // Catches controller power cycles that do not raise WM_DEVICECHANGE,
        // such as a wireless dongle staying attached while the pad sleeps.
        _rescanTimer = new System.Windows.Forms.Timer { Interval = RescanIntervalMs };
        _rescanTimer.Tick += (_, _) => Rescan();
    }

    public event Action<string>? SwitchTriggered;
    public event Action? MouseToggleRequested;
    public event Action? AltTabTriggered;
    public event Action? AltTabCloseRequested;
    public event Action? AltTabCancelRequested;
    public event Action<BindingCapturedEventArgs>? BindingCaptured;
    public event Action? DevicesChanged;

    public bool IsBusy { get; set; }
    public bool IsRecording { get; private set; }
    public TriggerKind RecordKind { get; private set; } = TriggerKind.Chord;
    public RecordTarget RecordTarget { get; private set; } = RecordTarget.DisplaySwitch;
    public string? RecordDisplayPath { get; private set; }
    public IReadOnlyList<string> ConnectedNames { get; private set; } = [];
    public GamepadMouseService? Mouse { get; set; }

    public AppSettings CurrentSettings { get; set; } = new();

    public void Start()
    {
        _ui = SynchronizationContext.Current;
        try
        {
            _directInput = DInput.DirectInput8Create();
        }
        catch
        {
            _directInput = null;
        }

        Rescan();
        _pollTimer.Start();
        _rescanTimer.Start();
    }

    public void Reacquire()
    {
        lock (_gate)
        {
            foreach (var tracked in _devices)
            {
                try
                {
                    tracked.Device.Acquire();
                    tracked.NextAcquireAt = DateTime.MinValue;
                }
                catch
                {
                    // Keep the existing device; the poll retry will acquire later.
                }
            }
        }
    }

    public void BeginRecord(TriggerKind kind, RecordTarget target, string? displayPath = null)
    {
        lock (_gate)
        {
            IsRecording = true;
            RecordKind = kind;
            RecordTarget = target;
            RecordDisplayPath = target == RecordTarget.DisplaySwitch ? displayPath : null;
            _recordButtons.Clear();
            _chordLastDownAt = DateTime.MinValue;
            _recordLastSequenceAt = DateTime.MinValue;
            _mouseSequenceIndex = 0;
        }
    }

    public void CancelRecord()
    {
        lock (_gate)
        {
            IsRecording = false;
            RecordDisplayPath = null;
            _recordButtons.Clear();
            _chordLastDownAt = DateTime.MinValue;
            _recordLastSequenceAt = DateTime.MinValue;
        }
    }

    public void StopRecord()
    {
        BindingCapturedEventArgs captured;
        lock (_gate)
        {
            IsRecording = false;
            captured = new BindingCapturedEventArgs(
                _recordButtons.ToList(),
                RecordTarget,
                RecordKind,
                RecordDisplayPath);
        }

        BindingCaptured?.Invoke(captured);
    }

    public void ResetSequence()
    {
        lock (_gate)
        {
            _mouseSequenceIndex = 0;
            _lastMouseSequenceAt = DateTime.MinValue;
            _altTabSequenceIndex = 0;
            _altTabLastSequenceAt = DateTime.MinValue;
            foreach (var state in _shortcutStates.Values)
            {
                state.SequenceIndex = 0;
                state.LastSequenceAt = DateTime.MinValue;
            }
        }
    }

    public bool IsAltTabActive
    {
        get
        {
            lock (_gate)
            {
                return _altTabActive;
            }
        }
    }

    public void SetAltTabActive(bool active)
    {
        lock (_gate)
        {
            _altTabActive = active;
            _altTabCloseState = new AltTabCloseWatchState { WaitingForInitialRelease = active };
        }
    }

    public void Rescan()
    {
        if (_directInput is null)
        {
            return;
        }

        if (Interlocked.Exchange(ref _scanInProgress, 1) != 0)
        {
            _rescanPending = true;
            return;
        }

        // DirectInput enumeration blocks for ~150-250 ms with this controller stack.
        // Do it on a worker thread so the UI thread and the poll timer stay responsive.
        Task.Run(() =>
        {
            List<DeviceInstance>? instances = null;
            try
            {
                using var directInput = DInput.DirectInput8Create();
                instances = directInput
                    .GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly)
                    .ToList();
            }
            catch
            {
                // Enumeration failed; keep existing devices and retry on the next scan.
            }

            void Complete() => ApplyScan(instances);

            var ui = _ui;
            if (ui is not null)
            {
                ui.Post(_ => Complete(), null);
            }
            else
            {
                Complete();
            }
        });
    }

    private void ApplyScan(List<DeviceInstance>? scanned)
    {
        try
        {
            if (_disposed || _directInput is null || scanned is null)
            {
                return;
            }

            var instances = new Dictionary<Guid, DeviceInstance>();
            foreach (var instance in scanned)
            {
                instances[instance.InstanceGuid] = instance;
            }

            bool changed = false;
            lock (_gate)
            {
                var plan = PlanScan(
                    instances.Keys.ToList(),
                    _devices.Select(d => (d.Guid, d.Healthy)).ToList());

                foreach (var action in plan)
                {
                    TrackedDevice? tracked = _devices.FirstOrDefault(d => d.Guid == action.Guid);
                    switch (action.Kind)
                    {
                        case DeviceScanActionKind.Remove:
                            if (tracked is not null)
                            {
                                RemoveTracked(tracked);
                                changed = true;
                            }

                            break;

                        case DeviceScanActionKind.Recreate:
                            if (tracked is not null)
                            {
                                RemoveTracked(tracked);
                            }

                            changed = true;
                            if (instances.TryGetValue(action.Guid, out var recreateInstance))
                            {
                                TryAddDevice(recreateInstance);
                            }

                            break;

                        case DeviceScanActionKind.Add:
                            if (instances.TryGetValue(action.Guid, out var addInstance)
                                && TryAddDevice(addInstance))
                            {
                                changed = true;
                            }

                            break;
                    }
                }

                ConnectedNames = _devices.Select(d => d.Name).ToList();
            }

            if (changed)
            {
                DevicesChanged?.Invoke();
            }
        }
        finally
        {
            Interlocked.Exchange(ref _scanInProgress, 0);
            if (_rescanPending && !_disposed)
            {
                _rescanPending = false;
                Rescan();
            }
        }
    }

    private bool TryAddDevice(DeviceInstance instance)
    {
        IDirectInputDevice8? device = null;
        try
        {
            device = _directInput!.CreateDevice(instance.InstanceGuid);
            var axes = GamepadButtons.DetectAxes(device);
            device.SetCooperativeLevel(_hwnd, CooperativeLevel.NonExclusive | CooperativeLevel.Background);
            device.SetDataFormat<RawJoystickState>();
            bool acquired = true;
            try
            {
                device.Acquire();
            }
            catch
            {
                acquired = false;
            }

            var tracked = new TrackedDevice(
                instance.InstanceGuid,
                string.IsNullOrWhiteSpace(instance.InstanceName) ? instance.ProductName : instance.InstanceName,
                device,
                axes)
            {
                Healthy = acquired
            };
            _devices.Add(tracked);
            AppLog.Write(acquired
                ? $"DirectInput device connected: {tracked.Name}"
                : $"DirectInput device opened but not acquired yet: {tracked.Name}");
            return true;
        }
        catch (Exception ex)
        {
            device?.Dispose();
            AppLog.Write($"DirectInput device open failed for {instance.InstanceName}: {ex.Message}");
            return false;
        }
    }

    private void RemoveTracked(TrackedDevice tracked)
    {
        tracked.Dispose();
        _devices.Remove(tracked);
        _previousButtons.Remove(tracked.Guid);
        _xInputSlots.Remove(tracked.Guid);
        _reportedXInput.Remove(tracked.Guid);
        AppLog.Write($"DirectInput device removed: {tracked.Name}");
    }

    private void Poll()
    {
        List<DeviceSnapshot> snapshots = [];
        lock (_gate)
        {
            var rawDevices = new List<(TrackedDevice Tracked, JoystickState State)>();
            var now = DateTime.UtcNow;
            foreach (var tracked in _devices.ToList())
            {
                if (!tracked.Healthy && now < tracked.NextAcquireAt)
                {
                    continue;
                }

                try
                {
                    if (!tracked.Healthy)
                    {
                        tracked.Device.Acquire();
                    }

                    tracked.Device.Poll();
                    var state = tracked.Device.GetCurrentJoystickState();
                    if (!tracked.Healthy)
                    {
                        // Treat buttons held while the controller was asleep as fresh presses.
                        tracked.Healthy = true;
                        _previousButtons.Remove(tracked.Guid);
                        AppLog.Write($"DirectInput device responsive again: {tracked.Name}");
                    }

                    rawDevices.Add((tracked, state));
                }
                catch (Exception ex)
                {
                    var failedAt = DateTime.UtcNow;
                    tracked.NextAcquireAt = failedAt.AddMilliseconds(AcquireRetryMs);
                    if (tracked.Healthy)
                    {
                        tracked.Healthy = false;
                        AppLog.Write($"DirectInput poll failed: {ex.Message}");
                        if (failedAt >= _nextLossRescanAt)
                        {
                            _nextLossRescanAt = failedAt.AddMilliseconds(LossRescanCooldownMs);
                            Rescan();
                        }
                    }
                }
            }

            if (rawDevices.Count > 0)
            {
                for (int slot = 0; slot < _xInputPads.Length; slot++)
                {
                    _xInputPads[slot] = XInputInterop.Poll(slot);
                }

                var inputs = new List<ControllerInput>(rawDevices.Count);
                foreach (var (tracked, state) in rawDevices)
                {
                    var physical = new bool[GamepadButtons.VirtualButtonBase];
                    Array.Copy(state.Buttons, physical, Math.Min(state.Buttons.Length, physical.Length));
                    inputs.Add(new ControllerInput(
                        tracked.Guid,
                        physical,
                        state.X,
                        state.Y,
                        state.RotationX,
                        state.RotationY));
                }

                ControllerMatcher.AssignSlots(inputs, _xInputPads, _xInputSlots);

                foreach (var (tracked, state) in rawDevices)
                {
                    _previousButtons.TryGetValue(tracked.Guid, out var previous);
                    var buttons = GamepadButtons.FromState(state, tracked.Axes, previous);
                    if (_xInputSlots.TryGetValue(tracked.Guid, out int slot)
                        && slot >= 0
                        && slot < _xInputPads.Length
                        && _xInputPads[slot].Connected)
                    {
                        var pad = _xInputPads[slot];
                        GamepadButtons.ApplySeparateTriggers(
                            buttons,
                            previous,
                            pad.LeftTrigger,
                            pad.RightTrigger);
                        if (_reportedXInput.Add(tracked.Guid))
                        {
                            AppLog.Write($"Using separate XInput trigger values for {tracked.Name} (slot {slot}).");
                        }
                    }

                    snapshots.Add(new DeviceSnapshot(
                        tracked.Guid,
                        buttons,
                        state.X,
                        state.Y));
                }
            }
        }

        if (snapshots.Count == 0)
        {
            CancelAltTabIfActive();
            Mouse?.ReleaseButtons();
            return;
        }

        if (IsRecording)
        {
            CancelAltTabIfActive();
            HandleRecording(snapshots);
            StorePrevious(snapshots);
            return;
        }

        if (IsBusy)
        {
            CancelAltTabIfActive();
            ResetSequence();
            Mouse?.ReleaseButtons();
            StorePrevious(snapshots);
            return;
        }

        var settings = CurrentSettings;
        bool mouseEnabled = Mouse is { Enabled: true };
        bool altTabClose = false;
        if (IsAltTabActive)
        {
            var altTabSnapshots = new List<(Guid Device, bool[] Pressed, bool[]? Previous)>(snapshots.Count);
            foreach (var snapshot in snapshots)
            {
                _previousButtons.TryGetValue(snapshot.Guid, out var previousButtons);
                altTabSnapshots.Add((snapshot.Guid, snapshot.Buttons, previousButtons));
            }

            altTabClose = UpdateAltTabClose(altTabSnapshots, _altTabCloseState);
        }

        var toggleSnapshots = mouseEnabled
            ? WithoutClickButtons(snapshots)
            : snapshots;

        bool mouseSuperset = ShortcutRules.HasStrictSupersetChord(
            settings,
            settings.MouseTriggerKind,
            settings.MouseButtons);

        bool mouseToggled = TryTrigger(
            settings.MouseButtons,
            settings.MouseTriggerKind,
            toggleSnapshots,
            _mouseChord,
            mouseSuperset,
            ref _mouseSequenceIndex,
            ref _lastMouseSequenceAt);

        if (mouseToggled)
        {
            SuppressAllChordGestures();
            MouseToggleRequested?.Invoke();
        }

        if (mouseEnabled)
        {
            ApplyMouse(snapshots);
        }

        if (altTabClose)
        {
            AltTabCloseRequested?.Invoke();
        }

        if (mouseToggled)
        {
            ResetSequence();
            StorePrevious(snapshots);
            return;
        }

        if (!IsAltTabActive && settings.AltTabButtons.Count > 0)
        {
            bool altTabSuperset = ShortcutRules.HasStrictSupersetChord(
                settings,
                settings.AltTabTriggerKind,
                settings.AltTabButtons);
            bool altTabTriggered = TryTrigger(
                settings.AltTabButtons,
                settings.AltTabTriggerKind,
                snapshots,
                _altTabChord,
                altTabSuperset,
                ref _altTabSequenceIndex,
                ref _altTabLastSequenceAt);
            if (altTabTriggered)
            {
                SuppressAllChordGestures();
                AltTabTriggered?.Invoke();
                StorePrevious(snapshots);
                return;
            }
        }

        var displaySnapshots = mouseEnabled
            ? WithoutClickButtons(snapshots)
            : snapshots;

        var switchTarget = EvaluateSwitchShortcuts(settings, displaySnapshots);
        if (switchTarget is not null)
        {
            SuppressAllChordGestures();
            SwitchTriggered?.Invoke(switchTarget);
        }

        StorePrevious(snapshots);
    }

    private string? EvaluateSwitchShortcuts(AppSettings settings, List<DeviceSnapshot> snapshots)
    {
        var shortcuts = ShortcutRules.GetSwitchShortcuts(settings);
        lock (_gate)
        {
            var activePaths = shortcuts
                .Select(s => s.DevicePath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var stale in _shortcutStates.Keys.Where(p => !activePaths.Contains(p)).ToList())
            {
                _shortcutStates.Remove(stale);
            }

            foreach (var shortcut in shortcuts)
            {
                if (shortcut.ConflictWith is not null)
                {
                    continue;
                }

                if (!_shortcutStates.TryGetValue(shortcut.DevicePath, out var state))
                {
                    state = new ShortcutState();
                    _shortcutStates[shortcut.DevicePath] = state;
                }

                bool hasSuperset = ShortcutRules.HasStrictSupersetChord(
                    settings,
                    shortcut.Kind,
                    shortcut.Buttons);

                if (TryTrigger(
                        shortcut.Buttons,
                        shortcut.Kind,
                        snapshots,
                        state.Chord,
                        hasSuperset,
                        ref state.SequenceIndex,
                        ref state.LastSequenceAt))
                {
                    return shortcut.DevicePath;
                }
            }
        }

        return null;
    }

    private void ApplyMouse(List<DeviceSnapshot> snapshots)
    {
        if (Mouse is null)
        {
            return;
        }

        int bestX = 32767;
        int bestY = 32767;
        float bestMagnitude = -1f;
        int leftButton = CurrentSettings.MouseLeftButton;
        int rightButton = CurrentSettings.MouseRightButton;
        bool leftDown = false;
        bool rightDown = false;

        foreach (var snapshot in snapshots)
        {
            float nx = NormalizeAxis(snapshot.X);
            float ny = NormalizeAxis(snapshot.Y);
            float magnitude = MathF.Sqrt((nx * nx) + (ny * ny));
            if (magnitude > bestMagnitude)
            {
                bestMagnitude = magnitude;
                bestX = snapshot.X;
                bestY = snapshot.Y;
            }

            if (IsButtonDown(snapshot.Buttons, leftButton))
            {
                leftDown = true;
            }

            if (IsButtonDown(snapshot.Buttons, rightButton))
            {
                rightDown = true;
            }
        }

        Mouse.Speed = CurrentSettings.MouseSpeed;
        Mouse.Apply(bestX, bestY, leftDown, rightDown);
    }

    private static float NormalizeAxis(int value)
    {
        return Math.Clamp((value - 32767) / 32767f, -1f, 1f);
    }

    private void HandleRecording(List<DeviceSnapshot> snapshots)
    {
        foreach (var snapshot in snapshots)
        {
            _previousButtons.TryGetValue(snapshot.Guid, out var previous);
            for (int i = 0; i < snapshot.Buttons.Length; i++)
            {
                bool wasDown = previous is not null && i < previous.Length && previous[i];
                bool isDown = snapshot.Buttons[i];
                if (isDown && !wasDown)
                {
                    if (RecordTarget is RecordTarget.LeftClick or RecordTarget.RightClick)
                    {
                        _recordButtons.Clear();
                        _recordButtons.Add(i);
                        StopRecord();
                        return;
                    }

                    if (RecordKind == TriggerKind.Chord)
                    {
                        if (!_recordButtons.Contains(i))
                        {
                            _recordButtons.Add(i);
                        }

                        _chordLastDownAt = DateTime.UtcNow;
                    }
                    else
                    {
                        _recordButtons.Add(i);
                        _recordLastSequenceAt = DateTime.UtcNow;
                    }
                }
            }
        }

        if (RecordKind == TriggerKind.Chord && _recordButtons.Count > 0)
        {
            if (AnyBoundDown(_recordButtons, snapshots))
            {
                _chordLastDownAt = DateTime.UtcNow;
            }
            else if ((DateTime.UtcNow - _chordLastDownAt).TotalMilliseconds >= ChordReleaseGraceMs)
            {
                // Short grace period so a staggered press or a one-frame release gap
                // does not finish recording with only part of the combination.
                StopRecord();
                return;
            }
        }

        if (RecordKind == TriggerKind.Sequence
            && _recordButtons.Count > 0
            && (DateTime.UtcNow - _recordLastSequenceAt).TotalMilliseconds >= SequenceTimeoutMs)
        {
            StopRecord();
        }
    }

    private bool TryTrigger(
        IReadOnlyList<int> buttons,
        TriggerKind kind,
        List<DeviceSnapshot> snapshots,
        ChordWatchState chordState,
        bool hasStrictSuperset,
        ref int sequenceIndex,
        ref DateTime lastSequenceAt)
    {
        if (buttons.Count == 0)
        {
            return false;
        }

        if (kind == TriggerKind.Chord)
        {
            return UpdateChord(buttons, snapshots, chordState, hasStrictSuperset);
        }

        return UpdateSequence(buttons, snapshots, ref sequenceIndex, ref lastSequenceAt);
    }

    internal static bool IsChordPressed(IReadOnlyList<int> buttons, bool[] pressed)
    {
        var expected = new HashSet<int>();
        foreach (int button in buttons)
        {
            if (button >= 0 && button < pressed.Length)
            {
                expected.Add(button);
            }
        }

        if (expected.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < pressed.Length; i++)
        {
            if (pressed[i] && !expected.Contains(i))
            {
                return false;
            }
        }

        foreach (int button in expected)
        {
            if (!pressed[button])
            {
                return false;
            }
        }

        return true;
    }

    internal static bool UpdateChord(
        IReadOnlyList<int> buttons,
        bool[] pressed,
        bool hasStrictSuperset,
        ChordWatchState state)
    {
        ComputeChordFlags(buttons, pressed, out bool exact, out bool anyChordDown, out bool anyOutsideDown);
        return UpdateChordState(exact, anyChordDown, anyOutsideDown, hasStrictSuperset, state);
    }

    private static bool UpdateChord(
        IReadOnlyList<int> buttons,
        List<DeviceSnapshot> snapshots,
        ChordWatchState state,
        bool hasStrictSuperset)
    {
        bool exact = false;
        bool anyChordDown = false;
        bool anyOutsideDown = false;
        foreach (var snapshot in snapshots)
        {
            ComputeChordFlags(buttons, snapshot.Buttons, out bool e, out bool c, out bool o);
            exact |= e;
            anyChordDown |= c;
            anyOutsideDown |= o;
        }

        return UpdateChordState(exact, anyChordDown, anyOutsideDown, hasStrictSuperset, state);
    }

    private static void ComputeChordFlags(
        IReadOnlyList<int> buttons,
        bool[] pressed,
        out bool exact,
        out bool anyChordDown,
        out bool anyOutsideDown)
    {
        var expected = new HashSet<int>();
        foreach (int button in buttons)
        {
            if (button >= 0 && button < pressed.Length)
            {
                expected.Add(button);
            }
        }

        exact = expected.Count > 0 && IsChordPressed(buttons, pressed);
        anyChordDown = false;
        anyOutsideDown = false;
        for (int i = 0; i < pressed.Length; i++)
        {
            if (!pressed[i])
            {
                continue;
            }

            if (expected.Contains(i))
            {
                anyChordDown = true;
            }
            else
            {
                anyOutsideDown = true;
            }
        }
    }

    private static bool UpdateChordState(
        bool exact,
        bool anyChordDown,
        bool anyOutsideDown,
        bool hasStrictSuperset,
        ChordWatchState state)
    {
        if (!anyChordDown)
        {
            bool pendingReleased = state.Pending && !state.Blocked && !exact;
            state.Armed = true;
            state.Pending = false;
            state.Blocked = false;
            return pendingReleased;
        }

        if (!hasStrictSuperset)
        {
            if (exact && state.Armed && !state.Blocked)
            {
                state.Armed = false;
                return true;
            }

            return false;
        }

        // A shorter chord that is a subset of a longer configured chord must wait
        // until release. Pressing a superset button first must block the shorter
        // chord for the whole gesture.
        if (anyOutsideDown)
        {
            state.Pending = false;
            state.Blocked = true;
        }

        if (state.Pending && !state.Blocked && !exact)
        {
            state.Pending = false;
            state.Armed = false;
            return true;
        }

        if (exact && !state.Blocked && state.Armed)
        {
            state.Pending = true;
            state.Armed = false;
        }

        return false;
    }

    private void SuppressAllChordGestures()
    {
        lock (_gate)
        {
            _mouseChord.Pending = false;
            _mouseChord.Blocked = true;
            _mouseChord.Armed = false;
            _altTabChord.Pending = false;
            _altTabChord.Blocked = true;
            _altTabChord.Armed = false;
            foreach (var state in _shortcutStates.Values)
            {
                state.Chord.Pending = false;
                state.Chord.Blocked = true;
                state.Chord.Armed = false;
            }
        }
    }

    private void CancelAltTabIfActive()
    {
        if (IsAltTabActive)
        {
            AltTabCancelRequested?.Invoke();
        }
    }

    internal static bool UpdateAltTabClose(
        IReadOnlyList<(Guid Device, bool[] Pressed, bool[]? Previous)> snapshots,
        AltTabCloseWatchState state)
    {
        bool anyDown = false;
        foreach (var snapshot in snapshots)
        {
            for (int i = 0; i < snapshot.Pressed.Length; i++)
            {
                if (snapshot.Pressed[i] && !GamepadButtons.IsStickDirection(i))
                {
                    anyDown = true;
                    break;
                }
            }

            if (anyDown)
            {
                break;
            }
        }

        if (state.WaitingForInitialRelease)
        {
            if (!anyDown)
            {
                state.WaitingForInitialRelease = false;
                state.Armed = true;
            }

            return false;
        }

        if (state.ClosePending)
        {
            bool devicePresent = false;
            foreach (var snapshot in snapshots)
            {
                if (snapshot.Device != state.PendingDevice)
                {
                    continue;
                }

                devicePresent = true;
                if (state.PendingButton >= 0
                    && state.PendingButton < snapshot.Pressed.Length
                    && !snapshot.Pressed[state.PendingButton])
                {
                    ResetAltTabClose(state);
                    return true;
                }
            }

            if (!devicePresent)
            {
                ResetAltTabClose(state);
                return true;
            }

            return false;
        }

        if (!state.Armed)
        {
            return false;
        }

        foreach (var snapshot in snapshots)
        {
            if (snapshot.Previous is null)
            {
                continue;
            }

            int count = Math.Min(snapshot.Pressed.Length, snapshot.Previous.Length);
            for (int i = 0; i < count; i++)
            {
                if (GamepadButtons.IsStickDirection(i))
                {
                    continue;
                }

                if (snapshot.Pressed[i] && !snapshot.Previous[i])
                {
                    state.Armed = false;
                    state.ClosePending = true;
                    state.PendingButton = i;
                    state.PendingDevice = snapshot.Device;
                    return false;
                }
            }
        }

        return false;
    }

    private static void ResetAltTabClose(AltTabCloseWatchState state)
    {
        state.ClosePending = false;
        state.PendingButton = -1;
        state.PendingDevice = Guid.Empty;
        state.Armed = true;
    }

    private bool UpdateSequence(
        IReadOnlyList<int> buttons,
        List<DeviceSnapshot> snapshots,
        ref int sequenceIndex,
        ref DateTime lastSequenceAt)
    {
        if (sequenceIndex > 0 && (DateTime.UtcNow - lastSequenceAt).TotalMilliseconds >= SequenceTimeoutMs)
        {
            sequenceIndex = 0;
        }

        var presses = new List<int>();
        foreach (var snapshot in snapshots)
        {
            _previousButtons.TryGetValue(snapshot.Guid, out var previous);
            for (int i = 0; i < snapshot.Buttons.Length; i++)
            {
                bool wasDown = previous is not null && i < previous.Length && previous[i];
                if (snapshot.Buttons[i] && !wasDown)
                {
                    presses.Add(i);
                }
            }
        }

        foreach (int pressed in presses)
        {
            if (pressed == buttons[sequenceIndex])
            {
                sequenceIndex++;
                lastSequenceAt = DateTime.UtcNow;
                if (sequenceIndex >= buttons.Count)
                {
                    sequenceIndex = 0;
                    return true;
                }
            }
            else
            {
                sequenceIndex = pressed == buttons[0] ? 1 : 0;
                if (sequenceIndex == 1)
                {
                    lastSequenceAt = DateTime.UtcNow;
                }
            }
        }

        return false;
    }

    private static bool AnyBoundDown(IReadOnlyList<int> buttons, List<DeviceSnapshot> snapshots)
    {
        return snapshots.Any(s => buttons.Any(b => b >= 0 && b < s.Buttons.Length && s.Buttons[b]));
    }

    private static bool IsButtonDown(bool[] buttons, int index)
    {
        return index >= 0 && index < buttons.Length && buttons[index];
    }

    private List<DeviceSnapshot> WithoutClickButtons(List<DeviceSnapshot> snapshots)
    {
        int left = CurrentSettings.MouseLeftButton;
        int right = CurrentSettings.MouseRightButton;
        var filtered = new List<DeviceSnapshot>(snapshots.Count);
        foreach (var snapshot in snapshots)
        {
            var buttons = (bool[])snapshot.Buttons.Clone();
            if (left >= 0 && left < buttons.Length)
            {
                buttons[left] = false;
            }

            if (right >= 0 && right < buttons.Length)
            {
                buttons[right] = false;
            }

            filtered.Add(snapshot with { Buttons = buttons });
        }

        return filtered;
    }

    private void StorePrevious(List<DeviceSnapshot> snapshots)
    {
        foreach (var snapshot in snapshots)
        {
            _previousButtons[snapshot.Guid] = snapshot.Buttons;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _pollTimer.Stop();
        _pollTimer.Dispose();
        _rescanTimer.Stop();
        _rescanTimer.Dispose();
        Mouse?.ReleaseButtons();

        lock (_gate)
        {
            foreach (var device in _devices)
            {
                device.Dispose();
            }

            _devices.Clear();
            _directInput?.Dispose();
            _directInput = null;
        }
    }

    private readonly record struct DeviceSnapshot(Guid Guid, bool[] Buttons, int X, int Y);

    internal enum DeviceScanActionKind
    {
        Keep,
        Add,
        Recreate,
        Remove
    }

    internal static List<(Guid Guid, DeviceScanActionKind Kind)> PlanScan(
        IReadOnlyCollection<Guid> enumeratedGuids,
        IReadOnlyCollection<(Guid Guid, bool Healthy)> trackedDevices)
    {
        var enumerated = enumeratedGuids.ToHashSet();
        var trackedGuids = trackedDevices.Select(t => t.Guid).ToHashSet();
        var plan = new List<(Guid Guid, DeviceScanActionKind Kind)>();
        foreach (var (guid, healthy) in trackedDevices)
        {
            if (!enumerated.Contains(guid))
            {
                // Guard against a transient empty DirectInput scan dropping a
                // working controller. A dead device has already been marked
                // unhealthy by Poll and is removed so it can reconnect cleanly.
                if (enumerated.Count == 0 && healthy)
                {
                    plan.Add((guid, DeviceScanActionKind.Keep));
                }
                else
                {
                    plan.Add((guid, DeviceScanActionKind.Remove));
                }
            }
            else if (!healthy)
            {
                plan.Add((guid, DeviceScanActionKind.Recreate));
            }
            else
            {
                plan.Add((guid, DeviceScanActionKind.Keep));
            }
        }

        foreach (Guid guid in enumerated)
        {
            if (!trackedGuids.Contains(guid))
            {
                plan.Add((guid, DeviceScanActionKind.Add));
            }
        }

        return plan;
    }

    internal sealed class ChordWatchState
    {
        public bool Armed = true;
        public bool Pending;
        public bool Blocked;
    }

    internal sealed class AltTabCloseWatchState
    {
        public bool WaitingForInitialRelease = true;
        public bool Armed;
        public bool ClosePending;
        public Guid PendingDevice = Guid.Empty;
        public int PendingButton = -1;
    }

    private sealed class ShortcutState
    {
        public ChordWatchState Chord { get; } = new();
        public int SequenceIndex;
        public DateTime LastSequenceAt = DateTime.MinValue;
    }

    private sealed class TrackedDevice(Guid guid, string name, IDirectInputDevice8 device, GamepadButtons.Axes axes) : IDisposable
    {
        public Guid Guid { get; } = guid;
        public string Name { get; } = string.IsNullOrWhiteSpace(name) ? "Joystick" : name;
        public IDirectInputDevice8 Device { get; } = device;
        public GamepadButtons.Axes Axes { get; } = axes;
        public bool Healthy { get; set; } = true;
        public DateTime NextAcquireAt { get; set; } = DateTime.MinValue;

        public void Dispose()
        {
            try
            {
                Device.Unacquire();
            }
            catch
            {
                // Already disconnected.
            }

            Device.Dispose();
        }
    }
}
