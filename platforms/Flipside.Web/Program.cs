using Flipside.Client;
using WindEngine.Generated;
using WindEngine.Platforms.Web;

BrowserApplication.Run(AppInfo.Id, services => new FlipsideApp(services, AppInfo.DisplayVersion),
    new BrowserHostOptions
    {
        LogicalWidth = FlipsideApp.Width,
        LogicalHeight = FlipsideApp.Height
    });
