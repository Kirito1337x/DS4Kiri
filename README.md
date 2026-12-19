<p align="center">
  <img src="Assets/DS4Kiri.png" width="96" alt="DS4Kiri logo" />
</p>

# DS4Kiri

DS4Kiri is a Windows app that makes PlayStation controllers (DualSense and DualShock 4) work on PC by mapping them to a virtual Xbox 360 controller. It shows your controller's input live, and has profiles, stick and trigger settings, vibration, touchpad, light bar color and one-click driver setup.

<p align="center">
  <img src="docs/screenshot.png" width="900" alt="DS4Kiri dashboard" />
</p>

## Features

- **Two output modes**: PlayStation (native, no virtual pad) and Xbox 360 (via ViGEmBus). Xbox 360 mode also works with other USB / Bluetooth HID gamepads.
- **USB and Bluetooth** DualSense / DualShock 4, with battery level and charging state.
- **Live input view** of sticks, triggers, buttons and touchpad.
- **Profiles** with stick sensitivity, deadzone, vibration on/off and intensity, adaptive trigger presets, touchpad mode and light bar color. Pick a profile from the drop-down, save the current settings under a new name, or delete one. Profiles can switch automatically when a listed game is in focus.
- **Global shortcuts**: `Ctrl+Shift+F9` next output mode, `Ctrl+Shift+F10` next profile.
- **Tray mode** and optional start with Windows (starts quietly in the tray).
- **Driver setup** for ViGEmBus and HidHide from the official Nefarius releases (signature checked).
- 5 themes, each with its own animated effect and animated borders: Kirito (night rain, the default, styled after kirito1337.org), Inferno (fire embers), Glacier (snow and ice), Sakura (cherry petals) and Midnight (starfield). Effects can be turned off.
- Every change is saved automatically; **Reset all** in Drivers & app restores the defaults.

<p align="center">
  <img src="docs/themes.png" width="900" alt="Inferno, Glacier, Sakura and Midnight themes" />
</p>

<p align="center">
  <img src="docs/settings.png" width="445" alt="Controller settings" />
  <img src="docs/drivers.png" width="445" alt="Drivers and app" />
</p>

## Requirements

- Windows 10 or 11, 64-bit
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) to build from source
- ViGEmBus for Xbox 360 mode
- HidHide is optional (hides the PlayStation controller from games to avoid double input)

Driver installation needs administrator approval. ViGEmBus is archived upstream; check its current support status before installing it.

## Build and run

```powershell
dotnet run --project .\DS4Kiri.csproj
```

## Create a portable release

```powershell
.\Publish-Portable.ps1
```

This writes a self-contained, single-file `DS4Kiri.exe` to `portable\`. No extra files are needed.

Settings are saved in `config.json` next to the exe when that folder is writable (portable mode), otherwise in `%APPDATA%\DS4Kiri`. Unexpected errors are logged to `error.log` in the same folder.

## Other gamepads

When no PlayStation controller is connected, Xbox 360 mode reads standard HID gamepad and joystick reports and maps their axes, buttons and D-pad to the virtual Xbox controller. Compatibility depends on the controller's HID report descriptor; proprietary or XInput-only devices may not be recognized. Generic controllers do not report battery or vibration through this mode.

## Project layout

- `Config/` — app and profile settings
- `Engine/` — controller polling and virtual controller output
- `Hid/` — Sony and generic HID input/output reports
- `Mapping/` — input mapping, trigger effects and the live input view
- `Native/` — Windows interop
- `Services/` — drivers, HidHide, startup, tray, hotkeys, auto profiles, error log
- `Ui/` — owner-drawn WinForms interface (themes and particle effects, widgets, animated logo, dialogs)
- `Assets/` — app icon and logo (regenerate with `Tools\Make-Icon.ps1`)

## Links

- Website: [kirito1337.org](https://kirito1337.org/)
- Discord: [discord.gg/4sgq9Y5BuY](https://discord.gg/4sgq9Y5BuY)
- YouTube: [@Kirito1337x](https://www.youtube.com/@Kirito1337x)

## License

This project is distributed under the MIT License. See [LICENSE](./LICENSE).

DS4Kiri is an independent community project and is not affiliated with or endorsed by Sony Interactive Entertainment or Nefarius Software Solutions.
