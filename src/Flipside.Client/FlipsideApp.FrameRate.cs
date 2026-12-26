using System.Diagnostics;
using WindEngine.App;

namespace Flipside.Client;

public sealed partial class FlipsideApp
{
    private const string FrameRateKey = "flipside.frameRate";
    private PresentationState displayedRateState;

    private void LoadFrameRate()
    {
        int fps = 0;
        try
        {
            if (Registry.GetInt(FrameRateKey) is int saved && saved is 30 or 60 or 120)
                fps = saved;
        }
        catch (Exception error) when (IsSaveError(error))
        {
            Trace.TraceWarning("Could not read the frame rate. " + error.Message);
        }
        RequestFrameRate(fps);
    }

    private void RequestFrameRate(int fps)
    {
        // Keep the host's sync mode and the current online/offline background policy.
        Presentation.Request(Presentation.Requested with
        {
            Rate = fps == 0 ? RenderRate.FollowDisplay : RenderRate.Cap(fps)
        });
    }

    private void CycleFrameRate()
    {
        int fps = Presentation.Requested.Rate.FramesPerSecond switch
        {
            0 => 30,
            30 => 60,
            60 => 120,
            _ => 0,
        };
        RequestFrameRate(fps);
        try
        {
            // Save the player's selection, even if this screen has a lower ceiling.
            Registry.SetInt(FrameRateKey, fps);
            if (!Registry.Flush())
                Trace.TraceWarning("Could not persist the frame rate.");
        }
        catch (Exception error) when (IsSaveError(error))
        {
            Trace.TraceWarning("Could not save the frame rate. " + error.Message);
        }
        menus.Refresh();
    }

    private string FrameRateLabel()
    {
        var rate = Presentation.Requested.Rate;
        string label = rate.Kind == RenderRateKind.FollowDisplay
            ? onlineStrings["rate.display"]
            : onlineStrings.Format("rate.cap", rate.FramesPerSecond);
        displayedRateState = Presentation.Status.State;
        return displayedRateState switch
        {
            PresentationState.Constrained => onlineStrings.Format("rate.limited", label),
            PresentationState.Failed => onlineStrings.Format("rate.failed", label),
            _ => label,
        };
    }
}
