using Flipside.Client;
using WindEngine.Platforms.iOS.Legacy;

using LegacyIOSHost host = new(services => new FlipsideApp(services),
    new LegacyIOSHostOptions
    {
        LogicalWidth = FlipsideApp.Width,
        LogicalHeight = FlipsideApp.Height
    });
return host.Run();
