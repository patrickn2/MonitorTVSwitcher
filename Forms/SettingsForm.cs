using System.Drawing.Drawing2D;
using MonitorTVSwitcher.Models;
using MonitorTVSwitcher.Services;

namespace MonitorTVSwitcher.Forms;

internal sealed class SettingsForm : Form
{
    private static readonly Color PageBack = Color.FromArgb(244, 246, 249);
    private static readonly Color CardBorder = Color.FromArgb(221, 227, 234);
    private static readonly Color TileBack = Color.FromArgb(248, 250, 252);
    private static readonly Color TextPrimary = Color.FromArgb(15, 23, 42);
    private static readonly Color TextMuted = Color.FromArgb(100, 116, 139);
    private static readonly Color Accent = Color.FromArgb(37, 99, 235);
    private static readonly Color AccentHover = Color.FromArgb(29, 78, 216);

    private readonly JoystickWatcher _joystick;
    private readonly DisplaySwitchService _switcher;
    private readonly GamepadMouseService _mouse;
    private AppSettings _settings;

    private readonly Dictionary<string, TvShortcutControls> _shortcutControls = new(StringComparer.OrdinalIgnoreCase);
    private TableLayoutPanel _switchLayout = null!;
    private TableLayoutPanel _displayTable = null!;
    private readonly RadioButton _mouseChordRadio = new() { Text = "Combination (hold together)", AutoSize = true };
    private readonly RadioButton _mouseSequenceRadio = new() { Text = "Sequence (press in order)", AutoSize = true };
    private readonly Label _mouseBindingLabel = new() { AutoSize = true, MaximumSize = new Size(480, 0) };
    private readonly Button _mouseRecordButton = CreateButton("Record");
    private readonly Label _leftClickLabel = new() { AutoSize = true };
    private readonly Button _leftClickRecordButton = CreateButton("Record");
    private readonly Label _rightClickLabel = new() { AutoSize = true };
    private readonly Button _rightClickRecordButton = CreateButton("Record");
    private readonly Label _speedLabel = new() { AutoSize = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly TrackBar _speedBar = new()
    {
        Minimum = 1,
        Maximum = 100,
        TickFrequency = 10,
        Width = 220,
        AutoSize = true
    };
    private readonly Button _mouseTestButton = CreateButton("Test mouse", 104, primary: true);
    private readonly CheckBox _startWithWindows = new() { Text = "Start with Windows", AutoSize = true };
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
        ClientSize = new Size(620, 760);
        BackColor = PageBack;
        Font = new Font("Segoe UI", 9F);
        DoubleBuffered = true;
        ShowInTaskbar = true;
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = PageBack,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var scroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = PageBack,
            Padding = new Padding(16, 12, 16, 2)
        };
        var cards = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = PageBack,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddCard(cards, BuildTriggerCard());
        AddCard(cards, BuildMouseCard());
        AddCard(cards, BuildDisplayCard());
        AddCard(cards, BuildStartupCard());
        scroll.Controls.Add(cards);
        root.Controls.Add(scroll, 0, 0);

        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.White,
            Padding = new Padding(16, 10, 16, 12),
            Margin = Padding.Empty
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(CardBorder);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };
        _statusLabel.ForeColor = TextMuted;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.Margin = new Padding(0, 0, 12, 0);
        var close = CreateButton("Close", 88);
        close.Anchor = AnchorStyles.Right;
        close.Margin = Padding.Empty;
        close.Click += (_, _) => ScheduleHide();
        footer.Controls.Add(_statusLabel, 0, 0);
        footer.Controls.Add(close, 1, 0);
        root.Controls.Add(footer, 0, 1);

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

    private Control BuildTriggerCard()
    {
        var card = CreateCard("Monitor switch", "Record one shortcut per TV. Press it to switch, or press again to return to the monitor.");
        int row = card.RowCount;
        _switchLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = Color.White,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        _switchLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddCardRow(card, _switchLayout, ref row);
        return card;
    }

    private Control BuildMouseCard()
    {
        var card = CreateCard("Mouse control", "Left stick moves the pointer. Record a toggle and click buttons, then test it.");
        int row = card.RowCount;

        AddCardRow(card, CreateSectionLabel("Toggle shortcut"), ref row);
        _mouseChordRadio.Margin = new Padding(0, 0, 16, 0);
        _mouseSequenceRadio.Margin = Padding.Empty;
        var kindRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = false,
            BackColor = Color.White,
            Margin = new Padding(0, 0, 0, 6),
            Padding = Padding.Empty
        };
        kindRow.Controls.Add(_mouseChordRadio);
        kindRow.Controls.Add(_mouseSequenceRadio);
        AddCardRow(card, kindRow, ref row);

        AddCardRow(card, CreateFieldActionRow(_mouseBindingLabel, _mouseRecordButton), ref row);
        AddCardRow(card, CreateSectionLabel("Click buttons"), ref row);

        var clicks = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.White,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        clicks.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        clicks.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        var leftTile = BuildClickTile("Left click (LMB)", _leftClickLabel, _leftClickRecordButton);
        leftTile.Margin = new Padding(0, 0, 6, 0);
        var rightTile = BuildClickTile("Right click (RMB)", _rightClickLabel, _rightClickRecordButton);
        rightTile.Margin = new Padding(6, 0, 0, 0);
        clicks.Controls.Add(leftTile, 0, 0);
        clicks.Controls.Add(rightTile, 1, 0);
        AddCardRow(card, clicks, ref row);

        _speedLabel.AutoSize = true;
        _speedLabel.ForeColor = TextPrimary;
        _speedLabel.Margin = new Padding(0, 0, 12, 0);
        _speedLabel.Anchor = AnchorStyles.Left;
        _speedBar.Dock = DockStyle.Fill;
        _speedBar.AutoSize = false;
        _speedBar.Height = 40;
        _speedBar.Margin = new Padding(0, 2, 8, 0);
        _mouseTestButton.Anchor = AnchorStyles.Right;
        _mouseTestButton.Margin = Padding.Empty;

        var speedRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.White,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        speedRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        speedRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        speedRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        speedRow.Controls.Add(_speedLabel, 0, 0);
        speedRow.Controls.Add(_speedBar, 1, 0);
        speedRow.Controls.Add(_mouseTestButton, 2, 0);
        AddCardRow(card, speedRow, ref row);
        return card;
    }

    private Control BuildDisplayCard()
    {
        var card = CreateCard("Displays", "Choose which screen is the monitor or TV, and optionally set its sound device.");
        int row = card.RowCount;
        _displayTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 4,
            RowCount = 0,
            BackColor = Color.White,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        _displayTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        _displayTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 17));
        _displayTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        _displayTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16));
        AddCardRow(card, _displayTable, ref row);
        return card;
    }

    private Control BuildStartupCard()
    {
        var card = CreateCard(null, null);
        card.Padding = new Padding(18, 11, 18, 11);
        _startWithWindows.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        _startWithWindows.ForeColor = TextPrimary;
        _startWithWindows.AutoSize = true;
        _startWithWindows.Margin = Padding.Empty;
        var line = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.White,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var note = new Label
        {
            Text = "Launch Monitor/TV Switcher automatically when you sign in.",
            AutoSize = true,
            ForeColor = TextMuted,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(12, 1, 0, 0)
        };
        line.Controls.Add(_startWithWindows, 0, 0);
        line.Controls.Add(note, 1, 0);
        int row = 0;
        AddCardRow(card, line, ref row);
        return card;
    }

    private static CardTable CreateCard(string? title, string? subtitle)
    {
        var card = new CardTable();
        int row = 0;
        if (!string.IsNullOrWhiteSpace(title))
        {
            AddCardRow(card, new Label
            {
                Text = title,
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                ForeColor = TextPrimary,
                BackColor = Color.White,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, subtitle is null ? 4 : 0)
            }, ref row);
        }

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            AddCardRow(card, new Label
            {
                Text = subtitle,
                Font = new Font("Segoe UI", 8.5F),
                ForeColor = TextMuted,
                BackColor = Color.White,
                AutoSize = true,
                MaximumSize = new Size(540, 0),
                Margin = new Padding(0, 0, 0, 6)
            }, ref row);
        }

        return card;
    }

    private static void AddCard(TableLayoutPanel cards, Control card)
    {
        int row = cards.RowCount;
        cards.RowCount = row + 1;
        cards.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        cards.Controls.Add(card, 0, row);
    }

    private static void AddCardRow(TableLayoutPanel table, Control control, ref int row)
    {
        table.RowCount = row + 1;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(control, 0, row);
        row++;
    }

    private static Label CreateSectionLabel(string text)
    {
        return new Label
        {
            Text = text.ToUpperInvariant(),
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            ForeColor = TextMuted,
            BackColor = Color.White,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4)
        };
    }

    private static TableLayoutPanel CreateFieldActionRow(Label label, Button button)
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.White,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        label.AutoSize = false;
        label.Dock = DockStyle.Fill;
        label.AutoEllipsis = true;
        label.TextAlign = ContentAlignment.MiddleLeft;
        label.ForeColor = TextPrimary;
        label.Margin = new Padding(0, 0, 12, 0);
        button.Anchor = AnchorStyles.Right;
        button.Margin = Padding.Empty;
        row.Controls.Add(label, 0, 0);
        row.Controls.Add(button, 1, 0);
        return row;
    }

    private static TableLayoutPanel BuildClickTile(string caption, Label value, Button record)
    {
        var tile = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = TileBack,
            Padding = new Padding(12, 8, 12, 8),
            Margin = Padding.Empty
        };
        tile.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tile.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tile.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tile.Controls.Add(new Label
        {
            Text = caption,
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = TextMuted,
            BackColor = TileBack,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 2)
        }, 0, 0);

        var line = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = TileBack,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        value.AutoSize = false;
        value.Dock = DockStyle.Fill;
        value.AutoEllipsis = true;
        value.TextAlign = ContentAlignment.MiddleLeft;
        value.ForeColor = TextPrimary;
        value.Margin = new Padding(0, 0, 8, 0);
        record.Anchor = AnchorStyles.Right;
        record.Margin = Padding.Empty;
        line.Controls.Add(value, 0, 0);
        line.Controls.Add(record, 1, 0);
        tile.Controls.Add(line, 0, 1);
        return tile;
    }

    private static Button CreateButton(string text, int width = 92, bool primary = false)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = false,
            Size = new Size(width, 30),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Accent : Color.White,
            ForeColor = primary ? Color.White : TextPrimary,
            Font = new Font("Segoe UI", 9F),
            Cursor = Cursors.Hand,
            Margin = Padding.Empty,
            UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderSize = primary ? 0 : 1;
        button.FlatAppearance.BorderColor = CardBorder;
        button.FlatAppearance.MouseOverBackColor = primary ? AccentHover : Color.FromArgb(241, 245, 249);
        button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(30, 64, 175) : Color.FromArgb(226, 232, 240);
        return button;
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
        AddHeader("Action", 3);

        var displays = DisplayService.Enumerate();
        var audio = AudioService.GetPlaybackDevices();

        int row = 1;
        foreach (var display in displays)
        {
            AddDisplayRow();
            var mapping = _settings.GetOrCreateOverride(display.DevicePath);
            mapping.DisplayName = display.MenuLabel;

            var name = new Label
            {
                Text = display.MenuLabel,
                AutoSize = false,
                AutoEllipsis = true,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = TextPrimary,
                BackColor = Color.White,
                Margin = new Padding(0, 0, 8, 0)
            };

            var role = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill,
                Tag = display.DevicePath,
                Margin = new Padding(0, 5, 8, 5)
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
                Dock = DockStyle.Fill,
                Tag = display.DevicePath,
                DisplayMember = "Name",
                ValueMember = "Id",
                Margin = new Padding(0, 5, 8, 5)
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

            var switchButton = CreateButton("Switch", 78, primary: true);
            switchButton.Tag = display.DevicePath;
            switchButton.Enabled = !_switcher.IsBusy;
            switchButton.Dock = DockStyle.Fill;
            switchButton.Margin = new Padding(0, 3, 0, 3);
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
            _displayTable.RowCount = row + 1;
            _displayTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            var empty = new Label
            {
                Text = "No displays were detected.",
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = TextMuted,
                BackColor = Color.White,
                Margin = Padding.Empty
            };
            _displayTable.Controls.Add(empty, 0, row);
            _displayTable.SetColumnSpan(empty, 4);
        }

        _displayTable.ResumeLayout(true);
        RebuildSwitchBlocks();
        Save();
    }

    private void AddDisplayRow()
    {
        int row = _displayTable.RowCount;
        _displayTable.RowCount = row + 1;
        _displayTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
    }

    private void RebuildSwitchBlocks()
    {
        if (_joystick.IsRecording && _joystick.RecordTarget == RecordTarget.DisplaySwitch)
        {
            _joystick.CancelRecord();
        }

        _switchLayout.SuspendLayout();
        _switchLayout.Controls.Clear();
        _switchLayout.RowStyles.Clear();
        _switchLayout.RowCount = 0;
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
            var block = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 4,
                BackColor = TileBack,
                Padding = new Padding(12, 8, 12, 8),
                Margin = new Padding(0, 0, 0, 6)
            };
            block.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            block.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int i = 0; i < 4; i++)
            {
                block.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }

            var nameLabel = new Label
            {
                Text = label,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = TextPrimary,
                BackColor = TileBack,
                AutoSize = false,
                AutoEllipsis = true,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 0, 10, 0)
            };
            var record = CreateButton("Record");
            record.Anchor = AnchorStyles.Right;
            record.Margin = Padding.Empty;
            block.Controls.Add(nameLabel, 0, 0);
            block.Controls.Add(record, 1, 0);

            var chord = new RadioButton
            {
                Text = "Combination (hold together)",
                AutoSize = true,
                Checked = mapping.TriggerKind == TriggerKind.Chord,
                BackColor = TileBack,
                Margin = new Padding(0, 0, 16, 0)
            };
            var sequence = new RadioButton
            {
                Text = "Sequence (press in order)",
                AutoSize = true,
                Checked = mapping.TriggerKind == TriggerKind.Sequence,
                BackColor = TileBack,
                Margin = Padding.Empty
            };
            var kindRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = TileBack,
                Margin = new Padding(0, 2, 0, 2),
                Padding = Padding.Empty
            };
            kindRow.Controls.Add(chord);
            kindRow.Controls.Add(sequence);
            block.Controls.Add(kindRow, 0, 1);
            block.SetColumnSpan(kindRow, 2);

            var binding = new Label
            {
                Text = FormatBinding(mapping.TriggerKind, mapping.Buttons),
                AutoSize = true,
                ForeColor = TextPrimary,
                BackColor = TileBack,
                MaximumSize = new Size(500, 0),
                Margin = new Padding(0, 2, 0, 0)
            };
            block.Controls.Add(binding, 0, 2);
            block.SetColumnSpan(binding, 2);

            conflicts.TryGetValue(path, out var conflict);
            var warning = new Label
            {
                Text = conflict is null ? "" : $"Shortcut conflicts with {conflict} — record a new one.",
                ForeColor = Color.Firebrick,
                BackColor = TileBack,
                AutoSize = true,
                MaximumSize = new Size(500, 0),
                Visible = conflict is not null,
                Margin = new Padding(0, 4, 0, 0)
            };
            block.Controls.Add(warning, 0, 3);
            block.SetColumnSpan(warning, 2);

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

            AddSwitchRow(block);
        }

        if (entries.Count == 0)
        {
            var empty = new Label
            {
                Text = "No TVs configured. Set a display role to TV.",
                AutoSize = true,
                ForeColor = TextMuted,
                BackColor = Color.White,
                Margin = new Padding(0, 2, 0, 2)
            };
            _switchLayout.RowCount = 1;
            _switchLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _switchLayout.Controls.Add(empty, 0, 0);
        }

        _switchLayout.ResumeLayout(true);
    }

    private void AddSwitchRow(Control block)
    {
        int row = _switchLayout.RowCount;
        _switchLayout.RowCount = row + 1;
        _switchLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _switchLayout.Controls.Add(block, 0, row);
    }

    private void AddHeader(string text, int column)
    {
        if (_displayTable.RowCount == 0)
        {
            _displayTable.RowCount = 1;
            _displayTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        }

        _displayTable.Controls.Add(new Label
        {
            Text = text.ToUpperInvariant(),
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            ForeColor = TextMuted,
            BackColor = Color.White,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = column == 3 ? Padding.Empty : new Padding(0, 0, 8, 0)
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

    private sealed class CardTable : TableLayoutPanel
    {
        private const int Radius = 12;

        public CardTable()
        {
            DoubleBuffered = true;
            BackColor = Color.White;
            ColumnCount = 1;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Dock = DockStyle.Fill;
            Padding = new Padding(16, 12, 16, 12);
            Margin = new Padding(0, 0, 0, 10);
            ResizeRedraw = true;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            if (Width <= 0 || Height <= 0)
            {
                return;
            }

            using var path = CreateRoundRect(new Rectangle(0, 0, Width, Height), Radius);
            var old = Region;
            Region = new Region(path);
            old?.Dispose();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = CreateRoundRect(new Rectangle(0, 0, Width - 1, Height - 1), Radius);
            using var pen = new Pen(CardBorder);
            e.Graphics.DrawPath(pen, path);
        }

        private static GraphicsPath CreateRoundRect(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            if (diameter <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }

            var arc = new Rectangle(bounds.Location, new Size(diameter, diameter));
            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }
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
