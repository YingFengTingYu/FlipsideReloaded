using WindEngine.Input;
using WindEngine.App;
using WindEngine.App.Storage;
using WindEngine.Graphics.Rendering;
using System.Diagnostics;
using System.Reflection;
using Flipside.Client;
using Flipside.Game;
using StbImageWriteSharp;
using WindEngine;

internal static class PlayerChecks
{
    public static void Run(string[] args)
    {
        var output =
            args.Length > 0
                ? Path.GetFullPath(args[0])
                : Path.Combine(Path.GetTempPath(), "Flipside-player-check");
        foreach (var (width, height) in new[] { (550, 400), (960, 540) })
        {
            var destination = Path.Combine(output, $"{width}x{height}");
            Directory.CreateDirectory(destination);
            var input = new TestInput();
            var driver = TestGraphics.Create(new TestDisplay(width, height));
            var storage = GameStorage.InDirectory(Path.Combine(destination, "profile"));
            Uri? openedUrl = null;
            bool chinese = width == FlipsideApp.Width;
            using var app = new FlipsideApp(
                new AppHostServices(
                    driver,
                    input,
                    new UserDataRegistry(storage.UserData),
                    _ => { },
                    null
                )
                {
                    Storage = storage,
                    SystemLanguageProvider = () => chinese ? "zh-CN" : "en",
                    Interaction = new(() => throw new NotSupportedException(), (_, _) => throw new NotSupportedException(),
                        url => { openedUrl = url; return Task.FromResult(true); }, (_, _) => Task.CompletedTask),
                }
            );
            app.Resize(width, height, FlipsideApp.Width, FlipsideApp.Height);
            app.Initialize();
            var step = TimeSpan.FromMilliseconds(40);
            app.Tick(step);
            if (width == FlipsideApp.Width)
            {
                for (int i = 0; i < 112; i++)
                    app.Tick(step);
                Capture("intro");
            }
            Click(275, 200, "title");
            Capture("title");
            Click(275, 235, "mode", "play");
            Capture("mode");
            Click(390, 213, "double", "double");
            Capture("levels");
            Click(103, 160, "race", "level:1");
            var race = (RaceSession)
                typeof(FlipsideApp)
                    .GetField("race", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(app)!;
            if (race.Track != 1 || race.PlayerViews != 2)
                throw new InvalidOperationException("Wrong split-screen track");
            input.Enqueue(
                InputEvent.Keyboard(new InputKeyboardState([KeyCode.Right, (KeyCode)'A']))
            );
            for (int i = 0; i < 148; i++)
            {
                app.Tick(step);
                if (i == 55)
                    Capture("countdown");
            }
            Capture("driving");
            if (race.Frame < 148 || race.View(0).ScrollX == race.View(1).ScrollX)
                throw new InvalidOperationException("Split-screen cars did not move independently");
            Console.WriteLine(
                $"PASS {width}x{height} racing, frames {race.Frame}, cameras {race.View(0).ScrollX}/{race.View(1).ScrollX}"
            );
            // Present an advancing tick behind each online menu without needing a relay.
            var show = typeof(FlipsideApp).GetMethod("ShowScreen", BindingFlags.NonPublic | BindingFlags.Instance)!
                .CreateDelegate<Action<string>>(app);
            foreach (string menu in new[] { "onlinepause", "settings" })
            {
                show(menu);
                app.Tick(TimeSpan.Zero);
                CheckBetweenUpdates(menu, moving: true);
                show("race");
                app.Tick(step / 2);
            }
            input.Enqueue(InputEvent.Keyboard(new InputKeyboardState([(KeyCode)'P'])));
            app.Tick(step);
            int pausedAt = race.Frame;
            for (int i = 0; i < 4; i++)
                app.Tick(step);
            if (race.Frame != pausedAt)
                throw new InvalidOperationException("Local pause advanced the race.");
            Capture("pause");
            CheckBetweenUpdates("paused", moving: false);
            app.Tick(step / 2);
            Click(275, 186, "race", "resume");
            input.Enqueue(InputEvent.Keyboard(InputKeyboardState.Empty));
            app.Tick(step);
            input.Enqueue(InputEvent.Keyboard(new InputKeyboardState([(KeyCode)'P'])));
            app.Tick(step);
            Click(275, 226, "title", "end");
            Click(275, 301, "help", "help");
            Capture("help");
            Click(275, 322, "title", "back");
            Click(275, 334, "credits", "credits");
            Capture("credits");
            string notice = chinese ? "本项目完全免费开源。" : "This project is completely free and open source.";
            const string repository = "https://github.com/YingFengTingYu/FlipsideReloaded";
            if (LayoutChecks.FindMenuNode(app, "credits.open-source").Node.AccessibleName != notice ||
                LayoutChecks.FindMenuNode(app, "project-repository").Node.AccessibleName != repository)
                throw new InvalidOperationException("Missing localized project notice or repository URL on Credits.");
            Click(275, 380, "credits", "project-repository");
            if (openedUrl?.AbsoluteUri != repository)
                throw new InvalidOperationException("Clicking the Credits link did not open the project repository.");
            Click(275, 322, "title", "back");
            Click(275, 268, "scores", "scores");
            Capture("scores");
            Click(275, 322, "title", "back");

            void CheckBetweenUpdates(string menu, bool moving)
            {
                int frame = race.Frame;
                var before = driver.ReadFrame();
                app.Tick(step / 2);
                bool changed = !before.SequenceEqual(driver.ReadFrame());
                if (race.Frame != frame || changed != moving)
                    throw new InvalidOperationException($"Unexpected motion between updates behind {menu}.");
            }

            void Click(float x, float y, string screen, string? action = null)
            {
                // Keep the original Flash click coordinates as an independent 550 × 400 check.
                if (width != FlipsideApp.Width && action is not null)
                {
                    var center = LayoutChecks.FindMenuNode(app, action).Bounds.Center;
                    (x, y) = (center.X, center.Y);
                }
                double scale = Math.Min(width / 550d, height / 400d);
                var position = new InputPoint(
                    (float)((width - 550 * scale) / 2 + x * scale),
                    (float)((height - 400 * scale) / 2 + y * scale)
                );
                input.Enqueue(
                    InputEvent.Mouse(
                        new(position, InputButtonState.Pressed, InputButtonState.Released, 0)
                    )
                );
                input.Enqueue(
                    InputEvent.Mouse(
                        new(position, InputButtonState.Released, InputButtonState.Released, 0)
                    )
                );
                app.Tick(step);
                var state = typeof(FlipsideApp).GetField(
                    "screen",
                    BindingFlags.NonPublic | BindingFlags.Instance
                )!;
                var wait = Stopwatch.StartNew();
                for (
                    int ticks = 0;
                    (string)state.GetValue(app)! != screen && wait.Elapsed < TimeSpan.FromSeconds(30);
                    ticks++
                )
                {
                    app.Tick(step);
                    if (ticks >= 24)
                        Thread.Sleep(1);
                }
                var actual = (string)state.GetValue(app)!;
                if (actual != screen)
                    throw new InvalidOperationException(
                        $"Click at {position} expected {screen}, got {actual}"
                    );
                for (int i = 0; i < 12; i++)
                    app.Tick(step);
            }
            void Capture(string name)
            {
                byte[] rgba = new byte[width * height * 4];
                driver.CopyFrameRgba(rgba);
                using var stream = File.Create(Path.Combine(destination, name + ".png"));
                new ImageWriter().WritePng(
                    rgba,
                    width,
                    height,
                    ColorComponents.RedGreenBlueAlpha,
                    stream
                );
            }
        }
        Console.WriteLine(output);
    }
}

internal sealed class TestInput : IInputSource
{
    private readonly Queue<InputEvent> events = [];
    public int? MaximumTouchCount => 0;
    public bool SupportsOrderedInput => true;

    public void Enqueue(InputEvent input) => events.Enqueue(input);

    public bool TryDequeueInputEvent(out InputEvent input) => events.TryDequeue(out input);


    public InputKeyboardState GetKeyboardState() => InputKeyboardState.Empty;

    public InputMouseState GetMouseState() => default;

    public IReadOnlyList<InputTouch> GetTouchState() => [];

}

internal sealed class TestDisplay(int width, int height) : IGraphicsDriverHost
{
    public nint WindowHandle => 0;
    public int BackBufferWidth => width;
    public int BackBufferHeight => height;
    public int DisplayWidth => width;
    public int DisplayHeight => height;
    public bool IsFullScreen => false;
    public bool IsRenderThread => true;

    public void InvokeOnRenderThread(Action action) => action();

    public T InvokeOnRenderThread<T>(Func<T> action) => action();

    public void SetCursorFromPng(
        ReadOnlyMemory<byte> bytes,
        int width,
        int height,
        MouseCursorType type
    ) { }

    public void SetPreferredWindowSize(int width, int height) { }

    public void SetFullScreen(bool fullScreen) { }

    public void ToggleFullScreen() { }
}
