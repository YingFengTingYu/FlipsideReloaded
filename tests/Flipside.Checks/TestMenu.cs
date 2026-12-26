using Flipside.Client;
using WindEngine;
using WindEngine.App.Storage;
using WindEngine.Input;

internal static class TestMenu
{
    public static FlipsideApp Create(IRegistry registry, TestInput input, string language = "en")
    {
        var app = new FlipsideApp(new(new HeadlessGraphicsDriver(new TestDisplay(550, 400)), input, registry, _ => { })
        {
            SystemLanguageProvider = () => language
        });
        app.Resize(550, 400, 550, 400);
        app.Initialize();
        app.Tick(TimeSpan.FromMilliseconds(40));
        return app;
    }

    public static void ClickMenu(FlipsideApp app, TestInput input, string name)
    {
        var center = LayoutChecks.FindMenuNode(app, name).Bounds.Center;
        Click(app, input, center.X, center.Y);
    }

    public static void Click(FlipsideApp app, TestInput input, float x, float y)
    {
        var position = new InputPoint(x, y);
        input.Enqueue(InputEvent.Mouse(new(position, InputButtonState.Pressed, InputButtonState.Released, 0)));
        input.Enqueue(InputEvent.Mouse(new(position, InputButtonState.Released, InputButtonState.Released, 0)));
        app.Tick(TimeSpan.FromMilliseconds(40));
        app.Tick(TimeSpan.FromMilliseconds(40));
    }
}
