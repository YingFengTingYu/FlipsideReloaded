using WindEngine.Graphics.Rendering;
using WindEngine.Input;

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
