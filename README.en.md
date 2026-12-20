# MBHelper — lightweight replacement for HONOR PC Manager

[Русский](README.md) | **English**

Runs in the system tray, shows Windows 11-style OSD popups for Fn hotkeys, switches performance modes, sets battery charge limits, controls Eye Care color temperature, and reads the built-in touchpad NFC tag. No telemetry, no network calls, no background services, and no vendor drivers required.

Two components:

| File | Description | Memory |
|---|---|---|
| `MBHelper.exe` (~270 KB, 170 KB icon) | Tray core: Fn hotkeys, OSD, BIOS WMI, Eye Care. Always running on built-in .NET Framework 4.8 | ~35 MB |
| `settings\MBHelper.Settings.exe` | **WinUI 3** settings window (.NET 10, Mica backdrop, Windows 11 Settings style). Runs only while open and exits on close | ~180–200 MB while open |

Open Settings by clicking the tray icon, pressing the HONOR key (F10), or launching `MBHelper.exe` again. Right-click the tray icon for the quick menu. If the `settings` folder is absent, all core controls work from the tray menu.

Tested live on **HONOR MagicBook BRI-XX** (Ryzen 7 8845HS, BIOS 1.09).

## Settings Window

- **Home:** Battery percentage and live charge/discharge wattage, Windows power mode (Best power efficiency / Balanced / Best performance), firmware performance mode (Fn+P), CPU/GPU/battery temperatures and fan RPM, battery charge threshold (presets or custom range), Charge Turbo toggle, Lid-open power-on, Fn-Lock, **Eye Care** color temperature (GDI gamma ramp), **Keyboard backlight** mode, and **OS Auto Recovery** (auto-hidden if unsupported by BIOS).
- **Keys:** Lists only keys actually observed on this laptop (`SeenKeys`). Rebind keys to default/none/MBHelper/screenshot/media/custom app, or suppress OSD for firmware-handled keys. Includes volume step and Fn+P ↔ Windows power mode sync.
- **NFC (touchpad):** Safe read-only probe for the embedded `ACPI\NTAG0001\1` dynamic NFC tag via `\\.\SPBNFCDRIVER` (7-byte UID, Capability Container capacity, NDEF URI/MIME/Text decoding, selectable hex dump).
- **Notifications:** OSD position and duration, unknown-key debug option, preview button.
- **System:** Autostart task management and repair, active PC Manager conflict warning, log, diagnostics, device info.

Changes apply immediately: Settings writes `settings.ini` and signals the tray core via named events. If you switch modes via Fn+P, the window updates automatically.

## How It Works

MagicBook BIOS reports Fn hotkeys via `root\WMI:OemWMIEvent` (`Force` field = key code), handled by the inbox Windows `wmiacpi` driver—**no HONOR services or drivers are needed**.

Keys marked ✓ have been verified live on BRI-XX; others come from HONOR's OSD event table.

| Key / Event | Code | Default MBHelper Action |
|---|---|---|
| F1 / F2 brightness ✓ | 0x281 / 0x282 | Handled by Windows; MBHelper shows OSD |
| F3 touchpad ✓ | 0x2A3 off / 0x283 on | OSD (toggled by firmware) |
| F4–F6 volume | 0x284 / 0x285 / 0x286 | Windows Core Audio + OSD slider |
| F7 mic mute ✓ | 0x287 | Mutes/unmutes **all** microphones, toggles BIOS LED, OSD |
| F8 camera ✓ | 0x288 | Without PC Manager: disables/enables camera device in Windows. With PC Manager: displays status only |
| Wi-Fi | 0x289 | Toggles Wi-Fi radio (Native Wi-Fi API), OSD |
| F10 HONOR key ✓ | 0x28A | Opens MBHelper Settings |
| F11 HONOR key ✓ | 0x28B | None (rebindable) |
| F11 long press | 0x28F | None (rebindable) |
| F12 screenshot ✓ | 0x28E | Opens Snipping Tool |
| Retractable camera (out / in) | 0x2E0 / 0x2E1 | OSD (models with pop-up camera) |
| Fn+P performance mode ✓ | 0x2A1 on / 0x2A0 off / 0x2A8 Hunter | OSD + syncs Windows power mode |
| Mode switch failure | 0x2A5 / 0x2A6 | OSD warning |
| Fn+Space keyboard backlight ✓ | 0x2B1 off / 0x2B2 low / 0x2B3 high / 0x2B4 auto | OSD (toggled by firmware) |
| Win-key lock | 0x28C / 0x28D | OSD |
| Refresh rate | 0x2A7 | Toggles max/min refresh rate, OSD |
| Charger / USB-C PD / USB4 warnings | 0x296, 0x293, 0x294, 0x290, 0x291 | OSD warnings |

## BIOS WMI Commands (`root\WMI:OemWMIMethod`, `OemWMIfun`)

