using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine;
using WindEngine.UI.Geometry;

namespace Flipside.Client.Presentation;

public sealed partial class ScreenLayer
{
    private const int PanelCap = 12;

    private enum ArtworkLayout
    {
        Original,
        SolidBackground,
        ExtendPanel,
        ExtendTitleStrip,
    }

    private void ArrangeItems(UiTransform menu, UiRect menuClip, UiRect visible, UiRect safe,
        UiTransform cornerButtons, UiTransform transition, bool widescreen, bool tallScreen)
    {
        const float maximumMenuWidth = 860;
        float width = widescreen && menu.ScaleX > 0
            ? Math.Clamp(safe.Width / menu.ScaleX, Width, maximumMenuWidth)
            : Width;
        bool spread = width >= 630;
        bool levelMenu = ScreenName is "single" or "double";
        bool widerPanel = spread && (levelMenu || ScreenName == "mode");
        bool fillBackground = widescreen || tallScreen;
        var wideClip = new UiRect(safe.Left, menuClip.Top, safe.Width, menuClip.Height);

        foreach (ItemView view in views)
        {
            ScreenItem item = view.Item;
            if (item.Key == "transition")
            {
                view.SetLayout(transition, visible);
            }
            else if (item.Action is "music" or "sound" || (ScreenName == "race" && item.Action == "pause"))
            {
                view.SetLayout(cornerButtons, safe);
            }
            else if (fillBackground && item.Art is ("#1403" or "#131" or "#1399"))
            {
                view.SetLayout(menu, visible, ArtworkLayout.SolidBackground);
            }
            else if (widescreen && ScreenName == "title" && item.Art == "#1406")
            {
                view.SetLayout(menu, visible, ArtworkLayout.ExtendTitleStrip);
            }
            else if (widerPanel && item.Art == "#1408")
            {
                view.SetLayout(menu, wideClip, ArtworkLayout.ExtendPanel, width - Width);
            }
            else if (widerPanel && (levelMenu ? IsLevelEntry(item) : IsPlayerChoice(item)))
            {
                float x = Width / 2f + (item.X - Width / 2f) * (width / Width);
                view.SetLayout(MoveItem(menu, item, x, item.Y), wideClip);
            }
            else
            {
                view.SetLayout(menu, menuClip);
            }
        }
    }

    private static bool IsLevelEntry(ScreenItem item) =>
        item.Action?.StartsWith("level:", StringComparison.Ordinal) == true
        || item.Key?.StartsWith("score:", StringComparison.Ordinal) == true;

    private static bool IsPlayerChoice(ScreenItem item) =>
        item.Action is "single" or "double" || item.LabelKey is "menu.solo" or "menu.split";

    private static UiTransform MoveItem(UiTransform menu, ScreenItem item, float x, float y) => menu with
    {
        OffsetX = menu.OffsetX + (x - item.X) * menu.ScaleX,
        OffsetY = menu.OffsetY + (y - item.Y) * menu.ScaleY,
    };

    private static void DrawArtwork(DrawingContext graphics, SpriteFrame frame, Transform2D transform,
        UiRect clip, Color tint, ArtworkLayout layout, float extension)
    {
        if (layout == ArtworkLayout.Original)
        {
            frame.Draw(graphics, transform, tint);
            return;
        }
        if (tint.Alpha <= 0)
            return;

        Image image = frame.Image;
        if (layout == ArtworkLayout.SolidBackground)
        {
            var sample = new Rect(image.Width / 2, image.Height / 2, 1, 1);
            DrawRegion(graphics, image, sample, clip.Left, clip.Top, clip.Width, clip.Height, tint);
            return;
        }

        float left = transform.M02 + frame.OffsetX * transform.M00;
        float top = transform.M12 + frame.OffsetY * transform.M11;
        float height = image.Height * transform.M11;
        if (layout == ArtworkLayout.ExtendPanel && image.Width > 2 * PanelCap)
        {
            float capWidth = PanelCap * transform.M00;
            left -= extension * transform.M00 / 2;
            DrawPanel(graphics, image, left, top, (image.Width + extension) * transform.M00, height, capWidth, tint);
            return;
        }

        if (layout == ArtworkLayout.ExtendTitleStrip)
        {
            // The outside columns contain only the band and its rails.
            float right = left + image.Width * transform.M00;
            DrawRegion(graphics, image, new Rect(0, 0, 1, image.Height),
                clip.Left, top, left - clip.Left, height, tint);
            DrawRegion(graphics, image, new Rect(image.Width - 1, 0, 1, image.Height),
                right, top, clip.Right - right, height, tint);
        }
        frame.Draw(graphics, transform, tint);
    }

    // The menu panels, fields and buttons all have a uniform middle and rounded ends.
    private static void DrawPanel(DrawingContext graphics, Image image, float left, float top,
        float width, float height, float capWidth, Color tint)
    {
        capWidth = Math.Min(capWidth, width * .5f);
        DrawRegion(graphics, image, new Rect(0, 0, PanelCap, image.Height), left, top, capWidth, height, tint);
        DrawRegion(graphics, image, new Rect(PanelCap, 0, image.Width - 2 * PanelCap, image.Height),
            left + capWidth, top, width - 2 * capWidth, height, tint);
        DrawRegion(graphics, image, new Rect(image.Width - PanelCap, 0, PanelCap, image.Height),
            left + width - capWidth, top, capWidth, height, tint);
    }

    private static void DrawRegion(DrawingContext graphics, Image image, Rect source,
        float x, float y, float width, float height, Color tint)
    {
        if (width <= 0 || height <= 0)
            return;

        var transform = new Transform2D(
            width / source.Width, 0, graphics.TransX + x + width / 2,
            0, height / source.Height, graphics.TransY + y + height / 2,
            0, 0, 1);
        graphics.BltMatrix(image, ref transform, graphics.ClippingRectangle, tint, graphics.DrawMode, source);
    }
}
