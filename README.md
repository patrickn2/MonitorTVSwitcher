# Monitor/TV Switcher

A Windows tray app that switches your PC between a **monitor** and your **TVs** from a joystick or gamepad. Give each TV its own shortcut; when you switch, the app applies the right resolution, turns HDR on when the TV is selected, and moves Windows sound to the matching playback device.

**Requirements:** Windows 10 or 11, 64-bit. No .NET install is required.

## Screenshots

<p>
  <img src="Assets/screenshot-settings-2.png" alt="Settings window: TV shortcuts, mouse control, Alt+Tab, display roles, and sound" width="620">
</p>

<p>
  <img src="Assets/screenshot-tray-2.png" alt="Tray menu to switch between monitor and TV" width="280">
</p>

## Download 1.1

- **[Installer (recommended)](https://github.com/patrickn2/MonitorTVSwitcher/releases/download/v1.1/MonitorTVSwitcher-Setup-1.1.exe)** — `MonitorTVSwitcher-Setup-1.1.exe`
- **[Portable zip](https://github.com/patrickn2/MonitorTVSwitcher/releases/download/v1.1/MonitorTVSwitcher-1.1-win-x64.zip)** — extract and run `MonitorTVSwitcher.exe`
- All files: **[Releases](https://github.com/patrickn2/MonitorTVSwitcher/releases/tag/v1.1)**

Setup does not need administrator rights. Optional desktop shortcut and “Start with Windows” are offered during install.

Windows SmartScreen may warn on the first run because this build is not Authenticode-signed. That is expected for a new unsigned app. Choose **More info** → **Run anyway** if you trust this project.

## Antivirus

Microsoft Defender scanned the 1.1 binaries on 10 November 2026 and **found no threats**.

| File | SHA256 | Defender |
| --- | --- | --- |
| `MonitorTVSwitcher-Setup-1.1.exe` | `3F2B6BC11DE60AFED5463EA83C7AE28C30A3A47607A37FA2F51CD1EC3B84B879` | No threats found |
| `MonitorTVSwitcher-1.1-win-x64.zip` | `4AC748DA080E0DD8DBB6E4F5907047E4E252A06450433F0F3C918DDC8CAA4E35` | No threats found |

Full scan log: [antivirus-report.md](antivirus-report.md)

Re-check the installer yourself on [VirusTotal](https://www.virustotal.com/gui/file/3F2B6BC11DE60AFED5463EA83C7AE28C30A3A47607A37FA2F51CD1EC3B84B879).

## How it works

The app stays in the notification area.

- **TV shortcuts** — record one shortcut per TV (a button combination to hold together, or a sequence to press in order). Pressing a TV's shortcut switches to that TV; pressing it again while on that TV returns to the monitor. Pressing another TV's shortcut jumps to that TV when it is connected, or returns to the monitor when it is not.
- **Tray menu** — pick a display by name.
- **Settings** — mark each screen as Auto, TV, or Monitor, and optionally pin a sound device to that screen. Every recorded shortcut has a clear (**×**) button next to its record button, so you can remove a binding without recording a new one.

Buttons, triggers (**LT** / **RT**), and stick directions can all be used in shortcuts. In Combination mode, analog triggers and sticks use hysteresis and a dominant-direction rule so leaning slightly off-axis or holding both triggers together does not break a combination.

### Mouse control

A recorded shortcut (combination or sequence, same as the TV shortcuts) toggles mouse mode on any screen:

- **Left stick** moves the pointer.
- Record which buttons are **left click** and **right click** (hold to drag).
- **Pointer speed** is adjustable in Settings.
- **Test mouse** in Settings turns the pointer on immediately so you can try stick, clicks, and speed.
- The same shortcut turns it off.
- Display switching still works while mouse mode is on, from the TV shortcuts, the tray menu, or Settings. Click buttons are left out of the display-switch shortcuts so a click does not also count as a switch button. Settings Switch buttons disable only while a switch is already running.

Record the mouse shortcut and click buttons in **Settings → Mouse control**.

### Alt+Tab

A dedicated recorded shortcut (combination or sequence) opens the Windows **Alt+Tab** switcher and holds **Alt**:

- Press your Alt+Tab shortcut to open the switcher; **Alt** stays held so the switcher stays visible.
- Use the **left analog stick** (or any input Windows accepts) to move the selection. Moving the stick inside the switcher does not close it.
- Press and release any physical controller button or trigger to release **Alt** and confirm the highlighted window.
- Releasing the buttons that opened the switcher is ignored, so letting go of the opening chord does not close it.

Record the Alt+Tab shortcut in **Settings → Alt+Tab**.

When you switch:

1. The chosen display becomes the only active screen.
2. A suitable resolution is applied.
3. HDR is enabled on the TV when the display supports it.
4. Default playback follows the TV. A sound device pinned in Settings is used as-is. Otherwise the app picks the playback device whose name matches the TV, then falls back to HDMI, ARC, or other display audio. Switching back restores the speakers that were in use on the monitor.

## Build from source

```powershell
.\build-installer.ps1
```

That publishes a self-contained `win-x64` build and compiles `dist\MonitorTVSwitcher-Setup-1.1.exe` with Inno Setup (downloaded automatically if needed).

Open `MonitorTVSwitcher.slnx` in Visual Studio or run `dotnet build MonitorTVSwitcher.slnx -c Release`.
