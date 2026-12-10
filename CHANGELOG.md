# Changelog

## 0.1.2 — 2026-12-10

Adds a unified native low-RAM launcher and phone shell (`app/launcher/vphone-windows.exe`) tuned for 8–16 GB PCs, plus automated GitHub Release builds for the launcher.

### Added

- Unified single-process 64-bit WinForms app (`vphone-windows.exe`, built with .NET Framework 4.x `csc.exe`) replacing the dual PowerShell host/control scripts (`vphone.ps1` + `vphone-ctl.ps1`).
- Hardware-adaptive performance profiles (`app/launcher/SystemProfiler.cs`):
  - **Low-End / 8 GB PC**: `4G` guest RAM, up to `4` vCPUs, `512 MB` JIT cache + Auto-Trim
  - **Smooth Low-RAM (8–16 GB PC)**: `4G` guest RAM, up to `6` vCPUs, `768 MB` JIT cache + Auto-Trim
  - **Balanced (16 GB Dedicated)**: `5G` guest RAM, up to `6` vCPUs, `1 GB` JIT cache + Auto-Trim
  - **Stock Workstation (24+ GB)**: `8G` guest RAM, up to `8` vCPUs, `2 GB` JIT cache
- Physical-core CPU affinity pinning via `GetLogicalProcessorInformationEx` (`RelationProcessorCore`), reserving host cores for Windows and GPU rendering.
- Automatic working-set trimming (`EmptyWorkingSet`) after boot settles (~75s) and when host free RAM drops below `3.0 GB`, plus on-demand **Phone > Free Unused RAM** (`Ctrl+R`) and live RAM readout in the status bar.
- Pre-launch option to shut down idle WSL2 (`vmmemWSL`) before booting QEMU, plus automatic `GpuPreference=2` registration for `qemu-system-aarch64.exe` and `--launch` / `--stop` CLI flags.
- GitHub Actions workflow (`.github/workflows/release.yml`) to build and publish `vphone-windows.exe`, `vphone-windows-launcher-<tag>.zip`, and `SHA256SUMS.txt` on tagged releases.

## 0.1.1 — 2026-12-05

Makes the first start understandable. No change to the emulator.

### Added

- First start shows a page that says what a phone folder is, links to the step-by-step guide and
  to Apple's firmware file, and has the button to choose the folder. Before, only a bare folder
  picker appeared.
- A folder without `Disk.img`, `nvram.bin`, `ecid` or `config.plist` is refused with a message
  that says what is missing, instead of failing later.
- README (English and Chinese) and the site have a step-by-step setup guide with the firmware
  addresses, daily use and a troubleshooting table.

## 0.1.0 — 2026-12-05

First release. iOS 27.0.1 boots to the home screen on native x86-64 Windows with GPU rendering,
in one window with a menu bar and a status bar. There is an installer for the emulator; the phone
image is still made by the user.

### Added

Emulator and graphics:

- Native Windows build of the `qemu-vphone` fork (patch against `be35519`):
  - Linux-only code paths made portable.
  - Guest RAM allocated as a pagefile-backed section so the graphics library can map it again.
  - Automatic placement on performance cores and opt-out of power throttling.
  - `apple-gfx` passes the RAM section handle to the graphics library on Windows.
- Windows host support for the reims-vgpu and metal2vulkan forks (patches): memory views over the
  guest RAM section, Win32 Vulkan surface, threads, clocks. Builds for
  `x86_64-pc-windows-gnullvm`.
- QEMU device `virtio-vsock-user-pci`: relays a local TCP port to guest vsock ports, so the
  control daemon inside iOS (vphoned) is reachable on Windows.
- QEMU device for the Apple virtual-platform power source (PCI 106b:1a07). iOS shows a battery
  level; charge and connection can be changed at run time (`/machine/battery`).
- A virtio sound device on the machine; iOS plays sound through it. Machine options `sound=off`
  and `audiodev=<id>`.

The phone window:

- One window: a menu bar on top, the iPhone picture, and a status bar at the bottom. It appears
  as soon as the phone starts.
- Phone menu: Home (Ctrl+H), Lock / Wake (Ctrl+L), Volume up (Ctrl+Up), Volume down (Ctrl+Down),
  Mute (Ctrl+M), Screenshot (Ctrl+S), Open screenshot folder, Shut down.
- View menu: Actual size, 75%, 50%, Fit to screen. The window can be resized and the picture
  scales with it. It opens at a size that leaves part of the screen free.
- Help menu: Website, Discord, Telegram, Report a problem, Check for updates, About.
- The status bar shows what iOS is doing ("iOS is starting", "Ready"), the result of an action
  (the volume level, the path of a saved screenshot) and the current zoom.
- Closing the window asks, then shuts iOS down cleanly.
- New-version check: when the window opens it asks GitHub's public release list once whether a
  newer version exists and, if so, shows "Version X is available" as a link in the status bar.
  Help > Check for updates does the same on demand. Nothing is sent except that request.
- An icon (`app/vphone.ico`, drawn by `installer/make-icon.ps1`) for the window, the taskbar, the
  shortcuts and the installer.

Launcher, tools and packaging:

- Launcher `app/vphone.cmd` / `app/vphone.ps1`. It waits for iOS, sets the clock and unlocks.
  `vphone.cmd -Stop` shuts iOS down cleanly. Switches `-Gui` and `-ChooseVM`; the chosen VM
  folder is remembered in `%APPDATA%\vphone-windows\vm-folder.txt`.
- `app/vphone-ctl.ps1` and `app/vphoned.py`: buttons, unlock, clock sync, screenshot, location,
  process list, shutdown. `vphone-ctl.ps1 -Attend` / `-Bar` opens the phone window.
- `app/package.ps1`: makes a self-contained portable folder (the QEMU build, its DLLs and the
  launcher) that runs without MSYS2.
- A Windows installer, `vphone-windows-<version>-setup.exe`, built by `installer/build.ps1` from
  the NSIS script `installer/vphone-windows.nsi`. The version comes from `app/VERSION`. It
  installs per user without administrator rights to `%LOCALAPPDATA%\Programs\vphone-windows` and
  adds Start-menu shortcuts. It contains the emulator, not iOS.
- Boot script and QMP helpers under `experiments/H-native-boot` (tap, swipe, screenshot,
  frame-rate sampling), and benchmark and profiling helpers (`bench.sh`, `abtest.sh`,
  `sampler.py`, `stacks2.py`).
- Experiments: TCG benchmark on Windows, Vulkan host-pointer import probe.
- English and Simplified Chinese READMEs; experiment log.
- The project site, <https://atomsprout.com/vphone-windows/>.

### Verified on one machine (RTX 4080 SUPER, Windows 11)

- Boot to the lock screen in about a minute; unlock; Settings; Safari loading real pages.
- Mouse input on the phone window, verified by a person; keyboard input.
- Clean shutdown in about 20 seconds; lock and wake; volume buttons.
- Weather app and widget with live data (after turning Location Services on and setting a
  location); Calendar widget; video playback in Safari; Camera opens (no picture).
- Sound heard by a person.
- Scrolling Settings averages about 59 frames per second once the phone is idle after boot,
  measured with the graphics library's own frame counter. Cold app launches take 10–15 seconds
  at 12–19 frames per second.

### Known limits

- Sound is quiet; the volume is not tuned yet.
- Camera shows no picture.
- The installer has no phone image. VM images are still made in WSL2.
- The window is drawn by a helper process. If that helper is closed forcibly, the picture goes
  away while iOS keeps running; `vphone.cmd -Stop` still shuts it down cleanly.
- Tested on one machine only; no long-run stability testing.
