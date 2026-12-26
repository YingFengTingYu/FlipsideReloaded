# Windows 实机检查

## 宽屏赛车

在带有 Windows 桌面会话的机器上，从仓库根目录运行以下命令，并保持游戏窗口处于活动状态。默认客户区高度为 576 像素，窗口分别使用 1024×576 与 1344×576。较小的显示器可以在最后追加 504 等能被 9 整除的高度。

```powershell
dotnet run --project tests/Flipside.Residency.Checks -c Release -- --widescreen Direct3D11 outputs/widescreen/D3D11
dotnet run --project tests/Flipside.Residency.Checks -c Release -- --widescreen Vulkan outputs/widescreen/Vulkan
```

测试在真实 `WindowsHost` 窗口中通过主菜单分别进入第一条赛道的单人和本地双人比赛。每个后端保存两种尺寸的标题与模式菜单、16:9 单人选关、21:9 双人选关，以及两种尺寸的单人和双人比赛。截图由 Windows 窗口合成器提供，范围为游戏客户区。测试验证所选驱动、实际窗口尺寸、统一渲染比例、两侧新增画面的纹理，以及双人分割线是否贯穿窗口。

切换窗口宽度时先暂停以固定物理帧。比较两次截图中可以通过同一水平偏移对齐的前景像素，允许镜头在赛道边缘改变横向位置。缩放验证失败时会另存切换前后的暂停画面。

## D3D11 图集驻留

检查在真实的 WindowsHost 中运行 FlipsideApp，依次经过冷启动、两段片头、标题、模式与选关、第一条赛道的双人比赛、快速暂停与恢复、返回标题。探针读取真实 Wind 资源表和当前 D3D11 设备适配器，输入由测试脚本驱动。

### 复现

在 Flipside 仓库根目录用 PowerShell 运行。

```powershell
dotnet build tests/Flipside.Residency.Checks/Flipside.Residency.Checks.csproj -c Release
$probe = 'tests/Flipside.Residency.Checks/bin/Release/net10.0-windows/Flipside.Residency.Checks.dll'
& ./tests/Flipside.Residency.Checks/Measure.ps1 -Probe $probe `
    -OutputDirectory (Join-Path $env:TEMP 'FlipsideResidencyAfter') -VerifyReleased
```

`stages.log` 每阶段记录一个 JSON 对象，内容包括 Wind 当前页和租约、图集估算、软件像素缓存字节与 DXGI 当前用量。Windows 提供 GPU Process Memory 计数器时，`wddm.jsonl` 另存本进程的 dedicated/shared 用量，按 UTC 时间与阶段对应。进程退出时的样本属于释放步骤，阶段对照取退出前的样本。快速暂停和恢复会检查 Wind 的页面加载序号，以识别页面重载。标题和比赛切换会检查确有旧页和精灵退出驻留集合。

以下命令用同一个探针复测改动前的 `c7f12f8`，让基准代码也从 NuGet.org 还原最新的 WindEngine 包。

```powershell
$repo = (Get-Location).Path
$before = Join-Path $env:TEMP ('FlipsideResidencyBefore-' + [Guid]::NewGuid().ToString('N'))
$archive = Join-Path $before 'baseline.zip'
$source = Join-Path $before 'src'
New-Item -ItemType Directory -Path $before | Out-Null
git archive --format=zip --output=$archive c7f12f8
Expand-Archive -LiteralPath $archive -DestinationPath $source
$test = Join-Path $source 'tests/Flipside.Residency.Checks'
New-Item -ItemType Directory -Path $test | Out-Null
Copy-Item 'tests/Flipside.Residency.Checks/*.cs' -Destination $test
Copy-Item 'tests/Flipside.Residency.Checks/*.csproj' -Destination $test
Copy-Item (Join-Path $repo 'NuGet.Config') -Destination $source -Force
dotnet build (Join-Path $test 'Flipside.Residency.Checks.csproj') -c Release '-p:WindEngineVersion=*-*' '-p:WindEngineBuildVersion=*-*'
$baselineProbe = Join-Path $test 'bin/Release/net10.0-windows/Flipside.Residency.Checks.dll'
& ./tests/Flipside.Residency.Checks/Measure.ps1 -Probe $baselineProbe -OutputDirectory $before
```

探针通过 `Diagnostics.CaptureSnapshot()` 区分已加载页 `AtlasPages` 和有设备副本的 `ResidentAtlasPages`。按物理页汇总 `ResidentTextureBytes` 得到 `ResidentAtlasBytes`，同一图集的子图不重复计数。`ResidentAtlasBytesDelta` 是本次与前次快照的差值，首次为 null。另记录预载租约数 `PreloadLeases` 和压力等级 `MemoryPressure`。Wind 提供的是设备分配估算，进程占用另看 DXGI 和 WDDM。

### 历史 Release 实测

下表的图集像素估算沿用旧探针的每像素 4 字节算法。新探针已改用上述驻留字节，压缩或尚未上传的页面不能与旧值直接比较。

Intel Arc 140V，驱动 32.0.101.8132，D3D11 功能级别 11.0，550×400。改动后采样采用同一版本，仅替换租约管理和帧边界调用。数字为阶段抽样。

| 阶段 | Wind 图集页 | Wind 精灵租约 | 图集像素估算（MiB） | DXGI Local（MiB） |
| --- | ---: | ---: | ---: | ---: |
| 冷启动，应用构造后 | 0 → 0 | 0 → 0 | 0 → 0 | 8.6 → 8.6 |
| 首帧绘制前 | 3 → 3 | 3 → 3 | 48 → 48 | 82.3 → 82.3 |
| MTV 片头 | 7 → 6 | 47 → 46 | 112 → 96 | 155.7 → 139.7 |
| Nitrome 片头 | 12 → 8 | 157 → 87 | 192 → 128 | 235.8 → 171.8 |
| 标题 | 12 → 4 | 314 → 110 | 192 → 64 | 260.0 → 132.0 |
| 选关 | 12 → 7 | 354 → 161 | 192 → 112 | 260.0 → 180.0 |
| 双人比赛 | 12 → 6 | 388 → 92 | 192 → 96 | 281.6 → 185.6 |
| 恢复比赛 | 12 → 7 | 392 → 111 | 192 → 112 | 281.6 → 201.6 |
| 返回标题 | 12 → 6 | 392 → 121 | 192 → 96 | 281.6 → 185.6 |

改动后从恢复比赛到返回标题，实际释放 51 个旧精灵租约和一页，同时按需加载标题资源。快速暂停和恢复期间，已驻留图集页的加载序号保持一致。

- **CPU 缓存** 软件路径统计独立精灵副本和图集页缓存的像素字节。借用引擎已有像素视图不另计。D3D11 的 GPU 特效路径未分配上述软件缓存。测试没有统计 CPU 进程工作集。
- **Wind 图集估算** 每张驻留页按宽 × 高 × 4 字节计算。这里每页为 2048×2048，即 16 MiB。精灵租约是游戏持有的子图租约，Wind 页租约来自子图依赖。
- **设备用量** DXGI Local 是这个进程在设备适配器对应本地区段的用量，包括后备缓冲与其他图形资源。上述阶段 DXGI NonLocal 均为 0。集显的 WDDM Dedicated 均为 0，退出前返回标题阶段的 Shared 抽样为 285.8 → 189.6 MiB。驱动计数随设备和采样时刻变化，验证只断言资源是否释放。 [Microsoft DXGI 进程显存用量说明](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_4/nf-dxgi1_4-idxgiadapter3-queryvideomemoryinfo)
