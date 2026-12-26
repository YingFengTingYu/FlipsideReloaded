using Flipside.Client;
using Flipside.Platforms;
using WindEngine.App;
using WindEngine.Generated;
using WindEngine.Graphics.Rendering;
using WindEngine.Platforms.Linux;

var launch = DesktopLaunch.Parse(args, GraphicsBackend.Vulkan, GraphicsBackend.OpenGL, GraphicsBackend.OpenGLES);
if (launch is null) return 2;

bool wayland = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))
    || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_SOCKET"));
var host = new LinuxHost(new()
{
    WindowSystem = wayland ? LinuxWindowSystem.Wayland : LinuxWindowSystem.X11,
    Title = AppInfo.Title,
    ApplicationId = AppInfo.Id,
    Width = FlipsideApp.Width,
    Height = FlipsideApp.Height,
    Backend = launch.Backend ?? GraphicsBackend.Auto,
    FramePacing = new FramePacingOptions(MaxFramesPerSecond: 0, InactiveFramesPerSecond: 30, VerticalSync: true),
    StorageDirectory = launch.DataRoot
});
host.Run(services =>
{
    host.SetPreferredWindowSize(FlipsideApp.Width * 2, FlipsideApp.Height * 2);
    return new FlipsideApp(services, AppInfo.DisplayVersion) { FrameLimit = launch.Frames };
});
return 0;
