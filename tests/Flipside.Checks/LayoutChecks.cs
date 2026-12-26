using WindEngine.Input;
using WindEngine.App.Storage;
using WindEngine.Graphics.Direct3D11;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Rendering;
using System.Diagnostics;
using System.Reflection;
using Flipside.Client;
using Flipside.Client.Presentation;
using Flipside.Game;
using Flipside.Network;
using WindEngine;
using WindEngine.UI.Core;
using WindEngine.UI.Geometry;

internal static class LayoutChecks
{
    private const BindingFlags NonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
    private const byte Left = 1;
    private const byte Right = 2;
    private const byte Jump = 4;

    public static void Run()
    {
        CheckWindow(new(550, 400), split: false);
        CheckWindow(new(960, 540), split: true);
        CheckWindow(new(1008, 432), split: false);
        CheckWindow(new(841, 587, new UiThickness(21, 47, 83, 28)), split: true);
        CheckWindow(new(405, 899, new UiThickness(15, 61, 35, 24)), split: false);
        CheckWindow(new(390, 844, new UiThickness(11, 52, 31, 37)), split: true, rotate: true);
    }

    private static void CheckWindow(Window window, bool split, bool rotate = false)
    {
        using var run = new Player(window);
        run.CheckViewport();
        run.Tap(new(window.Width / 2f, window.Height / 2f), touch: false);
        run.WaitFor("title", settle: false);
        run.CheckWorldEdges(split: false);
        run.Tick(12);
        run.CheckMenu();
        if (window.Width == 550)
            CheckLayoutEditor(run, window);
        if (window.Width > 2 * window.Height)
        {
            run.Resize(new Window(960, 540));
            run.App.Tick(TimeSpan.Zero);
            run.CheckMenu();
            run.Resize(window);
            run.App.Tick(TimeSpan.Zero);
            run.CheckMenu();
            foreach (string page in new[] { "help", "credits", "scores" })
            {
                run.ClickButton(page, page, touch: false);
                run.CheckMenu();
                run.ClickButton("back", "title", touch: true);
            }
        }
        run.ClickButton("play", "mode", touch: rotate);
        run.CheckMenu();
        run.ClickButton(split ? "double" : "single", split ? "double" : "single", touch: true);
        run.CheckMenu();
        if (window.Width > 2 * window.Height)
            run.CheckSelectionResize(window);
        run.ClickButton("level:1", "race", touch: true);
        Require(run.Race is { Track: 1 } && run.Race.PlayerViews == (split ? 2 : 1),
            $"{window}: menu did not start the requested race.");
        run.CheckWorldEdges(split);

        var buttons = run.CheckControls(split);
        if (split)
        {
            run.CheckDivider();
            CheckDualInput(run, buttons);
        }
        else
        {
            UiRect stick = buttons[(0, false)];
            run.Touch(1, stick.Center, InputTouchState.Pressed);
            run.Tick();
            run.ExpectInput(false, (0, 0), "stick center dead zone");
            run.Touch(1, new UiPoint(stick.Center.X + 2, stick.Center.Y - 100), InputTouchState.Moved);
            run.Tick();
            run.ExpectInput(false, (0, 0), "vertical drag does not steer");
            run.Touch(1, StickPoint(stick, 1), InputTouchState.Moved);
            run.Tick();
            run.ExpectInput(false, (Right, 0), "single-player drive");
            run.Touch(1, buttons[(0, true)].Center, InputTouchState.Moved);
            run.Tick();
            run.ExpectInput(false, (Right, 0), "stick stays captured outside its circle and over jump");
            run.Touch(1, StickPoint(stick, -1), InputTouchState.Moved);
            run.Tick();
            run.ExpectInput(false, (Left, 0), "steer the other way without lifting the finger");
            run.Touch(1, stick.Center, InputTouchState.Released);
            run.Tick();
            run.ExpectInput(false, (0, 0), "single-player release");

            CheckFloatingStick(run, stick, buttons[(0, true)], window);
            if (window.Width == 550)
                CheckFixedStick(run, stick, window);
        }

        if (rotate)
        {
            run.Touch(91, run.Button("pause").Bounds.Center, InputTouchState.Pressed);
            run.Tick();
            var rotated = new Window(844, 390, new UiThickness(61, 8, 32, 15));
            run.Resize(rotated);
            run.CheckViewport();
            run.ExpectInput(true, (0, 0), "resize releases both active touches");
            run.Tick();
            var rearranged = run.CheckControls(split: true);
            Require(rearranged[(0, false)] != buttons[(0, false)], "Rotation did not change the touch layout.");
            run.Touch(91, run.Button("pause").Bounds.Center, InputTouchState.Released);
            UiPoint left = StickPoint(rearranged[(0, false)], -1), right = StickPoint(rearranged[(1, false)], 1);
            run.Touch(1, left, InputTouchState.Moved);
            run.Touch(2, right, InputTouchState.Moved);
            run.Tick();
            run.ExpectInput(true, (0, 0), "stale move events cannot reattach after rotation");
            Require(run.Screen == "race", "Releasing a pre-rotation HUD touch activated the button.");
            run.Touch(1, left, InputTouchState.Released);
            run.Touch(2, right, InputTouchState.Released);
            run.Tick();

            run.Touch(1, rearranged[(0, false)].Center, InputTouchState.Pressed);
            run.Touch(2, rearranged[(1, false)].Center, InputTouchState.Pressed);
            run.Touch(1, left, InputTouchState.Moved);
            run.Touch(2, right, InputTouchState.Moved);
            run.Tick();
            run.ExpectInput(true, (Left, Right), "new touches can drive after rotation");
            run.Touch(1, left, InputTouchState.Invalid);
            run.Tick();
            run.ExpectInput(true, (0, Right), "canceling one finger preserves the other player");
            run.Touch(0, left, InputTouchState.CanceledAll);
            run.Tick();
            run.ExpectInput(true, (0, 0), "group cancellation releases all players");
            run.Touch(1, rearranged[(0, false)].Center, InputTouchState.Pressed);
            run.Touch(2, rearranged[(1, false)].Center, InputTouchState.Pressed);
            run.Touch(1, left, InputTouchState.Moved);
            run.Touch(2, right, InputTouchState.Moved);
            run.Tick();
            run.ExpectInput(true, (Left, Right), "new contacts can reuse canceled IDs");
            run.SetInsets(new UiThickness(79, 17, 41, 30));
            run.CheckViewport();
            run.ExpectInput(true, (0, 0), "changing only safe-area insets releases both active touches");
            run.Tick();
            run.CheckControls(split: true);
            run.CheckDivider();
            run.CheckWorldEdges(split: true);
        }

        if (!split && (window.Width > 2 * window.Height || window.Height > window.Width))
            run.CheckRaceResize(window);

        run.CheckHud();
        bool music = Field<bool>(run.App, "musicEnabled"), sound = Field<bool>(run.App, "soundEnabled");
        UiRect musicButton = run.Button("music").Bounds;
        UiPoint edge = new(musicButton.Center.X, musicButton.Bottom - 1);
        UiRect idleStick = run.ControlBounds(split, 0);
        run.Touch(93, edge, InputTouchState.Pressed);
        run.Tick();
        Near(run.ControlBounds(split, 0), idleStick, "Pressing the music icon must leave the stick in place");
        run.Touch(93, edge, InputTouchState.Released);
        run.Tick();
        Require(Field<bool>(run.App, "musicEnabled") != music && Field<bool>(run.App, "soundEnabled") == sound,
            "The music HUD button did not toggle only music.");
        run.ClickButton("sound", "race", touch: rotate);
        Require(Field<bool>(run.App, "musicEnabled") != music && Field<bool>(run.App, "soundEnabled") != sound,
            "The sound HUD button did not toggle only sound.");
        if (run.Button("pause").Bounds.Top > 20)
        {
            run.Tap(run.Physical(new UiPoint(485, 10)), touch: false);
            run.Tick();
            Require(run.Screen == "race", "The pre-inset HUD coordinate still accepts a click.");
        }
        run.ClickButton("pause", "paused", touch: rotate);
        int pausedAt = run.Race.Frame;
        run.Tick(3);
        Require(run.Race.Frame == pausedAt, "The race advanced after the HUD Pause button was activated.");
        if (rotate)
        {
            run.ClickButton("settings", "settings", touch: true);
            run.ClickButton("touch-layout", "touch-layout", touch: true);
            Require(Property<bool>(Field<object>(run.App, "touchEditor"), "Split"), "Pause did not preview the split layout.");
            run.ClickButton("touch-cancel", "settings", touch: true);
            run.ClickButton("settings.back", "paused", touch: true);
            Require(run.Race.Frame == pausedAt, "Editing the touch layout advanced a paused local race.");
        }
        run.ClickButton("resume", "race", touch: rotate);
        Require(run.Race.Frame > pausedAt, "The menu Resume button did not resume the race.");

        Console.WriteLine($"PASS {window}, {(split ? "split" : "single")}{(rotate ? ", including rotation and inset changes" : "")}");
    }

