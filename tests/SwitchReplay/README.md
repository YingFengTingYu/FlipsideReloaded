# Flipside 的 Switch 回放测试

在仓库根目录用 PowerShell 7 运行。示例使用系统安装的 .NET 11 libnx 工作负载和相邻的 NativeAOT_libnx 仓库，WindEngine 从 NuGet.org 还原。使用独立版 CLI 时先执行安装目录里的 `activate.ps1`。本次验证使用 [libnx 11.0.1-preview.4](https://github.com/YingFengTingYu/NativeAOT_libnx/releases/tag/v11.0.1-preview.4) 和 [WindEngine 2ebb97d0](https://github.com/YingFengTingYu/WindEngine/commit/2ebb97d0ce8623846f81310ee66c2f8bf60c96bb)。

```powershell
dotnet publish platforms/Flipside.Switch.Homebrew -c Release -o artifacts/libnx/play
dotnet publish platforms/Flipside.Switch.Homebrew -c Release -p:FlipsideSwitchReplay=true -o artifacts/libnx/replay
```

第一个 NRO 使用普通手柄输入。仅第二次构建会包含 `Replay.cs` 和 `track1-dual.inputs`。这两个项目配置都使用已激活的 .NET 11 libnx 工作负载。

```powershell
$markers = @(
    '[WIND-NX] egl.ready=1',
    '[WIND-NX] audio.ready=48000 stereo pcm16',
    '[REPLAY] draw=mtv',
    '[REPLAY] draw=nitrome',
    '[REPLAY] draw=title',
    '[REPLAY] draw=mode',
    '[REPLAY] draw=double',
    '[REPLAY] draw=race',
    '[REPLAY] draw=p1win',
    '[REPLAY] finish=2660 winner=0 score=1331 checksum=239D3D68',
    '[REPLAY] PASS returned to title'
)
../NativeAOT_libnx/ports/libnx/tests/run-eden.ps1 -EdenCli D:/Eden/eden-cli.exe -Nro artifacts/libnx/replay/Flipside.Switch.Homebrew.nro -Output artifacts/libnx/verified -Expect $markers
```

回放正常绘制片头，随后把选择操作排入应用菜单队列，进入本地双人赛的第一条赛道。种子为 37，逐帧读入两名玩家的操作并调用正常比赛逻辑。抵达结算时检查帧数、获胜方、得分和校验值，回到标题后发出通过标记。它不能代替物理手柄输入、画面逐像素比对或设备测试。

## 图形对照

测试使用 Eden 0.2.1。下表中 GCC、MSVC、Clang 均指 Windows 上 Eden 自身的构建工具。游戏 NRO 使用 devkitA64，客体图形后端和模拟器宿主渲染器独立选择。

| 游戏客体 | Eden 主机构建 | 宿主渲染器 | 观察结果 |
| --- | --- | --- | --- |
| OpenGL，离屏竞赛特效开启 | MSVC、Clang PGO、GCC | Vulkan | 同一份早期 NRO 在片头结束附近异常退出 |
| OpenGL，离屏竞赛特效开启 | MSVC | OpenGL | 仍异常退出 |
| OpenGL，离屏竞赛特效开启 | MSVC | Null | 完成逻辑回放，未验证画面 |
| OpenGL，精灵采样光照 | MSVC、GCC | Vulkan | 相同 NRO 完成有渲染的回放，结果一致 |
| Deko3D | MSVC | Vulkan | 另一个客体构建在图形初始化附近退出，未进入比赛 |

普通 .NET 11 真机包默认启用原始离屏特效。仅传 `-p:FlipsideSwitchReplay=true` 的 Eden 回放沿用精灵采样光照，保留 OpenGL 绘制、音频和正常游戏流程。普通包需要在 Eden 运行时，加 `-p:FlipsideSwitchGpuEffects=false`。成功回放里仍有 Eden Maxwell 解码告警。用户反馈旧版 Switch 真机没有同类闪退，模拟器结果无法判定真机 Deko3D 的状态。


## 真机光效对照

2026-12-16 的 Switch 真机测试中，两个 NRO 从 SD 卡回读的 SHA-256 都与本机构建一致，RomFS 内容相同。两份日志均确认双人第一关在第 2660 个逻辑帧结束，玩家一获胜，得分 1331，校验值 `239D3D68`。两次都返回标题并释放了宿主。数据来自各自 `replay.log` 的结算检查点，耗时统计至 `host.disposed`，包含片头和菜单。

| 实际驱动 | 全流程耗时 | Panes | Glow | Lighten | Fallback |
| --- | ---: | ---: | ---: | ---: | ---: |
| OpenGLGraphicsDriver | 121.074 秒 | 12634 | 42567 | 12782 | 0 |
| Deko3dGraphicsDriver | 120.867 秒 | 12104 | 40224 | 12161 | 0 |

使用专用 .NET 11 CLI 执行以下命令。两个包都显式开启原始离屏光效，禁止自动切换后端，各自使用独立的 SD 卡数据路径。

```powershell
./tests/SwitchReplay/PublishDevice.ps1
```

将 `artifacts/libnx/device/Flipside-GL-FX` 和 `Flipside-DK-FX` 两个目录复制到 SD 卡的 `switch` 目录。先退出 USB 文件传输，用完整应用模式打开 hbmenu，分别启动 Flipside-OpenGL-FX 和 Flipside-Deko3d-FX。观察赛车灯光、画面是否缺失或闪烁以及声音是否正常。每次约两分钟，回到标题后自动退出。

各包会在同名目录里追加 `replay.log`，每个检查点关闭文件，便于分析中途退出。取回两个目录内的日志后运行以下命令。目录参数指向包含两个子目录的位置。

```powershell
./tests/SwitchReplay/CheckDevice.ps1 -Directory ./artifacts/libnx/device/device-logs
```

脚本只验证每个后端最后一次启动，分别检查实际驱动、两段片头、菜单、比赛、校验值、光效调用和清理。光效计数从比赛输入第 0 帧开始，排除标题演示。Panes 是完成离屏合成的画面区域数，Glow 和 Lighten 计入实际提交绘制的精灵，Fallback 记录需要采样但改用备用路径的区域。调用计数不能证明屏幕像素和声音正确。

需要自行控制游戏时，常规发布加 `-p:FlipsideSwitchBackend=OpenGL` 或 `-p:FlipsideSwitchBackend=Deko3d`，同时设置 `-p:FlipsideSwitchGpuEffects=true`。不传两个回放和设备测试参数，普通版本继续使用原存档目录。

## 输出分辨率

使用同一对真机包分别跑两轮。每次取回日志后立即检查，脚本只读取每个日志的最后一次启动。新日志在首帧记录图形驱动报告的缓冲区尺寸，省略 `-ExpectedOutput` 仍可检查旧日志。

1. 确认 SD 卡的 `switch/Flipside-GL-FX/` 和 `switch/Flipside-DK-FX/` 都没有 `1080p.flag`。运行两个回放，取回日志，执行 `./tests/SwitchReplay/CheckDevice.ps1 -ExpectedOutput 720p`。
2. 在上述两个目录中各创建一个空文件 `1080p.flag`。重新运行两个回放，取回日志，执行 `./tests/SwitchReplay/CheckDevice.ps1 -ExpectedOutput 1080p`。

两轮都要确认分屏边界、赛车光效和帧率表现。再用普通包在 `switch/org.windengine.flipside/` 下放置或移除该文件，重启后检查菜单触点和手柄操作。输出在启动时确定，插拔底座不会改变渲染尺寸。
