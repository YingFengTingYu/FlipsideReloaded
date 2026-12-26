using WindEngine;
using WindEngine.Resources;
using WindEngine.Resources.Loading;

namespace Flipside.Client.Presentation;

// Owned by the game loop from race construction through the first draw. Keeping
// the individual handles lets cancellation unpin even partially loaded pages
// synchronously, including when the application is about to unmount the catalog.
internal sealed class RacePreload : IDisposable
{
    private readonly HashSet<ResourceId> scheduled = [];
    private readonly ResourceLeaseGroup opening = new();
    private readonly List<(ResourceGroupPreload Handle, Action Keep)> pending = [];

    public void Add<T>(ResourceRef<T> resource, ResourceLoadPriority priority) where T : class
    {
        if (!scheduled.Add(resource.Id))
            return;
        if (resource.CaptureResidency().IsLoaded)
            opening.Load(resource);
        else
            pending.Add((resource.BeginPreload(priority), () => opening.Load(resource)));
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
        return pending.Count == 0;
    }

    public void Dispose()
    {
        var cleanup = new DisposalBatch();
        foreach (var item in pending)
            cleanup.Dispose(item.Handle);
        pending.Clear();
        cleanup.Dispose(opening);
        cleanup.ThrowIfFailed("Failed to release the race preload.");
    }
}
