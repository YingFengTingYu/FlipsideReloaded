using WindEngine.Graphics.Rendering;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Flipside.Client;
using WindEngine;
using WindEngine.Platforms.Switch;

internal static class Program
{
    [UnmanagedCallersOnly(EntryPoint = "wind_switch_main", CallConvs = [typeof(CallConvCdecl)])]
    private static int Main()
    {
        try
        {
            var options = new SwitchHostOptions("sdmc:/switch/Flipside")
            {
                LogicalWidth = FlipsideApp.Width,
                LogicalHeight = FlipsideApp.Height,
                GraphicsBackend = GraphicsBackend.OpenGL,
                SaveMode = SwitchSaveMode.DevelopmentSd
            };
            using var host = new SwitchHost(services => new FlipsideApp(services), options);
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
