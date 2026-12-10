# vphone-windows

**English** | [简体中文](README.zh-CN.md)

**Site:** <https://atomsprout.com/vphone-windows/>

Run a full iOS 27 virtual iPhone as a normal windowed app on x86-64 Windows, with the screen
rendered by the host GPU.

<p>
  <img src="docs/images/window-home.png" width="260" alt="The vphone-windows window showing the iOS 27 home screen">
  <img src="docs/images/window-settings.png" width="260" alt="Settings in the vphone-windows window">
  <img src="docs/images/window-safari.png" width="260" alt="Safari showing Wikipedia in the vphone-windows window">
</p>

> **Fork Release: 0.1.2 (Low-RAM Native Launcher) on top of upstream 0.1.1.**
> Adds a single-process native 64-bit launcher & phone shell (`vphone-windows.exe`) built for
> **8–16 GB RAM and low-end PCs** — download it from this fork's
> [Releases page](https://github.com/margacis2/vphone-windows/releases/latest) after installing
> the base emulator runtime. You still create your own iOS VM image locally; no Apple files are
> distributed. See [Low-RAM Native Launcher](#low-ram-native-launcher-this-fork),
> [What works](#what-works), and [Known limits](#known-limits).

## What it is

vphone-windows is a native Windows port of the [vphone-linux](https://github.com/YahiaAngelo/vphone-linux)
stack. Nothing runs inside WSL or a Linux VM at run time.

| Layer | What does it | Windows work in this repo |
|---|---|---|
| CPU | QEMU's TCG JIT translates arm64 to x86-64 (the `qemu-vphone` fork) | Native MSYS2/Clang build; guest RAM as a shareable section; automatic P-core placement on hybrid CPUs |
| GPU | `apple-gfx` device → reims-vgpu → metal2vulkan → the Windows Vulkan driver | Windows host support for both libraries (memory views, Win32 surface, threads, clocks) |
| Window and input | SDL3 window opened by the graphics library; USB touch and keyboard | Launcher, QMP helper scripts |
| VM image | vphone-linux's `create-vm.sh` (firmware restore and patching) | Still made in WSL2, then copied to Windows |

For low-RAM / 8–16 GB PCs, download **`vphone-windows.exe`** from this fork's
[Releases page](https://github.com/margacis2/vphone-windows/releases/latest) or build it locally
(`app\launcher\build.ps1 -Install`) as documented in
[app/launcher/README.md](app/launcher/README.md). It replaces the PowerShell launcher/control scripts
with one native `.exe`, selects adaptive memory/JIT presets, pins QEMU to physical cores, and trims
unused working-set pages automatically.

## Low-RAM Native Launcher (this fork)

`app/launcher/` compiles into a single native x64 WinForms executable (`vphone-windows.exe`, compiled
with built-in `.NET Framework 4.x` `csc.exe`) that handles VM configuration, QEMU process launch,
embedded phone display, controls, and host memory management in one process (zero `powershell.exe`
helper processes).

| Profile | Guest RAM | Max vCPUs (Physical Cores) | TCG JIT Cache | Auto-Trim |
|---|---|---|---|---|
| **Low-End / 8 GB PC** | `4G` | Up to `4` | `512 MB` | On |
| **Smooth Low-RAM (8–16 GB PC)** | `4G` | Up to `6` | `768 MB` | On |
| **Balanced (16 GB Dedicated)** | `5G` | Up to `6` | `1024 MB` | On |
| **Stock Workstation (24+ GB)** | `8G` | Up to `8` | `2048 MB` | Off |

Key optimizations included in `vphone-windows.exe`:

- **Physical-core pinning (`NativeWin32.cs`, `SystemProfiler.cs`):** Queries `GetLogicalProcessorInformationEx` (`RelationProcessorCore`) and pins QEMU to one thread per physical core while reserving host cores (`2` reserved when `>= 6` physical cores, `1` when `>= 3`) for Windows UI and GPU rendering.
- **Working-set trimming (`EmptyWorkingSet`):** Reclaims unused mapped pages ~75 seconds after iOS finishes booting, whenever host free RAM falls below `3.0 GB` (or QEMU working set exceeds guest RAM + `0.35 GB`), and manually via **Phone > Free Unused RAM** (`Ctrl+R`).
- **Pre-launch WSL2 cleanup & GPU preference:** Optionally shuts down idle WSL2 (`vmmemWSL`) before starting QEMU to free host RAM, and sets per-app `GpuPreference=2` (`High Performance`) for `qemu-system-aarch64.exe`.
- **CLI shortcuts:** `vphone-windows.exe --launch` starts immediately with your saved/recommended preset; `vphone-windows.exe --stop` sends a clean `system.shutdown` request to `vphoned`.

This project is not affiliated with vphone-cli or vphone-linux. The name is similar because the
goal is the same.

## What works

Tested on one machine: Windows 11, Intel hybrid CPU (16 P-threads used), 32 GB RAM, RTX 4080 SUPER,
iOS 27.0.1 (iPhone17,3 image, 2x display scale).

- Boots to the lock screen in about a minute; the launcher then sets the clock and unlocks.
- Home screen, Settings, Safari (real web pages), Weather with live data, home-screen widgets,
  video playback in Safari.
- Sound: iOS plays through a virtio sound device. It is quiet; the volume is not tuned yet.
- Touch (tap, swipe, long press) with the mouse on the window, and keyboard input.
- Battery level in the status bar, from an emulated battery that can be changed while running.
- One window with an icon: a menu bar on top, the iPhone picture, and a status bar at the bottom.
  - **Phone** menu: Home (`Ctrl+H`), Lock / Wake (`Ctrl+L`), Volume up (`Ctrl+Up`), Volume down
    (`Ctrl+Down`), Mute (`Ctrl+M`), Screenshot (`Ctrl+S`), Open screenshot folder, Free Unused RAM
    (`Ctrl+R` in `vphone-windows.exe`), Shut down.
  - **View** menu: Actual size, 75%, 50%, Fit to screen. The window can also be resized by
    dragging; the picture scales with it. It opens at a size that leaves part of the screen free.
  - **Help** menu & update check (legacy `vphone-ctl.ps1` control bar): Website, Discord, Telegram,
    Report a problem, Check for updates, About; checks upstream GitHub releases on startup. (`vphone-windows.exe` omits background web checks to save RAM.)
  - The status bar shows what iOS is doing ("iOS is starting", "Ready"), live QEMU/free RAM (in `vphone-windows.exe`), the result of an action, and the current zoom.
- Clean shutdown: closing the window asks, then shuts iOS down; so do Phone > Shut down,
  `vphone-windows.exe --stop`, and `app\vphone.cmd -Stop` (about 20 seconds).
- **Speed: usable, not smooth.** Opening an app for the first time takes 10–15 seconds at 12–19
  frames per second. Everyday use averaged about 16 frames per second in a hands-on session.
  Scrolling an app that is already open, on an otherwise idle phone, reaches about 59. The GPU
  needs about 1 ms per frame; the limit is CPU translation.

<p>
  <img src="docs/images/home-weather.jpg" width="200" alt="Home screen with battery and Weather widget">
  <img src="docs/images/weather.jpg" width="200" alt="Weather">
  <img src="docs/images/video.jpg" width="200" alt="Video in Safari">
</p>

Measurements and the full log are in [docs/experiment-log.md](docs/experiment-log.md).

## Known limits

- **Sound is quiet.** The volume is not tuned yet. `sound=off` on the machine turns the sound
  device off; `audiodev=<id>` picks a QEMU audio backend.
- **Camera opens but shows no picture.** Nothing feeds it frames yet.
- **Slow for a few minutes after boot.** iOS background services keep several cores busy; frame
  rates are roughly a third lower until they finish.
- **Location Services are off in a fresh image.** Weather needs them on and a location set (see
  `app/vphoned.py location`), then its permission prompts answered once.
- **The installer has no phone image.** It contains the emulator, not iOS. Making the image still
  needs WSL2 and a few hours.
- **The installer was tested on one machine only.**
- **The window is drawn by a helper process.** If that helper is closed forcibly, the picture
  goes away while iOS keeps running. `vphone.cmd -Stop` still shuts it down cleanly.
- **No long-run stability testing.**
- The Windows code in the graphics libraries is new and only partly reviewed.

## Controlling the phone from scripts

iOS in this image runs a control daemon (vphoned, from vphone-cli). QEMU exposes it on a local
TCP port, and two small clients talk to it:

- `app\vphone-ctl.ps1` (no dependencies): `-Button home`, `-Unlock`, `-Clock`, `-Screenshot f.jpg`,
  `-Stop`, `-Rpc <method> -Params '<json>'`. `-Attend` and `-Bar` open the phone's window (menu
  bar, picture, status bar); the launcher uses them.
- `app/vphoned.py` (Python): the same plus `location <lat> <lon>`, `top` (busiest processes inside
  iOS) and `methods` (everything the daemon offers).

The battery is set through QEMU's control socket, for example
`qom-set /machine/battery charge 80` and `qom-set /machine/battery connected false`.

## Getting it running

### Install and first start

There are two parts: the app, which is a normal installer, and a **phone folder** with iOS in
it, which you make once yourself. The app does not ask for a firmware file and you never pick
one by hand: the script that makes the phone folder downloads the right firmware from Apple.

**What you need:** Windows 10/11 x64; a Vulkan graphics card with
`VK_EXT_external_memory_host` (tested on NVIDIA only); **8 GB RAM minimum** with the Low-RAM
launcher preset (**16 GB+ recommended**); about 100 GB of free disk while making the phone folder
(temporary — can be reclaimed afterward); WSL2 for building the VM image.

**1. Install the base emulator and this fork's Low-RAM launcher.**

1. Install the base QEMU + graphics runtime (`vphone-windows-<version>-setup.exe`) from upstream
   [atomsprout/vphone-windows releases](https://github.com/atomsprout/vphone-windows/releases). It
   is not code-signed, so if SmartScreen warns choose "More info", then "Run anyway". It installs
   per-user without administrator rights into `%LOCALAPPDATA%\Programs\vphone-windows`.
2. Download **`vphone-windows.exe`** (or `vphone-windows-launcher-<version>.zip`) from **this fork's
   [Releases page](https://github.com/margacis2/vphone-windows/releases/latest)** — or build it
   yourself from source:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File app\launcher\build.ps1 -Install
   ```

   If downloaded manually, copy `vphone-windows.exe` into `%LOCALAPPDATA%\Programs\vphone-windows`
   (or run it directly from any folder — it automatically finds QEMU inside
   `%LOCALAPPDATA%\Programs\vphone-windows\bin\qemu-system-aarch64.exe`).

**2. Make the phone folder (once, a few hours, mostly waiting).** This is done in WSL2 with
[vphone-linux](https://github.com/YahiaAngelo/vphone-linux), which restores Apple's firmware
onto a disk image and patches it to boot in the emulator.

In an administrator PowerShell, install Ubuntu 25.04 or later (24.04 is too old), then restart:

```powershell
wsl --install -d Ubuntu
```

In the Ubuntu terminal:

```bash
git clone https://github.com/YahiaAngelo/vphone-linux.git && cd vphone-linux
./setup/setup.sh
./setup/create-vm.sh --device iPhone17,3 --ios 27.0.1 --scale 2 --name ios27
```

`setup.sh` installs packages and builds the tools (it asks for your Linux password; do not run
it with `sudo`). `create-vm.sh` downloads the firmware, builds the phone and boots it once
inside WSL2. iPhone17,3 with iOS 27.0.1 is the combination this project is tested with; use it
unless you have a reason not to. If either script fails, its own
[README](https://github.com/YahiaAngelo/vphone-linux#readme) is the place to look.

The firmware comes straight from Apple's servers. `create-vm.sh` fetches these two files itself
(about 13.5 GB together) and keeps them in `~/.cache/vphone`; the addresses are here so you can
see exactly what is downloaded:

- iPhone firmware, iPhone17,3, iOS 27.0.1 (24A446), 12.3 GB:
  <https://updates.cdn-apple.com/2026FallFCS/38dca0ee-bb5d-4132-ad13-62d57bcd6d32/iPhone17,3_27.0.1_24A446_Restore.ipsw>
- cloudOS 26.4, 1.2 GB (the graphics driver is taken from it):
  <https://updates.cdn-apple.com/private-cloud-compute/c0ecdb4b310cf5239ab2b248dd3098eec297dc5aa3bbe6ada27273262b0b8b64>

There is no ready-made phone folder to download: it would contain Apple's iOS, which this
project may not redistribute.

**3. Copy the phone folder to Windows.** Stop the phone that `create-vm.sh` left running in
WSL2 (see the vphone-linux README), then copy the folder to a Windows drive, for example:

```bash
mkdir -p /mnt/c/vphone
cp -r --sparse=always ~/vphone-setup-work/devices/ios27 /mnt/c/vphone/
```

The folder holds `Disk.img` (the phone's storage, up to 64 GB), `nvram.bin`, `ecid`,
`config.plist`, `SEPStorage` and the boot ROMs. Keep them together.

**4. Start.** Open **`vphone-windows.exe`** (from `%LOCALAPPDATA%\Programs\vphone-windows` or your Start Menu / Desktop shortcut). Verify or browse to the VM folder (`C:\vphone\ios27` in the example — the folder containing `Disk.img`, `nvram.bin`, `ecid`, and `config.plist`), keep the recommended profile for your PC's RAM, and click **Launch iPhone**. The window shows the iOS home screen after about a minute; the first few minutes are slow while iOS settles.

**Every day.** Start `vphone-windows.exe` directly (or pass `--launch` to auto-start). Click and drag with the mouse as a finger, type with the keyboard. The **Phone** menu has Home (`Ctrl+H`), Lock / Wake (`Ctrl+L`), Volume up/down, Mute (`Ctrl+M`), Screenshot (`Ctrl+S`), **Free Unused RAM** (`Ctrl+R`), and Shut down; **View** sets the window size (`Ctrl+1`/`2`/`3`/`0`). Closing the window asks, then shuts iOS down cleanly. From a terminal: `vphone-windows.exe --stop` (or `vphone.cmd -Stop` in the install folder).

**If it does not start**

| What you see | What to do |
|---|---|
| "VM folder ... has no Disk.img" (or `nvram.bin`, `ecid`, `config.plist`) | The wrong folder was chosen, or the copy was incomplete. Run "Choose VM folder" and pick the folder that contains those files. |
| "already running" | An earlier phone is still running. Use Phone > Shut down, or `vphone.cmd -Stop`. |
| The window stays black for more than a few minutes | Look at `qemu.err.log`, `qemu.out.log`, and `serial.log` in the phone folder. A graphics card or driver without `VK_EXT_external_memory_host` is the usual cause. |
| Anything else | Ask on upstream [Discord](https://discord.gg/eGzEaP6TzR) or upstream [issues](https://github.com/atomsprout/vphone-windows/issues), with `qemu.err.log` and `serial.log`. |

Once running, `vphone-windows.exe` does **not** make background update requests (the legacy PowerShell control bar `app/vphone-ctl.ps1` still checks upstream GitHub releases on demand). Full QEMU and graphics library source archives are attached to [upstream releases](https://github.com/atomsprout/vphone-windows/releases).

### Build from source

You build three things and make one VM image. The steps below are a summary; each folder under
`experiments/` has the details.

1. **Toolchain.** MSYS2 (CLANG64 environment) with clang, meson, ninja and QEMU's dependencies;
   Rust nightly with the `x86_64-pc-windows-gnullvm` target.
2. **Graphics library.** Check out the vphone-linux forks of reims-vgpu and metal2vulkan, apply
   the patches in [`experiments/E-graphics-port`](experiments/E-graphics-port), and build the
   static library (`experiments/F-native-build/build-lib.sh`).
3. **QEMU.** Check out `qemu-vphone`, apply
   [`experiments/F-native-build/qemu-vphone-windows-build.patch`](experiments/F-native-build),
   and build with the graphics library enabled (`build-pvg.sh`).
4. **VM image.** In WSL2 (Ubuntu 25.04 or later), run vphone-linux's `setup.sh` and
   `create-vm.sh --device iPhone17,3 --ios 27.0.1 --scale 2`. This downloads firmware from Apple
   and takes a few hours. Copy the resulting folder to Windows.
5. **Run.** `powershell -NoProfile -ExecutionPolicy Bypass -File app\launcher\build.ps1 -Install` for the low-RAM native launcher, or `app\vphone.cmd -VM <folder>` for the script launcher.

To package the result, `app\package.ps1` makes a self-contained portable folder, and
`installer\build.ps1` builds the installer from it (NSIS script `installer/vphone-windows.nsi`).
The version comes from the file `app/VERSION` unless `-Version <v>` is given.

Requirements: a Vulkan GPU and driver with `VK_EXT_external_memory_host` (tested on NVIDIA
only), 16 GB RAM or more, about 40 GB of disk.

## Repository layout

| Path | Contents |
|---|---|
| `app/` | Windows launcher (`vphone.cmd`, `vphone.ps1`), control tools (`vphone-ctl.ps1`, `vphoned.py`), packaging script (`package.ps1`) |
| `app/launcher/` | Native C# low-RAM unified `.exe` launcher & phone shell ([app/launcher/README.md](app/launcher/README.md)) |
| `installer/` | NSIS installer script and build script |
| `experiments/A-tcg-baseline` | CPU translation benchmark on native Windows |
| `experiments/E-graphics-port` | Windows patches for reims-vgpu and metal2vulkan |
| `experiments/F-native-build` | QEMU patch and build scripts |
| `experiments/G-vk-hostptr-probe` | Probe: importing shared-section memory into Vulkan |
| `experiments/H-native-boot` | Boot script and QMP helpers (tap, swipe, screenshot, frame-rate) |
| `docs/experiment-log.md` | The experiment log: methods, measurements and conclusions |
| `docs/research-*.md` | Research notes and the early plan |
| `docs/` | Roadmap, licensing notes, images, the project site; index in [docs/README.md](docs/README.md) |

## Roadmap

The plan, with what is realistic and the open tasks for each version, is in
[docs/ROADMAP.md](docs/ROADMAP.md). The goals are speed first, then installing apps, then games.

- **0.2, faster, and install apps.** Use the settings and fixes that are already known, add a
  benchmark, and make dragging an `.ipa` onto the window install it. Target: an idle phone uses
  less than half a host core (today about 1.3) and an app opens for the first time in 8 seconds
  or less (today 10–15). On x86 the phone can get clearly better but not ten times faster: an
  app launch runs at the single-thread speed of instruction translation.
- **0.3, games: find out first.** Try a handful of games and write down what stops each one,
  before promising anything. Also keep the VM resident and keep compiled shaders between runs.
- **0.4, games: make the reachable ones playable.** Multi-touch, key mapping, controllers,
  landscape, missing graphics features.

Installing is for app files that are not encrypted. App Store downloads are protected by
FairPlay and this project does not remove that.

## Legal

- No Apple files are distributed. Firmware is downloaded from Apple by the user.
- No App Store and no Apple ID sign-in.
- The code written for this repository is MIT-licensed ([LICENSE](LICENSE)). The patches under
  `experiments/` modify GPL and AGPL projects and keep those projects' licences; see
  [docs/LICENSING.md](docs/LICENSING.md).

## Credits

This builds directly on [vphone-linux](https://github.com/YahiaAngelo/vphone-linux) and its QEMU
fork, [vphone-cli](https://github.com/Lakr233/vphone-cli),
[reims-vgpu](https://github.com/steelbrain/reims-vgpu) and
[metal2vulkan](https://github.com/steelbrain/metal2vulkan), and on QEMU.
