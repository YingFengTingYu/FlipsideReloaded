using WindEngine.App;
using WindEngine.Graphics.Rendering;
using Flipside.Client;
using Flipside.Platforms;
using WindEngine;
using WindEngine.Platforms.SDL;

var launch = DesktopLaunch.Parse(args, GraphicsBackend.Vulkan, GraphicsBackend.OpenGL);
if (launch is null) return 2;

var defaults = SdlWindowOptions.ForGame("Flipside", "Flipside");
var options = defaults with
{
    Width = FlipsideApp.Width,
    Height = FlipsideApp.Height,
    Backend = launch.Backend ?? defaults.Backend,
    FramePacing = new FramePacingOptions(MaxFramesPerSecond: 0, InactiveFramesPerSecond: 30, VerticalSync: true),
    StorageDirectory = launch.DataRoot ?? defaults.StorageDirectory
};
using var host = new SdlHost(options);
host.SetPreferredWindowSize(FlipsideApp.Width * 2, FlipsideApp.Height * 2);
host.Run(services => new FlipsideApp(services) { FrameLimit = launch.Frames });
return 0;
