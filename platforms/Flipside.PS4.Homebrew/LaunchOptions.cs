using System.Globalization;
using Flipside.Client;
using Flipside.Network;

internal readonly record struct LaunchOptions
{
    public const string Usage = "Usage: Flipside.PS4.Homebrew [--1080p] [--hid | --ime] [--touchpad] [--savedata] [--frames N] " +
        "[--host ws://IPv4:port/race ROOM [TRACK] | --join ws://IPv4:port/race ROOM]";

    public int FrameLimit { get; init; }
    public bool FullHd { get; init; }
    public bool Hid { get; init; }
    public bool Ime { get; init; }
    public bool Touchpad { get; init; }
    public bool SaveData { get; init; }
    public OnlineRaceRequest? Online { get; init; }

    public static bool TryParse(string[] args, out LaunchOptions options)
    {
        options = default;
        int index = 0;
        while (index < args.Length && args[index] is not ("--host" or "--join"))
        {
            switch (args[index++])
            {
                case "--1080p" when !options.FullHd: options = options with { FullHd = true }; break;
                case "--hid" when !options.Hid && !options.Ime: options = options with { Hid = true }; break;
                case "--ime" when !options.Ime && !options.Hid: options = options with { Ime = true }; break;
                case "--touchpad" when !options.Touchpad: options = options with { Touchpad = true }; break;
                case "--savedata" when !options.SaveData: options = options with { SaveData = true }; break;
                case "--frames" when options.FrameLimit == 0 && index < args.Length &&
                    int.TryParse(args[index++], NumberStyles.None, CultureInfo.InvariantCulture, out int frames) && frames > 0:
                    options = options with { FrameLimit = frames };
                    break;
                default: return false;
            }
        }
        if (index == args.Length) return true;
        args = args[index..];
        if (args.Length is < 3 or > 4 || args.Length == 4 && args[0] != "--host" ||
            !Uri.TryCreate(args[1], UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme != "ws" || endpoint.HostNameType != UriHostNameType.IPv4 || endpoint.Port <= 0 ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.AbsoluteUri.Length > 512 ||
            !LockstepClient.IsValidRoom(args[2]))
            return false;
        byte track = 1;
        if (args.Length == 4 && (!byte.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out track)
            || track >= RaceSetup.TrackCount))
            return false;
        options = options with { Online = new OnlineRaceRequest(endpoint, args[2], args[0] == "--host" ? RaceSetup.TrackIndex(track) : null) };
        return true;
    }
}
