# Native Low-RAM Launcher (`vphone-windows.exe`)

A unified native 64-bit Windows WinForms executable that replaces the dual PowerShell launcher/control scripts (`vphone.ps1` + `vphone-ctl.ps1`) for lower host memory overhead and smooth operation on 8 GB–16 GB PCs.

## Features

- **Unified Single-Process Phone Shell (`PhoneShellForm.cs`, `VphonedClient.cs`):** Embeds the QEMU display window, Phone menu (`Home`, `Lock / Wake`, `Volume`, `Mute`, `Screenshot`, `Free Unused RAM`, `Shut down`), zoom controls, and live RAM status bar directly inside `vphone-windows.exe` (zero `powershell.exe` helper processes).
- **Hardware-Adaptive Low-RAM Presets (`SystemProfiler.cs`):**
  - **Low-End / 8 GB PC:** `4G` guest RAM, up to `4` vCPUs, `512 MB` JIT cache + Auto-Trim
  - **Smooth Low-RAM (8–16 GB PC):** `4G` guest RAM, up to `6` vCPUs, `768 MB` JIT cache + Auto-Trim
  - **Balanced (16 GB Dedicated):** `5G` guest RAM, up to `6` vCPUs, `1 GB` JIT cache + Auto-Trim
  - **Stock Workstation (24+ GB):** `8G` guest RAM, up to `8` vCPUs, `2 GB` JIT cache
- **Physical-Core CPU Pinning (`NativeWin32.cs`):** Queries `GetLogicalProcessorInformationEx` (`RelationProcessorCore`), prioritizes higher-efficiency cores, pins QEMU to one thread per physical core to avoid SMT contention, and reserves host cores for Windows UI/GPU rendering.
- **Automatic Working-Set Trimming & WSL2 Cleanup:** Calls `EmptyWorkingSet` after boot settles and when host free RAM drops below `3.0 GB` (plus manual **Free Unused RAM** / `Ctrl+R`), shuts down idle WSL2 (`vmmemWSL`) before launch if active, and configures `GpuPreference=2` for `qemu-system-aarch64.exe`.

## Build & Install

Built using the standard Windows `.NET Framework 4.x` C# compiler (`csc.exe` — no SDK install required):

```powershell
# Build app\vphone-windows.exe locally:
powershell -NoProfile -ExecutionPolicy Bypass -File app\launcher\build.ps1

# Build, install to %LOCALAPPDATA%\Programs\vphone-windows, and update Start Menu / Desktop shortcuts:
powershell -NoProfile -ExecutionPolicy Bypass -File app\launcher\build.ps1 -Install
```

## CLI Flags

- `--launch` — Immediately start (or attach to) the VM using the saved/auto-detected preset.
- `--stop` — Send a clean `system.shutdown` request to the running guest via `vphoned`.
