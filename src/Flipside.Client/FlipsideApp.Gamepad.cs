using System.Diagnostics;
using Flipside.Game;
using WindEngine.Input;

namespace Flipside.Client;

public sealed partial class FlipsideApp
{
    private const string DeadZoneKey = "flipside.gamepadDeadZone";
    private const string VibrationKey = "input.vibration";
    private int deadZonePercent = 32;
    private bool vibrationEnabled = true;
    private readonly int[] nextImpactFrame = new int[2];
    private int connectedRacePads;
    private int missingRacePads;

    private int RacePads(InputGamePadFrame pads)
    {
        static bool Physical(InputGamePadState pad) => pad.IsConnected && !pad.IsKeyboard;
        return (Physical(pads[0]) ? 1 : 0) | (IsLocalSplit && Physical(pads[1]) ? 2 : 0);
    }

    private void CheckRacePads(InputGamePadFrame pads)
    {
        if (!IsActive || race is not { Demo: false, Finished: false }) return;
        int current = RacePads(pads);
        int lost = connectedRacePads & ~current;
        connectedRacePads = current;
        int missing = (missingRacePads | lost) & ~current;
        if (missing == missingRacePads) return;
        missingRacePads = missing;
        if (lost != 0 && screen == "race" && connection is null)
            QueueAction("pause");
        menus.Refresh();
    }

    private string? DisconnectedPadMessage()
    {
        if (missingRacePads == 0) return null;
        if (!IsLocalSplit) return onlineStrings["gamepad.lost"];
        return missingRacePads == 3 ? onlineStrings["gamepad.lost-both"]
            : onlineStrings.Format("gamepad.lost-seat", missingRacePads);
    }

    private void LoadGamepadSettings()
    {
        try
        {
            if (Registry.GetInt(DeadZoneKey) is int saved && saved is 10 or 20 or 32 or 40)
                deadZonePercent = saved;
            vibrationEnabled = Registry.GetBool(VibrationKey) != false;
        }
        catch (Exception error) when (IsSaveError(error))
        {
            Trace.TraceWarning("Could not read controller settings. " + error.Message);
        }
    }

    private void ChangeGamepadSetting(string action)
    {
        try
        {
            if (action == "gamepad-deadzone")
            {
                deadZonePercent = deadZonePercent switch { 10 => 20, 20 => 32, 32 => 40, _ => 10 };
                Registry.SetInt(DeadZoneKey, deadZonePercent);
            }
            else
            {
                vibrationEnabled = !vibrationEnabled;
                if (!vibrationEnabled) StopGamepadFeedback();
                Registry.SetBool(VibrationKey, vibrationEnabled);
            }
            if (!Registry.Flush())
                Trace.TraceWarning("Could not persist controller settings.");
        }
        catch (Exception error) when (IsSaveError(error))
        {
            Trace.TraceWarning("Could not save controller settings. " + error.Message);
        }
        menus.Refresh();
    }

    // Online input always comes from local slot zero, even for a guest driving car two.
    private void PlayGamepadFeedback(RaceSession session, int? localSeat = null)
    {
        if (!CanDrive || !vibrationEnabled || session.InCountdown || session.Demo) return;
        int count = localSeat.HasValue ? 1 : session.PlayerViews;
        for (int slot = 0; slot < count; slot++)
        {
            var car = session.Driver(localSeat ?? slot);
            bool impact = car.LastImpactFrame == session.Frame && session.Frame >= nextImpactFrame[slot];
            if (!impact && car.LastJumpFrame != session.Frame) continue;
            if (Input.Gamepads[slot] is not { IsConnected: true, IsKeyboard: false } ||
                Input.GetGamepadCapabilities(slot).Rumble == GamepadRumble.None) continue;

            if (Input.SetGamepadVibration(slot, impact ? .65f : .15f, impact ? .45f : .35f,
                    TimeSpan.FromMilliseconds(impact ? 110 : 65)))
            {
                // Several wheel contacts can belong to the same landing.
                nextImpactFrame[slot] = session.Frame + (impact ? 5 : 1);
            }
        }
    }

    private void StopGamepadFeedback()
    {
        for (int slot = 0; slot < nextImpactFrame.Length; slot++)
        {
            if (nextImpactFrame[slot] != 0)
                Input.SetGamepadVibration(slot, 0, 0, TimeSpan.Zero);
            nextImpactFrame[slot] = 0;
        }
    }
}
