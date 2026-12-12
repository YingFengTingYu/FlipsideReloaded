using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Rendering;
using System.Diagnostics;
using System.Reflection;
using Flipside.Client;
using Flipside.Client.Presentation;
using Flipside.Game;
using WindEngine;
using WindEngine.Platforms.Windows;
using WindEngine.UI.Core;
using WindEngine.UI.Geometry;

internal sealed class WidescreenCheck(WindowsHost host, string output, int height) : IInputSource
{
    private const BindingFlags State = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo ScreenField = typeof(FlipsideApp).GetField("screen", State)!;
    private static readonly FieldInfo RaceField = typeof(FlipsideApp).GetField("race", State)!;
    private static readonly FieldInfo MenusField = typeof(FlipsideApp).GetField("menus", State)!;
    private static readonly FieldInfo MenuHandleField = typeof(ScreenLayer).GetField("handle", State)!;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Queue<InputEvent> input = new();
    private int WideWidth => height * 16 / 9;
    private int UltrawideWidth => height * 21 / 9;
    private FlipsideApp app = null!;
    private InputKeyboardState keyboard = InputKeyboardState.Empty;
    private InputMouseState mouse;
    private TimeSpan? readyAt;
    private int step;
    private int pausedFrame;
    private WindowCapture? paused;
    private double[] startingCarPositions = [];
    private bool completed;

    public static void Run(string[] args)
    {
        if (args.Length is < 2 or > 3 ||
            !Enum.TryParse(args[0], ignoreCase: true, out GraphicsBackend backend) ||
            backend is not (GraphicsBackend.Direct3D11 or GraphicsBackend.Vulkan))
            throw new ArgumentException("--widescreen <Direct3D11|Vulkan> <capture-directory> [client-height]");

        int height = args.Length == 3 ? int.Parse(args[2]) : 576;
        if (height < 288 || height % 9 != 0)
            throw new ArgumentException("Use a client height of at least 288 pixels and divisible by nine.");

        Trace.Listeners.Add(new ConsoleTraceListener());
        string output = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(output);
        string storage = Path.Combine(Path.GetTempPath(), "Flipside.Widescreen.Checks", Guid.NewGuid().ToString("N"));
        using var host = new WindowsHost(new WindowOptions($"Flipside widescreen {backend}", storage,
            Width: FlipsideApp.Width, Height: FlipsideApp.Height, Backend: backend, EnableAudio: false));
        var scenario = new WidescreenCheck(host, output, height);
        WindowCapture.PreventWindowMaximization(host.WindowHandle);
        host.SetPreferredWindowSize(scenario.WideWidth, height);
        host.Run(services =>
        {
            var app = new FlipsideApp(services with { Input = scenario }) { FrameLimit = 9000 };
            string? actualBackend = app.Render.RenderDevice.RenderEffectBackend;
            string expectedBackend = backend == GraphicsBackend.Direct3D11 ? "d3d11" : "vulkan";
            if (actualBackend != expectedBackend)
                throw new InvalidOperationException($"Requested {backend}, but WindowsHost provided {actualBackend}.");
            scenario.app = app;
            Console.WriteLine($"WindowsHost {host.GraphicsBackendName}, {actualBackend}, output {output}");
            return app;
        });
        if (!scenario.completed)
            throw new InvalidOperationException($"The widescreen scenario did not complete (stage {scenario.step}).");
    }

    public int? MaximumTouchCount => 0;
    public bool SupportsOrderedInput => true;
    public InputGamePadState GetGamePadState() => default;
    public InputKeyboardState GetKeyboardState() => keyboard;
    public InputMouseState GetMouseState() => mouse;
    public IReadOnlyList<InputTouch> GetTouchState() => [];
    public void SetTouchDisplaySize(int width, int height) { }

    public bool TryDequeueInputEvent(out InputEvent inputEvent)
    {
        if (input.Count == 0)
            Advance();
        return input.TryDequeue(out inputEvent);
    }

