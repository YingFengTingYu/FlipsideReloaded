using WindEngine.Resources.Loaders;
using System.Xml.Linq;
using WindEngine;
using WindEngine.Resources;

namespace Flipside.Game;

public static class TrackContent
{
    private static byte[][]? tracks;

    public static void Load(ResourceManager resources)
    {
        byte[][] data = new byte[MatchLimits.TrackCount + 1][];
        for (int i = 0; i < data.Length; i++)
        {
            using var lease = resources
                .Get<BinaryResource>(new ResourceId("flipside", $"Level{i:D2}"))
                .Load();
            data[i] = lease.Value.Bytes.ToArray();
        }
        Volatile.Write(ref tracks, data);
    }

    internal static XElement Read(int index)
    {
        var data = Volatile.Read(ref tracks)
            ?? throw new InvalidOperationException(
                "Load the WindEngine track catalog before starting a race."
            );
        using var stream = new MemoryStream(data[index], writable: false);
        return XElement.Load(stream);
    }

    public static void LoadInstalled()
    {
        using var resources = new ResourceManager();
        resources.Register(new BinaryResourceLoader());
        resources.MountAssetCatalog("flipside", "Flipside.catalog");
        Load(resources);
    }
}
