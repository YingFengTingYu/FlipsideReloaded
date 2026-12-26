# Flipside Reloaded · 双人旋转赛车重置版

开着两轮赛车冲上墙壁和天花板，跳过缺口，抢在对手前跑完三圈。游戏有 16 条赛道，可以自己挑战电脑，也可以和朋友在同一台设备上分屏，或者各用一台设备联机。

## 网页版

[在浏览器里玩 Flipside](https://yingfengtingyu.github.io/FlipsideReloaded/)。支持单人和本地双人分屏。网页版联机请填写双方均可访问的 `wss://` 中继地址。

## 下载并开始玩

正式版可从 [GitHub Releases](https://github.com/YingFengTingYu/FlipsideReloaded/releases/latest) 下载。要试用最新构建，请登录 GitHub，打开 [GitHub Actions](https://github.com/YingFengTingYu/FlipsideReloaded/actions/workflows/nativeaot.yml) 中最近一次打绿勾的 `main` 构建，在 **Artifacts** 里选择下表中的下载项。

| 设备 | 下载项 | 怎么打开 |
| --- | --- | --- |
| Windows（x64） | `package-win-x64` | 解压下载包，再完整解压里面的 `Flipside-win-x64.zip`。双击 `Flipside.exe`，把 `Game.content` 留在同一文件夹。 |
| Windows Legacy（x86、x64） | `package-win-legacy` | 启用 .NET Framework 3.5，完整解压 `Flipside-win-legacy.zip` 后运行 `Flipside.exe`。 |
| Windows Phone 7.1 | `package-wp7` | 用兼容的部署工具安装 `Flipside-wp7.xap`。 |
| PS Vita | `package-vita-arm` | 在支持自制软件的设备上安装 `Flipside-vita-arm.vpk`。 |
| PS4 社区版 | `package-ps4-x64` | 用支持自制软件的工具安装 `Flipside-ps4-x64.pkg`。真机尚未验证。 |
| Linux（glibc） | `package-linux-<架构>` | 选择 x64、ARM64、RISC-V64 或 LoongArch64 的包。解压后运行 `./Flipside`，把 `Game.content` 留在同一文件夹。 |
| Linux（musl） | `package-linux-musl-<架构>` | 选择对应架构的 musl 包。解压后的运行方式相同。 |
| Nintendo Switch | `package-switch-arm64` | 将 `Flipside-switch-arm64.nro` 放入 SD 卡的 `switch/org.windengine.flipside/`，从 Homebrew Menu 启动。 |
| Android（ARM64） | `package-android-arm64` | 从下载包解出 `Flipside-android-arm64.apk`，打开后按系统提示安装。 |
| Apple 芯片的 Mac | `package-osx-arm64` | 解压后自行签名，再打开 `Flipside Reloaded.app`。 |
| iPhone | `package-ios-arm64` | 需要自行签名后安装。 |
| Apple Vision Pro | `package-visionos-arm64` | `Flipside-visionos-arm64-unsigned.ipa` 需配置开发签名、权限和描述文件后才能安装。尚未在实体头显上验证。 |
| visionOS 模拟器 | `package-visionossimulator-arm64` | 在 Apple 芯片 Mac 上解压后按[模拟器说明](DEVELOPMENT.md#visionos-客户端)签名并安装。 |
| 鸿蒙设备（ARM64） | `package-openharmony-arm64` | 需要自行签名后安装。 |

在 **设置 → 语言**（英文界面为 **Settings → Language**）中选择 **跟随系统、简体中文或 English**。选好后立即生效，重启也会保留。默认跟随系统，中文环境显示简体中文，其他语言显示英文。

点一下画面或按空格跳过片头，然后点 **开始游戏（Play）**。自己玩选 **单人竞速**，两个人共用一台设备选 **双人竞速**。两种模式都能直接选择全部 16 条赛道。选关页最上方的 **0** 就是主界面背景里的赛道，单人获胜后可以继续挑战第 1 关。单人选关时还可以看到自己在每条赛道的最快夺冠时间。

Switch 默认以 720p 渲染。要启用 **1080p**，在 SD 卡上创建空文件 `switch/org.windengine.flipside/1080p.flag`，再启动游戏。删除这个文件并重启游戏即可恢复 720p。插拔底座不会自动切换分辨率。

Windows Phone 7.1 版仍在试验中，目前已在 WPR 兼容层验证启动和菜单操作。开发者可参阅 [Windows Legacy](DEVELOPMENT.md#windowslegacy-客户端)、[WP7](DEVELOPMENT.md#windows-phone-71-客户端) 和 [PS Vita](platforms/Flipside.Vita.Homebrew/README.md) 的构建说明。

PS4 社区版也可按[本地构建说明](DEVELOPMENT.md#ps4-客户端)生成 `Flipside.PS4.Homebrew.pkg` 或 `eboot.bin` 和资源。shadPS4 已验证离线双人回放和[本机联机测试](DEVELOPMENT.md#在本机验证-ps4-联机)。联机需要 SDK 运行器的 `-HostEntropy`，仅供可信本机测试，直接用模拟器打开游戏时只建议离线游玩。

## 怎么开车

| 操作 | 键盘玩家一 | 键盘玩家二 |
| --- | --- | --- |
| 向左、向右开 | `←`、`→` | `A`、`D` |
| 跳跃 | `↑` | `W` |

单人和联机都可以用任意一组键。按 `Esc` 或 `P` 打开暂停菜单，联机时比赛会继续。

- **手柄**用左摇杆或方向键左右开，按 `A` 或方向键上跳跃。菜单中按 `B` 返回上一级。
- **触屏**在自己的比赛画面里左右拖动摇杆，点圆形上箭头跳跃。可以在 **设置 → 触屏布局** 调整按钮的大小和位置。

**触屏按键** 默认按玩家自动显示。键盘或手柄驾驶时隐藏对应按键，触摸比赛画面时恢复。也可以在设置中选择始终显示或隐藏。隐藏只影响显示，触控仍然有效。

在 **设置** 中可以调整 **手柄摇杆死区**（10%、20%、32%、40%，默认 32%）。摇杆松开后仍会转向时，可以调大死区。方向键不受影响。**手柄震动** 默认开启，支持的设备在起跳、重撞和被激光击中时有反馈。分屏时各自的手柄只反馈自己的车，联机时用本机第一只手柄。

手柄断开后，本地比赛会暂停。重新连接或改用键盘、触屏后，选择继续。联机比赛只显示断开提示，比赛照常进行。

点 **跟随屏幕刷新率**，可依次切换 30、60、120 FPS 上限，再回到跟随屏幕。游戏会记住选择。实际帧率受设备和系统限制。**平滑显示** 单独控制画面插值，切换这两项都不会改变每秒 25 次的比赛逻辑和联机同步。

## 跟朋友联机

1. 双方进入 **开始游戏 → 联机（Play → Online）**，填同一个中继地址。中继是负责把两台设备连起来的服务。 [自己开中继的步骤](DEVELOPMENT.md#启动联机中继)
2. 一个人选赛道、起个房间码，点 **创建房间**。另一人填同一个房间码，点 **加入房间**。从赛道 1 往左选一次就是赛道 0，双方和中继都需使用支持这条赛道的版本。
3. 两人进场后自动倒计时。赛后双方都点 **再赛一局**，就能留在同一个房间继续比。

Flipside 由 Nitrome 创作。本项目是玩家制作的重制版，游戏内的 **制作名单（Credits）** 保留原作署名。