    private static UiPoint StickPoint(UiRect stick, int direction) =>
        new(stick.Center.X + direction * stick.Width / 4, stick.Center.Y);

    private static void CheckFloatingStick(Player run, UiRect stick, UiRect jump, Window window)
    {
        run.Touch(4, jump.Center, InputTouchState.Pressed);
        run.Tick();
        run.ExpectInput(false, (Jump, 0), "jump takes priority over the floating stick");
        Near(run.ControlBounds(false, 0), stick, "Jump leaves the idle stick in place");

        var origin = new UiPoint(window.Safe.Right - 25, window.Safe.Top + 78);
        run.Touch(1, origin, InputTouchState.Pressed);
        run.Tick();
        run.ExpectInput(false, (Jump, 0), "landing away from the saved stick position starts in neutral");
        UiRect floating = run.ControlBounds(false, 0);
        Require(Math.Abs(floating.Center.X - origin.X) < 2 && Math.Abs(floating.Center.Y - origin.Y) < 2,
            "The floating stick was not centered at the press origin.");
        run.CheckControlTransparency(origin);
        run.CheckControlTransparency(jump.Center);
        run.Touch(1, StickPoint(floating, -1), InputTouchState.Moved);
        run.Tick();
        run.ExpectInput(false, (Left | Jump, 0), "steer relative to press origin while holding jump");
        Near(run.ControlBounds(false, 0), floating, "Dragging keeps the floating base at the press origin");
        run.Touch(1, origin, InputTouchState.Released);
        run.Touch(4, jump.Center, InputTouchState.Released);
        run.Tick();
        Near(run.ControlBounds(false, 0), stick, "Release restores the floating stick to its saved position");
        run.ExpectInput(false, (0, 0), "release floating stick and jump");
    }