    private void Advance()
    {
        if (completed)
            return;
        string screen = (string)ScreenField.GetValue(app)!;
        RaceSession? race = (RaceSession?)RaceField.GetValue(app);
        if (clock.Elapsed > TimeSpan.FromSeconds(95))
            throw new TimeoutException($"Stage {step} on '{screen}' at race frame {race?.Frame}, " +
                $"with {host.ClientWidth}×{host.ClientHeight} client area.");

        switch (step)
        {
            case 0 when Ready(screen == "mtv", 0.3):
                Click("intro");
                break;
            case 1 when Ready(screen == "title"):
                CaptureMenu("title-16x9", WideWidth);
                Click("play");
                break;
            case 2 when Ready(screen == "mode"):
                CaptureMenu("mode-16x9", WideWidth);
                Click("single");
                break;
            case 3 when Ready(screen == "single"):
                CaptureMenu("solo-select-16x9", WideWidth);
                Click("level:1");
                break;
            case 4 when Ready(screen == "race", 0):
                StartDriving(race!, seats: 1);
                break;
            case 5 when screen == "race" && race is { Frame: >= 169 }:
                CaptureRace("solo-16x9", WideWidth, race, seats: 1);
                Keys((KeyCode)'P');
                break;
            case 6 when Ready(screen == "paused", 0.25):
                FreezeAndResize(race!, WideWidth, UltrawideWidth);
                break;
            case 7 when Ready(screen == "paused" && host.ClientWidth == UltrawideWidth, 0.35):
                VerifyResize(race!, UltrawideWidth, seats: 1);
                Click("resume");
                break;
            case 8 when screen == "race" && race is not null && race.Frame >= pausedFrame + 9:
                CaptureRace("solo-21x9", UltrawideWidth, race, seats: 1);
                Keys((KeyCode)'P');
                break;
            case 9 when Ready(screen == "paused", 0.25):
                Keys();
                Click("end");
                break;
            case 10 when Ready(screen == "title"):
                CaptureMenu("title-21x9", UltrawideWidth);
                Click("play");
                break;
            case 11 when Ready(screen == "mode"):
                CaptureMenu("mode-21x9", UltrawideWidth);
                Click("double");
                break;
            case 12 when Ready(screen == "double"):
                CaptureMenu("split-select-21x9", UltrawideWidth);
                Click("level:1");
                break;
            case 13 when Ready(screen == "race", 0):
                StartDriving(race!, seats: 2);
                break;
            case 14 when screen == "race" && race is { Frame: >= 169 }:
                CaptureRace("split-21x9", UltrawideWidth, race, seats: 2);
                Keys((KeyCode)'P');
                break;
            case 15 when Ready(screen == "paused", 0.25):
                FreezeAndResize(race!, UltrawideWidth, WideWidth);
                break;
            case 16 when Ready(screen == "paused" && host.ClientWidth == WideWidth, 0.35):
                VerifyResize(race!, WideWidth, seats: 2);
                Click("resume");
                break;
            case 17 when screen == "race" && race is not null && race.Frame >= pausedFrame + 9:
                CaptureRace("split-16x9", WideWidth, race, seats: 2);
                completed = true;
                app.RequestExit();
                break;
            default:
                return;
        }
        step++;
        readyAt = null;
    }

    private bool Ready(bool condition, double seconds = 0.75)
    {
        if (!condition)
        {
            readyAt = null;
            return false;
        }
        readyAt ??= clock.Elapsed;
        return clock.Elapsed - readyAt >= TimeSpan.FromSeconds(seconds);
    }

