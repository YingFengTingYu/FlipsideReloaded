using System;
using Flipside.Client;
using WindEngine.Generated;
using WindEngine.Platforms.Vita.Homebrew;

internal static class Program
{
    private static int Main()
    {
        try
        {
            var options = new VitaHostOptions
            {
                LogicalWidth = FlipsideApp.Width,
                LogicalHeight = FlipsideApp.Height
            };
            using var host = new VitaHost(services => new FlipsideApp(services, AppInfo.DisplayVersion)
            {
                RequireRaceGpuEffects = true
            }, options);
            host.Run();
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}
