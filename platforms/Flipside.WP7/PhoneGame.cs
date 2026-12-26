using Flipside.Client;
using WindEngine.App;
using WindEngine.Generated;
using WindEngine.Platforms.WP7;

namespace Flipside.Phone;

public sealed class PhoneGame : XnaApplicationGame
{
    protected override Application CreateApplication(AppHostServices services) => new FlipsideApp(services, AppInfo.DisplayVersion);
}