    private static void CheckFixedStick(Player run, UiRect stick, Window window)
    {
        run.ClickButton("pause", "paused", touch: true);
        run.ClickButton("settings", "settings", touch: true);
        Require(run.Button("stick-position").Node.AccessibleName == run.App.Localization.Translate("touch.stick-follow"),
            "The settings menu did not show follow finger by default.");
        run.ClickButton("stick-position", "settings", touch: true);
        Require(run.Button("stick-position").Node.AccessibleName == run.App.Localization.Translate("touch.stick-fixed"),
            "The settings menu did not show the selected fixed mode.");
        using (var reopened = new Player(window, run.StorageDirectory))
            Require(Field<bool>(reopened.App, "fixedStick"), "Restart lost the fixed stick preference.");
        run.ClickButton("settings.back", "paused", touch: true);
        run.ClickButton("resume", "race", touch: true);

        var outside = new UiPoint(stick.Right + stick.Width * .25f, stick.Center.Y);
        run.Touch(1, outside, InputTouchState.Pressed);
        run.Touch(1, stick.Center, InputTouchState.Moved);
        run.Touch(1, StickPoint(stick, 1), InputTouchState.Moved);
        run.Tick();
        run.ExpectInput(false, (0, 0), "press beyond the fixed hit circle stays unclaimed");
        run.Touch(1, stick.Center, InputTouchState.Released);
        var ring = new UiPoint(stick.Right + stick.Width * .10f, stick.Center.Y);
        run.Touch(2, ring, InputTouchState.Pressed);
        run.Tick();
        run.ExpectInput(false, (Right, 0), "press just outside the visible stick steers immediately");
        Near(run.ControlBounds(false, 0), stick, "Fixed stick stays at its custom layout position");
        run.Touch(2, StickPoint(stick, -1), InputTouchState.Moved);
        run.Tick();
        run.ExpectInput(false, (Left, 0), "fixed stick reverses around its saved center");
        run.Touch(2, stick.Center, InputTouchState.Released);
        run.Tick();
        run.ExpectInput(false, (0, 0), "release fixed stick");
    }

    private static void CheckLayoutEditor(Player run, Window window)
    {
        UiRect defaultStick = run.ControlBounds(split: false, index: 0);
        UiRect defaultJump = run.ControlBounds(split: false, index: 1);
        Require(defaultStick.Width == 126 && defaultJump.Width == 96, "Wrong base control diameters at 550x400.");
        UiRect defaultUpperJump = run.ControlBounds(split: true, index: 1);
        UiRect defaultLowerJump = run.ControlBounds(split: true, index: 3);
        run.ClickButton("settings", "settings", touch: true);
        run.ClickButton("touch-layout", "touch-layout", touch: true);
        run.CheckEditorButton();
        UiRect defaultPreview = run.PreviewBounds(0);
        UiPoint stick = defaultPreview.Center;
        run.Drag(stick, new(stick.X + 150, stick.Y - 108), touch: true);
        Require(run.PreviewBounds(0).Center.X > stick.X + 100, "Touch drag did not move the preview stick.");
        for (int size = 100; size < 200; size += 10)
            run.ClickButton("touch-larger", "touch-layout", touch: true);
        Require(!FindMenuNode(run.App, "touch-larger").Node.Enabled, "Stick size exceeded 200%.");
        Require(run.PreviewBounds(0).Width > defaultPreview.Width, "Increasing stick size did not change the preview.");
        run.ClickButton("touch-preview", "touch-layout", touch: true);
        UiPoint jump = run.PreviewBounds(3).Center;
        run.Drag(jump, new(jump.X - 140, jump.Y - 12), touch: false);
        Require(run.PreviewBounds(3).Center.X < jump.X - 100, "Mouse drag did not move the second player's jump button.");
        for (int size = 100; size > 50; size -= 10)
            run.ClickButton("touch-smaller", "touch-layout", touch: false);
        Require(!FindMenuNode(run.App, "touch-smaller").Node.Enabled, "Jump size went below 50%.");
        run.ClickButton("touch-save", "settings", touch: true);
        UiRect customStick = run.ControlBounds(split: false, index: 0);
        UiRect customLowerJump = run.ControlBounds(split: true, index: 3);
        Require(customStick.Center.X > defaultStick.Center.X + 100 && customStick.Center.Y < defaultStick.Center.Y - 100,
            "Saving did not apply the preview stick position to the solo race.");
        Require(customLowerJump.Center.X < defaultLowerJump.Center.X - 100 &&
            run.ControlBounds(split: true, index: 1) == defaultUpperJump,
            "Editing the second player's layout did not leave the first player's layout intact.");
        Require(Math.Abs(customStick.Width / defaultStick.Width - 2f) < .001f &&
            Math.Abs(customLowerJump.Width / defaultLowerJump.Width - .5f) < .001f &&
            run.ControlBounds(split: false, index: 1) == defaultJump,
            "Saved sizes did not apply independently to the selected controls.");

        using (var reopened = new Player(window, run.StorageDirectory))
        {
            Near(reopened.ControlBounds(split: false, index: 0), customStick, "Saved solo stick after relaunch");
            Near(reopened.ControlBounds(split: true, index: 3), customLowerJump, "Saved second-player jump after relaunch");
        }

        run.ClickButton("touch-layout", "touch-layout", touch: false);
        run.ClickButton("touch-reset", "touch-layout", touch: false);
        Near(run.PreviewBounds(0), defaultPreview, "Preview after resetting layout");
        run.ClickButton("touch-cancel", "settings", touch: false);
        Near(run.ControlBounds(split: false, index: 0), customStick, "Cancel retains saved layout");
        run.ClickButton("settings.back", "title", touch: true);
    }

