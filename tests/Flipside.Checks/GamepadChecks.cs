using System.Reflection;
using Flipside.Client;
using Flipside.Game;
using WindEngine.App.Storage;
using WindEngine.Input;
using static TestMenu;

internal static class GamepadChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void Run()
    {
        CheckBackNavigation();
        var registry = new MemoryRegistry();
        var input = new TestInput { SupportsGamepadVibration = true };
        registry.SetInt("flipside.gamepadDeadZone", 100);
        using (var app = Create(registry, input))
        {
            Click(app, input, 275, 200);
            ClickMenu(app, input, "settings");
            var display = LayoutChecks.FindMenuNode(app, "touch-display");
            Check(display.Node.AccessibleName.EndsWith("Auto"), "default automatic touch controls");
            ClickMenu(app, input, "touch-display");
            Check(app.TouchVisible(0) && app.TouchVisible(1), "force controls on even without a touchscreen");
            ClickMenu(app, input, "touch-display");
            Check(!app.TouchVisible(0), "hide touch controls");
            var zone = LayoutChecks.FindMenuNode(app, "gamepad-deadzone");
            var rumble = LayoutChecks.FindMenuNode(app, "gamepad-vibration");
            Check(zone.Bounds.Top >= LayoutChecks.FindMenuNode(app, "stick-position").Bounds.Bottom &&
                  zone.Bounds.Bottom <= rumble.Bounds.Top &&
                  rumble.Bounds.Bottom <= LayoutChecks.FindMenuNode(app, "smooth").Bounds.Top,
                "controller buttons fit between touch and video settings");
            Check(zone.Node.AccessibleName.EndsWith("32%"), "invalid setting falls back to original threshold");
            foreach (int percent in new[] { 40, 10, 20 })
            {
                ClickMenu(app, input, "gamepad-deadzone");
                Check(zone.Node.AccessibleName.EndsWith($"{percent}%"), "dead zone cycle");
            }
            ClickMenu(app, input, "gamepad-vibration");
            Check(rumble.Node.AccessibleName.EndsWith("Off"), "disable vibration");
        }

        using var player = Create(registry, input, "zh-CN");
        Click(player, input, 275, 200);
        ClickMenu(player, input, "settings");
        Check(LayoutChecks.FindMenuNode(player, "touch-display").Node.AccessibleName == "触屏按键：隐藏",
            "restore touch visibility after reopening");
        ClickMenu(player, input, "touch-display");
        Check(LayoutChecks.FindMenuNode(player, "gamepad-deadzone").Node.AccessibleName == "手柄摇杆死区：20%" &&
              LayoutChecks.FindMenuNode(player, "gamepad-vibration").Node.AccessibleName == "手柄震动：关",
            "restore both settings after reopening");
        ClickMenu(player, input, "settings.back");
        void Step() => player.Tick(TimeSpan.FromMilliseconds(40));
        void Select(string name)
        {
            ClickMenu(player, input, name);
            for (int i = 0; i < 24; i++) Step();
        }
        Select("play");
        Select("double");
        Select("level:1");
        var raceField = typeof(FlipsideApp).GetField("race", Private)!;
        for (int i = 0; i < 500 && raceField.GetValue(player) == null; i++)
        {
            Step();
            Thread.Sleep(1);
        }
        var session = raceField.GetValue(player) as RaceSession ?? throw new TimeoutException("Race did not start.");
        Check(!player.TouchVisible(0) && !player.TouchVisible(1), "desktop mouse does not show touch controls");
        void Tap(int y)
        {
            var point = new InputPoint(96, y);
            input.Enqueue(InputEvent.Touch(new(6, point, point, false, InputTouchState.Pressed)));
            input.Enqueue(InputEvent.Touch(new(6, point, point, true, InputTouchState.Released)));
            Step();
        }
        Tap(140);
        Tap(344);
        Check(player.TouchVisible(0) && player.TouchVisible(1), "a real touch overrides a reported zero capacity");
        var read = typeof(FlipsideApp).GetMethod("ReadLocalControls", Private)!
            .CreateDelegate<Func<bool, (byte, byte)>>(player);
        var one = new InputGamePadState(13, InputGamePadButtons.None, new(-.2f, 1));
        var two = new InputGamePadState(27, InputGamePadButtons.None, new(.21f, 0));
        input.Gamepads = new(one) { [1] = two };
        Step();
        Check(read(true) == (0, 2), "independent axes and inclusive threshold on both pads");
        Check(player.TouchVisible(0) && !player.TouchVisible(1), "player two driving keeps player one's touch UI");
        input.Gamepads = new(two) { [1] = one with { Buttons = InputGamePadButtons.DPadLeft } };
        Step();
        Check(read(true) == (1, 2), "direction buttons bypass the dead zone and slots survive reordering");
        Check(!player.TouchVisible(0) && !player.TouchVisible(1), "both controllers in use");
        one = one with { LeftStick = default };
        two = two with { LeftStick = default };
        input.Gamepads = new(one with { Buttons = InputGamePadButtons.A }) { [1] = two };
        for (int i = 0; i < 125 && session.InCountdown; i++) Step();
        Check(session.Driver(0).LastJumpFrame == session.Frame && input.Vibrations.Count == 0,
            "disabled feedback stays silent through a real jump");
        ClickMenu(player, input, "pause");
        ClickMenu(player, input, "settings");
        int pausedFrame = session.Frame;
        ClickMenu(player, input, "language");
        ClickMenu(player, input, "language:en");
        Check(session.Frame == pausedFrame && raceField.GetValue(player) == session, "switch language while paused");
        ClickMenu(player, input, "language");
        ClickMenu(player, input, "language:system");
        ClickMenu(player, input, "gamepad-vibration");
        ClickMenu(player, input, "gamepad-deadzone");
        ClickMenu(player, input, "settings.back");
        ClickMenu(player, input, "resume");
        input.Gamepads = new(one with { LeftStick = new(-.32f, 0) })
            { [1] = two with { Buttons = InputGamePadButtons.A, LeftStick = new(.33f, 0) } };
        Step();
        Check(read(true) == (0, 6), "default threshold and jump");
        Check(input.Vibrations is [{ Device: 27, Duration.TotalMilliseconds: 65 }],
            "only the jumping second player gets a pulse");
        Step();
        Check(input.Vibrations.Count(x => x.Duration > TimeSpan.Zero) == 1, "holding jump does not repeat");
        input.Gamepads = new(one);
        int atDisconnect = session.Frame;
        Step();
        Check(input.Vibrations.Any(x => x.Device == 27 && x.Duration == TimeSpan.Zero),
            "disconnected controller silenced");
        var notice = LayoutChecks.FindMenuNode(player, "notice").Node;
        Check(session.Frame == atDisconnect && notice.Visible && notice.AccessibleName.Contains("玩家 2"),
            "pause immediately and identify the disconnected seat");
        input.Gamepads = new(one) { [1] = two };
        Step();
        Check(!notice.Visible && session.Frame == atDisconnect, "reconnect without starting the race");
        ClickMenu(player, input, "resume");
        Step();
        Check(session.Frame > atDisconnect, "resume after reconnect");
        for (int i = 0; i < 20; i++) Step();
        Check(!input.Vibrations.Any(x => x.Device == 13), "gentle landings stay silent");
        input.Gamepads = new(one with { Buttons = InputGamePadButtons.DPadRight }) { [1] = two };
        for (int i = 0; i < 250 && !input.Vibrations.Any(x => x.Device == 13); i++) Step();
        Check(input.Vibrations.Any(x => x.Device == 13 && x.Low > .5f && x.Duration.TotalMilliseconds == 110),
            "high-speed collision on the first pad");
        ClickMenu(player, input, "pause");
        Check(input.Vibrations.Last() is { Device: 13, Duration: { Ticks: 0 } }, "pause stops rumble");
        Console.WriteLine("PASS controller settings, dead zones, split input, jumps, landings, disconnect and pause.");
    }

    private static void CheckBackNavigation()
    {
        var input = new TestInput();
        using var app = Create(new MemoryRegistry(), input);
        void Pad(InputGamePadButtons buttons)
        {
            input.Gamepads = new(new InputGamePadState(8, buttons, default));
            for (int i = 0; i < 26; i++) app.Tick(TimeSpan.FromMilliseconds(40));
        }
        Click(app, input, 275, 200);
        ClickMenu(app, input, "settings");
        ClickMenu(app, input, "touch-layout");
        Pad(0);
        Pad(InputGamePadButtons.B);
        Check(LayoutChecks.FindMenuNode(app, "settings.back").Node.Visible, "held Back exits just one page");
        Pad(0);
        Pad(InputGamePadButtons.B);
        ClickMenu(app, input, "play");
        Pad(0);
        ClickMenu(app, input, "double");
        Pad(0);
        Pad(InputGamePadButtons.B);
        Check(LayoutChecks.FindMenuNode(app, "single").Node.Visible, "Back from track selection");
        Pad(0);
        Check(app.UI.HandleBackButtonPress(), "route a platform Back command to the menu");
        Pad(0);
        Check(LayoutChecks.FindMenuNode(app, "play").Node.Visible, "Back from mode selection");
    }

    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }
}
