# Flipside PS4 验收

使用[社区 SDK](https://github.com/YingFengTingYu/NativeAOT_OpenOrbis/releases/tag/v11.0.1-preview.2) 和 shadPS4 v.0.21.0 Windows SDL。先按[PS4 构建步骤](../../DEVELOPMENT.md#ps4-客户端)准备本地引擎包并生成普通客户端。下列命令从 Flipside 根目录运行。每次测试使用独立的模拟器配置和日志目录。

```powershell
. "$Sdk/activate.ps1"
$version = '0.1.0-dev.99.ps4.5'
./tests/Flipside.PS4.Replay/test-player.ps1
./tests/Flipside.PS4.Replay/test.ps1 -WindEngineVersion $version
```

- `test-player.ps1` 默认读取 `artifacts/player/PS4`，可用 `-Player` 指定包含 `Flipside.PS4.pkg` 或 `eboot.bin` 和资源的目录，也可传入 `.pkg` 文件。运行器校验 PKG，解包到独立目录，然后在 shadPS4 启动其中的 `eboot.bin`。传入 `--frames 180` 后静音并检查实际绘制的帧数。再用同一镜像确认 `--frames 0` 被拒绝。日常启动不传参数，不限帧数。
- `test.ps1 -Test Simulation` 发布无图形对照。加载游戏目录和赛道，复用桌面端的 [ReplayChecks.cs](../Flipside.Checks/ReplayChecks.cs) 与双人输入，逐逻辑帧比对两根车轴和四个车轮。
- `test.ps1 -Test Game` 发布真实 GNM 客户端，启用现有的双人回放和两个画面检查点。测试检查绑定模块、GPU 特效计数、音频混音、比赛结果、返回标题和退出。默认两项都跑。另传 `-DisableEffects` 可以复现基础 2D 路径。
- 已有同一版的可信 PS4 资源时，在 `test.ps1` 命令后加 `-PackedAssets $assets`，`$assets` 指向先前 `obj/Flipside.Game/release/wind` 目录，见[构建说明](../../DEVELOPMENT.md#ps4-客户端)。验收会比对包与实际运行镜像、图标、目录文件及各资源包的散列。
- 两个脚本均支持 `-Out` 指定新目录。游戏测试将完整 RGBA8 图像写在 `game/run/user/temp/FLIP00001/`，`frames.json` 记录尺寸、颜色采样与哈希。特效累计次数和像素散列受渲染时序影响。判定依据是回放状态、非空且不同的两帧、多项特效实际执行、无意外回退和退出状态。

## 结果

本轮从同一份 BC7 缓存发布普通版和两项回放。[包内文件](evidence/pkg/player/package.json)含三个资源包和两个目录文件，五个文件的 [SHA-256](evidence/pkg/player/packed-assets.json) 均与原输出一致。[标题与版本](evidence/pkg/player/metadata.log)来自解包后的 `param.sfo`。两项回放也使用默认 PKG。独立 `eboot.bin` 已完成[正常启动](evidence/pkg/eboot/result.json)和[参数反例](evidence/pkg/eboot/invalid/result.json)。

| 测试 | 模拟器已跑 | 证据 |
| --- | --- | --- |
| 普通版 | 1280 × 720，180 帧后退出 0，非法参数退出 2 | [日志](evidence/pkg/player/guest.log)、[参数反例](evidence/pkg/player/invalid/result.json)、[ELF / SELF / Jaguar 检查](evidence/pkg/player/audit.log) |
| 无图形回放 | 2,660 个逻辑帧全部与基准一致，最终状态 `239D3D68`，退出 0 | [Windows 对照](evidence/desktop.log)、[客体结果](evidence/pkg/simulation/guest.log)、[审计](evidence/pkg/simulation/audit.log) |
| GNM 完整回放 | 第一位玩家胜，得分 1,331，最终状态 `239D3D68`，三个特效计数均为正，回退 0 次，返回标题，退出 0 | [日志](evidence/pkg/game/guest.log)、[两帧读回](evidence/pkg/game/frames.json)、[图集](evidence/pkg/game/atlas-check.json)、[绑定](evidence/pkg/game/bindings.json)、[审计](evidence/pkg/game/audit.log) |

以上测试均为 **PS4 真机未验证**。音频在非静音混音完成后清零再提交。模拟器将部分 Pad 和 UserService 初始化、终止接口标记为占位。退出时模拟器打印应用状态后触发断点，`result.json` 分开记录客体退出码和宿主状态。
