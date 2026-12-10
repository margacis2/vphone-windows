# vphone-windows

[English](README.md) | **简体中文**

> **低内存原生启动器分支** — 基于原作者 [**Everett (AtomSprout)**](https://github.com/everettjf) 的 [**atomsprout/vphone-windows**](https://github.com/atomsprout/vphone-windows)([项目主页](https://atomsprout.com/vphone-windows/))。

**[下载发布版 (`v0.1.2`)](https://github.com/margacis2/vphone-windows/releases/latest)** · **[原作者仓库 (`atomsprout/vphone-windows`)](https://github.com/atomsprout/vphone-windows)** · **[安装指南](#怎么跑起来)** · **[致谢与原作者](#致谢)**

在 x86-64 的 Windows 上以普通窗口应用运行完整的 iOS 27 虚拟 iPhone,画面由本机 Vulkan 显卡渲染。本分支在此基础上加入了针对 **8–16 GB 内存与低配置 PC** 优化的单进程原生 C# 启动器 (`vphone-windows.exe`)。

<p>
  <img src="docs/images/window-home.png" width="260" alt="vphone-windows 窗口里的 iOS 27 主屏幕">
  <img src="docs/images/window-settings.png" width="260" alt="vphone-windows 窗口里的设置">
  <img src="docs/images/window-safari.png" width="260" alt="vphone-windows 窗口里的 Safari 打开维基百科">
</p>

## 项目简介与本分支改动

原版 `vphone-windows` 由 **Everett ([AtomSprout](https://atomsprout.com/vphone-windows/))** 开发,将 [vphone-linux](https://github.com/YahiaAngelo/vphone-linux) 方案原生移植到 Windows(运行时不再经过 WSL 或 Linux 虚拟机)。

本分支 (`margacis2/vphone-windows`) 在保留上游 QEMU 与图形运行时的同时,用单个原生 64 位 WinForms 程序 **`vphone-windows.exe`** ([`app/launcher/`](app/launcher/README.md)) 替代原本的双 PowerShell 控制脚本,面向 **8–16 GB 低内存电脑** 做了专门优化:

| 预设档位 | 客户机内存 | 最大 vCPU(物理核) | TCG JIT 缓存 | 自动内存回收 |
|---|---|---|---|---|
| **Low-End / 8 GB PC** | `4G` | 最多 `4` | `512 MB` | 开启 |
| **Smooth Low-RAM (8–16 GB PC)** | `4G` | 最多 `6` | `768 MB` | 开启 |
| **Balanced (16 GB Dedicated)** | `5G` | 最多 `6` | `1024 MB` | 开启 |
| **Stock Workstation (24+ GB)** | `8G` | 最多 `8` | `2048 MB` | 关闭 |

- **物理核绑核:** 通过 `GetLogicalProcessorInformationEx` 识别物理核心并避免超线程争抢,为 Windows 界面与 Vulkan 渲染预留核心(`>= 6` 核预留 `2` 核,`>= 3` 核预留 `1` 核)。
- **自动回收未使用内存 (`EmptyWorkingSet`):** 系统就绪后约 75 秒、当宿主机可用内存低于 `3.0 GB`(或 QEMU 工作集超过配置内存 + `0.35 GB`)时自动回收空闲页,也可通过 **Phone > Free Unused RAM** (`Ctrl+R`) 手动释放。
- **启动前 WSL2 清理与低内存提示:** 检测到可用内存紧张时提示切换 `4G` 低内存档位;支持启动前自动执行 `wsl --shutdown` 释放 `vmmemWSL` 内存,并为 `qemu-system-aarch64.exe` 自动设置高性能 GPU 偏好 (`GpuPreference=2`)。
- **一体化手机窗口与命令行支持:** 内置 Phone/View 菜单快捷键(`Ctrl+H`/`L`/`S`/`R` 等)与实时内存状态栏,并支持 `--launch` 和 `--stop`。

## 能做什么与已知限制

- **能做什么:** 启动 iOS 27.0.1 (`iPhone17,3`,2x 缩放) 并在约 1 分钟到达锁屏后自动对时解锁;支持主屏幕、设置、Safari 网页与视频、天气、小组件、鼠标触控、键盘输入、virtio 声音、模拟电池与正常关机。
- **已知限制:** 性能受 CPU arm64 → x86-64 TCG 指令翻译单核速度限制;音量偏小;相机无画面;新镜像需开启定位后用 `app/vphoned.py location` 设置坐标;不支持 Apple ID / App Store / FairPlay 加密应用;不分发任何 Apple/iOS 文件。

## 怎么跑起来

**系统要求:** Windows 10/11 x64;支持 `VK_EXT_external_memory_host` 的 Vulkan 显卡(上游仅在 NVIDIA 上测过);配合低内存预设最低 **8 GB 内存**(**建议 16 GB 以上**);制作镜像期间 WSL2 需约 100 GB 临时磁盘空间。

**1. 安装上游基础运行时并获取本分支启动器**

1. 先从原作者的 [上游发布页](https://github.com/atomsprout/vphone-windows/releases) 下载并安装 `vphone-windows-<版本>-setup.exe` 到 `%LOCALAPPDATA%\Programs\vphone-windows`(若 SmartScreen 警告请点“更多信息” → “仍要运行”)。
2. 从本分支的 [发布页](https://github.com/margacis2/vphone-windows/releases/latest) 下载 **`vphone-windows.exe`**(或 `vphone-windows-launcher-v0.1.2.zip`),放到 `%LOCALAPPDATA%\Programs\vphone-windows` 或直接运行;也可本地用系统自带 `csc.exe` 编译安装:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File app\launcher\build.ps1 -Install
```

**2. 在 WSL2 里制作手机目录(仅需一次)**

在管理员 PowerShell 中安装 Ubuntu 25.04 或更新版本(24.04 过旧):

```powershell
wsl --install -d Ubuntu
```

在 Ubuntu 终端中使用 [vphone-linux](https://github.com/YahiaAngelo/vphone-linux) 创建镜像(不要用 `sudo` 运行 `setup.sh`):

```bash
git clone https://github.com/YahiaAngelo/vphone-linux.git && cd vphone-linux
./setup/setup.sh
./setup/create-vm.sh --device iPhone17,3 --ios 27.0.1 --scale 2 --name ios27
```

固件直接来自 Apple 官方服务器(共约 13.5 GB,缓存在 `~/.cache/vphone`):
- iPhone17,3, iOS 27.0.1 (24A446), 12.3 GB: <https://updates.cdn-apple.com/2026FallFCS/38dca0ee-bb5d-4132-ad13-62d57bcd6d32/iPhone17,3_27.0.1_24A446_Restore.ipsw>
- cloudOS 26.4, 1.2 GB: <https://updates.cdn-apple.com/private-cloud-compute/c0ecdb4b310cf5239ab2b248dd3098eec297dc5aa3bbe6ada27273262b0b8b64>

**3. 拷贝到 Windows 并启动**

停掉 WSL2 里运行中的虚拟机后拷贝到 Windows:

```bash
mkdir -p /mnt/c/vphone
cp -r --sparse=always ~/vphone-setup-work/devices/ios27 /mnt/c/vphone/
```

确认 `C:\vphone\ios27` 内包含 `Disk.img`、`nvram.bin`、`ecid`、`config.plist`、`SEPStorage` 和启动 ROM,然后打开 `vphone-windows.exe`,选择该目录与推荐预设后点击 **Launch iPhone**。遇到黑屏或异常时可查看手机目录中的 `qemu.err.log`、`qemu.out.log` 与 `serial.log`。

## 从源码构建

- **仅构建启动器:** `powershell -NoProfile -ExecutionPolicy Bypass -File app\launcher\build.ps1 -Install`(GitHub Releases 由 [`.github/workflows/release.yml`](.github/workflows/release.yml) 自动构建发布)。
- **构建完整 QEMU 与图形库:** 参考 `experiments/E-graphics-port`、`experiments/F-native-build`、`app/package.ps1` 与 `installer/build.ps1`。

## 法律与许可证

- **不分发任何 Apple 软件或固件**,镜像需由用户自行在 WSL2 中从 Apple 服务器下载制作;不提供 App Store 与 Apple ID 登录。
- 本仓库原创代码(启动器、脚本与文档)采用 **MIT 许可证**([`LICENSE`](LICENSE), `Copyright (c) 2026 Everett`)。
- `qemu-vphone`、`reims-vgpu`、`metal2vulkan` 相关补丁沿用各自原项目许可证(GPL / AGPL / LGPL),详见 [`docs/LICENSING.md`](docs/LICENSING.md)。

## 致谢

衷心感谢原作者与各上游开源项目贡献者的开创性工作:

- **`vphone-windows` 原作者:** [**Everett (`@everettjf`)**](https://github.com/everettjf) / [**AtomSprout**](https://atomsprout.com/vphone-windows/) — 原仓库 [`atomsprout/vphone-windows`](https://github.com/atomsprout/vphone-windows),完成了 QEMU (`qemu-vphone`) 与 `reims-vgpu`/`metal2vulkan` 的原生 Windows 移植、显卡与设备适配、安装包、实验日志及文档。
  - 项目主页: <https://atomsprout.com/vphone-windows/> · X: <https://x.com/everettjf> · Discord: <https://discord.gg/eGzEaP6TzR> · Telegram: <https://t.me/atomsprout>
- **上游基础项目:**
  - [**vphone-linux**](https://github.com/YahiaAngelo/vphone-linux) 与 [**qemu-vphone**](https://github.com/YahiaAngelo/qemu-vphone)(**YahiaAngelo**,基于 [**ChefKissInc/QEMUAppleSilicon**](https://github.com/ChefKissInc/QEMUAppleSilicon))
  - [**vphone-cli**](https://github.com/Lakr233/vphone-cli)(**Lakr233**)
  - [**reims-vgpu**](https://github.com/steelbrain/reims-vgpu) 与 [**metal2vulkan**](https://github.com/steelbrain/metal2vulkan)(**steelbrain**)
  - [**QEMU**](https://www.qemu.org/) 社区
- **上游致谢贡献者:** `@weishu1024`、`CLANKAK-DEV`、`reiasu2`。
- **本分支 (`margacis2/vphone-windows`):** 统一原生 C# 低内存启动器与嵌入式手机窗口 (`app/launcher/`)、自适应低内存预设、物理核绑核、工作集自动回收以及自动化 Release 构建流程。
