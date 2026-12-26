using WindEngine.App;
using WindEngine.Generated;
using Flipside.Client;
using Foundation;
using UIKit;
using WindEngine;
using WindEngine.Platforms.iOS;

namespace Flipside.iOS;

internal static class Program
{
    private static void Main(string[] args) => UIApplication.Main(args, null, typeof(GameDelegate));
}

[Register("GameDelegate")]
public sealed class GameDelegate : IOSAppDelegate
{
    protected override IOSHostOptions HostOptions => new() { Width = FlipsideApp.Width, Height = FlipsideApp.Height };

    protected override Application CreateApp(AppHostServices services) => new FlipsideApp(services, AppInfo.DisplayVersion);
}
