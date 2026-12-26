using Flipside.Client;
using WindEngine.Generated;
using WindEngine.Platforms.iOS.Legacy;

using LegacyIOSHost host = new(services => new FlipsideApp(services, AppInfo.DisplayVersion),
    new LegacyIOSHostOptions
    {
        LogicalWidth = FlipsideApp.Width,
        LogicalHeight = FlipsideApp.Height
    });
return host.Run();
