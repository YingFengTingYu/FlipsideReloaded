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
