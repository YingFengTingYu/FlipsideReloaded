# 源码构建与测试

## Windows 客户端

安装 .NET 10 SDK 或兼容的较新 SDK，并将 WindEngine 签出到相邻目录。默认从 `../WindEngine/artifacts/packages` 还原最新的 `*-dev.*` 包。可用 `-p:WindEngineVersion=<版本>` 固定版本，也可通过 CI 的引擎引导脚本准备包源。 [CI 引擎依赖](scripts/ci/windengine.md)

在仓库根目录运行。

```powershell
./run.ps1
./run.ps1 --backend=Vulkan
```

Windows NativeAOT 打包需要 Visual Studio C++ 工具链和 PowerShell 7.2 或更新版本。下面的命令生成 `outputs/Windows-x64`。其他平台的发布入口见 [`scripts/publish.ps1`](scripts/publish.ps1)。

```powershell
./scripts/package-windows.ps1 -Component Client -ClientProject platforms/Flipside.Windows/Flipside.Windows.csproj -OutputDirectory outputs
```

## Linux 客户端

在 X11 或 Wayland 桌面上运行 `dotnet run --project platforms/Flipside.Linux`。窗口系统由当前会话决定。可以用 `--backend=OpenGLES`、`--backend=OpenGL` 或 `--backend=Vulkan` 指定图形后端。

## 启动联机中继

中继可以独立运行。在一台双方都能访问的电脑上安装 .NET 10 SDK，然后在项目源码目录用 PowerShell 运行以下命令。打包后的中继也可以通过 `Relay-Windows-x64/Start-Relay.cmd` 启动。

```powershell
./run-relay.ps1 --urls http://0.0.0.0:5088
```

同一 Wi-Fi 下，玩家填写 `ws://192.168.1.20:5088/race` 这样的地址，把示例 IP 换成中继电脑的局域网 IP。在中继电脑上玩可以填 `ws://127.0.0.1:5088/race`。跨网络游玩时，双方都需要能访问该中继。

如需生成可直接双击的 Windows 中继，运行以下命令。输出目录为 `outputs/Relay-Windows-x64`。

```powershell
./scripts/package-windows.ps1 -Component Relay -OutputDirectory outputs
```

## 资源构建

游戏资源位于 `assets/`。`sprites.json` 中每个精灵帧包含相对路径及 `x`、`y` 偏移。修改资源目录或登记内容后，运行 `python tools/content/build_manifest.py` 更新清单和索引。可用 `-p:FlipsideContentRoot=<目录>` 指定其他资源目录，清单生成器也接受该目录作为参数。 [着色器构建](assets/effects/README.md)

## 发布

在 Windows x64 上，Linux 端使用相邻包源里的 `WindEngine.Publish.<Linux RID>`。Switch 端使用 .NET 11 libnx 工作负载，默认输出带 RomFS 的 `Flipside.Switch.nro`。安装 [预编译 workload](https://github.com/YingFengTingYu/NativeAOT_libnx/releases/tag/v11.0.1-preview.3) 后，在 PowerShell 里执行 `. D:/libnx/dotnet/activate.ps1` 激活独立 CLI。

```powershell
./scripts/publish.ps1 Linux -RuntimeIdentifier linux-musl-riscv64
./scripts/publish.ps1 Switch
```

Linux 支持 `linux-x64`、`linux-arm64`、`linux-riscv64`、`linux-loongarch64` 以及对应的 `linux-musl-*`。RISC-V64 和 LoongArch64 还需要在包源准备对应的 .NET 目标包。 [WindEngine 发布 SDK](../WindEngine/tools/WindEngine.Publish/README.md)

推送 `v` 开头的标签会在全部目标打包成功后发布 GitHub Release，并附上 `SHA256SUMS`。带连字符的标签发布为预览版。普通提交、拉取请求和手动运行的下载包随构建上传。 [构建工作流](.github/workflows/nativeaot.yml)

Android 在 `main` 和 `v*` 标签的构建中使用 `android-signing` 环境。签名作业读取 `ANDROID_SIGNING_KEYSTORE_BASE64` 和 `ANDROID_SIGNING_PASSWORD` 两个 Secret，以及 `ANDROID_SIGNING_CERT_SHA256` 变量。密钥库格式为 PKCS#12，别名为 `flipside`。密码同时用于密钥库和密钥，证书摘要为 64 个十六进制字符。后续版本使用同一签名证书才能覆盖安装。

## 测试

```powershell
dotnet run -c Release --project tests/Flipside.Checks -- replay
dotnet run -c Release --project tests/Flipside.Checks -- course-replays
dotnet run -c Release --project tests/Flipside.Checks -- tracks
dotnet run -c Release --project tests/Flipside.Checks -- numerics
dotnet run -c Release --project tests/Flipside.Checks -- atlas
dotnet run -c Release --project tests/Flipside.Checks -- player
dotnet run -c Release --project tests/Flipside.Checks -- layout
dotnet run -c Release --project tests/Flipside.Checks -- scores
dotnet run -c Release --project tests/Flipside.Checks -- languages
dotnet run -c Release --project tests/Flipside.Checks -- motion
dotnet run -c Release --project tests/Flipside.Gpu.Checks
```

- 车辆轨迹、AI 和机关的同输入测试。 [原版对照](tools/reference/README.md)
- 同一比赛帧的画面对照。 [截图测试](tools/reference_images/README.md)
- 本机双端、延迟和断线测试。 [联机测试](tests/Flipside.Checks/ONLINE.md)
- Windows 真窗口截图和显存用量。 [实机检查](tests/Flipside.Residency.Checks/README.md)
