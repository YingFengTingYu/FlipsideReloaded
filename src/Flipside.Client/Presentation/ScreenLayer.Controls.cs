using WindEngine;
using WindEngine.Graphics.Drawing;
using WindEngine.UI.Containers;
using WindEngine.UI.Controls;
using WindEngine.UI.Geometry;

namespace Flipside.Client.Presentation;

public sealed partial class ScreenLayer
{
    // The editable lobby survives a language change, while the menu layer is replaced.
    // Resolve the active layer when drawing and keep the original WindEngine controls.
    internal sealed class MenuPanel(Func<ScreenLayer> menu) : UiNineSlicePanelNode
    {
        protected override void DrawSelf(DrawingContext g)
        {
            Image = menu().assets.SampleFrame("#1408").Image;
            base.DrawSelf(g);
        }
    }

    internal sealed class MenuField(Func<ScreenLayer> menu) : UiTextInputNode
    {
        protected override void DrawSelf(DrawingContext g)
        {
            Color color = !Enabled ? new Color(255, 255, 255, 120) : IsFocused ? CursorColor : Color.White;
            menu().DrawControlFrame(g, "#1117", 0, GetAbsoluteBounds(), color);
            base.DrawSelf(g);
        }
    }

    internal sealed class MenuLabel(Func<ScreenLayer> menu, float scale = 1) : UiLabelNode
    {
        private readonly ControlCaption caption = new();

        protected override void DrawSelf(DrawingContext g) =>
            caption.Draw(menu(), g, Text, GetAbsoluteBounds(), Color.White, scale);
    }

    internal sealed class MenuButton(Func<ScreenLayer> menu) : UiButtonNode
    {
        private readonly ControlCaption caption = new();

        protected override void DrawSelf(DrawingContext g)
        {
            ScreenLayer layer = menu();
            var bounds = GetAbsoluteBounds();
            bool active = Enabled && (IsHovered || IsFocusVisible);
            Color tint = Enabled ? Color.White : new Color(255, 255, 255, 102);
            layer.DrawControlFrame(g, "#180", active ? 10 : 0, bounds, IsFocusVisible ? FocusColor : tint);
            caption.Draw(layer, g, Text, bounds.Deflate(new UiThickness(PanelCap, 0)), tint, 1);
        }
    }

    private void DrawControlFrame(DrawingContext g, string art, int index, UiRect bounds, Color tint)
    {
        var image = assets.SampleFrame(art, index).Image;
        // Position the artwork on whole pixels within the larger touch target.
        float left = MathF.Round(bounds.Left);
        float top = MathF.Floor(bounds.Center.Y - image.Height / 2f);
        DrawPanel(g, image, left, top, MathF.Round(bounds.Width), image.Height, PanelCap, tint);
    }

    private sealed class ControlCaption
    {
        private static readonly ScreenItem ButtonStyle = new("#180", 0, 0, Width: 338);
        private GlyphFont? font;
        private string? label;
        private float width;
        private LabelLayout? layout;

        public void Draw(ScreenLayer layer, DrawingContext g, string value, UiRect bounds, Color tint, float scale)
        {
            if (bounds.Width <= 0 || value.Length == 0)
                return;
            if (layout is null || font != layer.text || label != value || width != bounds.Width)
            {
                font = layer.text;
                label = value;
                width = bounds.Width;
                layout = font.Layout(value, ButtonStyle, width / scale);
            }
            var transform = Transform2D.CreateTranslation(MathF.Round(bounds.Center.X), MathF.Round(bounds.Center.Y) - 1)
                * Transform2D.CreateScale(scale);
            layout.Draw(g, transform, .5f, tint);
        }
    }
}