    private static void CheckDualInput(Player run, Dictionary<(int, bool), UiRect> buttons)
    {
        UiPoint first = StickPoint(buttons[(0, false)], -1), second = StickPoint(buttons[(1, false)], 1);
        int idleFirst = run.GreenAt(first), idleSecond = run.GreenAt(second);
        run.Touch(1, buttons[(0, false)].Center, InputTouchState.Pressed);
        run.Touch(2, buttons[(1, false)].Center, InputTouchState.Pressed);
        run.Touch(1, first, InputTouchState.Moved);
        run.Touch(2, second, InputTouchState.Moved);
        run.Tick();
        run.ExpectInput(true, (Left, Right), "simultaneous split-screen drive");
        Require(run.GreenAt(first) > idleFirst + 20 && run.GreenAt(second) > idleSecond + 20,
            "Simultaneous touches did not highlight the two drawn controls.");

        // A tap's release has already cleared the touch by the time the simulation consumes the jump.
        (byte, byte) firstJump = (0, 0), secondJump = (0, 0), simultaneousJump = (0, 0);
        void Observe(InputEvent input)
        {
            if (input.Kind != InputEventKind.Touch || input.TouchState.State != InputTouchState.Released)
                return;
            switch (input.TouchState.Id)
            {
                case 3: firstJump = run.ReadInput(split: true); break;
                case 4: secondJump = run.ReadInput(split: true); break;
                case 6: simultaneousJump = run.ReadInput(split: true); break;
            }
        }

        run.App.Input.EventReceived += Observe;
        try
        {
            run.Tap(run.Physical(buttons[(0, true)].Center), touch: true, id: 3);
            run.Tick();
            Require(firstJump == (Left | Jump, Right), $"Seat one jump reached the wrong input: {firstJump}.");
            run.ExpectInput(true, (Left, Right), "seat one jump is a single edge");

            run.Tap(run.Physical(buttons[(1, true)].Center), touch: true, id: 4);
            run.Tick();
            Require(secondJump == (Left, Right | Jump), $"Seat two jump reached the wrong input: {secondJump}.");
            run.ExpectInput(true, (Left, Right), "seat two jump is a single edge");

            run.Touch(5, buttons[(0, true)].Center, InputTouchState.Pressed);
            run.Touch(6, buttons[(1, true)].Center, InputTouchState.Pressed);
            run.Touch(5, buttons[(0, true)].Center, InputTouchState.Released);
            run.Touch(6, buttons[(1, true)].Center, InputTouchState.Released);
            run.Tick();
            Require(simultaneousJump == (Left | Jump, Right | Jump),
                $"Simultaneous jumps did not reach both seats: {simultaneousJump}.");
            run.ExpectInput(true, (Left, Right), "both jump edges clear independently");
        }
        finally
        {
            run.App.Input.EventReceived -= Observe;
        }
    }

    private static void Near(UiRect actual, UiRect expected, string description) =>
        Require(
            Math.Abs(actual.Left - expected.Left) < .01f && Math.Abs(actual.Top - expected.Top) < .01f &&
            Math.Abs(actual.Right - expected.Right) < .01f && Math.Abs(actual.Bottom - expected.Bottom) < .01f,
            $"{description}: expected {expected}, got {actual}."
        );

    private static void Inside(UiRect outer, UiRect inner, string description)
    {
        const float rounding = 1.01f;
        Require(inner.Width > 0 && inner.Height > 0 && inner.Left >= outer.Left - rounding &&
            inner.Top >= outer.Top - rounding && inner.Right <= outer.Right + rounding &&
            inner.Bottom <= outer.Bottom + rounding, $"{description} {inner} is outside {outer}.");
    }

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static T Field<T>(object owner, string name) =>
        (T)owner.GetType().GetField(name, NonPublic)!.GetValue(owner)!;

    private static T Property<T>(object owner, string name) =>
        (T)owner.GetType().GetProperty(name)!.GetValue(owner)!;

    internal static (UiNode Node, UiRect Bounds) FindMenuNode(FlipsideApp app, string action)
    {
        ScreenLayer layer = Field<ScreenLayer>(app, "menus");
        UiRootHandle handle = Field<UiRootHandle>(layer, "handle");
        var node = handle.Root.RootNode.Children.Single(child => child.DebugName == action);
        Rect root = handle.Root.WidgetBounds;
        return (node, node.GetAbsoluteBounds().Offset(root.X, root.Y));
    }

