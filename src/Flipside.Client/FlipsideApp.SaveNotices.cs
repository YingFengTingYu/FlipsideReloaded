using System.Diagnostics;
using WindEngine.App.Storage;
using Flipside.Network;

namespace Flipside.Client;

public sealed partial class FlipsideApp
{
    // Loading precedes localization. Keep translation keys until a menu can show them.
    private readonly List<(string Area, string Message)> saveNotices = [];
    private int saveNoticeTicks;

    private void ReportSaveSource(string area, SaveSource source)
    {
        ClearSaveFailure(area, "save.read-error");
        if (source == SaveSource.Backup) ReportSave(area, "save.recovered");
        if (source == SaveSource.Corrupt) ReportSave(area, "save.corrupt");
    }

    private void ReportSave(string area, string message)
    {
        int index = saveNotices.FindIndex(n => n.Area == area);
        if (index >= 0) saveNotices.RemoveAt(index);
        if (message == "save.write-error")
            saveNotices.Insert(0, (area, message));
        else
            saveNotices.Add((area, message));
        if (index == 0 || saveNotices.Count == 1 || message == "save.write-error")
            saveNoticeTicks = 0;
    }

    private void ClearSaveFailure(string area, string message = "save.write-error")
    {
        if (saveNotices.Count == 0) return;
        int index = saveNotices.FindIndex(n => n.Area == area && n.Message == message);
        if (index < 0) return;
        saveNotices.RemoveAt(index);
        if (index == 0) saveNoticeTicks = 0;
    }

    private bool ShowPadNotice => missingRacePads != 0 && screen is "race" or "paused" or "onlinepause";

    private string? CurrentNotice()
    {
        if (ShowPadNotice) return DisconnectedPadMessage();
        if (saveNotices.Count == 0) return null;
        var (area, message) = saveNotices[0];
        return onlineStrings.Format(message, onlineStrings[area]);
    }

    private void UpdateSaveNotice()
    {
        if (saveNotices.Count == 0 || screen is "mtv" or "nitrome" or "online" or "touch-layout" ||
            !IsActive || ShowPadNotice || transitionFrame >= 0 || IsLoadingLocalRace) return;
        if (++saveNoticeTicks < 5 * LockstepClient.TickRate) return;
        saveNotices.RemoveAt(0);
        saveNoticeTicks = 0;
        menus.Refresh();
    }

    private void SaveSetting(Action store)
    {
        try
        {
            store();
            if (Registry.Flush())
            {
                ClearSaveFailure("save.settings");
                return;
            }
        }
        catch (Exception error) when (IsSaveError(error))
        {
            Trace.TraceWarning("Could not save settings. " + error.Message);
        }
        ReportSave("save.settings", "save.write-error");
    }
}
