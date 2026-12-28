using MonitorTVSwitcher.Models;
using MonitorTVSwitcher.Services;

namespace MonitorTVSwitcher.Forms;

internal sealed class SettingsForm : Form
{
    private readonly JoystickWatcher _joystick;
    private readonly DisplaySwitchService _switcher;
    private readonly GamepadMouseService _mouse;
    private AppSettings _settings;

    private readonly Dictionary<string, TvShortcutControls> _shortcutControls = new(StringComparer.OrdinalIgnoreCase);
    private GroupBox _switchGroup = null!;
    private Panel _switchScroll = null!;
    private FlowLayoutPanel _switchLayout = null!;
    private readonly RadioButton _mouseChordRadio = new() { Text = "Combination (hold together)", AutoSize = true };
    private readonly RadioButton _mouseSequenceRadio = new() { Text = "Sequence (press in order)", AutoSize = true };
    private readonly Label _mouseBindingLabel = new() { AutoSize = true, MaximumSize = new Size(480, 0) };
    private readonly Button _mouseRecordButton = new() { Text = "Record", AutoSize = true };
    private readonly Label _leftClickLabel = new() { AutoSize = true };
    private readonly Button _leftClickRecordButton = new() { Text = "Record", AutoSize = true };
    private readonly Label _rightClickLabel = new() { AutoSize = true };
    private readonly Button _rightClickRecordButton = new() { Text = "Record", AutoSize = true };
    private readonly Label _speedLabel = new() { AutoSize = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly TrackBar _speedBar = new()
    {
        Minimum = 1,
        Maximum = 100,
        TickFrequency = 10,
        Width = 220,
        AutoSize = true
    };
    private readonly Button _mouseTestButton = new() { Text = "Test mouse", AutoSize = true };
    private readonly CheckBox _startWithWindows = new() { Text = "Start with Windows", AutoSize = true };
    private readonly TableLayoutPanel _displayTable = new()
    {
        ColumnCount = 4,
        AutoSize = true,
        Dock = DockStyle.Top
    };
    private readonly Label _statusLabel = new() { AutoEllipsis = true, Dock = DockStyle.Fill };
    private bool _suppressEvents;

    private const int WmClose = 0x0010;
    private const int WmSysCommand = 0x0112;
    private const int WmNcLButtonDown = 0x00A1;
    private const int ScClose = 0xF060;
    private const int HtClose = 20;
    private const int HtCaption = 2;

    private bool _movingForm;
    private Point _moveCursorOrigin;
    private Point _moveFormOrigin;
    private readonly System.Windows.Forms.Timer _formMoveTimer = new() { Interval = 16 };

    public SettingsForm(JoystickWatcher joystick, DisplaySwitchService switcher, GamepadMouseService mouse, AppSettings settings)
    {
        _joystick = joystick;
        _switcher = switcher;
        _mouse = mouse;
        _settings = settings;

        Text = AppInfo.DisplayName;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(560, 760);
        Font = new Font("Segoe UI", 9F);
        ShowInTaskbar = true;
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6,
            Padding = new Padding(12)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));

        root.Controls.Add(BuildTriggerGroup(), 0, 0);
        root.Controls.Add(BuildMouseGroup(), 0, 1);
        root.Controls.Add(_startWithWindows, 0, 2);
        root.Controls.Add(BuildDisplayGroup(), 0, 3);
        root.Controls.Add(_statusLabel, 0, 4);

