using Flipside.Client.Presentation;
using WindEngine.Diagnostics;
using WindEngine.Resources;

// A page can remain leased while its device allocation has been reclaimed.
// Diagnostic snapshots inspect metadata without bringing those pages back.
internal sealed record AtlasSnapshot(string[] Pages, long Bytes, long? BytesDelta, int PreloadLeases)
{
    private static bool IsPage(ResourceId id) => id.Package == AssetBank.PackageName &&
        id.Name.StartsWith("SpriteAtlasPage", StringComparison.Ordinal);

    public static AtlasSnapshot Measure(DiagnosticsSnapshot current, DiagnosticsSnapshot? previous)
    {
        var resident = current.Resources.Where(r => IsPage(r.Id) && r.IsTextureResident && !r.IsShared).ToArray();
        return new(
            resident.Select(r => r.Id.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray(),
            resident.Sum(r => r.ResidentTextureBytes),
            previous is null ? null : current.CompareTo(previous).Where(change => IsPage(change.Id))
                .Sum(change => change.TextureBytesDelta),
            current.Resources.Where(r => r.Id.Package == AssetBank.PackageName).Sum(r => r.PreloadLeaseCount));
    }
}