    private readonly record struct Window(int Width, int Height, UiThickness Insets = default)
    {
        private double Scale => Math.Min(Width / (double)FlipsideApp.Width, Height / (double)FlipsideApp.Height);
        private int X => Width * FlipsideApp.Height > Height * FlipsideApp.Width
            ? (int)((Width - FlipsideApp.Width * Scale) / 2) : 0;
        private int Y => Height * FlipsideApp.Width > Width * FlipsideApp.Height
            ? (int)((Height - FlipsideApp.Height * Scale) / 2) : 0;
        public UiRect Bounds => Map(0, 0, Width, Height);
        public UiRect Safe => Map(Insets.Left, Insets.Top, Width - Insets.Right, Height - Insets.Bottom);

        public InputPoint Physical(UiPoint point) =>
            new((float)(X + point.X * Scale), (float)(Y + point.Y * Scale));

        private UiRect Map(float left, float top, float right, float bottom) =>
            new((float)((left - X) / Scale), (float)((top - Y) / Scale),
                (float)((right - left) / Scale), (float)((bottom - top) / Scale));

        public override string ToString() =>
            Insets == default ? $"{Width}x{Height}" : $"{Width}x{Height} with {Insets} insets";
    }

    private sealed class Player : IDisposable
    {
        private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(40);
        private readonly LayoutHost host;
        private readonly IGraphicsDriver driver;
        private readonly Func<bool, (byte, byte)> readInput;
        private Window window;

        public FlipsideApp App { get; }
        public string StorageDirectory { get; }
        public string Screen => Field<ScreenLayer>(App, "menus").ScreenName!;
        public RaceSession Race => Field<RaceSession>(App, "race");

        public Player(Window initial, string? storageDirectory = null)
        {
            host = new LayoutHost { BackBufferWidth = initial.Width, BackBufferHeight = initial.Height };
            driver = TestGraphics.Create(host);
            StorageDirectory = storageDirectory ?? Path.Combine(Path.GetTempPath(), "Flipside.LayoutChecks", Guid.NewGuid().ToString("N"));
            var storage = GameStorage.InDirectory(StorageDirectory);
            App = new FlipsideApp(new(driver, host, new UserDataRegistry(storage.UserData), _ => { }) { Storage = storage });
            readInput = typeof(FlipsideApp).GetMethod("ReadLocalControls", NonPublic)!
                .CreateDelegate<Func<bool, (byte, byte)>>(App);
            Resize(initial);
            App.Initialize();
            Tick();
        }

        public void Dispose() => App.Dispose();

        public void Resize(Window next)
        {
            window = next;
            host.BackBufferWidth = next.Width;
            host.BackBufferHeight = next.Height;
            ((D3D11GraphicsDriver)driver).OnClientSizeChanged();
            App.Resize(next.Width, next.Height, FlipsideApp.Width, FlipsideApp.Height, next.Insets);
        }

        public void SetInsets(UiThickness insets)
        {
            window = window with { Insets = insets };
            App.SetSafeAreaInsets(insets);
        }

        public void Tick(int count = 1)
        {
            for (int i = 0; i < count; i++)
                App.Tick(Step);
        }

        public void WaitFor(string screen, bool settle = true)
        {
            var clock = Stopwatch.StartNew();
            while (Screen != screen && clock.Elapsed < TimeSpan.FromSeconds(20))
            {
                Tick();
                Thread.Sleep(1);
            }
            Require(Screen == screen, $"Expected screen '{screen}', got '{Screen}' at {window}.");
            if (settle) Tick(12);
        }

        public InputPoint Physical(UiPoint point) => window.Physical(point);

        public void Tap(InputPoint point, bool touch, int id = 101)
        {
            if (touch)
            {
                host.Enqueue(InputEvent.Touch(new(id, point, point, false, InputTouchState.Pressed)));
                host.Enqueue(InputEvent.Touch(new(id, point, point, true, InputTouchState.Released)));
            }
            else
            {
                host.Enqueue(InputEvent.Mouse(new(point, InputButtonState.Pressed, InputButtonState.Released, 0)));
                host.Enqueue(InputEvent.Mouse(new(point, InputButtonState.Released, InputButtonState.Released, 0)));
            }
        }

        public void Touch(int id, UiPoint logical, InputTouchState state)
        {
            InputPoint point = Physical(logical);
            host.Enqueue(InputEvent.Touch(new(id, point, point, state != InputTouchState.Pressed, state)));
        }

        public void Drag(UiPoint from, UiPoint to, bool touch)
        {
            if (touch)
            {
                Touch(103, from, InputTouchState.Pressed);
                Touch(103, to, InputTouchState.Moved);
                Touch(103, to, InputTouchState.Released);
            }
            else
            {
                host.Enqueue(InputEvent.Mouse(new(Physical(from), InputButtonState.Pressed, InputButtonState.Released, 0)));
                host.Enqueue(InputEvent.Mouse(new(Physical(to), InputButtonState.Pressed, InputButtonState.Released, 0)));
                host.Enqueue(InputEvent.Mouse(new(Physical(to), InputButtonState.Released, InputButtonState.Released, 0)));
            }
            Tick();
        }