    private void Click(string action)
    {
        var root = ((UiRootHandle)MenuHandleField.GetValue(MenusField.GetValue(app))!).Root;
        UiNode button = root.RootNode.Children.Single(node => node.DebugName == action);
        UiRect bounds = button.GetAbsoluteBounds();
        Rect viewport = root.WidgetBounds;
        ScreenScales scale = app.Render.ScreenScales;
        var point = new InputPoint(
            (bounds.Center.X + viewport.X) * scale.ScaleRatioX + scale.TranslationX,
            (bounds.Center.Y + viewport.Y) * scale.ScaleRatioY + scale.TranslationY);
        input.Enqueue(InputEvent.Mouse(new InputMouseState(point, InputButtonState.Pressed, InputButtonState.Released, 0)));
        mouse = new InputMouseState(point, InputButtonState.Released, InputButtonState.Released, 0);
        input.Enqueue(InputEvent.Mouse(mouse));
    }

    private void Keys(params KeyCode[] keys)
    {
        keyboard = new InputKeyboardState(keys);
        input.Enqueue(InputEvent.Keyboard(keyboard));
    }

    private void StartDriving(RaceSession race, int seats)
    {
        startingCarPositions = Enumerable.Range(0, seats).Select(seat => race.InspectCar(seat).X).ToArray();
        if (seats == 1)
            Keys(KeyCode.Right);
        else
            Keys(KeyCode.Right, (KeyCode)'D');
    }

    private WindowCapture Capture(int width)
    {
        WindowCapture image = WindowCapture.Grab(host.WindowHandle);
        Check(image.Width == width && image.Height == height,
            $"Expected a {width}×{height} client, read {image.Width}×{image.Height}. Use a desktop large enough for the test window.");
        ScreenScales scale = app.Render.ScreenScales;
        float expectedScale = height / (float)FlipsideApp.Height;
        Check(Math.Abs(scale.ScaleRatioX - expectedScale) < 0.01f && Math.Abs(scale.ScaleRatioY - expectedScale) < 0.01f,
            $"The app must keep uniform scale {expectedScale:F3}. Actual scale is {scale.ScaleRatioX:F3}×{scale.ScaleRatioY:F3}.");
        return image;
    }

    private void CaptureRace(string name, int width, RaceSession race, int seats)
    {
        Check(race.Track == 1 && race.PlayerViews == seats, $"Wrong race for {name}.");
        for (int seat = 0; seat < seats; seat++)
            Check(Math.Abs(race.InspectCar(seat).X - startingCarPositions[seat]) > 0.5,
                $"Car {seat + 1} has not moved under scripted input. Keep the test window active while driving.");
        WindowCapture image = Capture(width);
        string path = Path.Combine(output, name + ".png");
        image.Save(path);
        Console.WriteLine($"{name} {width}×{height} game frame {race.Frame}, " +
            string.Join(", ", Enumerable.Range(0, seats).Select(seat =>
            {
                RaceView view = race.View(seat);
                return $"camera {seat + 1}=({view.ScrollX},{view.ScrollY})";
            })));

        CheckExtensions(image, name, seats);

        if (seats == 2)
        {
            int black = Enumerable.Range(0, width).Count(x => image[x, height / 2] == 0);
            Check(black >= width * 0.99, $"Only {black}/{width} pixels of the split divider are black in {path}.");
            Console.WriteLine($"  Split divider centerline: {black}/{width} black pixels");
        }
    }

    private void CaptureMenu(string name, int width)
    {
        WindowCapture image = Capture(width);
        image.Save(Path.Combine(output, name + ".png"));
        Console.WriteLine($"{name} {width}×{height}");
        CheckExtensions(image, name, panes: 1);
    }

    private void CheckExtensions(WindowCapture image, string name, int panes)
    {
        int wingWidth = (int)MathF.Floor(app.Render.ScreenScales.TranslationX);
        Check(wingWidth > 32, $"The original stage did not leave measurable side bands for {name}.");
        for (int pane = 0; pane < panes; pane++)
        {
            int paneHeight = height / panes;
            int top = paneHeight * pane + 42;
            int bottom = paneHeight * (pane + 1) - 12;
            CheckWing(image, name, pane, "left", 8, wingWidth - 8, top, bottom);
            CheckWing(image, name, pane, "right", image.Width - wingWidth + 8, image.Width - 8, top, bottom);
        }
    }

