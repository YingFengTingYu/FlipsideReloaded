# Adobe Flash 对照与定点回放

## 原版运行环境

原版采样使用 Adobe Flash Player Projector Debugger 32.0.0.465，运行时报告 `WIN 32,0,0,465`。Windows Authenticode 验证结果为 `Valid`，签名者为 Adobe Inc.，时间戳由 DigiCert 签发。[Adobe 历史 CDN](https://fpdownload.macromedia.com/pub/flashplayer/updaters/32/flashplayer_32_sa_debug.exe)

| 文件 | SHA-256 |
| --- | --- |
| 用户提供的 `双人旋转赛车.swf` | `c5f35051a56e8889ca3688216d360de2ce2e8e84c01ee49331b5034511e4e785` |
| Windows Adobe Projector Debugger | `9d51df0c26e9ec4717a3da2e184cde831ca139d49e4a7c2f9e26028f8c4dfa52` |

两端使用相同的关卡文件和逐帧输入，默认将随机种子固定为 37。比较程序核对关卡、输入的 SHA-256 和种子，再按帧比较。使用 `--unseeded` 可以在同一 Adobe 播放器中采集原始 SWF。

采样器使用本地文件，在临时目录运行测量并收集比赛数据。它结束后清理本次使用的临时数据。

## 已测结果

- 15 关各双人输入运行 480 帧，每 5 帧采样，共 1,455 个配对观测。倒数阶段至第 120 帧，车轴最大位置差为约 `5.1e-13 px`。整个 480 帧中，2、4、5、6、7、8、9、11、14 关被测车轴位置差始终小于 1 px。
- 第 1 关翻车落地，原版和定点端均在第 170 帧样本观察到二号车落地，并在第 200 和 230 帧样本观察到一号车落地。逐子步测量中，两端二号车的车轴差在第 284 帧第 5 子步首次超过 1 px，达到 1.146525 px。整帧采样首次报出超过 1 px 的时点为第 285 帧。
- 第 12 关带回位弹簧的门板移动 112.85 px，转过 71.94°。原版和定点端最大位置差为 `3.98e-8 px`。第 10 关按钮受碰撞后，最大位置差为 13.10 px。
- 第 8 关活动桥的两半转过约 60°。两端桥面位置最大差小于 `7e-13 px`。第 10 和 13 关绳桥中段的位置最大差分别为 31.24 和 25.81 px。
- 单人模式另外采样第 1、5、14 关各 600 帧。第 1 关三辆 AI 车分别在第 175、180、185 帧样本由右转指令切到左转，两端一致。后续发生不同的过弯时序，第 600 帧样本原版 AI 位于门 8、8、9，定点端三辆 AI 均位于门 4。第 14 关第 600 帧样本三辆 AI 均处于相同圈数和门序。
- 第 6 关最早测到的差异出现在第 169 帧第 4 子步的加速块接触。用同一关卡、种子和输入复测后，前 480 帧的最大车轴位置差由 3,069.697690 px 降至 0.00001249 px。 [第 6 关逐子步数据](track06-impact.json)
- 接地状态修正后，用同一份输入复测第 2、8、11、15 关。前 480 帧的最大车轴位置差分别从 855.08、1,913.84、570.02、2,740.31 px 降到 0.00325、0.00000436、0.03113、410.35 px。

将当前定点版的 15 份完整外部输入送进 Adobe。原版验证了每帧实际键态与录像输入，并推进了 147,799 帧。该批原版观测有 0 场双方完赛、0 名选手冲线。[逐关圈号与门序](full-input-results.md)

独立的定点回放检查对第 2 至 15 关各录制一场三圈双人比赛。14 关均从第 0 帧走到两位选手完赛，共验证 145,139 帧。赛道 2、4、6、8、9、10、11、12、13、15 的最终录像在保留旧输入的基础上追加了实际驾驶指令。检查读取外部输入录像，逐帧散列车轴和车轮的定点位置、角度、速度，以及圈数、排名和门序，最后核对完赛帧、赢家、分数和状态校验值。第 1 关的既有 2,660 帧回放仍使用 `replay` 命令。

## 单人第 11、12 关的掉头与恢复

用仓库的第 11、12 关录像驱动一号车，另外三辆车由两端各自的 AI 控制。两端的关卡摘要和输入摘要一致。以下帧号以 25 Hz 计，小数点后的数字是帧内子步编号。

| 关卡与时点 | 观测 |
| --- | --- |
| 第 11 关 465.5 | 四号车在通道内仍执行 `l`。定点端先释放左轮接触，Adobe 到 466.1 才释放。后续定点端二号车在第 1400 和 1440 帧之间从等待第 4 道检查点退回等待第 3 道。 |
| 第 12 关 407.3 | 四号车在弯道前仍执行 `r`。左轮接触下界为 `y = 21.484375`。子步开始时 Adobe 的轮心为 `21.483896725`，定点端为 `21.485162124`，两者相差约 0.04 像素，分居接触边界两侧。Adobe 释放该接触，定点端继续施加约 0.73239 的法线冲量。该子步后车轴的速度向量相差约 0.58147 个物理单位每秒。 |

按每 85 帧的长回放样本，第 11 关原版四号车约 102 秒没有推进到新的检查点。第 12 关原版三号车在第 5170 帧完赛，定点端三辆 AI 到第 5650 帧仍在赛道上。用未经改写的 SWF 复跑第 12 关，前 1250 帧的共同采样点与固定种子的原版采样完全一致。采样窗口内先出现接触和车身状态差异，两端随后才读到不同的方向指令。

使用下方复验命令，将定点端设为 `5650 85 solo 11 12`，Adobe 端使用 `--solo --frames 5650 --stride 85 11 12`，可对照长回放的门序与方向。未经改写的 SWF 对照使用 `--solo --unseeded --frames 1250 --stride 40 12`。

## 在 Windows 复验

在仓库根目录运行。需要 Python 3、.NET 10、Java 21、FFDec、上表中的 Adobe 播放器及本地原版 SWF。将 PowerShell 变量 `$sourceSwf`、`$adobeDebugger`、`$ffdecDir`、`$javaExe` 设为对应的本地路径。

```powershell
$checkProject = 'tests/Flipside.Checks/Flipside.Checks.csproj'
$fixtureDir = 'tests/Flipside.Checks/Fixtures'
$referenceOutput = Join-Path $env:TEMP 'Flipside.ReferenceChecks'

dotnet run --project $checkProject -c Release -- toi
dotnet run --project $checkProject -c Release -- course-replays
dotnet run --project $checkProject -c Release -- flash-samples "$referenceOutput/fixed" $fixtureDir 480 5 dual
python tools/reference/run_flash_reference.py --swf $sourceSwf --projector $adobeDebugger --ffdec $ffdecDir --java $javaExe --inputs $fixtureDir --fixed-samples "$referenceOutput/fixed" --output "$referenceOutput/adobe"
python tools/reference/compare_trajectories.py "$referenceOutput/fixed" "$referenceOutput/adobe" --output "$referenceOutput/comparison.json"
```

将两端的长度改为 600，选择 `solo` 或 `--solo`，并在末尾指定 `1 5 14` 可复验单人 AI 观测。两套采样命令都支持 `--diagnose 168 172 6`，可复查第 6 关的逐子步数据。第 1 关落地、碎块和赛道接缝的数据分别用 `--diagnose 167 181 1`、`--diagnose 240 245 1` 和 `--diagnose 268 289 1` 复查，帧数须覆盖对应区间。

可用 `--frames 28000 --stride 175 --timeout 170` 对全部输入采集稀疏观测和终局状态。探针检查比赛实例、关卡、分屏模式与推进帧数，外层脚本逐行检查样本对应的录像输入。

通过 `course-replays --record <目录> [赛道...]` 可以生成新的定点回放。加 `--prefix <既有录像目录>` 可在回放既有输入后继续驾驶。当前检查使用仓库中已经完整跑通的输入文件。记录的输入和定点散列可在没有 Adobe 播放器的 CI 上复验。

也可以用同一份输入并排对照游戏画面。 [截图对照测试](../reference_images/README.md)
