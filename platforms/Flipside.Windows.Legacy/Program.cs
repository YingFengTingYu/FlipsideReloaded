using System;
using System.IO;
using Flipside.Client;
using WindEngine.Generated;
using WindEngine.App.Storage;
using WindEngine.Graphics.Rendering;
using WindEngine.Platforms.Windows.Legacy;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        int frames = 0;
        GraphicsBackend backend = GraphicsBackend.Auto;
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.Id);
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case string option when option.StartsWith("--backend=", StringComparison.OrdinalIgnoreCase):
                    // .NET 3.5 has no Enum.TryParse.
                    switch (option.Substring("--backend=".Length).ToLowerInvariant())
                    {
                        case "auto": backend = GraphicsBackend.Auto; break;
                        case "direct3d10": backend = GraphicsBackend.Direct3D10; break;
                        case "direct3d9": backend = GraphicsBackend.Direct3D9; break;
                        case "opengl": backend = GraphicsBackend.OpenGL; break;
                        case "direct3d8" when IntPtr.Size == 4: backend = GraphicsBackend.Direct3D8; break;
                        default: return 2;
                    }
                    break;
                case "--frames" when i + 1 < args.Length && int.TryParse(args[++i], out frames) && frames > 0:
                    break;
                case "--data-root" when i + 1 < args.Length && args[i + 1].Trim().Length > 0:
                    root = Path.GetFullPath(args[++i]);
                    break;
                default:
                    return 2;
            }
        }

        using var host = new WindowsLegacyHost(AppInfo.Title, FlipsideApp.Width, FlipsideApp.Height, backend);
        host.SetPreferredWindowSize(FlipsideApp.Width * 2, FlipsideApp.Height * 2);
        host.Run(services => new FlipsideApp(services, AppInfo.DisplayVersion) { FrameLimit = frames }, GameStorage.InDirectory(root));
        return 0;
    }
}
