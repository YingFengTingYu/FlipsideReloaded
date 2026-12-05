using Bootsharp;
using WindEngine.Platforms.Web;

public static partial class BrowserViewport
{
    // Older generated sessions export UpdateSurfaceSize but the native host also accepts safe-area metrics.
    [Export]
    public static void UpdateSurfaceMetrics(
        IBrowserSession session, int width, int height, float left, float top, float right, float bottom)
    {
        ((BrowserHost)session).UpdateSurfaceMetrics(width, height, left, top, right, bottom);
    }
}
