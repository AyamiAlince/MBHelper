<div align="center">

<img src="settings/Assets/AppIcon.png" alt="MBHelper Icon" width="96" height="96" />

# MBHelper

**Lightweight, open-source, zero-telemetry replacement for HONOR PC Manager**

[![Windows 11](https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](https://github.com/AyamiAlince/MBHelper)
[![.NET](https://img.shields.io/badge/.NET-4.8%20%2B%2010%20WinUI%203-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Zero Telemetry](https://img.shields.io/badge/Telemetry-0%25%20%E2%80%A2%20Offline-00B294?style=flat-square)](#)
[![Build](https://img.shields.io/github/actions/workflow/status/AyamiAlince/MBHelper/release.yml?style=flat-square&label=release%20build)](.github/workflows/release.yml)
[![Release](https://img.shields.io/github/v/release/AyamiAlince/MBHelper?style=flat-square&color=0078D4)](../../releases)

**English** · [Русский](README.ru.md)

</div>

---

Lives in the system tray, displays Windows 11–style OSD popups for Fn hotkeys, switches performance & power modes, controls battery charge limits and keyboard backlight, reads the **integrated touchpad NFC tag**, and applies a built-in **Eye Care** color temperature filter. **No updates, no cloud, no telemetry, no vendor services, no extra drivers.**

Tested live on **HONOR MagicBook BRI-XX** (Ryzen 7 8845HS, BIOS `1.09`).

## ✨ Architecture

| Component | Description | RAM |
|---|---|---|
| `MBHelper.exe` | Always-on tray core: Fn hotkeys, acrylic OSD, BIOS WMI, Eye Care, NFC probe. Runs on built-in **.NET Framework 4.8** | ~35 MB |
| `settings\MBHelper.Settings.exe` | **WinUI 3** settings window (.NET 10, Mica backdrop, Windows 11 Settings style). Runs **only while open** and exits on close | ~180–200 MB *(open only)* |

Open settings by clicking the tray icon, pressing the **HONOR key (F10)**, or launching `MBHelper.exe` again. Right-click the tray icon for a quick menu. If the `settings` folder is absent, everything remains accessible from the tray.

---

## 🚀 Features

### 🏠 Home
- **Battery & Power** — live charge %, AC/discharging wattage (`BatteryStatus.ChargeRate`), Windows Power Mode (`Eco` / `Balanced` / `Performance`, synced with AMD PMF).
- **Firmware Mode (`Fn+P`)** — reads and switches laptop BIOS performance mode (`Normal` / `Performance` / `Hunter` on supported models).
- **Sensors** — CPU, GPU, and battery temperatures + fan RPM (`OemWMIfun 0x0202`, `0x0802`). Unsupported sensors hide automatically.
- **Charge Limit & Charge Turbo** — preset (`70–90%`, `50–80%`, `40–70%`, unlimited) or custom range, plus Turbo charging (`0x3306`/`0x3406`).
- **Keyboard Backlight (`0x1306`/`0x1406`) & timeout (`0x1206`/`0x1106`)** — Off / Low / High / Auto; timeout 15 s / 30 s / 1 / 5 / 10 min / Never *(verified live on BRI-XX)*.
- **OS Auto Recovery (`0x2E06`/`0x2D06`)** — BIOS switch (auto-hidden when unsupported).
- **Eye Care (`EyeCare.cs`)** — pure Win32 GDI `SetDeviceGammaRamp` color temperature filter (**Off / ~5000K / ~4000K / ~3200K**) with clean restore on exit, **no Honor DLLs**.
- **Power & Input** — Power on lid open (`0x1D06`/`0x1E06`) and Fn-Lock (`0x0604`/`0x0704`).

### 📡 NFC (Touchpad)
Directly probes the integrated touchpad NFC chip (**`ACPI\NTAG0001\1`**, NXP NTAG dynamic NFC tag over I2C/SPB) via **`\\.\SPBNFCDRIVER`** — **no Honor PC Manager and no elevation required**:
- Opens/closes `\Device\RESOURCE_HUB\<ConnectionId>` via `IOCTL 0x04001c00` / `0x04001c04`.
- Performs safe **read-only** 2-byte big-endian offset selects + 16-byte raw reads (`0x00..0xA0`).
- Displays 7-byte **UID**, Capability Container (`NFC Forum Type 2 v1.0, 872 B`), decoded **NDEF** records (**URI**, **Text**, **MIME**), and selectable raw hex dump.
- Verified live on BRI-XX: UID `1D:8C:19:00:40:0C:00`, CC `E1 10 6D 00`.

> [!NOTE]
> `SpbNfcDriver.sys` enforces an internal command filter and SHA-256 check on `WriteFile` payloads longer than 2 bytes. MBHelper intentionally performs **safe read-only** inspection without bypassing vendor driver checks.

### ⌨️ Hotkeys & Rebinding
MagicBook exposes Fn keys as WMI events (`root\WMI:OemWMIEvent`, handled by built-in Windows `wmiacpi` — **no HONOR drivers needed**).

| Key / Event | Code | Default Action |
|---|---|---|
| F1 / F2 Brightness ✓ | `0x281` / `0x282` | OSD with level *(handled by Windows)* |
| F3 Touchpad ✓ | `0x2A3` / `0x283` | OSD *(handled by firmware)* |
| F4–F6 Volume | `0x284` / `0x285` / `0x286` | Windows Core Audio + OSD slider |
| F7 Microphone ✓ | `0x287` | Toggle all mics + BIOS LED (`0x0B04`) + OSD |
| F8 Camera ✓ | `0x288` | Disable/enable camera device via `pnputil` *(OSD-only while PC Manager is running)* |
| Wi-Fi | `0x289` | Toggle Wi-Fi radio (Native Wi-Fi API) + OSD |
| F10 HONOR Key ✓ | `0x28A` | Open MBHelper window |
| F11 HONOR Key ✓ | `0x28B` | None *(rebindable)* |
| F11 Long Press | `0x28F` | None *(rebindable)* |
| F12 Screenshot ✓ | `0x28E` | Open Snipping Tool |
| Fn+P Performance ✓ | `0x2A1` / `0x2A0` / `0x2A8` / `0x2A5` / `0x2A6` | OSD + sync Windows Power Mode |
| Fn+Space Backlight ✓ | `0x2B1`–`0x2B4` | OSD *(Off / Low / High / Auto)* |
| Retractable Camera | `0x2E0` / `0x2E1` | OSD *(out / in)* |
| Win-key Lock | `0x28C` / `0x28D` | OSD |
| Refresh Rate | `0x2A7` | Toggle max/min display refresh rate + OSD |
| USB-C / PD / Charger | `0x290`, `0x291`, `0x293`, `0x294`, `0x296` | Warning OSD |

Rebindable actions (`Key.<hex>=<action>` in `settings.ini`): `default`, `none`, `mbhelper`, `screenshot`, `playpause`, `next`, `prev`, or `run:<path>|<args>` (launched non-elevated via Explorer).

---

## 🛠️ BIOS Commands (`OemWMIMethod.OemWMIfun`)

| Feature | Opcode | Notes |
|---|---|---|
| Battery charge threshold | `0x1103` / `0x1003` | Start / end % (`huawei-wmi` compatible) |
| Charge Turbo | `0x3406` / `0x3306` | Read / write turbo charging |
| Fn-Lock | `0x0604` / `0x0704` | Read / write (`2` = on, `1` = off) |
| Mic Mute LED | `0x0B04` | Hardware LED on F7 |
| Performance mode | `0x0E04` / `0x0F04` / `0x1004` | Normal / Perf / Hunter / support level |
| Temperatures / Fans | `0x0202` / `0x0802` | CPU (`5`), GPU (`6`), Battery (`0x0E`); Fan `0..1` RPM |
| Lid-open power on | `0x1E06` / `0x1D06` | Read / write |
| Keyboard backlight / timeout | `0x1306` / `0x1406`, `0x1206` / `0x1106` | Read / write (mode `0x02` Off, `0x03` Low, `0x04` High, `0x10` Auto; timeout is 16-bit seconds) *(live-verified on BRI-XX)* |
| OS Auto Recovery | `0x2E06` / `0x2D06` | Read / write *(auto-hidden if unsupported)* |
| Read-only `--diag` probes | `0x0607`, `0x1202`, `0x1302`, `0x1203`, `0x1403`, `0x1603`, `0x3C06`, `0x3706`, `0x0E06` | AMD PL, EAG/ESL, Smart Charge, AC/Cam/Boot status |

---

## 📦 Build & Install

| Command | Output | Requirements |
|---|---|---|
| `build.cmd` | `bin\` (~38 MB) | .NET 10 Runtime + Windows App Runtime |
| `build.cmd portable` | `bin-portable\` (2 single-file exes) | None (self-contained) |

- The core `MBHelper.exe` builds with Windows' built-in `csc.exe` (.NET Framework 4.8).
- `build.cmd` automatically falls back to `%USERPROFILE%\.dotnet\dotnet.exe` if `dotnet` on `PATH` has no SDK.
- Copy the full `bin` (or `bin-portable`) folder to a permanent location (e.g., `C:\Tools\MBHelper\`), run `MBHelper.exe`, and enable **Launch at Windows sign-in** under **System** (creates a highest-privilege scheduled task with no UAC prompt).

> [!IMPORTANT]
> **Before removing HONOR PC Manager**, press **F8** to make sure the camera is powered **ON**. A powered-off camera is invisible to Windows and cannot be re-enabled without PC Manager's RPC service. Use [HonorCleaner](https://github.com/AyamiAlince/HonorCleaner) to cleanly remove PC Manager, QiAnXin, and `OSDServer`.

---

## 💻 CLI Flags

| Flag | Action |
|---|---|
| `--diag` | Read-only hardware & BIOS self-check → `%LOCALAPPDATA%\MBHelper\diag.txt` |
| `--tray` | Start silently in the system tray |
| `--osd-preview <dir>` | Render all OSD styles to PNG |
| `--install-autostart` / `--remove-autostart` | Manage scheduled task *(requires Admin)* |
| `--quiet` | Suppress opening `diag.txt` after `--diag` |

## 📁 Project Structure

- `src\` — tray core (C# 5 / .NET Framework 4.8). `Bios.cs`, `Config.cs`, `Hardware.cs`, `Native.cs`, `Autostart.cs`, `Keys.cs`, `EyeCare.cs`, and `NfcTag.cs` are shared with the WinUI 3 settings app.
- `settings\` — unpackaged WinUI 3 app (.NET 10, Windows App SDK).
- `.github\workflows\release.yml` — automated GitHub Actions builds (`standard` + `portable` zips) on `v*` tag push.
