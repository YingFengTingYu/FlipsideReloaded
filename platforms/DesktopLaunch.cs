using WindEngine.Graphics.Rendering;
using WindEngine;

namespace Flipside.Platforms;

internal sealed record DesktopLaunch(int Frames, string? DataRoot, GraphicsBackend? Backend)
{
    public static DesktopLaunch? Parse(string[] args, params GraphicsBackend[] backends)
    {
        int frames = 0;
        string? dataRoot = null;
        GraphicsBackend? backend = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case string option when option.StartsWith("--backend=", StringComparison.OrdinalIgnoreCase)
                    && Enum.TryParse<GraphicsBackend>(option["--backend=".Length..], true, out var requested)
                    && backends.Contains(requested):
                    backend = requested;
                    break;
                case "--frames" when i + 1 < args.Length && int.TryParse(args[++i], out frames) && frames > 0:
                    break;
                case "--data-root" when i + 1 < args.Length && !string.IsNullOrWhiteSpace(args[i + 1]):
                    dataRoot = Path.GetFullPath(args[++i]);
                    break;
                default:
                    Console.Error.WriteLine($"Flipside [--backend={string.Join('|', backends)}] [--frames N] [--data-root directory]");
                    return null;
            }
        }

        return new DesktopLaunch(frames, dataRoot, backend);
    }
}
