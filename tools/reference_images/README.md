# 重新采集对照图

在 Windows 上使用 Python 3、.NET 10、Java 21、JPEXS FFDec 和 Adobe Flash Player 32 独立调试播放器。准备待对照的本地 SWF。脚本使用 `tools/reference` 的采样工具验证 SWF 和播放器的 SHA-256，读取 `tests/Flipside.Checks/Fixtures` 的双人输入录制。

在仓库根目录运行以下命令，参数使用本机路径。

```powershell
python tools/reference_images/gallery.py `
  --swf 'C:/path/双人旋转赛车.swf' `
  --projector 'C:/path/flashplayer_32_sa_debug.exe' `
  --ffdec 'C:/path/ffdec' `
  --java 'C:/path/jdk-21/bin/java.exe'
```

打开 `outputs/reference/index.html`。默认采集赛道 1、10 和 12。可以在命令末尾指定这些赛道号中的一个或多个，或用 `--output` 将图片和网页写入另一目录。点击网页中的图片可打开原尺寸 PNG。

Adobe 端在临时显示树摘除片头后，每次 `EXIT_FRAME` 执行一个原版游戏 tick，保留赛车场景的显示列表动画。从该场景直接取出 550 × 400 的 PNG。临时 SWF 使用种子为 37 的随机源。脚本通过独立命名的 Flash `SharedObject` 接收截图，清理本次写入的数据。原始 SWF、播放器和全局 Flash 配置保持原样。

C# 端对同一关卡和逐 tick 的双人输入关闭平滑渲染，使用 WindowsHost、D3D11 离屏目标和游戏的实际 `RaceRenderer`。两端按 tick 核对输入掩码，并校验整段输入和关卡 XML 的 SHA-256。页面显示每辆车的物理坐标和角度差。两张 PNG 共用同一逻辑尺寸和分屏位置，各自保留引擎计算的摄像机位置。
