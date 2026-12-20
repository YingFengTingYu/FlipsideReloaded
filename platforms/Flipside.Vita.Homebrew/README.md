# Flipside for PS Vita

在 Windows x64 上安装 [NativeAOT_vita 11.0.1-dev.3](https://github.com/YingFengTingYu/NativeAOT_vita/releases/tag/vita-v11.0.1-dev.3) 工作负载。在 Flipside 根目录执行以下命令，依赖从 NuGet.org 还原。

```powershell
dotnet publish platforms/Flipside.Vita.Homebrew -c Release
```

输出文件为 `platforms/Flipside.Vita.Homebrew/bin/Release/net11.0-vita/publish/Flipside.Vita.Homebrew.vpk`，应用 ID 为 `FLIP00001`。发布时 WindPack 从共享的 `RaceSpriteEffects.slang` 编译 GXP，比赛使用 GXM 渲染。
