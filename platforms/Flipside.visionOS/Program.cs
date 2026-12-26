using Flipside.Client;
using WindEngine.Generated;
using WindEngine.Platforms.visionOS;

using VisionOSHost host = new(services => new FlipsideApp(services, AppInfo.DisplayVersion),
    new VisionOSHostOptions { Width = FlipsideApp.Width, Height = FlipsideApp.Height });
return host.Run();
