using Flipside.Client;
using WindEngine.Platforms.visionOS;

using VisionOSHost host = new(services => new FlipsideApp(services),
    new VisionOSHostOptions { Width = FlipsideApp.Width, Height = FlipsideApp.Height });
return host.Run();
