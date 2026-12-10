# vphone-windows

[English](README.md) | **简体中文**

**Site:** <https://atomsprout.com/vphone-windows/>

在 x86-64 的 Windows 上,以一个普通窗口应用的形式运行完整的 iOS 27 虚拟 iPhone,画面由本机显卡渲染。

<p>
  <img src="docs/images/window-home.png" width="260" alt="vphone-windows 窗口里的 iOS 27 主屏幕">
  <img src="docs/images/window-settings.png" width="260" alt="vphone-windows 窗口里的设置">
  <img src="docs/images/window-safari.png" width="260" alt="vphone-windows 窗口里的 Safari 打开维基百科">
</p>

> **分支版本:0.1.2(低内存原生启动器),基于上游 0.1.1。** 新增面向 **8–16 GB 低内存 PC** 优化的单进程原生启动器与手机窗口 (`vphone-windows.exe`),可在安装上游基础运行时后从本仓库[发布页](https://github.com/margacis2/vphone-windows/releases/latest)下载或本地编译 (`app\launcher\build.ps1 -Install`)。手机镜像仍需自行构建,不分发任何 Apple 文件。使用前请先看[能做什么](#能做什么)和[已知限制](#已知限制)。

## 这是什么

vphone-windows 是 [vphone-linux](https://github.com/YahiaAngelo/vphone-linux) 这套方案的原生 Windows 移植。运行时不经过 WSL,也不经过 Linux 虚拟机。

| 层 | 谁来做 | 本仓库做的 Windows 工作 |
|---|---|---|
| CPU | QEMU 的 TCG 把 arm64 指令翻译成 x86-64 执行(`qemu-vphone` 分叉) | 用 MSYS2/Clang 原生构建;客户机内存改成可共享的内存段;在大小核 CPU 上自动选性能核 |
| 显卡 | `apple-gfx` 设备 → reims-vgpu → metal2vulkan → Windows 的 Vulkan 驱动 | 给两个库加 Windows 支持(内存视图、Win32 窗口表面、线程、时钟) |
| 窗口和输入 | 图形库打开的 SDL3 窗口;USB 触摸和键盘 | 启动器、QMP 辅助脚本 |
| 虚拟机镜像 | vphone-linux 的 `create-vm.sh`(固件恢复和修补) | 仍在 WSL2 里制作,做好后拷到 Windows |

本项目与 vphone-cli、vphone-linux 没有隶属关系,名字相近是因为目标相同。

## 能做什么

只在一台机器上测过:Windows 11,Intel 大小核 CPU(用 16 个性能核线程),32 GB 内存,RTX 4080 SUPER,iOS 27.0.1(iPhone17,3 镜像,2 倍缩放)。

- 约 1 分钟到锁屏;启动器随后自动对时并解锁。
- 主屏幕、设置、Safari(真实网页)、天气(真实数据)、主屏幕小组件、Safari 里播放视频。
- 声音:iOS 通过 virtio 声卡出声。音量偏小,还没调。
- 用鼠标在窗口上触摸(点按、滑动、长按),以及键盘输入。
- 状态栏电池电量:来自模拟的电池,运行中可以改电量和是否接电。
- 一个带图标的窗口:上面是菜单栏,中间是 iPhone 画面,下面是状态栏。
  - **Phone** 菜单:Home(Ctrl+H)、Lock / Wake(锁屏/唤醒,Ctrl+L)、Volume up(音量加,Ctrl+Up)、Volume down(音量减,Ctrl+Down)、Mute(静音,Ctrl+M)、Screenshot(截图,Ctrl+S)、Open screenshot folder(打开截图目录)、Shut down(关机)。
  - **View** 菜单:Actual size(原始大小)、75%、50%、Fit to screen(适应屏幕)。窗口也可以拖动边框调整大小,画面跟着缩放。窗口打开时的大小会给屏幕留出一部分空间。
  - **Help** 菜单:Website、Discord、Telegram、Report a problem(报告问题)、Check for updates(检查更新)、About。
  - 状态栏显示 iOS 当前的状态("iOS is starting"、"Ready")、操作的结果(音量大小、截图保存到哪里)和当前缩放比例。
- 新版本检查:窗口打开时会向 GitHub 的公开发布列表查询一次有没有新版本,有的话在状态栏里显示一个 "Version X is available" 链接。Help > Check for updates 可以随时再查一次。除了这一次请求,不发送任何别的东西。
- 正常关机:关窗口时会先询问,然后正常关闭 iOS;Phone > Shut down 和 `app\vphone.cmd -Stop` 也一样(约 20 秒)。
- **速度:能用,不流畅。** 第一次打开一个应用要 10–15 秒,期间 12–19 帧/秒。一次实际上手操作平均约 16 帧/秒。应用已经打开、手机空闲时滑动可到约 59 帧。显卡每帧只用约 1 毫秒,瓶颈在 CPU 指令翻译。

<p>
  <img src="docs/images/home-weather.jpg" width="200" alt="主屏幕:电池和天气小组件">
  <img src="docs/images/weather.jpg" width="200" alt="天气">
  <img src="docs/images/video.jpg" width="200" alt="Safari 里的视频">
</p>

测量数据和完整记录见 [docs/experiment-log.md](docs/experiment-log.md)(英文)。

## 已知限制

- **声音偏小。** 音量还没调。机器选项 `sound=off` 可以关掉声卡,`audiodev=<id>` 指定 QEMU 的音频后端。
- **相机能打开,但没有画面。** 还没有给它送图像。
- **开机后头几分钟偏慢。** iOS 的后台服务会占用好几个核,这段时间帧率大约低三分之一。
- **新镜像里定位服务是关的。** 天气需要打开定位并设置一个位置(见 `app/vphoned.py location`),再点一次它弹出的授权。
- **安装包里没有手机镜像。** 里面是模拟器,不含 iOS。做镜像仍然需要 WSL2 和几个小时。
- **安装包只在一台机器上测过。**
- **窗口由一个辅助进程绘制。** 如果这个辅助进程被强行关掉,画面会消失,但 iOS 还在运行。这时 `vphone.cmd -Stop` 仍然可以正常关机。
- **没测长时间稳定性。**
- 图形库里的 Windows 代码是新写的,只审过一部分。

## 用脚本控制手机

镜像里的 iOS 运行着一个控制守护进程(vphoned,来自 vphone-cli)。QEMU 把它暴露在本机的一个 TCP 端口上,有两个小客户端:

- `app\vphone-ctl.ps1`(无依赖):`-Button home`、`-Unlock`、`-Clock`、`-Screenshot f.jpg`、`-Stop`、`-Rpc <方法> -Params '<json>'`。`-Attend` 和 `-Bar` 打开手机的窗口(菜单栏、画面、状态栏),启动器用的就是它们。
- `app/vphoned.py`(Python):以上功能,另有 `location <纬度> <经度>`、`top`(iOS 里最忙的进程)、`methods`(守护进程支持的全部方法)。

电池通过 QEMU 的控制接口设置,例如 `qom-set /machine/battery charge 80`、`qom-set /machine/battery connected false`。

## 怎么跑起来

### 安装和第一次启动

分两部分:程序本身,是一个普通安装包;还有一个装着 iOS 的**手机目录**,需要你自己做一次。程序不会让你选固件文件,你也不用手动挑固件:制作手机目录的脚本会自己从 Apple 下载对应的固件。

**需要:** Windows 10/11 x64;支持 Vulkan 和 `VK_EXT_external_memory_host` 的显卡(只在 NVIDIA 上测过);配合低内存预设最低 **8 GB 内存**(**建议 16 GB 以上**);制作手机目录期间约 100 GB 空闲磁盘;WSL2。

**1. 安装基础程序并获取本分支的低内存启动器。** 先从上游[发布页](https://github.com/atomsprout/vphone-windows/releases)下载并安装基础运行时 `vphone-windows-<版本>-setup.exe` 到 `%LOCALAPPDATA%\Programs\vphone-windows`(若 SmartScreen 警告请点"更多信息" → "仍要运行"),再从本分支的[发布页](https://github.com/margacis2/vphone-windows/releases/latest)下载 `vphone-windows.exe`(或运行 `app\launcher\build.ps1 -Install` 本地编译)放回 `%LOCALAPPDATA%\Programs\vphone-windows` 或直接运行即可。

**2. 制作手机目录(只做一次,几个小时,大部分时间在等)。** 这一步在 WSL2 里用 [vphone-linux](https://github.com/YahiaAngelo/vphone-linux) 完成,它把 Apple 的固件恢复到一个磁盘镜像上,并打补丁让它能在模拟器里启动。

在管理员 PowerShell 里安装 Ubuntu 25.04 或更新版本(24.04 太旧),然后重启:

```powershell
wsl --install -d Ubuntu
```

在 Ubuntu 终端里:

```bash
git clone https://github.com/YahiaAngelo/vphone-linux.git && cd vphone-linux
./setup/setup.sh
./setup/create-vm.sh --device iPhone17,3 --ios 27.0.1 --scale 2 --name ios27
```

`setup.sh` 安装依赖并编译工具(会问你的 Linux 密码;不要用 `sudo` 运行它)。`create-vm.sh` 下载固件、做出手机,并在 WSL2 里启动一次。iPhone17,3 配 iOS 27.0.1 是本项目测试用的组合,没有特别理由就用它。脚本出错的话,先看它自己的 [README](https://github.com/YahiaAngelo/vphone-linux#readme)。

固件直接来自 Apple 的服务器。`create-vm.sh` 会自己下载下面两个文件(合计约 13.5 GB),放在 `~/.cache/vphone` 里;把地址列在这里,是为了让你清楚下载的到底是什么:

- iPhone 固件,iPhone17,3,iOS 27.0.1 (24A446),12.3 GB:
  <https://updates.cdn-apple.com/2026FallFCS/38dca0ee-bb5d-4132-ad13-62d57bcd6d32/iPhone17,3_27.0.1_24A446_Restore.ipsw>
- cloudOS 26.4,1.2 GB(图形驱动取自它):
  <https://updates.cdn-apple.com/private-cloud-compute/c0ecdb4b310cf5239ab2b248dd3098eec297dc5aa3bbe6ada27273262b0b8b64>

没有现成的手机目录可以下载:里面是 Apple 的 iOS,本项目无权再分发。

**3. 把手机目录拷到 Windows。** 先把 `create-vm.sh` 留在 WSL2 里运行的那台手机停掉(方法见 vphone-linux 的 README),再把目录拷到 Windows 盘上,例如:

```bash
mkdir -p /mnt/c/vphone
cp -r --sparse=always ~/vphone-setup-work/devices/ios27 /mnt/c/vphone/
```

目录里有 `Disk.img`(手机的存储,最大 64 GB)、`nvram.bin`、`ecid`、`config.plist`、`SEPStorage` 和启动 ROM。这些文件要放在一起。

**4. 启动。** 从开始菜单打开 "vphone-windows"。第一次会弹出对话框让你选手机目录:选刚拷过来的那个(例子里是 `C:\vphone\ios27`),也就是直接包含 `Disk.img` 的那一层目录。选过之后会记住。大约一分钟后窗口里出现 iOS 主屏;开机后头几分钟比较慢,等 iOS 的后台服务安定下来就好。

**日常使用。** 从开始菜单启动。鼠标点击和拖动相当于手指,键盘可以直接打字。**Phone** 菜单里有 Home、Lock / Wake、音量、Screenshot 和 Shut down;**View** 菜单调窗口大小。关窗口时会先询问,然后让 iOS 正常关机。要换手机目录,运行开始菜单里的 "Choose VM folder"。命令行用法:在安装目录里运行 `vphone.cmd -VM <目录>` 和 `vphone.cmd -Stop`。

**启动不了时**

| 现象 | 处理 |
|---|---|
| 提示 "VM folder ... has no Disk.img"(或 `nvram.bin`、`ecid`、`config.plist`) | 选错了目录,或者拷贝不完整。运行 "Choose VM folder",选包含这些文件的那一层目录。 |
| 提示 "already running" | 上一台手机还在运行。用 Phone > Shut down,或 `vphone.cmd -Stop`。 |
| 窗口黑屏超过几分钟 | 看手机目录里的 `qemu.err.log` 和 `serial.log`。最常见的原因是显卡或驱动不支持 `VK_EXT_external_memory_host`。 |
| 其他情况 | 带上这两个日志,到 [Discord](https://discord.gg/eGzEaP6TzR) 问,或者开一个 [issue](https://github.com/atomsprout/vphone-windows/issues)。 |

运行后,程序每次启动会联系 GitHub 一次,检查有没有新版本(见[能做什么](#能做什么))。模拟器和两个图形库的源码以 `<组件>-<版本>-source.tar.gz` 的形式附在每个发布里。

### 从源码构建

需要自己编三样东西、做一个虚拟机镜像。下面是概要,细节在 `experiments/` 的各个目录里。

1. **工具链。** MSYS2(CLANG64 环境),装 clang、meson、ninja 和 QEMU 的依赖;Rust nightly,加 `x86_64-pc-windows-gnullvm` 目标。
2. **图形库。** 检出 vphone-linux 用的 reims-vgpu 和 metal2vulkan 分叉,打上 [`experiments/E-graphics-port`](experiments/E-graphics-port) 里的补丁,编出静态库(`experiments/F-native-build/build-lib.sh`)。
3. **QEMU。** 检出 `qemu-vphone`,打上 [`experiments/F-native-build/qemu-vphone-windows-build.patch`](experiments/F-native-build),带图形库构建(`build-pvg.sh`)。
4. **虚拟机镜像。** 在 WSL2(Ubuntu 25.04 或更新)里跑 vphone-linux 的 `setup.sh` 和 `create-vm.sh --device iPhone17,3 --ios 27.0.1 --scale 2`。它会从 Apple 下载固件,整个过程要几个小时。做好后把目录拷到 Windows。
5. **运行。** `app\vphone.cmd -VM <目录>`。

要打包的话:`app\package.ps1` 生成一个独立的便携目录,`installer\build.ps1` 再用它构建安装包(NSIS 脚本是 `installer/vphone-windows.nsi`)。版本号默认取自文件 `app/VERSION`,也可以用 `-Version <版本>` 指定。

要求:显卡和驱动支持 Vulkan 和 `VK_EXT_external_memory_host` 扩展(只在 NVIDIA 上测过),内存 16 GB 以上,磁盘约 40 GB。

## 目录结构

| 路径 | 内容 |
|---|---|
| `app/` | Windows 启动器(`vphone.cmd`、`vphone.ps1`)、控制工具(`vphone-ctl.ps1`、`vphoned.py`)、打包脚本(`package.ps1`) |
| `installer/` | NSIS 安装包脚本和构建脚本 |
| `experiments/A-tcg-baseline` | 原生 Windows 上的 CPU 翻译基准 |
| `experiments/E-graphics-port` | reims-vgpu 和 metal2vulkan 的 Windows 补丁 |
| `experiments/F-native-build` | QEMU 补丁和构建脚本 |
| `experiments/G-vk-hostptr-probe` | 探针:把共享内存段导入 Vulkan |
| `experiments/H-native-boot` | 启动脚本和 QMP 辅助脚本(点按、滑动、截图、帧率) |
| `docs/experiment-log.md` | 实验记录:做法、数据和结论(英文) |
| `docs/research-*.md` | 调研笔记和早期方案(英文) |
| `docs/` | 路线图、许可证说明、图片、项目网站;索引见 [docs/README.md](docs/README.md) |

## 路线图

各版本的规划、现实预期和待办事项见 [docs/ROADMAP.md](docs/ROADMAP.md)(英文)。目标依次是:性能、安装应用、游戏。

- **0.2,更快,并且能装应用。** 用上已知的设置和修复,加一个基准测试,让 `.ipa` 拖到窗口上就能安装。目标:空闲时占用不到半个核(现在约 1.3 个),第一次打开应用不超过 8 秒(现在 10–15 秒)。在 x86 上可以明显变好,但做不到快十倍:应用启动的速度取决于指令翻译的单线程速度。
- **0.3,游戏:先摸底。** 实际装几个游戏,记下每个卡在哪里,再决定承诺什么。同时让虚拟机常驻、把编译过的着色器留到下次。
- **0.4,游戏:把够得着的做到能玩。** 多点触控、按键映射、手柄、横屏、补缺的图形功能。

安装指的是未加密的应用文件。App Store 下载的应用受 FairPlay 保护,本项目不做解除。

## 法律

- 不分发任何 Apple 的文件。固件由使用者自己从 Apple 下载。
- 没有 App Store,也没有 Apple ID 登录。
- 本仓库自己写的代码用 MIT 许可证([LICENSE](LICENSE))。`experiments/` 下的补丁修改的是 GPL 和 AGPL 项目,沿用那些项目的许可证,见 [docs/LICENSING.md](docs/LICENSING.md)。

## 致谢

本项目直接建立在 [vphone-linux](https://github.com/YahiaAngelo/vphone-linux) 及其 QEMU 分叉、[vphone-cli](https://github.com/Lakr233/vphone-cli)、[reims-vgpu](https://github.com/steelbrain/reims-vgpu)、[metal2vulkan](https://github.com/steelbrain/metal2vulkan) 和 QEMU 之上。
