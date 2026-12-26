internal static class SwitchOutput
{
    internal static (int Width, int Height) Resolve(string[] args, string storage)
    {
        // A launcher can override the SD card setting for one session.
        // Ignore unrelated arguments supplied by homebrew loaders.
        for (int i = args.Length - 1; i >= 0; i--)
        {
            if (args[i] == "--1080p") return (1920, 1080);
            if (args[i] == "--720p") return (1280, 720);
        }
        return File.Exists(Path.Combine(storage, "1080p.flag")) ? (1920, 1080) : (1280, 720);
    }
}
