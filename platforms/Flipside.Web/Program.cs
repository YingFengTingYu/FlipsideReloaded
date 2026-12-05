using Flipside.Client;
using WindEngine.Platforms.Web;

BrowserApplication.Run("org.windengine.flipside", services => new FlipsideApp(services),
    new BrowserHostOptions
    {
        LogicalWidth = FlipsideApp.Width,
        LogicalHeight = FlipsideApp.Height
    });
