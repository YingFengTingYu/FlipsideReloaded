using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Flipside.Client;
using WindEngine.Platforms.OpenHarmony;

namespace Flipside.OpenHarmony;

public static class Entry
{
    [UnmanagedCallersOnly(EntryPoint = "wind_oh_initialize", CallConvs = [typeof(CallConvCdecl)])]
    public static nint Initialize(nint environment, nint exports) =>
        OpenHarmonyModule.Initialize(environment, exports, services => new FlipsideApp(services));
}
