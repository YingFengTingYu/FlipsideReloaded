using WindEngine.App;
using WindEngine.Generated;
using Android.App;
using Android.Content.PM;
using Flipside.Client;
using WindEngine;
using WindEngine.Platforms.Android;

namespace Flipside.Android;

[Activity(MainLauncher = true, Exported = true,
    Theme = "@android:style/Theme.DeviceDefault.NoActionBar.Fullscreen",
    ScreenOrientation = ScreenOrientation.FullUser,
    ConfigurationChanges = ConfigChanges.KeyboardHidden | ConfigChanges.Keyboard | ConfigChanges.Navigation |
        ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize |
        ConfigChanges.ScreenLayout | ConfigChanges.Density)]
public sealed class MainActivity : EngineActivity
{
    protected override AndroidHostOptions HostOptions => new() { Width = FlipsideApp.Width, Height = FlipsideApp.Height };

    protected override WindEngine.App.Application CreateApp(AppHostServices services) => new FlipsideApp(services, AppInfo.DisplayVersion);
}
