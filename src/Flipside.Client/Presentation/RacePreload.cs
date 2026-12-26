using WindEngine;
using WindEngine.Resources;
using WindEngine.Resources.Loading;

namespace Flipside.Client.Presentation;

// Each batch owns its handles so cancellation can unpin partially loaded assets
// synchronously, including when the application is about to unmount the catalog.
internal sealed class RacePreload : IDisposable
{
    private readonly HashSet<ResourceId> scheduled = [];
    private readonly ResourceLeaseGroup leases = new();
    private readonly List<(ResourceGroupPreload Handle, Action Keep)> pending = [];

    public bool IsComplete => pending.Count == 0;

    // Count each requested asset once, even if many sprites depend on the same page.
    // A pending asset earns partial credit as the engine prepares its dependencies.
    public int Percent
    {
        get
        {
            if (IsComplete) return 100;
            double complete = scheduled.Count - pending.Count;
            foreach (var (handle, _) in pending)
                if (handle.TotalCount > 0)
                    complete += (double)handle.LoadedCount / handle.TotalCount;
            return Math.Min(99, (int)(complete * 100 / scheduled.Count));
        }
    }

    public void Add<T>(ResourceRef<T> resource, ResourceLoadPriority priority) where T : class
    {
        if (!scheduled.Add(resource.Id))
            return;
        if (resource.CaptureResidency().IsLoaded)
            leases.Load(resource);
        else
            pending.Add((resource.BeginPreload(priority), () => leases.Load(resource)));
    }

    public bool Advance()
    {
        // Never wait for a worker. All handles share the application's frame budget.
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            var (handle, keep) = pending[i];
            if (!handle.Advance(TimeSpan.Zero))
                continue;
            keep();
            handle.Dispose();
            pending.RemoveAt(i);
        }
        return IsComplete;
    }

    public void Dispose()
    {
        var cleanup = new DisposalBatch();
        foreach (var item in pending)
            cleanup.Dispose(item.Handle);
        pending.Clear();
        cleanup.Dispose(leases);
        cleanup.ThrowIfFailed("Failed to release the race preload.");
    }
}
