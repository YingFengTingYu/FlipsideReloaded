using WindEngine;
using WindEngine.UI.Core;
using WindEngine.UI.Geometry;

namespace Flipside.Client.Presentation;

/// <summary>Window and safe-area bounds in the original stage's logical coordinates.</summary>
internal readonly record struct GameViewport(UiRect Bounds, UiRect Safe)
{
    private static readonly UiRect Stage = new(0, 0, RaceRenderer.Width, RaceRenderer.Height);
    public static GameViewport Original { get; } = new(Stage, Stage);

    // A pane renders whole logical pixels. Round both edges out to also cover partial
    // pixels at odd window sizes. Insets position the HUD independently of the world.
    public Rect RaceBounds
    {
        get
        {
            int left = Math.Min(0, (int)MathF.Floor(Bounds.Left));
            int top = Math.Min(0, (int)MathF.Floor(Bounds.Top));
            return new(left, top,
                Math.Max(RaceRenderer.Width, (int)MathF.Ceiling(Bounds.Right)) - left,
                Math.Max(RaceRenderer.Height, (int)MathF.Ceiling(Bounds.Bottom)) - top);
        }
    }

    public Rect Divider
    {
        get
        {
            Rect world = RaceBounds;
            int gap = RaceRenderer.SecondPaneY - RaceRenderer.SplitHeight;
            return new(world.X, world.Y + (world.Height - gap) / 2, world.Width, gap);
        }
    }

    public Rect GetRacePane(int seat, bool split)
    {
        Rect world = RaceBounds;
        if (!split)
            return world;
        Rect divider = Divider;
        int lowerTop = divider.Y + divider.Height;
        return seat == 0 ? new(world.X, world.Y, world.Width, divider.Y - world.Y)
            : new(world.X, lowerTop, world.Width, world.Y + world.Height - lowerTop);
    }

    public static GameViewport From(UiServices ui)
    {
        if (!UiViewport.TryGetCurrentScreenBounds(ui, out UiRect visible))
            return Original;

        UiRect safe = ui.SafeAreaBounds;
        float left = Math.Clamp(safe.Left, visible.Left, visible.Right);
        float top = Math.Clamp(safe.Top, visible.Top, visible.Bottom);
        float right = Math.Clamp(safe.Right, left, visible.Right);
        float bottom = Math.Clamp(safe.Bottom, top, visible.Bottom);
        return new(visible, new UiRect(left, top, right - left, bottom - top));
    }

    public UiRect GetSafePane(int seat, bool split)
    {
        if (!split)
            return Safe;
        Rect pane = GetRacePane(seat, split);
        float top = Math.Clamp(pane.Y, Safe.Top, Safe.Bottom);
        float bottom = Math.Clamp(pane.Y + pane.Height, top, Safe.Bottom);
        return new UiRect(Safe.X, top, Safe.Width, bottom - top);
    }

    public static float HudScale(UiRect safe) =>
        Math.Clamp(Math.Min(safe.Width / RaceRenderer.Width, safe.Height / 90f), 0, 1);

    public static UiTransform CornerButtonTransform(UiRect safe)
    {
        float scale = 2 * HudScale(safe);
        // Scale around the right edge and keep the original top padding.
        return new(safe.Right - RaceRenderer.Width * scale, safe.Top - 5 * scale, scale, scale);
    }

    public static UiRect TouchPlayArea(UiRect safe, UiRect pane)
    {
        // The tallest audio button ends at y=25 in the authored layout.
        float buttonsBottom = CornerButtonTransform(safe).TransformPoint(new(0, 25)).Y;
        float hudHeight = Math.Max(32 * HudScale(pane), buttonsBottom - pane.Top);
        return pane.Deflate(new UiThickness(0, hudHeight, 0, 0));
    }
}
