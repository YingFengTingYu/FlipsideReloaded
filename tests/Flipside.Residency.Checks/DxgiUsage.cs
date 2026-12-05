using System.Reflection;
using System.Runtime.InteropServices;
using WindEngine;

internal static unsafe class DxgiUsage
{
    private static readonly Guid DeviceId = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
    private static readonly Guid Adapter3Id = new("645967a4-1392-4310-a798-8053ce3e93fd");

    // Query the adapter for the actual Wind device. The counters are process segment
    // usage (including non-atlas allocations), not estimates from texture dimensions.
    public static (ulong? Local, ulong? NonLocal) Read(D3D11GraphicsDriver driver)
    {
        object pointer = driver.NativeGraphicsDevice;
        object? handle = pointer.GetType().GetField("Handle")?.GetValue(pointer);
        if (handle is not Pointer address)
            return default;

        void* device = Pointer.Unbox(address);
        void* dxgi = null;
        void* adapter = null;
        void* adapter3 = null;
        try
        {
            if (!Query(device, DeviceId, &dxgi))
                return default;
            // IDXGIDevice.GetAdapter is slot 7.
            var getAdapter = (delegate* unmanaged[Stdcall]<void*, void**, int>)(*(void***)dxgi)[7];
            if (getAdapter(dxgi, &adapter) < 0 || !Query(adapter, Adapter3Id, &adapter3))
                return default;
            return (ReadSegment(adapter3, 0), ReadSegment(adapter3, 1));
        }
        finally
        {
            Release(adapter3);
            Release(adapter);
            Release(dxgi);
        }
    }

    private static bool Query(void* value, Guid id, void** result)
    {
        if (value is null)
            return false;
        var query = (delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)(*(void***)value)[0];
        return query(value, &id, result) >= 0;
    }

    private static ulong? ReadSegment(void* adapter, uint segment)
    {
        MemoryInfo memory;
        // IDXGIAdapter3.QueryVideoMemoryInfo is slot 14.
        var read = (delegate* unmanaged[Stdcall]<void*, uint, uint, MemoryInfo*, int>)(*(void***)adapter)[14];
        return read(adapter, 0, segment, &memory) >= 0 ? memory.CurrentUsage : null;
    }

    private static void Release(void* value)
    {
        if (value is not null)
        {
            var release = (delegate* unmanaged[Stdcall]<void*, uint>)(*(void***)value)[2];
            release(value);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryInfo
    {
        public ulong Budget;
        public ulong CurrentUsage;
        public ulong AvailableForReservation;
        public ulong CurrentReservation;
    }
}
