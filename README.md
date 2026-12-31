<div align="center">

<img src="settings/Assets/AppIcon.png" alt="MBHelper Icon" width="96" height="96" />

# MBHelper

**轻量、开源、零遥测的 HONOR 电脑管家替代品（增强版）**

[![Windows 11](https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-0078D4?style=flat-square&logo=windows11&logoColor=white)](#)
[![.NET](https://img.shields.io/badge/.NET-4.8%20%2B%2010%20WinUI%203-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Zero Telemetry](https://img.shields.io/badge/Telemetry-0%25%20%E2%80%A2%20Offline-00B294?style=flat-square)](#)
[![Build](https://img.shields.io/github/actions/workflow/status/chenheike/MBHelper/release.yml?style=flat-square&label=release%20build)](.github/workflows/release.yml)

**简体中文** · [English](README.en.md) · [Русский](README.ru.md)

</div>

---

常驻系统托盘，为 Fn 热键显示 Windows 11 风格的 OSD 弹窗，切换性能与电源模式，控制电池充电限制、键盘背光和屏幕亮度，读取**触控板集成 NFC 标签**，内置**护眼**色温滤镜，并附带一套完整的**系统工具**（体检、清理、启动项、软件管理、进程与内存、设备与驱动、系统信息）、**硬件调节**（刷新率 / HDR / GPU 模式 / 色域 / 风扇）、**智慧音频**与**荣耀服务禁用/恢复**。**无更新、无云端、无遥测。**

已在 **HONOR MagicBook BRI-XX**（Ryzen 7 8845HS，BIOS `1.09`）与 **DRA-XX**（BIOS `1.15`）上实机验证。

## ✨ 架构

| 组件 | 说明 | 内存 |
|---|---|---|
| `MBHelper.exe` | 常驻托盘核心：Fn 热键、亚克力 OSD、BIOS WMI、护眼、NFC 探测、各类系统工具。运行于内置 **.NET Framework 4.8** | ~35 MB |
| `settings\MBHelper.Settings.exe` | **WinUI 3** 设置窗口（.NET 10，Mica 背景，Windows 11 设置风格）。**仅在打开时运行**，关闭即退出。便携版内嵌在 `MBHelper.exe` 中，首次打开时自动解包 | ~180–200 MB *（仅打开时）* |

点击托盘图标、按 **HONOR 键（F10）** 或再次启动 `MBHelper.exe` 即可打开设置。右键托盘图标可打开快捷菜单。若 `settings` 文件夹不存在，所有功能仍可在托盘中访问。

---

## 🚀 功能

### 🏠 主页
- **电池与电源** — 实时电量百分比、外接电源/放电功率（`BatteryStatus.ChargeRate`）、Windows 电源模式（`Eco` / `Balanced` / `Performance`，与 AMD PMF 同步）。
- **固件模式（`Fn+P`）** — 读取并切换笔记本 BIOS 性能模式（支持的机型为 `Normal` / `Performance` / `Hunter`；Hunter 模式始终在列表中显示）。
- **传感器** — CPU、核显、电池温度 + 风扇转速（`OemWMIfun 0x0202`、`0x0802`）。不支持的传感器会自动隐藏。
- **充电限制与快充** — 预设（`70–90%`、`50–80%`、`40–70%`、不限制）或自定义范围，以及快充（`0x3306`/`0x3406`）。
- **界面语言** — 设置 → 系统 → 语言：简体中文（默认）/ English / Русский / 繁體中文，即时生效并写入配置。
- **键盘背光（`0x1306`/`0x1406`）与背光超时（`0x1206`/`0x1106`）** — 关 / 低 / 高 / 自动；超时 15 秒 / 30 秒 / 1 / 5 / 10 分钟 / 永不。
- **OS Auto Recovery（`0x2E06`/`0x2D06`）** — BIOS 开关（不支持时自动隐藏）。
- **护眼** — 纯 Win32 GDI `SetDeviceGammaRamp` 色温滤镜（**关 / ~5000K / ~4000K / ~3200K**），退出时干净还原，**不依赖 Honor DLL**。
- **电源与输入** — 开盖自动开机（`0x1D06`/`0x1E06`）与 Fn-Lock（`0x0604`/`0x0704`）。

### 📡 NFC（触控板）
通过 **`\\.\SPBNFCDRIVER`** 直接探测触控板集成 NFC 芯片（**`ACPI\NTAG0001\1`**，I2C/SPB 上的 NXP NTAG 动态 NFC 标签）——**无需 Honor PC Manager，也无需提权**：
- 通过 `IOCTL 0x04001c00` / `0x04001c04` 打开/关闭 `\Device\RESOURCE_HUB\<ConnectionId>`。
- 执行安全的**只读** 2 字节大端偏移选择 + 16 字节原始读取（`0x00..0xA0`）。
- 显示 7 字节 **UID**、能力容器（`NFC Forum Type 2 v1.0, 872 B`）、解码后的 **NDEF** 记录（**URI**、**Text**、**MIME**），以及可选原始 hex 转储。
- 已在 BRI-XX 实机验证：UID `1D:8C:19:00:40:0C:00`，CC `E1 10 6D 00`。

> [!NOTE]
> `SpbNfcDriver.sys` 对超过 2 字节的 `WriteFile` 载荷强制内部命令过滤与 SHA-256 校验。MBHelper 刻意只做**安全的只读**检查，不绕过厂商驱动校验。

### ⌨️ 热键与重映射
MagicBook 通过 WMI 事件暴露 Fn 键（`root\WMI:OemWMIEvent`，由 Windows 内置 `wmiacpi` 处理——**无需 HONOR 驱动**）。

| 按键 / 事件 | 代码 | 默认动作 |
|---|---|---|
| F1 / F2 亮度 ✓ | `0x281` / `0x282` | 带数值的 OSD *(由 Windows 处理)* |
| F3 触控板 ✓ | `0x2A3` / `0x283` | OSD *(由固件处理)* |
| F4–F6 音量 | `0x284` / `0x285` / `0x286` | Windows Core Audio + OSD 滑块 |
| F7 麦克风 ✓ | `0x287` | 切换所有麦克风 + BIOS 指示灯（`0x0B04`）+ OSD |
| F8 摄像头 ✓ | `0x288` | 通过 `pnputil` 禁用/启用摄像头设备 *(PC Manager 运行时仅显示 OSD)* |
| Wi-Fi | `0x289` | 切换 Wi-Fi 无线电（Native Wi-Fi API）+ OSD |
| F10 HONOR 键 ✓ | `0x28A` | 打开 MBHelper 窗口 |
| F11 HONOR 键 ✓ | `0x28B` | 无操作 *(可重映射)* |
| F11 长按 | `0x28F` | 无操作 *(可重映射)* |
| F12 截屏 ✓ | `0x28E` | 打开截图工具 |
| Fn+P 性能 ✓ | `0x2A1` / `0x2A0` / `0x2A8` / `0x2A5` / `0x2A6` | OSD + 同步 Windows 电源模式 |
| Fn+空格 背光 ✓ | `0x2B1`–`0x2B4` | OSD *(关 / 低 / 高 / 自动)* |
| 升降摄像头 | `0x2E0` / `0x2E1` | OSD *(升起 / 收回)* |
| Win 键锁定 | `0x28C` / `0x28D` | OSD |
| 刷新率 | `0x2A7` | 切换屏幕最高/最低刷新率 + OSD |
| USB-C / PD / 充电器 | `0x290`, `0x291`, `0x293`, `0x294`, `0x296` | 警告 OSD |

可重映射动作（`settings.ini` 中 `Key.<hex>=<action>`）：`default`、`none`、`mbhelper`、`screenshot`、`playpause`、`next`、`prev`、`key:<组合键>`（如 `key:Ctrl+Shift+Esc`，通过 SendInput 发送）或 `run:<path>|<args>`（通过资源管理器以非提权方式启动）。

### 🔔 通知（OSD）
- 屏幕位置：底部 / 顶部 / 居中；显示时长可调（默认 1.6 秒）。
- 可显示未知按键代码（调试用），提供「显示示例」按钮预览所有样式。

### 🧰 系统工具
- **一键体检（`SysCheck.cs`）** — 8 项只读检查，满分 100 分，给出等级与扣分项。
- **进程与内存（`ProcessTools.cs`）** — 进程列表按内存排序，支持结束进程、清空工作集、清理空闲进程，显示物理内存总量/可用量。
- **网速悬浮窗（`NetMonitor.cs` / `FloatWindow.cs`）** — 桌面置顶无边框小窗，实时显示 ↓/↑ 网速；位置可配置。
- **弹窗拦截（`PopupGuard.cs`）** — 本地规则文件（进程名|标题关键词|动作：hide / close / log），默认关闭。
- **截图与录屏（`ScreenTools.cs`）** — 打开截图工具、开始/停止录屏、投影、投屏、手机连接、显示设置、显示切换（`DisplaySwitch`）。
- **诊断报告（`DiagReport.cs`）** — 一键生成纯文本诊断报告（系统信息、问题设备、驱动、服务等）。

### 🧹 清理
- **垃圾扫描（`JunkScanner.cs`）** — 临时文件、缓存目录、回收站等可清理位置；支持回收站/直接删除两种模式、清理白名单、按天数过滤、大文件扫描（阈值可调，只列出不删除）。
- 每个清理项显示大小与路径，清理前可逐项勾选。

### 🚀 启动项
- 枚举 HKCU / HKLM Run、WOW6432Node Run、用户/公共启动文件夹以及孤立的 `StartupApproved` 记录（`StartupItems.cs`）。
- 与任务管理器相同方式启用/禁用（写 `StartupApproved`；无权限时回退为移动 Run 值 / 重命名快捷方式）。

### 📦 软件
- 从卸载注册表读取已安装软件（名称、发布者、版本、大小、安装日期），支持筛选、卸载、静默卸载（MSI / NSIS 等，`AppInventory.cs`）。

### 🖥️ 系统信息
- 硬件摘要（CPU、内存、磁盘、显卡、系统版本、机型、BIOS、开机时长）、电池设计容量 / 满充容量 / 健康度 / 循环次数（`SysInfo.cs`）。

### 🔌 设备与驱动
- **有问题的设备** — `Win32_PnPEntity` 非零错误码设备（黄色感叹号）及错误码说明（`DeviceDiag.cs`）。
- **第三方驱动** — 列出非微软签名的第三方驱动（`DeviceDiag.cs`）。
- **设备检查（`DeviceCheck.cs`）** — 基于 `pnputil` 的只读检查与修复建议。

### 🎛️ 硬件
- **亮度** — 直接写 `WmiMonitorBrightnessMethods`，写入后回读校验（`Hardware.cs`）。
- **刷新率** — 切换显示器刷新率。
- **HDR** — 通过 DisplayConfig 读写高级彩色 / HDR 状态（`Display.cs`）。
- **护眼色温** — 2000–6500 K 可调（6500 K = 关闭）。
- **GPU 模式** — 独显直连 / 混合 / 集显（仅 BIOS 暴露 GPUMode 时可切，`GpuMode.cs`）；附带 NVML 读取独显温度/功耗/频率（`Nvml.cs`、`Sensors.cs`）。
- **自动亮度** — 电源策略通道优先，WMI ALS 通道兜底（`ColorProfile.cs`）。
- **色域（ICC 配置）** — 列出并应用 ICC 配置（需在设置中开启写入开关）。
- **OLED 防护** — 深色主题 + 亮度上限。
- **风扇与传感器（`FanControl.cs`）** — 读取风扇转速、探测风扇写命令、自定义风扇曲线与闭环控制。**注意：** 部分机型 EC 不接受写转速命令（仅能读取），探测失败时页面会明确提示，不会误写入。

### 🎵 智慧音频
读写 `HKCU\Software\HONOR\PCManager\SmartAudio` 注册表（`SmartAudio.cs`），对应原版荣耀电脑管家的智慧音频设置：
- 外放 / 耳机输出模式：`PlayOutEffect` / `HeadphoneSoundEffect`（Spatial / Stereo / DTS）
- 立体声风格：`StereoSoundStyle`（0 Standard / 1 Vocal / 2 Music / 3 Film / 4 Game）
- DTS 风格：`DtsSoundStyle`（0 Smart / 1 Vocal / 2 Music / 3 Film / 4 Game）
- 耳机类型：`EarphoneStyle`（0 HeadPhone / 1 InEar / 2 Earbuds）
- 支持刷新状态与恢复默认。

### 🛡️ 荣耀服务
列出并管理荣耀电脑管家家族服务（`HonorServices.cs`）：`MBAMainService`、`HunterCampService`、`HnUpdateService`、`MagicAnimationService`、`GuardService`、`OSDServer`、`QAXDefender.SDK`、`QaxEngManager`。
- **一键禁用** — 停止服务、启动类型改为「禁用」，并结束残留的荣耀进程；首次禁用前会把原启动类型与运行状态备份到 `settings.ini` 的 `HonorSvcBackup`。
- **关闭全部服务（保留 Magic 视界）** — 禁用除 `MagicAnimationService` 外的全部荣耀服务，把 Magic 视界服务设为自动启动并运行，同时写入当前用户开机启动项（`MagicAnimation\Launcher.exe start`），让 Magic 视界随用户登录自动启动。
- **恢复荣耀服务（原版）** — 按备份还原启动类型、重启原先运行的服务，并拉起 `PCManagerTray.exe`；同时移除本工具添加的 Magic 视界启动项。
- 适合不想彻底删除荣耀电脑管家、只想临时禁用、随时可恢复的场景。

---

## 🛠️ BIOS 命令（`OemWMIMethod.OemWMIfun`）

| 功能 | 操作码 | 备注 |
|---|---|---|
| 电池充电阈值 | `0x1103` / `0x1003` | 起始 / 终止 %（兼容 `huawei-wmi`） |
| 快充 | `0x3406` / `0x3306` | 读取 / 写入快充 |
| Fn-Lock | `0x0604` / `0x0704` | 读取 / 写入（`2` = 开，`1` = 关） |
| 麦克风静音指示灯 | `0x0B04` | F7 硬件指示灯 |
| 性能模式 | `0x0E04` / `0x0F04` / `0x1004` | 普通 / 性能 / Hunter / 支持级别 |
| 温度 / 风扇 | `0x0202` / `0x0802` | CPU（`5`）、GPU（`6`）、电池（`0x0E`）；风扇 `0..1` RPM |
| 开盖自动开机 | `0x1E06` / `0x1D06` | 读取 / 写入 |
| 键盘背光 / 超时 | `0x1306` / `0x1406`，`0x1206` / `0x1106` | 读取 / 写入（模式 `0x02` 关、`0x03` 低、`0x04` 高、`0x10` 自动；超时为 16 位秒数）*(已在 BRI-XX 实机验证)* |
| OS Auto Recovery | `0x2E06` / `0x2D06` | 读取 / 写入 *(不支持时自动隐藏)* |
| 只读 `--diag` 探测 | `0x0607`, `0x1202`, `0x1302`, `0x1203`, `0x1403`, `0x1603`, `0x3C06`, `0x3706`, `0x0E06` | AMD PL、EAG/ESL、Smart Charge、AC/摄像头/启动状态 |

---

## 📦 构建与安装

| 命令 | 输出 | 要求 |
|---|---|---|
| `build.cmd` | `bin-portable\MBHelper.exe`（单文件便携版，内嵌设置器） | 无（自包含） |
| `build.cmd slim` | `bin\MBHelper.exe` + `bin\settings\MBHelper.Settings.exe` | .NET 10 Runtime + Windows App Runtime |

- 核心 `MBHelper.exe` 使用 Windows 内置 `csc.exe`（.NET Framework 4.8）构建。
- 若 `PATH` 上的 `dotnet` 没有 SDK，`build.cmd` 会自动回退到 `%USERPROFILE%\.dotnet\dotnet.exe`；没有 SDK 时仍会构建托盘核心（无设置窗口）。
- 将 `bin-portable\MBHelper.exe` 复制到固定位置（如 `C:\Tools\MBHelper\`），运行后在**系统**中启用**登录 Windows 时启动**（创建不弹 UAC 的最高权限计划任务）。

> [!IMPORTANT]
> **在禁用或移除 HONOR PC Manager 之前**，请先按 **F8** 确认摄像头处于**开启**状态。断电的摄像头对 Windows 不可见，且没有 PC Manager 的 RPC 服务就无法重新启用。若只是想临时禁用，使用「荣耀服务」页即可随时恢复；若要彻底移除，可用 [HonorCleaner](https://github.com/AyamiAlince/HonorCleaner)。

---

## 💻 命令行参数

| 参数 | 作用 |
|---|---|
| `--diag` | 只读硬件与 BIOS 自检 → `%LOCALAPPDATA%\MBHelper\diag.txt` |
| `--diag-fan` | 风扇写命令探测（只读测试，结果写入日志） |
| `--tray` | 静默启动到系统托盘 |
| `--osd-preview <dir>` | 将所有 OSD 样式渲染为 PNG |
| `--install-autostart` / `--remove-autostart` | 管理计划任务 *(需要管理员权限)* |
| `--quiet` | `--diag` 后不自动打开 `diag.txt` |

## 📁 项目结构

- `src\` — 托盘核心（C# 5 / .NET Framework 4.8）。主要模块：
  - 核心：`Bios.cs`、`Config.cs`、`Hardware.cs`、`Native.cs`、`Autostart.cs`、`Keys.cs`、`EyeCare.cs`、`NfcTag.cs`、`Osd.cs`、`TrayApp.cs`、`Program.cs`
  - 系统工具：`SysCheck.cs`、`JunkScanner.cs`、`StartupItems.cs`、`AppInventory.cs`、`ProcessTools.cs`、`NetMonitor.cs`、`FloatWindow.cs`、`PopupGuard.cs`、`ScreenTools.cs`、`DiagReport.cs`
  - 硬件与设备：`Sensors.cs`、`Nvml.cs`、`GpuMode.cs`、`Display.cs`、`ColorProfile.cs`、`FanControl.cs`、`DeviceCheck.cs`、`DeviceDiag.cs`、`SysInfo.cs`
  - 荣耀相关：`SmartAudio.cs`、`HonorServices.cs`
  - 输入与启动：`InputSend.cs`、`Launcher.cs`
- `settings\` — 非打包 WinUI 3 应用（.NET 10，Windows App SDK），页面逻辑在 `MainWindow.xaml` / `MainWindow.xaml.cs` / `MainWindow.Tools.cs`。
- `build.cmd` — 构建脚本（默认便携版，`slim` 为分离版）。
- `.github\workflows\release.yml` — 推送 `v*` 标签时自动构建 GitHub Actions 产物。

## 🙏 致谢

- 原项目：[AyamiAlince/MBHelper](https://github.com/AyamiAlince/MBHelper)
- 本仓库：[chenheike/MBHelper](https://github.com/chenheike/MBHelper) — 在原作者基础上的中文增强版。