        public (byte, byte) ReadInput(bool split) => readInput(split);

        public void ExpectInput(bool split, (byte, byte) expected, string description)
        {
            var actual = ReadInput(split);
            Require(actual == expected, $"{description}: expected controls {expected}, got {actual}.");
        }

        public (UiNode Node, UiRect Bounds) Button(string action)
        {
            var button = FindMenuNode(App, action);
            Require(button.Node.Visible && button.Node.Enabled, $"Menu '{Screen}' button '{action}' is hidden or disabled.");
            return button;
        }

        public void ClickButton(string action, string expected, bool touch)
        {
            UiRect bounds = Button(action).Bounds;
            Inside(window.Safe, bounds, $"'{Screen}' button '{action}'");
            Tap(Physical(bounds.Center), touch);
            WaitFor(expected);
        }

        public void CheckViewport()
        {
            object viewport = Field<object>(App, "viewport");
            Near(Property<UiRect>(viewport, "Bounds"), window.Bounds, "Full logical viewport");
            Near(Property<UiRect>(viewport, "Safe"), window.Safe, "Logical safe area");
            Rect bounds = Property<Rect>(viewport, "RaceBounds");
            UiRect visible = window.Bounds;
            Inside(new UiRect(bounds.X, bounds.Y, bounds.Width, bounds.Height), visible, "World viewport");
            Require(bounds.Width < visible.Width + 2.01f && bounds.Height < visible.Height + 2.01f,
                $"World viewport does not enclose {window}.");
            Rect divider = Property<Rect>(viewport, "Divider");
            Require(Math.Abs(divider.Y + divider.Height / 2f - visible.Center.Y) <= 1.5f &&
                divider.Height == 2, "The divider did not follow the window center.");
            Near(SafePane(0, false), window.Safe, "Single-player safe pane");
            Near(SafePane(0, true), window.Safe with { Height = divider.Y - window.Safe.Top }, "Upper split safe pane");
            int lowerTop = divider.Y + divider.Height;
            Near(SafePane(1, true), new(window.Safe.Left, lowerTop, window.Safe.Width, window.Safe.Bottom - lowerTop),
                 "Lower split safe pane");
        }

        private UiRect SafePane(int seat, bool split)
        {
            object viewport = Field<object>(App, "viewport");
            return (UiRect)viewport.GetType().GetMethod("GetSafePane")!.Invoke(viewport, [seat, split])!;
        }

        public UiRect ControlBounds(bool split, int index) =>
            Property<UiRect>(Field<Array>(App, split ? "splitControls" : "soloControls").GetValue(index)!, "Bounds");

        public UiRect PreviewBounds(int index)
        {
            object editor = Field<object>(App, "touchEditor");
            object control = Field<Array>(editor, "controls").GetValue(index)!;
            var (_, bounds) = FindMenuNode(App, "touch-preview-area");
            UiRect local = ((UiNode)editor).GetAbsoluteBounds();
            return Property<UiRect>(control, "Bounds").Offset(bounds.X - local.X, bounds.Y - local.Y);
        }

        public Dictionary<(int, bool), UiRect> CheckControls(bool split)
        {
            var controls = new Dictionary<(int, bool), UiRect>();
            foreach (object control in Field<Array>(App, split ? "splitControls" : "soloControls"))
            {
                UiRect bounds = Property<UiRect>(control, "Bounds");
                int seat = Property<int>(control, "Player");
                bool jump = Property<bool>(control, "IsJump");
                UiRect pane = SafePane(seat, split);
                Inside(pane, bounds, $"Seat {seat + 1} {(jump ? "jump" : "stick")}");
                controls.Add((seat, jump), bounds);
                Color foreground = CheckControlTransparency(bounds.Center);
                if (jump)
                    Require(seat == 0 ? foreground.Blue > foreground.Red : foreground.Red > foreground.Blue,
                        $"Wrong jump arrow color for seat {seat + 1} at {window}.");
            }

            Require(controls.Count == (split ? 4 : 2), $"Expected {(split ? 4 : 2)} touch controls.");
            return controls;
        }

        public void CheckDivider()
        {
            Rect divider = Property<Rect>(Field<object>(App, "viewport"), "Divider");
            float middle = divider.Y + divider.Height / 2f;
            InputPoint center = Physical(new UiPoint(275, middle));
            int y = (int)center.Y;
            int start = (int)Physical(new UiPoint(230, middle)).X;
            int end = (int)Physical(new UiPoint(320, middle)).X;
            var pixels = driver.ReadFrame();
            int width = driver.BackBufferWidth;
            int above = (int)Physical(new UiPoint(275, middle - 3)).Y;
            int below = (int)Physical(new UiPoint(275, middle + 3)).Y;
            const uint black = 0xFF000000;
            bool upperPaneVisible = false, lowerPaneVisible = false;
            for (int x = start; x < end; x++)
            {
                Require((uint)pixels[y * width + x] == black,
                    $"Split divider is not black at physical ({x},{y}) in {window}.");
                upperPaneVisible |= (uint)pixels[above * width + x] != black;
                lowerPaneVisible |= (uint)pixels[below * width + x] != black;
            }
            Require(upperPaneVisible && lowerPaneVisible, $"The divider obscures a pane in {window}.");
            Require((uint)pixels[y * width] == black && (uint)pixels[y * width + width - 1] == black,
                $"The divider stopped inside the window at {window}.");
        }

