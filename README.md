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

> **Status: 0.1.1, early proof of feasibility.** It boots and is usable on one machine. There is
> an installer for the emulator, but you still make the phone image yourself. It is not fast and
> has had only a few hours of testing. See [What works](#what-works) and
> [Known limits](#known-limits) before expecting anything.

## What it is

vphone-windows is a native Windows port of the [vphone-linux](https://github.com/YahiaAngelo/vphone-linux)
stack. Nothing runs inside WSL or a Linux VM at run time.

| Layer | What does it | Windows work in this repo |
|---|---|---|
| CPU | QEMU's TCG JIT translates arm64 to x86-64 (the `qemu-vphone` fork) | Native MSYS2/Clang build; guest RAM as a shareable section; automatic P-core placement on hybrid CPUs |
| GPU | `apple-gfx` device → reims-vgpu → metal2vulkan → the Windows Vulkan driver | Windows host support for both libraries (memory views, Win32 surface, threads, clocks) |
| Window and input | SDL3 window opened by the graphics library; USB touch and keyboard | Launcher, QMP helper scripts |
| VM image | vphone-linux's `create-vm.sh` (firmware restore and patching) | Still made in WSL2, then copied to Windows |

For low-RAM / 8–16 GB PCs, build the unified native `.exe` launcher (`app/launcher/build.ps1 -Install`) documented in [app/launcher/README.md](app/launcher/README.md) — it replaces the PowerShell control host, pins QEMU to physical cores, and trims unused working-set pages automatically.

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
  - **Phone** menu: Home (Ctrl+H), Lock / Wake (Ctrl+L), Volume up (Ctrl+Up), Volume down
    (Ctrl+Down), Mute (Ctrl+M), Screenshot (Ctrl+S), Open screenshot folder, Shut down.
  - **View** menu: Actual size, 75%, 50%, Fit to screen. The window can also be resized by
    dragging; the picture scales with it. It opens at a size that leaves part of the screen free.
  - **Help** menu: Website, Discord, Telegram, Report a problem, Check for updates, About.
  - The status bar shows what iOS is doing ("iOS is starting", "Ready"), the result of an action
    (the volume level, where a screenshot was saved) and the current zoom.
- New-version check: when the window opens it asks GitHub's public release list once whether a
  newer version exists and, if so, shows "Version X is available" as a link in the status bar.
  Help > Check for updates does the same on demand. Nothing is sent except that request.
- Clean shutdown: closing the window asks, then shuts iOS down; so do Phone > Shut down and
  `app\vphone.cmd -Stop` (about 20 seconds).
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
`VK_EXT_external_memory_host` (tested on NVIDIA only); 16 GB RAM or more; about 100 GB of free
disk while making the phone folder; WSL2.

**1. Install the app.** Download `vphone-windows-<version>-setup.exe` from the
[releases page](https://github.com/atomsprout/vphone-windows/releases/latest) and run it. It is
not code-signed, so SmartScreen warns: choose "More info", then "Run anyway". It installs for
the current user, without administrator rights, to `%LOCALAPPDATA%\Programs\vphone-windows`,
and adds Start-menu shortcuts ("vphone-windows", "Choose VM folder", README, Uninstall).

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

**4. Start.** Open "vphone-windows" from the Start menu. The first time, a dialog asks for the
phone folder: choose the one you copied (`C:\vphone\ios27` in the example), the folder that has
`Disk.img` directly inside. The choice is remembered. The window shows the iOS home screen
after about a minute; the first few minutes are slow while iOS settles.

**Every day.** Start it from the Start menu. Click and drag with the mouse as a finger, type
with the keyboard. The **Phone** menu has Home, Lock / Wake, volume, Screenshot and Shut down;
**View** sets the window size. Closing the window asks, then shuts iOS down cleanly. To use a
different phone folder, run "Choose VM folder" from the Start menu. From a terminal:
`vphone.cmd -VM <folder>` and `vphone.cmd -Stop` in the install folder.

**If it does not start**

| What you see | What to do |
|---|---|
| "VM folder ... has no Disk.img" (or `nvram.bin`, `ecid`, `config.plist`) | The wrong folder was chosen, or the copy was incomplete. Run "Choose VM folder" and pick the folder that contains those files. |
| "already running" | An earlier phone is still running. Use Phone > Shut down, or `vphone.cmd -Stop`. |
| The window stays black for more than a few minutes | Look at `qemu.err.log` and `serial.log` in the phone folder. A graphics card or driver without `VK_EXT_external_memory_host` is the usual cause. |
| Anything else | Ask on [Discord](https://discord.gg/eGzEaP6TzR) or open an [issue](https://github.com/atomsprout/vphone-windows/issues), with those two log files. |

Once running, the app contacts GitHub once per start to check for a newer version (see
[What works](#what-works)). The source of the emulator and of the two graphics libraries is
attached to each release as `<component>-<version>-source.tar.gz`.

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
5. **Run.** `app\vphone.cmd -VM <folder>`.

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