| Feature | Opcode | Notes / Source |
|---|---|---|
| Battery charge threshold (get / set) | `0x1103` / `0x1003` | `huawei-wmi` (start, end %) |
| Fn-Lock (get / set) | `0x0604` / `0x0704` | `huawei-wmi` (`2`=on, `1`=off) |
| Mic mute LED (set) | `0x0B04` | `huawei-wmi` (`1`/`0`) |
| Charge Turbo (get / set) | `0x3406` / `0x3306` | `PowerPolicyPlugin.dll` / `CommonUIManagePlugin.dll` |
| Performance mode (get / set / support) | `0x0E04` / `0x0F04` / `0x1004` | `0`=Normal, `1`=Perf, `3`=Hunter, `4`=Silent Hunter |
| Temperature / Fan RPM | `0x0202` / `0x0802` | CPU=`5`, GPU=`6`, Battery=`0x0E`; Fan `0..1` |
| Lid-open power-on (set / get) | `0x1D06` / `0x1E06` | `MonPowerPlugin.dll` |
| Keyboard backlight (set / get) ✓ | `0x1206` / `0x1306` | `PowerPolicyPlugin.dll` (live-verified on BRI-XX: `0x1306` → `2`) |
| OS Auto Recovery (set / get) | `0x2D06` / `0x2E06` | `MonPowerPlugin.dll` (unsupported on BRI-XX; UI auto-hides) |
| Read-only `--diag` probes | `0x0607` (`AMD_PL_GET`), `0x1202` (`EAG_STATUS_GET`), `0x1302` (`ESL_STATUS_GET`), `0x1203`/`0x1403`/`0x1603` (`SMART_CHARGE_*`), `0x3C06` (`AC_STATUS_GET`), `0x3706` (`CAM_STATUS_GET`), `0x0E06` (`BOOT_INFO_GET`) | Read-only diagnostic probes logged to `diag.txt` |

## Eye Care (`src\EyeCare.cs`)

Pure Win32 GDI color-temperature filter (`GetDeviceGammaRamp` / `SetDeviceGammaRamp`) with no HONOR DLLs required. Modes: **Off**, **Low (~5000K)**, **Medium (~4000K)**, **High (~3200K)**. Configurable from the tray submenu or Settings → Home (`EyeCareMode` in `settings.ini`). Restores the original gamma ramp automatically on exit.

## Touchpad NFC Tag (`ACPI\NTAG0001\1`)

The touchpad NFC module is a passive **NXP NTAG** dynamic tag on I2C/SPB (`ACPI\NTAG0001\1`, `SpbNfcDriver.sys`, class `System`, symlink `\\.\SPBNFCDRIVER`)—not a full PC/SC or `NfcCx` reader.

`src\NfcTag.cs` talks to it directly without HONOR PC Manager and **without administrator elevation**:
- Opens the underlying SPB/I2C target (`\Device\RESOURCE_HUB\<ConnectionId>`) using `IOCTL 0x04001c00` (0-byte in/out) and always closes it with `IOCTL 0x04001c04` in `finally`.
- Reads 16-byte chunks using a 2-byte big-endian **byte offset** (`0x00..0xA0`, 176 bytes total) via `WriteFile` (len == 2) + `ReadFile`.
- Extracts the 7-byte UID (live-verified on BRI-XX: `1D:8C:19:00:40:0C:00`), parses the Capability Container (`E1 10 6D 00` → NFC Forum Type 2 v1.0, 872 B, R/W), and decodes NDEF records (URI `0x55`, Text `0x54`, and MIME `TNF=0x02` such as `application/vnd.huawei.handoff.ndefmsg`).

Writes longer than 2 bytes are gated by the vendor driver's embedded command filter (`BCrypt` SHA-256), so `NfcTag.cs` stays strictly **read-only**.

## Build & Install

| Command | Output | Requirements |
|---|---|---|
| `build.cmd` | `bin\` (core + `settings\` folder, ~38 MB) | .NET 10 Runtime & Windows App Runtime 2.6 |
| `build.cmd portable` | `bin-portable\` (two standalone EXEs) | None (self-contained .NET 10 + Windows App SDK) |

- Core `MBHelper.exe` builds with Windows' built-in `csc.exe` (.NET Framework 4.8).
- Settings `MBHelper.Settings.exe` requires the .NET 10 SDK (`winget install Microsoft.DotNet.SDK.10`). If `dotnet` on `PATH` has no SDKs, `build.cmd` automatically falls back to `%USERPROFILE%\.dotnet\dotnet.exe` (setting `DOTNET_ROOT` and `PATH`).
- Copy the full output folder (`bin` or `bin-portable`) to a permanent path such as `C:\Tools\MBHelper\` and launch `MBHelper.exe` (admin rights required for BIOS WMI).
- Run `MBHelper.exe --diag` (elevated) for a read-only BIOS and hardware check written to `%LOCALAPPDATA%\MBHelper\diag.txt`.

## Removing HONOR PC Manager

Use [HonorCleaner](../HonorCleaner/README.en.md) to remove PC Manager, QiAnXin, YOYO/AI services, bloat drivers, and registry leftovers safely while preserving hardware drivers (`SpbNfcDriver`, `WDTDrv`, `ASvidDMFT`, Senary/Fortemedia/Nahimic audio). **Turn the camera ON with F8 before removing PC Manager.**

## Command-Line Flags

| Flag | Description |
|---|---|
| `--diag` | Read-only self-check → `%LOCALAPPDATA%\MBHelper\diag.txt` |
| `--osd-preview <dir>` | Render all OSD styles to PNG |
| `--install-autostart` / `--remove-autostart` | Manage elevated Task Scheduler entry |
| `--tray` | Start silently in tray without opening Settings |

## Source Layout

- `src\` — Tray core (C# 5, .NET Framework 4.8). `Bios.cs`, `Config.cs`, `Hardware.cs`, `Native.cs`, `Autostart.cs`, `Keys.cs`, `EyeCare.cs`, and `NfcTag.cs` are shared directly with Settings.
- `settings\` — WinUI 3 settings app (.NET 10, Windows App SDK 2.6.5, unpackaged). `-p:Portable=true` produces a self-contained single-file EXE.