        public void CheckWorldEdges(bool split)
        {
            var frame = driver.ReadFrame().ToArray();
            int extra = (int)Physical(new UiPoint(0, 0)).X;
            int extraHeight = (int)Physical(new UiPoint(0, 0)).Y;
            if (extraHeight >= 24)
            {
                CheckScenery(0, extraHeight, "top");
                CheckScenery(window.Height - extraHeight, window.Height, "bottom");
            }
            if (extra < 4) return;
            for (int seat = 0; seat < (split ? 2 : 1); seat++)
            {
                int top = seat * RaceRenderer.SecondPaneY;
                int y0 = (int)Physical(new UiPoint(0, top + 30)).Y;
                int y1 = (int)Physical(new UiPoint(0, top + (split ? RaceRenderer.SplitHeight : RaceRenderer.Height) - 60)).Y;
                // Include both sky and ground. A single vertical tile edge can be flat for 64 pixels.
                foreach (int x in new[] { 0, extra / 2, window.Width - 1 - extra / 2, window.Width - 1 })
                {
                    var colors = new HashSet<int>();
                    for (int y = y0; y < y1; y++)
                        colors.Add(frame[y * driver.BackBufferWidth + x]);
                    // At a tile seam the centre can have only three shades. Also
                    // check the entire edge of this pane, without sampling its neighbour.
                    Require(colors.Count >= 3, $"Flat edge at x={x}, seat {seat + 1} on {Screen} in {window}.");
                    int start = (int)Physical(new UiPoint(0, top)).Y;
                    int end = (int)Physical(new UiPoint(0, top + (split ? RaceRenderer.SplitHeight : RaceRenderer.Height))).Y;
                    for (int y = Math.Max(0, start); y < Math.Min(window.Height, end); y++)
                        colors.Add(frame[y * driver.BackBufferWidth + x]);
                    Require(colors.Count >= 4, $"Missing track scenery at x={x}, seat {seat + 1} on {Screen} in {window}.");
                }
            }

            void CheckScenery(int firstRow, int endRow, string edge)
            {
                var colors = new HashSet<int>();
                for (int y = firstRow; y < endRow; y++)
                    foreach (int x in new[] { 2, window.Width / 4, window.Width / 2, window.Width - 3 })
                        colors.Add(frame[y * driver.BackBufferWidth + x]);
                Require(colors.Count >= 4, $"Missing track scenery at the {edge} of {Screen} in {window}.");
            }
        }

        public void CheckMenu()
        {
            CheckWorldEdges(split: false);
            CheckAudioButtonSizes();
            foreach (string action in new[] { "music", "sound" })
                Inside(window.Safe, Button(action).Bounds, $"{Screen} {action}");
            if (window.Safe.Width >= 650)
                Require(window.Safe.Right - Button("sound").Bounds.Right < 30,
                    $"Audio buttons did not follow the safe right edge on {Screen} at {window}.");

            if (window.Safe.Width >= 650 && Screen == "title")
            {
                float y = Button("play").Bounds.Center.Y;
                int row = 0;
                foreach (string action in new[] { "play", "scores", "help", "credits" })
                {
                    UiPoint center = Button(action).Bounds.Center;
                    Require(Math.Abs(center.X - window.Safe.Center.X) <= 1 && Math.Abs(center.Y - y - row * 33) <= 1,
                        $"'{action}' left the original centered column on the title screen.");
                    row++;
                }
            }
            if (window.Safe.Width >= 650 && Screen != "title")
                Require(Math.Abs(Button("back").Bounds.Center.X - window.Safe.Center.X) <= 1,
                    $"The Back button left the center of {Screen} at {window}.");

            if (Screen is not ("single" or "double")) return;
            for (int i = 1; i <= RaceSetup.TrackCount; i++)
                Inside(window.Safe, Button($"level:{i}").Bounds, $"Level {i}");
        }

        public void CheckSelectionResize(Window wide)
        {
            string screen = Screen;
            UiRect wideCard = Button("level:1").Bounds;
            Resize(new Window(550, 400));
            App.Tick(TimeSpan.Zero);
            UiRect originalCard = Button("level:1").Bounds;
            Require(Math.Abs(wideCard.Center.X - originalCard.Center.X) > originalCard.Width / 2,
                "The first column of the widescreen level grid stayed at its 550-wide position.");
            Require(Math.Abs(wideCard.Width - originalCard.Width) <= 1 &&
                Math.Abs(wideCard.Height - originalCard.Height) <= 1, "Widescreen stretched the level card.");
            Resize(wide);
            App.Tick(TimeSpan.Zero);
            Near(Button("level:1").Bounds, wideCard, "Level card after resizing back");
            CheckMenu();
            // The old center can land on level two once the columns spread out.
            float left = Math.Max(originalCard.Left, wideCard.Right);
            float right = Math.Min(originalCard.Right, Button("level:2").Bounds.Left);
            Require(left < right, "The old first card does not overlap the gap between columns.");
            Tap(Physical(new UiPoint((left + right) / 2, originalCard.Center.Y)), touch: false);
            Tick(25);
            Require(Screen == screen, "The former level-one position started the race after resizing.");
        }

