using Flipside.Client;
using WindEngine.Platforms.visionOS;

using VisionOSHost host = new(services => new FlipsideApp(services),
    new VisionOSHostOptions(FlipsideApp.Width, FlipsideApp.Height));
return host.Run();
