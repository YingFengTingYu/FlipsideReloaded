# Flipside for PS Vita

在 Windows x64 上安装 [NativeAOT_vita 11.0.1-dev.2](https://github.com/YingFengTingYu/NativeAOT_vita/releases/tag/vita-v11.0.1-dev.2) 工作负载。将 WindEngine 和 Flipside 放在同一父目录下，Flipside 的 NuGet 配置会使用相邻的 WindEngine 本地包源。

从 WindEngine 根目录执行以下 PowerShell 命令。

```powershell
$v = ([xml](Get-Content ./Directory.Build.props -Raw)).Project.PropertyGroup.Version
./build/pack-local.ps1 -Platforms Vita
Set-Location ../Flipside
dotnet publish platforms/Flipside.Vita.Homebrew -c Release "-p:WindEngineVersion=$v"
```

输出文件为 `platforms/Flipside.Vita.Homebrew/bin/Release/net11.0-vita/publish/Flipside.Vita.Homebrew.vpk`，应用 ID 为 `FLIP00001`。发布时 WindPack 从共享的 `RaceSpriteEffects.slang` 编译 GXP，比赛使用 GXM 渲染。
