# vphone-windows

**English** | [简体中文](README.zh-CN.md)

> **Low-RAM Native Launcher Fork** of [**atomsprout/vphone-windows**](https://github.com/atomsprout/vphone-windows) by [**Everett (AtomSprout)**](https://github.com/everettjf) ([Project Site](https://atomsprout.com/vphone-windows/)).

**[Download Release (`v0.1.2`)](https://github.com/margacis2/vphone-windows/releases/latest)** · **[Original Project (`atomsprout/vphone-windows`)](https://github.com/atomsprout/vphone-windows)** · **[Setup Guide](#getting-started)** · **[Credits](#credits)**

Run a full iOS 27 virtual iPhone as a normal windowed app on x86-64 Windows, with the screen
rendered by the host GPU via Vulkan — now paired with a single-process native `.exe` launcher
tuned for **8–16 GB RAM and low-end PCs**.

<p>
  <img src="docs/images/window-home.png" width="260" alt="The vphone-windows window showing the iOS 27 home screen">
  <img src="docs/images/window-settings.png" width="260" alt="Settings in the vphone-windows window">
  <img src="docs/images/window-safari.png" width="260" alt="Safari showing Wikipedia in the vphone-windows window">
</p>

## About This Project & Fork

Original `vphone-windows` was created by **Everett ([AtomSprout](https://atomsprout.com/vphone-windows/))** as a native Windows port of the [vphone-linux](https://github.com/YahiaAngelo/vphone-linux) stack. Nothing runs inside WSL or a Linux VM at run time:

| Layer | Component | What it does on Windows |
|---|---|---|
| **CPU** | `qemu-vphone` fork (QEMU TCG JIT) | Translates arm64 to x86-64 on native Windows with shareable guest RAM and core affinity |
| **GPU** | `apple-gfx` → `reims-vgpu` → `metal2vulkan` → Vulkan | Host GPU rendering via Win32 surface, Vulkan memory views, threads, and clocks |
| **Window & Input** | Embedded SDL/Vulkan surface + USB HID | Touch (mouse click/drag/long press), keyboard input, zoom, and screenshots |
| **VM Image** | Built once in WSL2 via `vphone-linux` | Restores and patches Apple firmware into a local VM folder (`Disk.img`, ROMs, NVRAM) |
| **Launcher (`margacis2` fork)** | Unified `vphone-windows.exe` (`app/launcher/`) | Native C# WinForms launcher + phone shell built for low-RAM PCs (replaces dual PowerShell scripts) |

### What This Fork Adds (`v0.1.2`)

This fork keeps the original emulator runtime and adds a lightweight, single-process 64-bit native Windows launcher & phone shell ([`app/launcher/`](app/launcher/README.md)) compiled directly with built-in `.NET Framework 4.x` (`csc.exe`, zero PowerShell helper processes):

| Profile | Guest RAM | Max vCPUs (Physical Cores) | TCG JIT Cache | Auto-Trim |
|---|---|---|---|---|
| **Low-End / 8 GB PC** | `4G` | Up to `4` | `512 MB` | On |
| **Smooth Low-RAM (8–16 GB PC)** | `4G` | Up to `6` | `768 MB` | On |
| **Balanced (16 GB Dedicated)** | `5G` | Up to `6` | `1024 MB` | On |
| **Stock Workstation (24+ GB)** | `8G` | Up to `8` | `2048 MB` | Off |

- **Physical-Core CPU Pinning (`NativeWin32.cs`, `SystemProfiler.cs`):** Uses `GetLogicalProcessorInformationEx` (`RelationProcessorCore`) to pin QEMU to one thread per physical core while reserving host cores (`2` reserved when `>= 6` physical cores, `1` when `>= 3`) for Windows UI and Vulkan rendering, avoiding SMT contention.
- **Automatic Working-Set Trimming (`EmptyWorkingSet`):** Reclaims unused mapped pages ~75 seconds after iOS becomes ready, whenever host free RAM drops below `3.0 GB` (or QEMU working set exceeds guest RAM + `0.35 GB`), and on demand via **Phone > Free Unused RAM** (`Ctrl+R`).
- **Low-Free-RAM Guard & WSL2 Cleanup:** Warns when free RAM is below the selected preset's estimate and offers a one-click drop to the 4 GB Low-End profile; optionally runs `wsl --shutdown` when `vmmemWSL` is active before launching QEMU.
- **GPU High-Performance Preference:** Registers `GpuPreference=2` for `qemu-system-aarch64.exe` automatically.
- **Unified Phone Window & Shortcuts:**
  - **Phone** menu: Home (`Ctrl+H`), Lock / Wake (`Ctrl+L`), Volume up (`Ctrl+Up`), Volume down (`Ctrl+Down`), Mute (`Ctrl+M`), Screenshot (`Ctrl+S` → `Pictures\vphone`), Open screenshot folder, Free Unused RAM (`Ctrl+R`), Shut down.
  - **View** menu: Actual size (`Ctrl+1`), 75% (`Ctrl+2`), 50% (`Ctrl+3`), Fit to screen (`Ctrl+0`), plus aspect-snapped drag resizing.
  - **Status bar:** Shows iOS boot/ready state, live QEMU working-set & host free RAM, action feedback, and zoom percentage.
  - **CLI flags:** `vphone-windows.exe --launch` (auto-start with saved/recommended preset) and `vphone-windows.exe --stop` (clean `system.shutdown` via `vphoned`).

## What Works & Known Limits

### What Works (from Upstream & This Fork)
- Boots iOS 27.0.1 (`iPhone17,3`, 2x scale) to the lock screen in roughly a minute, syncs the clock, and unlocks automatically via `vphoned`.
- Home screen, Settings, Safari web browsing and video playback, Weather with live data, home-screen widgets.
- Touch input (tap, swipe, long press), keyboard input, virtio audio, and emulated battery controls (via QMP: `qom-set /machine/battery charge 80`).
- Clean shutdown via **Phone > Shut down**, window close confirmation, `vphone-windows.exe --stop`, or `app\vphone.cmd -Stop`.

### Known Limits
- **CPU translation speed:** Host GPU handles rendering in ~1 ms/frame, while arm64 → x86-64 TCG JIT translation limits cold app launches (typically 10–15 seconds on first open; ~16 FPS during interaction, up to ~59 FPS when scrolling an already-open idle app on upstream's test machine).
- **Sound is quiet:** Volume levels in virtio sound are not tuned yet (`sound=off` disables audio).
- **Camera shows no picture:** No camera frame source is wired yet.
- **Location Services start disabled:** Weather requires enabling Location Services inside iOS and setting a simulated coordinate via `app/vphoned.py location <lat> <lon>`.
- **No Apple ID, App Store, or FairPlay apps:** Virtualized devices cannot pass Apple device attestation. Unencrypted `.ipa` testing only.
- **VM folder required:** Neither this repository nor its Releases include iOS or Apple firmware files; you build the phone folder once yourself in WSL2.
- **Tested hardware scope:** Upstream graphics support was verified primarily on NVIDIA Vulkan drivers exposing `VK_EXT_external_memory_host`.

## Getting Started

### Requirements
- **OS:** Windows 10 / 11 x64
- **GPU:** Vulkan driver supporting `VK_EXT_external_memory_host` (upstream tested on NVIDIA)
- **RAM:** **8 GB minimum** using the `Low-End / 8 GB PC` preset (`16 GB+` recommended)
- **Disk:** ~100 GB temporary free disk in WSL2 while creating the VM image (can be deleted after copying to Windows)
- **WSL2:** Ubuntu 25.04 or newer (required once to generate the VM folder)

### 1. Install the Base Runtime & Low-RAM Launcher
1. Install the base QEMU + graphics runtime (`vphone-windows-<version>-setup.exe`) from the original author's [upstream releases](https://github.com/atomsprout/vphone-windows/releases). Because the installer is unsigned, Windows SmartScreen will prompt — click **More info** → **Run anyway**. It installs per-user into `%LOCALAPPDATA%\Programs\vphone-windows`.
2. Download **`vphone-windows.exe`** (or **`vphone-windows-launcher-v0.1.2.zip`**) from this fork's [Releases page](https://github.com/margacis2/vphone-windows/releases/latest) — or compile it locally from source:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File app\launcher\build.ps1 -Install
   ```

   Copy `vphone-windows.exe` into `%LOCALAPPDATA%\Programs\vphone-windows` (or run it directly from any folder — it automatically finds QEMU at `%LOCALAPPDATA%\Programs\vphone-windows\bin\qemu-system-aarch64.exe`).

### 2. Create the Phone Folder in WSL2 (Once)
In an administrator PowerShell, install Ubuntu 25.04 or later (24.04 is too old):

```powershell
wsl --install -d Ubuntu
```

Inside the Ubuntu terminal, build the VM with [vphone-linux](https://github.com/YahiaAngelo/vphone-linux) (do not run `setup.sh` with `sudo`):

```bash
git clone https://github.com/YahiaAngelo/vphone-linux.git && cd vphone-linux
./setup/setup.sh
./setup/create-vm.sh --device iPhone17,3 --ios 27.0.1 --scale 2 --name ios27
```

`create-vm.sh` downloads Apple's public firmware directly from Apple's CDN (~13.5 GB combined, cached in `~/.cache/vphone`):
- iPhone firmware (`iPhone17,3`, iOS 27.0.1 `24A446`, 12.3 GB): <https://updates.cdn-apple.com/2026FallFCS/38dca0ee-bb5d-4132-ad13-62d57bcd6d32/iPhone17,3_27.0.1_24A446_Restore.ipsw>
- cloudOS 26.4 (1.2 GB, graphics driver source): <https://updates.cdn-apple.com/private-cloud-compute/c0ecdb4b310cf5239ab2b248dd3098eec297dc5aa3bbe6ada27273262b0b8b64>

### 3. Copy the Phone Folder to Windows
Stop the VM left running in WSL2 (see the [vphone-linux README](https://github.com/YahiaAngelo/vphone-linux#readme)), then copy the device folder to Windows:

```bash
mkdir -p /mnt/c/vphone
cp -r --sparse=always ~/vphone-setup-work/devices/ios27 /mnt/c/vphone/
```

Verify that `C:\vphone\ios27` directly contains `Disk.img`, `nvram.bin`, `ecid`, `config.plist`, `SEPStorage`, and the boot ROMs (`AVPBooter.vresearch1.bin` / `AVPSEPBooter.vresearch1.bin`). Afterward, you can reclaim WSL2 disk space by deleting `~/vphone-setup-work` and `~/.cache/vphone` once confirmed working on Windows.

### 4. Launch & Troubleshoot
Run `vphone-windows.exe`, select `C:\vphone\ios27` as your **VM Folder**, pick your RAM profile, and click **Launch iPhone**.

| Symptom | Fix |
|---|---|
| Missing `Disk.img` / `nvram.bin` / `ecid` / `config.plist` | Point **Browse...** to the folder containing those files directly (e.g. `C:\vphone\ios27`). |
| "already running" or unresponsive UI | Use **Phone > Shut down**, `vphone-windows.exe --stop`, or click **Stop Cleanly** in the launcher. |
| Black screen for several minutes | Inspect `qemu.err.log`, `qemu.out.log`, and `serial.log` inside the VM folder. Usually caused by missing `VK_EXT_external_memory_host` support in the GPU driver. |
| Host RAM spikes / Windows sluggish on 8–16 GB PCs | Choose the `Low-End / 8 GB PC` preset (`4G`, `512 MB` JIT, Auto-Trim), enable WSL2 shutdown before launch, or press `Ctrl+R` (**Free Unused RAM**). |

## Scripting & Control Tools

`vphoned` inside iOS is exposed by QEMU over local TCP (`4456`):
- `vphone-windows.exe --launch` / `--stop` — native launcher CLI controls
- `app\vphone-ctl.ps1` — PowerShell helper (`-Button home`, `-Unlock`, `-Clock`, `-Screenshot f.jpg`, `-Stop`, `-Rpc <method>`)
- `app\vphoned.py` — Python client with `location <lat> <lon>`, `top`, and `methods`
- QMP socket (`127.0.0.1:4455`) — e.g., `qom-set /machine/battery charge 80`

## Building from Source

### Launcher Only (`vphone-windows.exe`)
Requires only standard Windows `.NET Framework 4.x` (`csc.exe`):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File app\launcher\build.ps1 -Install
```

Release artifacts (`vphone-windows.exe`, `vphone-windows-launcher-<tag>.zip`, `SHA256SUMS.txt`) are built automatically on tagged pushes via [`.github/workflows/release.yml`](.github/workflows/release.yml).

### Full QEMU + Graphics Stack
1. **Toolchain:** MSYS2 (`CLANG64`) with `clang`, `meson`, `ninja`, and QEMU dependencies + Rust nightly (`x86_64-pc-windows-gnullvm`).
2. **Graphics libraries:** Apply [`experiments/E-graphics-port`](experiments/E-graphics-port) patches to `reims-vgpu` and `metal2vulkan` and build (`experiments/F-native-build/build-lib.sh`).
3. **QEMU:** Apply [`experiments/F-native-build/qemu-vphone-windows-build.patch`](experiments/F-native-build) to `qemu-vphone` and build (`build-pvg.sh`).
4. **Package / Installer:** Run `app\package.ps1` and `installer\build.ps1` (NSIS 3, uses `app/VERSION`).

## Repository Layout

| Path | Contents |
|---|---|
| `app/launcher/` | Low-RAM native C# WinForms launcher & phone shell ([README](app/launcher/README.md)) |
| `app/` | Legacy scripts (`vphone.cmd`, `vphone.ps1`, `vphone-ctl.ps1`), `vphoned.py`, `package.ps1`, `VERSION` |
| `.github/workflows/release.yml` | GitHub Actions workflow to build and publish tagged launcher releases |
| `installer/` | NSIS installer script and build helpers |
| `experiments/` | Native Windows bring-up benchmarks, graphics & QEMU patches, and QMP test scripts |
| `docs/` | Experiment log, licensing notes, research notes, images, and project site ([index](docs/README.md)) |

## Legal

- **No Apple software or firmware is distributed** in this repository or its releases. Firmware is fetched directly by the user from Apple during WSL2 setup.
- **No App Store or Apple ID sign-in** is supported or bypassed.
- Code original to this repository (including the launcher, scripts, and documentation) is licensed under the **MIT License** ([`LICENSE`](LICENSE), `Copyright (c) 2026 Everett`).
- Patches and builds involving `qemu-vphone`, `reims-vgpu`, and `metal2vulkan` retain their respective GPL/AGPL/LGPL licenses; see [`docs/LICENSING.md`](docs/LICENSING.md) and [`installer/notice.txt`](installer/notice.txt).

## Credits

Full credit and sincere thanks to the original creator and upstream maintainers whose work made this possible:

- **Original Author & Creator of `vphone-windows`:** [**Everett (`@everettjf`)**](https://github.com/everettjf) / [**AtomSprout**](https://atomsprout.com/vphone-windows/) — author of [`atomsprout/vphone-windows`](https://github.com/atomsprout/vphone-windows), responsible for the native Windows QEMU (`qemu-vphone`) port, Windows Vulkan/PVG graphics bring-up (`reims-vgpu` & `metal2vulkan`), vsock/battery/sound device wiring, installer, experiment logs, and architecture notes.
  - Project Site: <https://atomsprout.com/vphone-windows/>
  - X / Twitter: <https://x.com/everettjf> · Discord: <https://discord.gg/eGzEaP6TzR> · Telegram: <https://t.me/atomsprout>
- **Upstream Foundation Projects:**
  - [**vphone-linux**](https://github.com/YahiaAngelo/vphone-linux) & [**qemu-vphone**](https://github.com/YahiaAngelo/qemu-vphone) by **YahiaAngelo** (derived from [**ChefKissInc/QEMUAppleSilicon**](https://github.com/ChefKissInc/QEMUAppleSilicon))
  - [**vphone-cli**](https://github.com/Lakr233/vphone-cli) by **Lakr233** (`vphoned` daemon and guest control protocol)
  - [**reims-vgpu**](https://github.com/steelbrain/reims-vgpu) & [**metal2vulkan**](https://github.com/steelbrain/metal2vulkan) by **steelbrain**
  - [**QEMU**](https://www.qemu.org/) project contributors
- **Community Acknowledgements (from upstream):** `@weishu1024`, `CLANKAK-DEV`, and `reiasu2`.
- **This Fork (`margacis2/vphone-windows`):** Low-RAM native C# launcher & embedded phone shell (`app/launcher/`), adaptive low-memory presets, physical-core CPU pinning, working-set auto-trimming, and automated launcher release packaging.