        var close = new Button { Text = "Close", AutoSize = true, Anchor = AnchorStyles.Right };
        close.Click += (_, _) => ScheduleHide();
        var closeHost = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true };
        closeHost.Controls.Add(close);
        root.Controls.Add(closeHost, 0, 5);

        Controls.Add(root);

        _mouseChordRadio.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents || !_mouseChordRadio.Checked)
            {
                return;
            }

            _settings.MouseTriggerKind = TriggerKind.Chord;
            Save();
        };
        _mouseSequenceRadio.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents || !_mouseSequenceRadio.Checked)
            {
                return;
            }

            _settings.MouseTriggerKind = TriggerKind.Sequence;
            Save();
        };
        _mouseRecordButton.Click += (_, _) => ToggleRecord(RecordTarget.Mouse);
        _leftClickRecordButton.Click += (_, _) => ToggleRecord(RecordTarget.LeftClick);
        _rightClickRecordButton.Click += (_, _) => ToggleRecord(RecordTarget.RightClick);
        _speedBar.ValueChanged += (_, _) =>
        {
            if (_suppressEvents)
            {
                return;
            }

            _settings.MouseSpeed = _speedBar.Value;
            _mouse.Speed = _settings.MouseSpeed;
            UpdateSpeedLabel();
            Save();
        };
        _mouseTestButton.Click += (_, _) => ToggleMouseTest();
        _startWithWindows.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents)
            {
                return;
            }

            try
            {
                StartupService.SetEnabled(_startWithWindows.Checked);
                _settings.StartWithWindows = _startWithWindows.Checked;
                Save();
            }
            catch (Exception ex)
            {
                _suppressEvents = true;
                _startWithWindows.Checked = StartupService.IsEnabled();
                _suppressEvents = false;
                MessageBox.Show(this, ex.Message, AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        _joystick.BindingCaptured += OnBindingCaptured;
        _joystick.DevicesChanged += UpdateStatus;
        _switcher.StatusChanged += OnSwitcherStatus;
        _switcher.BusyChanged += OnSwitcherBusy;
        _mouse.EnabledChanged += OnMouseEnabledChanged;
        FormClosing += OnSettingsFormClosing;
        FormClosed += (_, _) =>
        {
            _formMoveTimer.Stop();
            _formMoveTimer.Dispose();
            _joystick.BindingCaptured -= OnBindingCaptured;
            _joystick.DevicesChanged -= UpdateStatus;
            _switcher.StatusChanged -= OnSwitcherStatus;
            _switcher.BusyChanged -= OnSwitcherBusy;
            _mouse.EnabledChanged -= OnMouseEnabledChanged;
            if (_joystick.IsRecording)
            {
                _joystick.CancelRecord();
            }
        };
        _formMoveTimer.Tick += (_, _) => UpdateFormMove();

        LoadValues();
        RebuildDisplayRows();
        UpdateStatus();
    }

    protected override void WndProc(ref Message m)
    {
        // Title-bar clicks run a nested DefWindowProc loop that waits for mouse-up.
        // Gamepad LMB is injected with SendInput on this same UI thread, so that
        // loop never sees mouse-up until a real mouse click. Hide on NC-down instead.
        if (m.Msg == WmNcLButtonDown)
        {
            int hit = (int)m.WParam;
            if (hit == HtClose)
            {
                AppLog.Write("Settings title-bar X click; hiding without title-bar mouse track.");
                HideSettings();
                return;
            }

            if (hit == HtCaption && _mouse.Enabled)
            {
                _movingForm = true;
                _moveCursorOrigin = Cursor.Position;
                _moveFormOrigin = Location;
                _formMoveTimer.Start();
                AppLog.Write("Settings title-bar drag started.");
                return;
            }

            if (_mouse.Enabled)
            {
                AppLog.Write($"Settings title-bar click ignored hit={hit} (gamepad mouse on)");
                return;
            }
        }

        if (m.Msg == WmClose
            || (m.Msg == WmSysCommand && ((int)m.WParam & 0xFFF0) == ScClose))
        {
            AppLog.Write($"Settings close intercepted msg=0x{m.Msg:X}");
            HideSettings();
            return;
        }

        base.WndProc(ref m);
    }

    private void OnSettingsFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (e.CloseReason is CloseReason.WindowsShutDown
            or CloseReason.TaskManagerClosing
            or CloseReason.ApplicationExitCall)
        {
            return;
        }

        e.Cancel = true;
        AppLog.Write($"Settings closing canceled reason={e.CloseReason}");
        HideSettings();
    }

    private void ScheduleHide()
    {
        HideSettings();
    }

    private void UpdateFormMove()
    {
        if (!_movingForm)
        {
            _formMoveTimer.Stop();
            return;
        }

        if (!_mouse.Enabled || (Control.MouseButtons & MouseButtons.Left) == 0)
        {
            _movingForm = false;
            _formMoveTimer.Stop();
            return;
        }

        Point now = Cursor.Position;
        Location = new Point(
            _moveFormOrigin.X + now.X - _moveCursorOrigin.X,
            _moveFormOrigin.Y + now.Y - _moveCursorOrigin.Y);
    }

    private void HideSettings()
    {
        if (IsDisposed)
        {
            return;
        }

        if (_joystick.IsRecording)
        {
            _joystick.CancelRecord();
            ResetRecordButtons();
            RefreshBindingLabels();
        }

        _movingForm = false;
        _formMoveTimer.Stop();
        // The X click is a gamepad LMB via SendInput. If poll drops for a frame,
        // LeftUp never goes out and the pointer looks dead. Release first.
        _mouse.ReleaseButtons();
        Hide();
        _joystick.Reacquire();
        AppLog.Write($"Settings hidden; gamepad mouse enabled={_mouse.Enabled}");
    }

    private Control BuildTriggerGroup()
    {
        _switchGroup = new GroupBox
        {
            Text = "Monitor switch",
            Dock = DockStyle.Top,
            Height = 84,
            Padding = new Padding(8)
        };

        _switchScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        _switchLayout = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false
        };
        _switchScroll.Controls.Add(_switchLayout);
        _switchGroup.Controls.Add(_switchScroll);
        return _switchGroup;
    }

    private Control BuildMouseGroup()
    {
        var group = new GroupBox
        {
            Text = "Mouse control",
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(8)
        };

        var layout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            AutoSize = true,
            WrapContents = false
        };
        layout.Controls.Add(new Label
        {
            Text = "Left stick moves the pointer on any screen. Record which buttons click, then use Test mouse to try it.",
            AutoSize = true,
            MaximumSize = new Size(500, 0)
        });
        layout.Controls.Add(_mouseChordRadio);
        layout.Controls.Add(_mouseSequenceRadio);
        layout.Controls.Add(_mouseBindingLabel);
        layout.Controls.Add(_mouseRecordButton);
        layout.Controls.Add(BuildClickRow("Left click (LMB)", _leftClickLabel, _leftClickRecordButton));
        layout.Controls.Add(BuildClickRow("Right click (RMB)", _rightClickLabel, _rightClickRecordButton));
        layout.Controls.Add(_speedLabel);
        layout.Controls.Add(_speedBar);
        layout.Controls.Add(_mouseTestButton);
        group.Controls.Add(layout);
        return group;
    }

    private static Control BuildClickRow(string caption, Label value, Button record)
    {
        var row = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = new Padding(0, 4, 0, 0)
        };
        row.Controls.Add(new Label
        {
            Text = caption + ":",
            AutoSize = true,
            Padding = new Padding(0, 6, 8, 0)
        });
        row.Controls.Add(value);
        row.Controls.Add(record);
        return row;
    }

    private Control BuildDisplayGroup()
    {
        var group = new GroupBox
        {
            Text = "Displays",
            Dock = DockStyle.Fill,
            Padding = new Padding(8)
        };

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        _displayTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        _displayTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
        _displayTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        _displayTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 14));
        scroll.Controls.Add(_displayTable);
        group.Controls.Add(scroll);
        return group;
    }

    private void LoadValues()
    {
        _suppressEvents = true;
        _mouseChordRadio.Checked = _settings.MouseTriggerKind == TriggerKind.Chord;
        _mouseSequenceRadio.Checked = _settings.MouseTriggerKind == TriggerKind.Sequence;
        _speedBar.Value = Math.Clamp(_settings.MouseSpeed, 1, 100);
        _startWithWindows.Checked = StartupService.IsEnabled();
        _settings.StartWithWindows = _startWithWindows.Checked;
        _suppressEvents = false;
        RefreshBindingLabels();
        UpdateSpeedLabel();
        UpdateMouseTestButton();
    }

    private void RebuildDisplayRows()
    {
        _displayTable.SuspendLayout();
        _displayTable.Controls.Clear();
        _displayTable.RowStyles.Clear();
        _displayTable.RowCount = 0;

        AddHeader("Display", 0);
        AddHeader("Role", 1);
        AddHeader("Sound", 2);
        AddHeader("", 3);

        var displays = DisplayService.Enumerate();
        var audio = AudioService.GetPlaybackDevices();

        int row = 1;
        foreach (var display in displays)
        {
            _displayTable.RowCount++;
            var mapping = _settings.GetOrCreateOverride(display.DevicePath);
            mapping.DisplayName = display.MenuLabel;

            var name = new Label
            {
                Text = display.MenuLabel,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(3, 8, 3, 3)
            };

            var role = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 110,
                Tag = display.DevicePath
            };
            role.Items.AddRange(["Auto", "TV", "Monitor"]);
            role.SelectedIndex = mapping.Role switch
            {
                DisplayRole.Tv => 1,
                DisplayRole.Monitor => 2,
                _ => 0
            };
            role.SelectedIndexChanged += RoleChanged;

            var sound = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 170,
                Tag = display.DevicePath,
                DisplayMember = "Name",
                ValueMember = "Id"
            };
            var autoItem = new AudioChoice("Auto", null);
            sound.Items.Add(autoItem);
            foreach (var device in audio)
            {
                sound.Items.Add(new AudioChoice(device.Name, device.Id));
            }

            int selected = 0;
            if (!string.IsNullOrWhiteSpace(mapping.PlaybackDeviceId))
            {
                for (int i = 1; i < sound.Items.Count; i++)
                {
                    if (sound.Items[i] is AudioChoice choice
                        && string.Equals(choice.Id, mapping.PlaybackDeviceId, StringComparison.OrdinalIgnoreCase))
                    {
                        selected = i;
                        break;
                    }
                }
            }

            sound.SelectedIndex = selected;
            sound.SelectedIndexChanged += SoundChanged;

            var switchButton = new Button
            {
                Text = "Switch",
                AutoSize = true,
                Tag = display.DevicePath,
                Enabled = !_switcher.IsBusy
            };
            switchButton.Click += (_, _) =>
            {
                AppLog.Write($"Settings Switch clicked {display.MenuLabel}");
                _switcher.SwitchTo((string)switchButton.Tag!);
            };

            _displayTable.Controls.Add(name, 0, row);
            _displayTable.Controls.Add(role, 1, row);
            _displayTable.Controls.Add(sound, 2, row);
            _displayTable.Controls.Add(switchButton, 3, row);
            row++;
        }

        if (displays.Count == 0)
        {
            _displayTable.RowCount++;
            _displayTable.Controls.Add(new Label
            {
                Text = "No displays were detected.",
                AutoSize = true
            }, 0, row);
        }

        _displayTable.ResumeLayout();
        RebuildSwitchBlocks();
        Save();
    }

    private void RebuildSwitchBlocks()
    {
        if (_joystick.IsRecording && _joystick.RecordTarget == RecordTarget.DisplaySwitch)
        {
            _joystick.CancelRecord();
        }

        _switchLayout.SuspendLayout();
        _switchLayout.Controls.Clear();
        _shortcutControls.Clear();

        var displays = DisplayService.Enumerate();
        var connected = displays.ToDictionary(d => d.DevicePath, StringComparer.OrdinalIgnoreCase);
        var entries = new List<(string Path, string Label, string Suffix)>();
        foreach (var display in displays)
        {
            if (DisplayClassifier.Resolve(display, _settings) != DisplayRole.Tv)
            {
                continue;
            }

            entries.Add((display.DevicePath, display.MenuLabel, display.GdiDeviceName));
        }

        foreach (var mapping in _settings.Displays)
        {
            if (mapping.Buttons.Count == 0
                || mapping.Role == DisplayRole.Monitor
                || connected.ContainsKey(mapping.DevicePath))
            {
                continue;
            }

            entries.Add((mapping.DevicePath, ShortcutRules.GetDisplayLabel(mapping), "offline"));
        }

        var labelCounts = entries
            .GroupBy(e => e.Label, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        var conflicts = ShortcutRules.GetSwitchShortcuts(_settings)
            .Where(s => s.ConflictWith is not null)
            .ToDictionary(s => s.DevicePath, s => s.ConflictWith!, StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            string label = entry.Label;
            if (labelCounts.TryGetValue(entry.Label, out int count) && count > 1)
            {
                label += $" ({entry.Suffix})";
            }

            var mapping = _settings.GetOrCreateOverride(entry.Path);
            string path = entry.Path;
            var block = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Margin = new Padding(0, 0, 0, 8)
            };

            block.Controls.Add(new Label
            {
                Text = label,
                Font = new Font(Font, FontStyle.Bold),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 2)
            });

            conflicts.TryGetValue(path, out var conflict);
            var warning = new Label
            {
                Text = conflict is null ? "" : $"Shortcut conflicts with {conflict} — record a new one.",
                ForeColor = Color.Firebrick,
                AutoSize = true,
                MaximumSize = new Size(480, 0),
                Visible = conflict is not null,
                Margin = new Padding(0, 0, 0, 2)
            };
            block.Controls.Add(warning);

            var chord = new RadioButton
            {
                Text = "Combination (hold together)",
                AutoSize = true,
                Checked = mapping.TriggerKind == TriggerKind.Chord
            };
            var sequence = new RadioButton
            {
                Text = "Sequence (press in order)",
                AutoSize = true,
                Checked = mapping.TriggerKind == TriggerKind.Sequence
            };
            var kindRow = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0, 0, 0, 2)
            };
            kindRow.Controls.Add(chord);
            kindRow.Controls.Add(sequence);
            block.Controls.Add(kindRow);

            var binding = new Label
            {
                Text = FormatBinding(mapping.TriggerKind, mapping.Buttons),
                AutoSize = true,
                MaximumSize = new Size(380, 0),
                Margin = new Padding(3, 6, 8, 0)
            };
            var record = new Button { Text = "Record", AutoSize = true };
            var bindingRow = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            bindingRow.Controls.Add(binding);
            bindingRow.Controls.Add(record);
            block.Controls.Add(bindingRow);

            var controls = new TvShortcutControls
            {
                DevicePath = path,
                Chord = chord,
                Sequence = sequence,
                Binding = binding,
                Record = record,
                Warning = warning
            };
            _shortcutControls[path] = controls;

            chord.CheckedChanged += (_, _) =>
            {
                if (_suppressEvents || !chord.Checked)
                {
                    return;
                }

                _settings.GetOrCreateOverride(path).TriggerKind = TriggerKind.Chord;
                Save();
                UpdateShortcutBindingLabel(path);
            };
            sequence.CheckedChanged += (_, _) =>
            {
                if (_suppressEvents || !sequence.Checked)
                {
                    return;
                }

                _settings.GetOrCreateOverride(path).TriggerKind = TriggerKind.Sequence;
                Save();
                UpdateShortcutBindingLabel(path);
            };
            record.Click += (_, _) => ToggleRecord(RecordTarget.DisplaySwitch, path);

            _switchLayout.Controls.Add(block);
        }

        if (entries.Count == 0)
        {
            _switchLayout.Controls.Add(new Label
            {
                Text = "No TVs configured. Set a display role to TV.",
                AutoSize = true
            });
        }

        _switchGroup.Height = Math.Clamp(entries.Count * 112 + 28, 84, 320);
        _switchScroll.AutoScrollPosition = Point.Empty;
        _switchLayout.ResumeLayout();
    }

    private void AddHeader(string text, int column)
    {
        if (_displayTable.RowCount == 0)
        {
            _displayTable.RowCount = 1;
        }

        _displayTable.Controls.Add(new Label
        {
            Text = text,
            Font = new Font(Font, FontStyle.Bold),
            AutoSize = true
        }, column, 0);
    }

    private void RoleChanged(object? sender, EventArgs e)
    {
        if (sender is not ComboBox combo || combo.Tag is not string path)
        {
            return;
        }

        var mapping = _settings.GetOrCreateOverride(path);
        mapping.Role = combo.SelectedIndex switch
        {
            1 => DisplayRole.Tv,
            2 => DisplayRole.Monitor,
            _ => DisplayRole.Auto
        };
        if (mapping.Role == DisplayRole.Monitor)
        {
            if (_joystick.IsRecording
                && _joystick.RecordTarget == RecordTarget.DisplaySwitch
                && string.Equals(_joystick.RecordDisplayPath, path, StringComparison.OrdinalIgnoreCase))
            {
                _joystick.CancelRecord();
            }

            mapping.Buttons = [];
            mapping.TriggerKind = TriggerKind.Chord;
        }

        Save();
        RebuildSwitchBlocks();
    }

    private void SoundChanged(object? sender, EventArgs e)
    {
        if (sender is not ComboBox combo || combo.Tag is not string path)
        {
            return;
        }

        var mapping = _settings.GetOrCreateOverride(path);
        mapping.PlaybackDeviceId = combo.SelectedItem is AudioChoice choice ? choice.Id : null;
        Save();
    }

    private void ToggleRecord(RecordTarget target, string? displayPath = null)
    {
        bool sameRecording = _joystick.IsRecording
            && _joystick.RecordTarget == target
            && (target != RecordTarget.DisplaySwitch
                || string.Equals(_joystick.RecordDisplayPath, displayPath, StringComparison.OrdinalIgnoreCase));
        if (sameRecording)
        {
            _joystick.StopRecord();
            return;
        }

        if (_joystick.IsRecording)
        {
            _joystick.CancelRecord();
            ResetRecordButtons();
            RefreshBindingLabels();
        }

        TriggerKind kind;
        Button recordButton;
        Label bindingLabel;
        string prompt;
        if (target == RecordTarget.Mouse)
        {
            kind = _settings.MouseTriggerKind;
            recordButton = _mouseRecordButton;
            bindingLabel = _mouseBindingLabel;
            prompt = kind == TriggerKind.Chord
                ? "Hold the buttons, then release…"
                : "Press the buttons in order…";
        }
        else if (target == RecordTarget.LeftClick)
        {
            kind = TriggerKind.Sequence;
            recordButton = _leftClickRecordButton;
            bindingLabel = _leftClickLabel;
            prompt = "Press a button…";
        }
        else if (target == RecordTarget.RightClick)
        {
            kind = TriggerKind.Sequence;
            recordButton = _rightClickRecordButton;
            bindingLabel = _rightClickLabel;
            prompt = "Press a button…";
        }
        else
        {
            if (displayPath is null || !_shortcutControls.TryGetValue(displayPath, out var controls))
            {
                return;
            }

            kind = _settings.GetOrCreateOverride(displayPath).TriggerKind;
            recordButton = controls.Record;
            bindingLabel = controls.Binding;
            prompt = kind == TriggerKind.Chord
                ? "Hold the buttons, then release…"
                : "Press the buttons in order…";
        }

        recordButton.Text = "Stop";
        bindingLabel.Text = prompt;
        _joystick.BeginRecord(kind, target, target == RecordTarget.DisplaySwitch ? displayPath : null);
    }

    private void OnBindingCaptured(BindingCapturedEventArgs e)
    {
        if (IsDisposed)
        {
            return;
        }

        BeginInvoke(() => ApplyCapturedBinding(e));
    }

    private void ApplyCapturedBinding(BindingCapturedEventArgs e)
    {
        if (IsDisposed)
        {
            return;
        }

        switch (e.Target)
        {
            case RecordTarget.Mouse:
                var mouseConflict = ShortcutRules.FindConflict(
                    _settings,
                    e.Kind,
                    e.Buttons,
                    excludeDisplayPath: null,
                    excludeMouse: true);
                if (mouseConflict is not null)
                {
                    ResetRecordButtons();
                    RefreshBindingLabels();
                    _mouseBindingLabel.Text = $"Shortcut already used by {mouseConflict}";
                    return;
                }

                _settings.MouseTriggerKind = e.Kind;
                _settings.MouseButtons = e.Buttons.ToList();
                break;
            case RecordTarget.LeftClick:
                if (e.Buttons.Count > 0)
                {
                    _settings.MouseLeftButton = e.Buttons[0];
                }
                break;
            case RecordTarget.RightClick:
                if (e.Buttons.Count > 0)
                {
                    _settings.MouseRightButton = e.Buttons[0];
                }
                break;
            default:
                if (e.DisplayPath is null)
                {
                    return;
                }

                var conflict = ShortcutRules.FindConflict(
                    _settings,
                    e.Kind,
                    e.Buttons,
                    excludeDisplayPath: e.DisplayPath,
                    excludeMouse: false);
                if (conflict is not null)
                {
                    ResetRecordButtons();
                    RefreshBindingLabels();
                    if (_shortcutControls.TryGetValue(e.DisplayPath, out var conflictControls))
                    {
                        conflictControls.Binding.Text = $"Shortcut already used by {conflict}";
                    }
                    return;
                }

                var mapping = _settings.GetOrCreateOverride(e.DisplayPath);
                mapping.TriggerKind = e.Kind;
                mapping.Buttons = e.Buttons.ToList();
                Save();
                RebuildSwitchBlocks();
                break;
        }

        ResetRecordButtons();
        RefreshBindingLabels();
        Save();
    }

    private void OnSwitcherStatus(string _) => UpdateStatus();

    private void OnSwitcherBusy()
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(OnSwitcherBusy);
            return;
        }

        UpdateSwitchButtons();
        UpdateStatus();
    }

    private void RefreshBindingLabels()
    {
        var conflicts = ShortcutRules.GetSwitchShortcuts(_settings)
            .Where(s => s.ConflictWith is not null)
            .ToDictionary(s => s.DevicePath, s => s.ConflictWith!, StringComparer.OrdinalIgnoreCase);
        foreach (var (path, controls) in _shortcutControls)
        {
            var mapping = _settings.GetOrCreateOverride(path);
            controls.Binding.Text = FormatBinding(mapping.TriggerKind, mapping.Buttons);
            if (conflicts.TryGetValue(path, out var conflict))
            {
                controls.Warning.Text = $"Shortcut conflicts with {conflict} — record a new one.";
                controls.Warning.Visible = true;
            }
            else
            {
                controls.Warning.Visible = false;
            }
        }

        UpdateMouseBindingLabel();
        UpdateClickLabels();
    }

    private void UpdateShortcutBindingLabel(string path)
    {
        if (_shortcutControls.TryGetValue(path, out var controls))
        {
            var mapping = _settings.GetOrCreateOverride(path);
            controls.Binding.Text = FormatBinding(mapping.TriggerKind, mapping.Buttons);
        }
    }

    private void UpdateMouseBindingLabel()
    {
        _mouseBindingLabel.Text = FormatBinding(_settings.MouseTriggerKind, _settings.MouseButtons);
    }

    private void UpdateClickLabels()
    {
        _leftClickLabel.Text = FormatButton(_settings.MouseLeftButton);
        _rightClickLabel.Text = FormatButton(_settings.MouseRightButton);
    }

    private void UpdateSpeedLabel()
    {
        _speedLabel.Text = $"Pointer speed: {_speedBar.Value}";
    }

    private void UpdateMouseTestButton()
    {
        _mouseTestButton.Text = _mouse.Enabled ? "Stop mouse" : "Test mouse";
    }

    private void OnMouseEnabledChanged(bool _)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(() => OnMouseEnabledChanged(_));
            return;
        }

        UpdateMouseTestButton();
        UpdateSwitchButtons();
    }

    private void UpdateSwitchButtons()
    {
        foreach (Control control in _displayTable.Controls)
        {
            if (control is Button switchButton && switchButton.Tag is string)
            {
                switchButton.Enabled = !_switcher.IsBusy;
            }
        }
    }

    private void ToggleMouseTest()
    {
        _mouse.Speed = _settings.MouseSpeed;
        _mouse.Enabled = !_mouse.Enabled;
        UpdateMouseTestButton();
    }

    private void ResetRecordButtons()
    {
        foreach (var controls in _shortcutControls.Values)
        {
            controls.Record.Text = "Record";
        }

        _mouseRecordButton.Text = "Record";
        _leftClickRecordButton.Text = "Record";
        _rightClickRecordButton.Text = "Record";
    }

    private void UpdateStatus()
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(UpdateStatus);
            return;
        }

        string joysticks = _joystick.ConnectedNames.Count == 0
            ? "No joystick connected."
            : $"{_joystick.ConnectedNames.Count} joystick(s): {string.Join(", ", _joystick.ConnectedNames)}";
        _statusLabel.Text = $"{joysticks}  {_switcher.LastStatus}";
    }

    private void Save()
    {
        _settings.MouseSpeed = Math.Clamp(_settings.MouseSpeed, 1, 100);
        _mouse.Speed = _settings.MouseSpeed;
        SettingsStore.Save(_settings);
        _joystick.CurrentSettings = _settings;
    }

    private static string FormatButton(int index)
    {
        return index < 0 ? "(not set)" : $"Button {index + 1}";
    }

    public static string FormatBinding(TriggerKind kind, IReadOnlyList<int> buttons)
    {
        if (buttons.Count == 0)
        {
            return "Buttons: (not set)";
        }

        IEnumerable<string> names = buttons.Select(i => $"Button {i + 1}");
        string joined = kind == TriggerKind.Chord
            ? string.Join(" + ", names)
            : string.Join(" → ", names);
        return "Buttons: " + joined;
    }

    private sealed record AudioChoice(string Name, string? Id)
    {
        public override string ToString() => Name;
    }

    private sealed class TvShortcutControls
    {
        public required string DevicePath { get; init; }
        public required RadioButton Chord { get; init; }
        public required RadioButton Sequence { get; init; }
        public required Label Binding { get; init; }
        public required Button Record { get; init; }
        public required Label Warning { get; init; }
    }
}