    private void FreezeAndResize(RaceSession race, int previousWidth, int width)
    {
        pausedFrame = race.Frame;
        paused = Capture(previousWidth);
        Keys();
        host.SetPreferredWindowSize(width, height);
    }

    private void VerifyResize(RaceSession race, int width, int seats)
    {
        Check(race.Frame == pausedFrame && race.PlayerViews == seats, "The paused race changed while resizing.");
        WindowCapture after = Capture(width);
        WindowCapture before = paused!;
        for (int seat = 0; seat < seats; seat++)
        {
            int top = seat * height / seats + 42;
            int bottom = (seat + 1) * height / seats - 16;
            var (ratio, shift) = MatchWorld(before, after, top, bottom);
            Console.WriteLine($"  Resize at frame {pausedFrame}, view {seat + 1}: {ratio:P2} matching foreground pixels, x offset {shift}.");
            if (ratio <= 0.75)
            {
                before.Save(Path.Combine(output, $"resize-{seats}p-before.png"));
                after.Save(Path.Combine(output, $"resize-{seats}p-after.png"));
                throw new InvalidOperationException("Foreground details did not retain size while resizing.");
            }
        }
        paused = null;
        if (seats == 1)
            Keys(KeyCode.Right);
        else
            Keys(KeyCode.Right, (KeyCode)'D');
    }

    private static (double Ratio, int Shift) MatchWorld(WindowCapture before, WindowCapture after, int top, int bottom)
    {
        // The skyline can move at a different rate from the track and the camera can clamp
        // at a track edge. Find one common screen-space translation for bright foreground
        // details, excluding the centered pause panel.
        WindowCapture narrow = before.Width < after.Width ? before : after;
        WindowCapture wide = before.Width < after.Width ? after : before;
        int growth = (wide.Width - narrow.Width) / 2;
        var samples = new List<(int X, int Y, int Color)>();
        for (int y = top; y < bottom; y += 3)
        {
            for (int x = 12; x < narrow.Width - 12; x += 3)
            {
                if (Math.Abs(x - narrow.Width / 2) < wide.Width / 7)
                    continue;
                int color = narrow[x, y];
                if ((color >> 16) > 105 || ((color >> 8) & 255) > 105 || (color & 255) > 150)
                    samples.Add((x, y, color));
            }
        }
        Check(samples.Count > 100, "The frozen window lacks foreground detail for comparing sizes.");
        int best = 0;
        int bestShift = 0;
        for (int shift = 0; shift <= 2 * growth; shift++)
        {
            int equal = 0;
            foreach (var sample in samples)
                if (ColorDistance(sample.Color, wide[sample.X + shift, sample.Y]) <= 20)
                    equal++;
            if (equal > best)
                (best, bestShift) = (equal, shift - growth);
        }
        return ((double)best / samples.Count, bestShift);
    }

    private static void CheckWing(WindowCapture image, string name, int seat, string side,
        int left, int right, int top, int bottom)
    {
        var colors = new HashSet<int>();
        int changed = 0;
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                int color = image[x, y];
                colors.Add(color);
                if (color != image[x + 1, y])
                    changed++;
            }
        }
        double edges = changed / (double)((right - left) * (bottom - top));
        Console.WriteLine($"  View {seat + 1} {side} extension: {colors.Count} RGB colors, {edges:P2} varying adjacent pixels.");
        Check(colors.Count >= 32 && edges >= 0.005, $"{name} view {seat + 1} {side} wing has no distinct rendered scenery.");
    }

    private static int ColorDistance(int left, int right) =>
        Math.Abs((left >> 16) - (right >> 16)) +
        Math.Abs(((left >> 8) & 255) - ((right >> 8) & 255)) +
        Math.Abs((left & 255) - (right & 255));

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