        public void CheckRaceResize(Window resized)
        {
            int frame = Race.Frame;
            uint state = Race.Checksum();
            foreach (Window size in new[] { new Window(550, 400), resized })
            {
                Resize(size);
                App.Tick(TimeSpan.Zero);
                CheckViewport();
                CheckWorldEdges(split: false);
                Require(Race.Frame == frame && Race.Checksum() == state, "Resizing advanced or changed the race.");
            }
        }

        public void CheckHud()
        {
            UiRect pause = Button("pause").Bounds;
            UiRect music = Button("music").Bounds;
            UiRect sound = Button("sound").Bounds;
            Inside(window.Safe, pause, "Pause HUD button");
            Inside(window.Safe, music, "Music HUD button");
            Inside(window.Safe, sound, "Sound HUD button");
            CheckAudioButtonSizes();
            Require(pause.Right <= music.Left && Math.Abs(pause.Height - 28 * HudScale) < .01f,
                "Pause button must be double size and clear of the audio buttons.");
            Require(window.Safe.Right - sound.Right < 25 && sound.Top - window.Safe.Top < 25,
                "Race HUD buttons did not anchor to the safe top-right edge.");
        }

        private float HudScale => Math.Min(1, Math.Min(window.Safe.Width / 550, window.Safe.Height / 90));

        private void CheckAudioButtonSizes()
        {
            UiRect music = Button("music").Bounds, sound = Button("sound").Bounds;
            float musicHeight = Field<bool>(App, "musicEnabled") ? 28 : 32;
            float soundHeight = Field<bool>(App, "soundEnabled") ? 28 : 32;
            Require(music.Right <= sound.Left && Math.Abs(music.Height - musicHeight * HudScale) < .01f &&
                Math.Abs(sound.Height - soundHeight * HudScale) < .01f, $"Wrong audio button sizes or spacing on {Screen}.");
        }

        public int GreenAt(UiPoint point) => (int)(PixelAt(point) >> 8) & 255;

        public Color CheckControlTransparency(UiPoint point)
        {
            int inRace = GreenAt(point);
            var draw = typeof(FlipsideApp).GetMethod("DrawTouchControls", NonPublic)!
                .CreateDelegate<Action<DrawingContext>>(App);
            DrawingContext graphics = App.Render.CreateGraphics();
            try
            {
                Color onBlack = DrawOn(Color.Black), onWhite = DrawOn(Color.White);
                // The difference measures how much background survives every overlapping layer at this pixel.
                Require(onWhite.Green - onBlack.Green is >= 50 and <= 105 &&
                    inRace >= onBlack.Green - 2 && inRace <= onWhite.Green + 2,
                    $"Missing or opaque thumb/arrow at {point} in {window}: black={onBlack.Green}, white={onWhite.Green}, race={inRace}.");
                return onBlack;
            }
            finally
            {
                graphics.PrepareForReuse();
                App.Tick(TimeSpan.Zero);
            }

            Color DrawOn(Color background)
            {
                driver.BeginFrame(0, RenderSortMode.Deferred, RenderRasterizerMode.Default, null);
                try
                {
                    graphics.Clear(background);
                    draw(graphics);
                }
                finally
                {
                    driver.EndFrame();
                }
                return new Color(unchecked((int)PixelAt(point)));
            }
        }

        public void CheckEditorButton()
        {
            UiRect bounds = Button("touch-preview").Bounds;
            uint fill = PixelAt(new UiPoint(bounds.Left + 5, bounds.Top + 5));
            Require(fill == 0xFF215B64, "The layout mode switch did not draw its button background.");
        }

        private uint PixelAt(UiPoint point)
        {
            InputPoint physical = Physical(point);
            return (uint)driver.ReadFrame()[(int)physical.Y * driver.BackBufferWidth + (int)physical.X];
        }
    }

    private sealed class LayoutHost : IInputSource, IGraphicsDriverHost
    {
        private readonly Queue<InputEvent> events = [];
        public int BackBufferWidth { get; set; }
        public int BackBufferHeight { get; set; }
        public int DisplayWidth => BackBufferWidth;
        public int DisplayHeight => BackBufferHeight;
        public nint WindowHandle => 0;
        public bool IsFullScreen => false;
        public bool IsRenderThread => true;
        // The host may provide touch events without advertising a touch device.
        public int? MaximumTouchCount => null;
        public bool SupportsOrderedInput => true;
        public void Enqueue(InputEvent next) => events.Enqueue(next);
        public bool TryDequeueInputEvent(out InputEvent next) => events.TryDequeue(out next);
        public InputMouseState GetMouseState() => default;
        public InputKeyboardState GetKeyboardState() => InputKeyboardState.Empty;
        public IReadOnlyList<InputTouch> GetTouchState() => [];
        public void InvokeOnRenderThread(Action action) => action();
        public T InvokeOnRenderThread<T>(Func<T> action) => action();
        public void SetCursorFromPng(ReadOnlyMemory<byte> png, int width, int height, MouseCursorType type) { }
        public void SetPreferredWindowSize(int width, int height) { }
        public void SetFullScreen(bool fullScreen) { }
        public void ToggleFullScreen() { }
    }
}
