using WindEngine.App;
using WindEngine.Generated;
using WindEngine.Graphics.Rendering;
using Flipside.Client;
using Flipside.Platforms;
using WindEngine;
using WindEngine.Platforms.Windows;

var launch = DesktopLaunch.Parse(args, GraphicsBackend.Auto, GraphicsBackend.Direct3D11,
    GraphicsBackend.Direct3D12, GraphicsBackend.Vulkan, GraphicsBackend.OpenGL);
if (launch is null) return 2;

var options = new WindowOptions(
    AppInfo.Title,
    launch.DataRoot ?? WindowsHost.GetGameDataRoot(AppInfo.Id))
{
    Width = FlipsideApp.Width,
    Height = FlipsideApp.Height,
    Backend = launch.Backend ?? GraphicsBackend.Auto,
    FramePacing = new FramePacingOptions(MaxFramesPerSecond: 0, InactiveFramesPerSecond: 30, VerticalSync: true)
};
using var host = new WindowsHost(options);
host.SetPreferredWindowSize(FlipsideApp.Width * 2, FlipsideApp.Height * 2);
host.Run(services => new FlipsideApp(services, AppInfo.DisplayVersion) { FrameLimit = launch.Frames });
return 0;
