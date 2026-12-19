# Flipside PS4 验收

使用[社区 SDK](https://github.com/YingFengTingYu/NativeAOT_OpenOrbis/releases/tag/v11.0.1-preview.4) 和 shadPS4 v.0.21.0 Windows SDL。先按[PS4 构建步骤](../../DEVELOPMENT.md#ps4-客户端)准备本地引擎包并生成普通客户端。下列命令从 Flipside 根目录运行。每次测试使用独立的模拟器配置和日志目录。

**系统 workload** 直接使用系统的 `dotnet`。将同版本的 [NativeAOT_OpenOrbis 源码](https://github.com/YingFengTingYu/NativeAOT_OpenOrbis/tree/v11.0.1-preview.4) 放在相邻目录，运行器可从系统 workload 自动定位打包工具。以下命令会下载并校验模拟器。已有同版本时可在 `install-shadps4.ps1` 后加 `-Directory` 指向它的目录。

```powershell
$eng = '../NativeAOT_OpenOrbis/eng'
$env:SHADPS4 = & "$eng/install-shadps4.ps1"
$runner = "$eng/run-shadps4.ps1"
```

**独立版** 用以下命令代替上面的系统设置。

```powershell
. "$Sdk/activate.ps1"
$runner = "$Sdk/run-shadps4.ps1"
```

**验收命令** 两种方式通用。

```powershell
$version = '0.1.0-dev.99.sdk.4'
$assets = (Resolve-Path ./artifacts/obj/Flipside.Game/release/wind).Path
./tests/Flipside.PS4.Replay/test-player.ps1 -Runner $runner
./tests/Flipside.PS4.Replay/test.ps1 -Runner $runner -WindEngineVersion $version -PackedAssets $assets
```

- `test-player.ps1` 可用 `-Player` 指定普通版的 PKG 或独立文件目录。默认运行 180 帧，再检查帧数 0、越界赛道、`wss://`、冲突的键盘选项均以 2 退出，无安全随机源的直接联机请求以 4 退出。可传 `-FullHd -Hid -Touchpad -SaveData` 启用附加功能，也可用 `-Ime` 替代 `-Hid` 单测软键盘模式的启动。
- `test.ps1 -Test Simulation` 发布无图形对照。加载游戏目录和赛道，复用桌面端的 [ReplayChecks.cs](../Flipside.Checks/ReplayChecks.cs) 与双人输入，逐逻辑帧比对两根车轴和四个车轮。
- `test.ps1 -Test Game` 发布真实 GNM 客户端，启用现有的双人回放和两个画面检查点。测试检查绑定模块、GPU 特效计数、音频混音、比赛结果、返回标题和退出。可用 `-FullHd` 改为 1080p，或 `-DisableEffects` 复现基础 2D 路径。不指定 `-Test` 时默认跑 Simulation 和 Game。
- `test.ps1 -Test Formats` 单独检查 RGBA8、BC3 和 BC7 三份临时清单、非法格式和缓存冲突。它在贴图编码前停止，不接受 `-PackedAssets`。其他模式复用可信缓存时，传入 `-PackedAssets $assets`，测试会核对发布包、启动镜像、图标、目录文件与资源包的哈希。
- 两个脚本均支持 `-Out` 指定新目录。游戏测试将完整 RGBA8 图像写在 `game/run/user/temp/FLIP00001/`，`frames.json` 记录尺寸、颜色采样与哈希。特效累计次数和像素散列受渲染时序影响。判定依据是回放状态、非空且不同的两帧、多项特效实际执行、无意外回退和退出状态。

重现 1080p 离线回放与图集校验可使用以下命令。图集校验需要运行在 .NET 10 或更新版本上的 PowerShell，示例使用默认的 RGBA8 图集。压缩缓存应按实际格式选择 `-Encoding bc3` 或 `-Encoding bc7`。

```powershell
$out = "./artifacts/ps4-1080-$(Get-Date -Format yyyyMMdd-HHmmss)"
./tests/Flipside.PS4.Replay/test.ps1 -Runner $runner -Test Game -WindEngineVersion $version -PackedAssets $assets -FullHd -Out $out
../WindEngine/tests/OpenOrbisGnmBc/check-flipside.ps1 -Game "$out/game" -Encoding rgba8888
```

## 本机联机验收

只在可信的本机运行自己编译的游戏。测试脚本显式开启 `-HostEntropy`，让模拟器里的 .NET WebSocket 客户端取得握手和逐帧掩码需要的安全随机数。不要在不可信应用、生产或公网服务中使用该测试选项。只监听 `127.0.0.1` 的动态端口，使用正式 [Kestrel 中继](../../tools/Flipside.Server) 与两个独立的 `LockstepClient`。两端都要完成真正的 HTTP 101 升级。不存在 TLS 验收或从 `wss://` 回退到 `ws://` 的步骤。

```powershell
$test = './tests/Flipside.PS4.Replay/test.ps1'
& $test -Runner $runner -Test OnlineHost -WindEngineVersion $version -PackedAssets $assets
& $test -Runner $runner -Test Online -WindEngineVersion $version -PackedAssets $assets -FullHd -Rounds 4
```

- **OnlineHost** 发布普通 PS4 游戏，由 PS4 创建第 2 条赛道的房间，Windows 端加入。使用相邻 WindEngine 仓库的 `tests/PS4Host/input.ps1`，仅向本次启动的模拟器 SDL 窗口发送按键。Windows 对手必须从中继的 250 个确认帧里观察到左、右和跳跃三种操作。PS4 在绘制 1,200 帧后退出。整个游戏未编入录制手柄。
- **Online** 使用 Windows 对手创建固定种子 37、三圈的第 1 条赛道，PS4 测试版以客人身份加入。两端分别读取[双人输入](../Flipside.Checks/Fixtures/track1-dual.inputs)中属于自己的部分。[测试手柄](Online/OnlineReplay.cs)实现引擎的 `IInputSource`，比赛使用正常的取样、发送、加载和渲染路径。两端核对每个确认帧的输入，每 25 帧比较状态哈希，并检查第 2,660 帧、胜者、分数与房间累计胜场。最后重赛 50 帧，由 Windows 对手断开，PS4 必须收到 `PeerLeft`、清空上局状态并返回大厅。
- `-Rounds` 默认为 1，可用 1 到 12。每轮至少约 107 秒，较长测试可设 `-TimeoutSeconds 3600`。每轮结束后记录一次强制回收后的托管内存。`run/emulator.csv` 每 5 秒记录一次模拟器进程的专用字节数和工作集，含模拟器自身的内存。两项数据可供对比趋势，无法单独排除泄漏。
- 联机脚本将中继及 Windows 对手输出写到 `opponent.log`，客体的输出与退出状态位于 `run/guest.log`、`run/result.json`，`online.json` 保存比较结果。测试完成后可保留这些日志、审计和发布清单，删除专用输出目录中的 `build`、`app`、`desktop`、`run/package` 与 `run/user`。如需复用本次生成的图集，先保留 `build/obj/Flipside.Game/release/wind`。

可选的 **DesktopOnline** 不需要 PS4 SDK，使用同一份游戏代码和录制手柄在 Windows 做无窗口对照。只有此项需要 `WindEngine.Testing`。在已打包引擎核心和构建工具的基础上，以下命令可补齐桌面测试依赖。

```powershell
foreach ($project in 'src/graphics/WindEngine.Graphics.Direct3D11','src/graphics/WindEngine.Graphics.OpenGL','tests/WindEngine.Testing') {
    dotnet pack "../WindEngine/$project" -c Release "-p:Version=$version" -o ../WindEngine/artifacts/packages
}
& $test -Test DesktopOnline -WindEngineVersion $version -Rounds 2
```

## 本轮对照记录

PS4 使用 SDK 11.0.1-preview.3 和 WindEngine 0.1.0-dev.99.ps4.6。[系统版本和包哈希](evidence/online/player/system.json)来自没有激活独立 CLI 的终端。普通版通过 `dotnet publish` 生成 [PKG](evidence/online/player/package.json)，运行器校验后解出程序和资源，模拟器运行的是解包后的游戏，未测试系统安装 PKG。本轮只复用[同一份 RGBA8 图集](evidence/online/player/packed-assets.json)。BC3、BC7 仅检查[资源清单与非法配置](evidence/online/formats.log)，没有重新编码。

| 测试 | 模拟器已跑 | 证据 |
| --- | --- | --- |
| 普通版 | 720p 运行 180 帧。1080p 加 HID、触摸板、SaveData 以及 720p 加 IME 两次启动也分别运行 180 帧，三次均退出 0 | [常规](evidence/online/player/result.json)、[1080p](evidence/online/player/hid/result.json)、[IME](evidence/online/player/ime/result.json)、[ELF / SELF / Jaguar 审计](evidence/online/player/audit.log) |
| 独立 `eboot.bin` | 系统版发布脚本指定 `OpenOrbisFormat=Eboot`，5 个资源文件与 PKG 逐个比对一致。720p 加 IME 运行 180 帧退出 0 | [日志](evidence/online/eboot/guest.log)、[退出状态](evidence/online/eboot/result.json)、[审计](evidence/online/eboot/audit.log) |
| 参数和随机源 | 4 种无效参数各退出 2。缺少安全随机源时直接联机退出 4，未发送连接请求 | [参数](evidence/online/player/arguments.json)、[错误提示](evidence/online/player/no-entropy/guest.log)、[退出状态](evidence/online/player/no-entropy/result.json) |
| 普通版开房 | PS4 主机与 Windows 对手两次 WebSocket 升级，250 个确认帧中左 18、右 9、跳跃 18 帧，双方均退出 0 | [汇总](evidence/online/host/online.json)、[对手日志](evidence/online/host/opponent.log)、[输入与退出状态](evidence/online/host/result.json) |
| 1080p 加入房间 | 4 局各 2,660 帧，每局终态 `239D3D68`，总比分 4–0。第 5 局对手在第 50 帧断开，游戏收到 `PeerLeft` 并返回大厅。426 组状态哈希全部一致，双方均退出 0 | [汇总](evidence/online/guest/online.json)、[PS4](evidence/online/guest/guest.log)、[Windows](evidence/online/guest/opponent.log)、[退出状态](evidence/online/guest/result.json) |
| 无图形回放 | 2,660 个逻辑帧全部与基准一致，最终状态 `239D3D68`，退出 0 | [日志](evidence/online/simulation/guest.log)、[退出状态](evidence/online/simulation/result.json) |
| 1080p 离线回放 | 第一位玩家胜，得分 1,331，最终状态 `239D3D68`。三种 GPU 特效均执行，回退 0 次。音频混音有非零采样，返回标题，退出 0 | [日志](evidence/online/game/guest.log)、[两帧读回](evidence/online/game/frames.json)、[图集](evidence/online/game/atlas-check.json)、[SDK 绑定](evidence/online/game/bindings.json)、[审计](evidence/online/game/audit.log) |

联机的四局结算后，托管堆强制回收读数从 43,264,776 到 43,268,080 字节，相差 3,304 字节。[模拟器进程内存](evidence/online/guest/emulator.csv)采样至 432 秒，共 86 个样本，最高专用字节数 1,473,400,832。这里只记录本轮变化，不能据此排除长期泄漏。

这些游戏启动测试没有操作实体键鼠、触摸板或软键盘，也没有验证存档跨进程持久化。shadPS4 将部分键鼠接口标为[占位](evidence/online/player/hid/hid.log)。联网仅测试本机回环。

另做了独立的 Windows 对照，使用[早期引擎包](evidence/online/desktop/versions.json)，未启动模拟器。连续两局各 2,660 帧，均以 `239D3D68` 结束。第三局 50 帧后对手断开，游戏回到大厅。共 214 个检查点，见[汇总](evidence/online/desktop/online.json)、[逐秒哈希](evidence/online/desktop/opponent.log)、[普通联机及手柄房间预设](evidence/online/desktop/normal-online.log)和[逐帧物理对照](evidence/online/desktop/normal-replay.log)。[Windows 网络测试](evidence/online/desktop/network-checks.log)另覆盖协议冲突、提前输入、慢加载、结果争议、断连和超时。

## 先前的 BC7 验收

11.0.1-preview.2 从同一份 BC7 缓存发布了普通版和两项回放。[包内文件](evidence/pkg/player/package.json)含三个资源包和两个目录文件，五个文件的 [SHA-256](evidence/pkg/player/packed-assets.json) 均与原输出一致。[标题与版本](evidence/pkg/player/metadata.log)来自解包后的 `param.sfo`。两项回放也使用默认 PKG。独立 `eboot.bin` 已完成[正常启动](evidence/pkg/eboot/result.json)和[参数反例](evidence/pkg/eboot/invalid/result.json)。

| 测试 | 模拟器已跑 | 证据 |
| --- | --- | --- |
| 普通版 | 1280 × 720，180 帧后退出 0，非法参数退出 2 | [日志](evidence/pkg/player/guest.log)、[参数反例](evidence/pkg/player/invalid/result.json)、[ELF / SELF / Jaguar 检查](evidence/pkg/player/audit.log) |
| 无图形回放 | 2,660 个逻辑帧全部与基准一致，最终状态 `239D3D68`，退出 0 | [Windows 对照](evidence/desktop.log)、[客体结果](evidence/pkg/simulation/guest.log)、[审计](evidence/pkg/simulation/audit.log) |
| GNM 完整回放 | 第一位玩家胜，得分 1,331，最终状态 `239D3D68`，三个特效计数均为正，回退 0 次，返回标题，退出 0 | [日志](evidence/pkg/game/guest.log)、[两帧读回](evidence/pkg/game/frames.json)、[图集](evidence/pkg/game/atlas-check.json)、[绑定](evidence/pkg/game/bindings.json)、[审计](evidence/pkg/game/audit.log) |

以上测试均为 **PS4 真机未验证**。音频在非静音混音完成后清零再提交。模拟器将部分 Pad 和 UserService 初始化、终止接口标记为占位。退出时模拟器打印应用状态后触发断点，`result.json` 分开记录客体退出码和宿主状态。
