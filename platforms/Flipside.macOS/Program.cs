using WindEngine.App;
using WindEngine.Generated;
using AppKit;
using Flipside.Client;
using Foundation;
using WindEngine;
using WindEngine.Platforms.macOS;

namespace Flipside.macOS;

internal static class Program
{
    private static void Main(string[] args)
    {
        NSApplication.Init();
        NSApplication.SharedApplication.Delegate = new GameDelegate();
        NSApplication.Main(args);
    }
}

[Register("GameDelegate")]
public sealed class GameDelegate : MacOSAppDelegate
{
    protected override MacOSHostOptions HostOptions => new()
    {
        Title = AppInfo.Title,
        Width = FlipsideApp.Width,
        Height = FlipsideApp.Height
    };

    protected override Application CreateApp(AppHostServices services) => new FlipsideApp(services, AppInfo.DisplayVersion);
}
