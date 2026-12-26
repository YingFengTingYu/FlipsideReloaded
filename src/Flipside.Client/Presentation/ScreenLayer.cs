using WindEngine.Graphics.Drawing;
using System.Text;
using System.Text.Json;
using WindEngine;
using WindEngine.Fonts;
using WindEngine.UI.Controls;
using WindEngine.UI.Core;
using WindEngine.UI.Geometry;
using WindEngine.UI.Input;
using WindEngine.UI.Layout;

namespace Flipside.Client.Presentation;

public sealed record ScreenItem(
    string Art,
    float X,
    float Y,
    string? Label = null,
    string? Action = null,
    int? Over = null,
    float Width = 0,
    float Height = 0,
    float Scale = 1,
    string? Align = null,
    string? Key = null,
    Transform2D? Matrix = null,
    Color? Tint = null,
    float Opacity = 1,
    float LabelX = 0,
    float LabelY = 0,
    float? LabelScale = null,
    Rect? Clip = null,
    bool NativeLabel = false,
    bool NativeButton = false,
    string? LabelKey = null,
    string? AccessibleName = null,
    bool Arcade = false
)
{
    // The fixed-width race dialogs also use #180, with their own caption layout.
    internal bool IsResizableWhiteButton => Art == "#180" && Width > 0;
    internal bool UsesMenuButtonStyle => Art is "#258" or "#262" || IsResizableWhiteButton;
}

public readonly record struct ScreenItemOverride(
    string? Label = null,
    bool? Disabled = null,
    int? Frame = null,
    int? Over = null,
    bool? Visible = null,
    string? AccessibleName = null
);

/// <summary>Renders authored screen layouts with native WindEngine focus and input routing.</summary>
public sealed partial class ScreenLayer : IDisposable
{
    public const int Width = 550;
    public const int Height = 400;
    private readonly UiManager ui;
    private readonly AssetBank assets;
    private readonly Action<string> activate;
    private readonly GlyphFont text;
    private readonly Dictionary<string, ScreenItem[]> screens;
    private UiRootHandle? handle;
    private Viewport? viewport;
    private GameViewport gameViewport = GameViewport.Original;
    private ItemView[] views = [];
    private Func<ScreenItem, ScreenItemOverride>? overrides;
    private float fade;
    private bool disposed;

    public ScreenLayer(
        UiManager ui,
        AssetBank assets,
        Stream layouts,
        Action<string> activate,
        Font? fallbackFont = null,
        Localization? localization = null,
        Font? displayFont = null
    )
    {
        this.ui = ui;
        this.assets = assets;
        this.activate = activate;
        text = new GlyphFont(assets, fallbackFont, displayFont, localization?.Culture == "zh-Hans");
        screens = ReadLayouts(layouts, localization);
    }

    public string? ScreenName { get; private set; }

    /// <summary>Opacity of the black overlay laid over the current viewport.</summary>
    public float Fade
    {
        get => fade;
        set
        {
            fade = float.IsNaN(value) ? 0 : Math.Clamp(value, 0, 1);
            if (viewport is not null)
            {
                viewport.Fade = fade;
            }
        }
    }

    public void Show(string? screenName, Func<ScreenItem, ScreenItemOverride>? overrideItem = null)
        => Show(screenName, overrideItem, null);

    internal void Show(string? screenName, Func<ScreenItem, ScreenItemOverride>? overrideItem,
        Func<ScreenItem[], ScreenItem[]>? layout, UiNode? preview = null, ScreenItem? notice = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (screenName is null)
        {
            Hide();
            return;
        }
        if (screenName == ScreenName)
        {
            overrides = overrideItem;
            Refresh();
            return;
        }

        if (!screens.TryGetValue(screenName, out var items))
        {
            throw new KeyNotFoundException($"Unknown screen '{screenName}'.");
        }
        if (layout is not null)
            items = layout(items);
        if (notice is not null)
            items = [.. items, notice];
        // The race uses Start/Select directly, and has no focusable menu.
        var nextViewport = new Viewport(screenName is "race" or "title" or "mtv" or "nitrome" ? null : activate)
            { Layout = UiLayoutSpec.Fill(), Fade = fade, Preview = preview };
        var nextViews = new ItemView[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            var view = new ItemView(this, items[i], i, screenName == "race");
            view.Update(overrideItem?.Invoke(items[i]) ?? default);
            nextViews[i] = view;
            nextViewport.AddChild(view.Node);
        }
        // Keep the interactive layout preview above the authored panel.
        if (preview is not null)
            nextViewport.AddChild(preview);

        Hide();
        var root = new UiRoot(nextViewport)
        {
            AutoUpdateViewportFromScreen = false,
            DrawWithManager = true,
            UpdateWithManager = true,
            BlocksPointerInput = true,
        };
        handle = ui.AddRoot(root);
        viewport = nextViewport;
        views = nextViews;
        overrides = overrideItem;
        ScreenName = screenName;
        ArrangeViewport(nextViewport, handle);
        handle.FocusDefault();
    }

    public void Refresh()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (handle is null)
        {
            return;
        }

        foreach (var view in views)
        {
            view.Update(overrides?.Invoke(view.Item) ?? default);
        }
        Rect bounds = handle.Root.WidgetBounds;
        handle.Root.UpdateViewport(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        RefreshFocus(handle.InputRouter);
    }

    internal void SetViewport(GameViewport value)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (gameViewport == value)
            return;

        gameViewport = value;
        if (handle is { } root && viewport is { } content)
        {
            root.InputRouter.CancelAllPointers(UiPointerKind.Mouse);
            root.InputRouter.CancelAllPointers(UiPointerKind.Touch);
            root.InputRouter.CancelAllPointers(UiPointerKind.Pen);
            ArrangeViewport(content, root);
        }
    }

    private void ArrangeViewport(Viewport content, UiRootHandle root)
    {
        UiRect visible = gameViewport.Bounds;
        UiRect safe = gameViewport.Safe;
        int left = (int)MathF.Floor(visible.Left);
        int top = (int)MathF.Floor(visible.Top);
        int right = (int)MathF.Ceiling(visible.Right);
        int bottom = (int)MathF.Ceiling(visible.Bottom);
        var visibleInRoot = visible.Offset(-left, -top);
        var safeInRoot = safe.Offset(-left, -top);
        content.VisibleBounds = visibleInRoot;
        bool widescreen = visible.Width > Width + 1;
        bool tallScreen = visible.Height > Height + 1;
        content.DimBackground = (widescreen || tallScreen) && ScreenName is not ("race" or "mtv" or "nitrome");

        var design = new UiRect(0, 0, Width, Height);
        float menuScale = Math.Clamp(Math.Min(safe.Width / Width, safe.Height / Height), 0, 1);
        float menuWidth = Width * menuScale;
        float menuHeight = Height * menuScale;
        float centerX = widescreen || tallScreen ? safe.Center.X : Width / 2f;
        float centerY = tallScreen ? safe.Center.Y : Height / 2f;
        float menuX = Math.Clamp(centerX - menuWidth / 2, safe.Left,
            safe.Left + Math.Max(0, safe.Width - menuWidth));
        float menuY = Math.Clamp(centerY - menuHeight / 2, safe.Top,
            safe.Top + Math.Max(0, safe.Height - menuHeight));
        var menu = new UiTransform(menuX - left, menuY - top, menuScale, menuScale);
        UiRect menuClip = Intersect(menu.TransformRect(design), safeInRoot);
        if (content.Preview is { } preview)
        {
            UiRect area = menu.TransformRect(new UiRect(24, 87, 502, 220));
            preview.Layout = UiLayoutSpec.Absolute(area.X, area.Y, area.Width, area.Height);
        }

        var cornerButtons = GameViewport.CornerButtonTransform(safeInRoot);
        var transition = new UiTransform(visibleInRoot.Left, visibleInRoot.Top,
            visible.Width / Width, visible.Height / Height);
        ArrangeItems(menu, menuClip, visibleInRoot, safeInRoot, cornerButtons, transition, widescreen, tallScreen);

        root.Root.UpdateViewport(left, top, right - left, bottom - top);
        RefreshFocus(root.InputRouter);
    }

    private static void RefreshFocus(UiInputRouter router)
    {
        if (!router.CanFocus(router.FocusedNode))
        {
            router.SetFocus(null);
            router.FocusDefault();
        }
    }

    private static UiRect Intersect(UiRect a, UiRect b)
    {
        float left = Math.Max(a.Left, b.Left);
        float top = Math.Max(a.Top, b.Top);
        return new UiRect(left, top, Math.Max(0, Math.Min(a.Right, b.Right) - left),
            Math.Max(0, Math.Min(a.Bottom, b.Bottom) - top));
    }

    public void Hide()
    {
        handle?.Dispose();
        handle = null;
        viewport = null;
        views = [];
        overrides = null;
        ScreenName = null;
    }

    public void Dispose()
    {
        if (!disposed)
        {
            Hide();
            disposed = true;
        }
    }

    private static Dictionary<string, ScreenItem[]> ReadLayouts(Stream stream, Localization? localization)
    {
        using var json = JsonDocument.Parse(stream);
        var result = new Dictionary<string, ScreenItem[]>(StringComparer.Ordinal);
        foreach (var screen in json.RootElement.EnumerateObject())
        {
            var items = new ScreenItem[screen.Value.GetArrayLength()];
            int i = 0;
            foreach (var value in screen.Value.EnumerateArray())
            {
                // Some English captions are entire sprites. Replace only the caption,
                // keeping its original artwork in the English layout.
                var caption = ReadOptional(value, "caption");
                string? captionKey = caption?.GetProperty("key").GetString();
                if (localization?.Culture == "zh-Hans" && caption is { } position && captionKey is not null)
                {
                    items[i++] = new ScreenItem("", Number(position, "x"), Number(position, "y"),
                        Label: localization.Translate(captionKey), Key: captionKey, LabelScale: Number(position, "scale", 1),
                        NativeLabel: true);
                    continue;
                }
                string? labelKey = String(value, "labelKey");
                string? accessKey = String(value, "accessKey") ?? captionKey;
                float scale = Number(value, "scale", 1);
                float? labelScale = ReadOptional(value, "labelScale") is { } size
                    ? Finite(size, "labelScale")
                    : null;
                if (scale <= 0 || labelScale <= 0)
                {
                    throw new InvalidDataException(
                        $"Invalid scale in screen '{screen.Name}' item {i}."
                    );
                }
                items[i++] = new ScreenItem(
                    String(value, "art") ?? "",
                    Number(value, "x"),
                    Number(value, "y"),
                    labelKey is not null && localization is not null ? localization.Translate(labelKey) : String(value, "label"),
                    String(value, "action"),
                    value.TryGetProperty("over", out var over)
                    && over.ValueKind != JsonValueKind.Null
                        ? over.GetInt32()
                        : null,
                    Number(value, "width"),
                    Number(value, "height"),
                    scale,
                    String(value, "align"),
                    String(value, "key") ?? captionKey,
                    ReadMatrix(value),
                    ReadTint(value),
                    Number(value, "opacity", 1),
                    Number(value, "labelX"),
                    Number(value, "labelY"),
                    labelScale,
                    ReadClip(value),
                    value.TryGetProperty("nativeLabel", out var nativeLabel) && nativeLabel.GetBoolean(),
                    value.TryGetProperty("nativeButton", out var nativeButton) && nativeButton.GetBoolean(),
                    labelKey,
                    accessKey is not null ? localization?.Translate(accessKey) : null,
                    value.TryGetProperty("arcade", out var arcade) && arcade.GetBoolean()
                );
            }
            result.Add(screen.Name, items);
        }
        return result;
    }

    private static string? String(JsonElement value, string name) =>
        value.TryGetProperty(name, out var field) ? field.GetString() : null;

    private static Rect? ReadClip(JsonElement value)
    {
        if (!value.TryGetProperty("clip", out var clip))
            return null;
        var bounds = clip.EnumerateArray().Select(v => (int)Math.Round(v.GetDouble())).ToArray();
        return new Rect(bounds[0], bounds[1], bounds[2], bounds[3]);
    }

    private static JsonElement? ReadOptional(JsonElement value, string name)
    {
        return value.TryGetProperty(name, out var field) && field.ValueKind != JsonValueKind.Null
            ? field
            : null;
    }

    private static float Number(JsonElement value, string name, float fallback = 0) =>
        ReadOptional(value, name) is { } field ? Finite(field, name) : fallback;

    private static float Finite(JsonElement value, string name)
    {
        if (
            value.ValueKind != JsonValueKind.Number
            || !value.TryGetSingle(out float number)
            || !float.IsFinite(number)
        )
        {
            throw new InvalidDataException($"Screen property '{name}' must be finite.");
        }
        return number;
    }

    private static Transform2D? ReadMatrix(JsonElement value)
    {
        if (ReadOptional(value, "matrix") is not { } matrix)
        {
            return null;
        }
        if (matrix.ValueKind != JsonValueKind.Array || matrix.GetArrayLength() != 6)
        {
            throw new InvalidDataException("A screen matrix requires [a,b,c,d,tx,ty].");
        }
        return new Transform2D(
            Finite(matrix[0], "matrix"),
            Finite(matrix[2], "matrix"),
            Finite(matrix[4], "matrix"),
            Finite(matrix[1], "matrix"),
            Finite(matrix[3], "matrix"),
            Finite(matrix[5], "matrix"),
            0,
            0,
            1
        );
    }

    private static Color? ReadTint(JsonElement value)
    {
        if (ReadOptional(value, "tint") is not { } tint)
        {
            return null;
        }
        if (tint.ValueKind != JsonValueKind.Array || tint.GetArrayLength() != 4)
        {
            throw new InvalidDataException("A screen tint requires four RGBA bytes.");
        }
        return new Color(
            tint[0].GetByte(),
            tint[1].GetByte(),
            tint[2].GetByte(),
            tint[3].GetByte()
        );
    }

    private sealed class Viewport(Action<string>? navigate) : UiNode
    {
        public UiNode? Preview { get; init; }
        public float Fade { get; set; }
        public UiRect VisibleBounds { get; set; }
        public bool DimBackground { get; set; }

        protected override bool OnCommand(UiInputRouter inputRouter, UiCommand command)
        {
            if (navigate is null || command is not (UiCommand.Back or UiCommand.Cancel))
                return base.OnCommand(inputRouter, command);
            navigate("back");
            return true;
        }

        protected override void DrawChildren(DrawingContext g)
        {
            using (var scope = g.Borrow())
            {
                DrawingContext clipped = scope.Graphics;
                UiRect visible = VisibleBounds;
                clipped.ClipRect(visible.X, visible.Y, visible.Width, visible.Height);
                Rect bounds = GetAbsoluteBounds().ToRect();
                if (DimBackground)
                {
                    clipped.DrawMode = DrawMode.Normal;
                    clipped.Color = new Color(0, 0, 0, 72);
                    clipped.FillRect(bounds);
                }
                base.DrawChildren(clipped);
                if (Fade > 0)
                {
                    clipped.DrawMode = DrawMode.Normal;
                    clipped.Color = new Color(0, 0, 0, (int)MathF.Round(Fade * 255));
                    clipped.FillRect(bounds);
                }
            }
        }
    }

    private sealed class ItemView
    {
        private readonly ScreenLayer layer;
        private SpriteFrame? normal;
        private SpriteFrame? hovered;
        private LabelLayout? text;
        private int? frame;
        private int? over;
        private string label = "";
        private UiRect? hitBounds;
        private UiRect authoredHitBounds;
        private FRect localHitBounds;
        private UiTransform viewportTransform;
        private UiRect viewportClip;
        private UiRect itemClip;
        private ArtworkLayout artworkLayout;
        private float panelExtension;
        private Transform2D displaySpriteTransform;
        private Transform2D displayLabelTransform;
        private readonly float alignment;
        private readonly float labelScale;
        private readonly Transform2D placement;
        private readonly Transform2D spriteTransform;
        private readonly Transform2D labelTransform;
        private readonly double determinant;

        private readonly bool onlyPointer;

        public ItemView(ScreenLayer layer, ScreenItem item, int index, bool onlyPointer)
        {
            this.layer = layer;
            this.onlyPointer = onlyPointer;
            Item = item;
            placement = item.Matrix ?? Transform2D.Identity;
            placement.M02 += item.X;
            placement.M12 += item.Y;
            determinant =
                (double)placement.M00 * placement.M11 - (double)placement.M01 * placement.M10;
            labelScale = item.LabelScale ?? item.Scale;
            spriteTransform = placement * Transform2D.CreateScale(item.Scale);
            labelTransform =
                placement
                * Transform2D.CreateTranslation(item.LabelX, item.LabelY)
                * Transform2D.CreateScale(labelScale);
            alignment = item.Align?.ToLowerInvariant() switch
            {
                "left" => 0,
                "right" => 1,
                _ => .5f,
            };
            if (item.Action is { Length: > 0 } action)
            {
                Node = new AuthoredButton(this)
                {
                    AccessibleName = action,
                    DebugName = item.Key ?? action,
                    Activated = _ => layer.activate(action),
                };
                Node.Navigation.TabIndex = index;
            }
            else
            {
                Node = new Decoration(this)
                {
                    DebugName = item.Key ?? item.Art,
                    HitTestMode = UiHitTestMode.None,
                };
            }
        }

        public ScreenItem Item { get; }
        public UiNode Node { get; }

        public void Update(ScreenItemOverride state)
        {
            int nextFrame = state.Frame ?? 0;
            if (frame != nextFrame)
            {
                frame = nextFrame;
                normal = Sample(nextFrame);
            }
            int nextOver = state.Over ?? Item.Over ?? -1;
            if (over != nextOver)
            {
                over = nextOver;
                hovered = nextOver >= 0 ? Sample(nextOver) : null;
            }

            string nextLabel = state.Label ?? Item.Label ?? "";
            if (nextLabel != label)
            {
                label = nextLabel;
                // Keep long captions clear of both rounded ends of the button.
                float available = float.PositiveInfinity;
                if ((Item.UsesMenuButtonStyle || Item.Arcade) && normal is not null)
                {
                    float width = Item.Width > 0 ? Item.Width : (float)NormalArtBounds().Width;
                    available = (width - 2 * PanelCap) / labelScale;
                }
                text = label.Length == 0 ? null : layer.text.Layout(label, Item, available);
            }
            Node.AccessibleName = state.AccessibleName ?? Item.AccessibleName ?? (label.Length == 0 ? Item.Action ?? "" : label);
            Node.Visible = state.Visible ?? true;
            Node.Enabled = !(state.Disabled ?? false);
            if (Node is not UiButtonNode)
            {
                return;
            }

            FRect area = NormalArtBounds();
            if (text is { } layout)
            {
                float textWidth = layout.Width * labelScale;
                float textHeight = layout.Height * labelScale;
                var textBounds = new FRect(
                    Item.LabelX - textWidth * alignment,
                    Item.LabelY - textHeight * .5f,
                    textWidth,
                    textHeight
                );
                area = area.IsEmpty() ? textBounds : area.Union(textBounds);
            }
            if (Item.Width > 0)
            {
                area.X = -Item.Width * .5;
                area.Width = Item.Width;
            }
            if (Item.Height > 0)
            {
                area.Y = -Item.Height * .5;
                area.Height = Item.Height;
            }
            localHitBounds = area;
            authoredHitBounds = TransformBounds(area);
            UpdateHitLayout();
            Node.Focusable =
                !onlyPointer
                && determinant != 0
                && !area.IsEmpty()
                && authoredHitBounds.Width > 0
                && authoredHitBounds.Height > 0;
        }

        public void SetLayout(UiTransform transform, UiRect clip,
            ArtworkLayout nextArtworkLayout = ArtworkLayout.Original, float nextPanelExtension = 0)
        {
            if (Item.UsesMenuButtonStyle && Item.Width > 0 && normal is { } button)
            {
                // Move each cap by whole pixels so thin borders stay sharp even for odd hit widths.
                nextPanelExtension = 2 * MathF.Round((Item.Width / Item.Scale - button.Image.Width) / 2);
                if (nextPanelExtension != 0)
                    nextArtworkLayout = ArtworkLayout.ExtendPanel;
            }
            if (viewportTransform == transform && viewportClip == clip
                && artworkLayout == nextArtworkLayout && panelExtension == nextPanelExtension)
                return;

            viewportTransform = transform;
            viewportClip = clip;
            artworkLayout = nextArtworkLayout;
            panelExtension = nextPanelExtension;
            itemClip = Item.Clip is { } authoredClip
                ? Intersect(clip, transform.TransformRect(new UiRect(
                    authoredClip.X, authoredClip.Y, authoredClip.Width, authoredClip.Height)))
                : clip;
            var matrix = Transform2D.CreateTranslation(transform.OffsetX, transform.OffsetY)
                * Transform2D.CreateScale(transform.ScaleX, transform.ScaleY);
            displaySpriteTransform = matrix * spriteTransform;
            displayLabelTransform = matrix * labelTransform;
            UpdateHitLayout();
        }

        private void UpdateHitLayout()
        {
            if (Node is not UiButtonNode)
                return;

            UiRect bounds = Intersect(viewportTransform.TransformRect(authoredHitBounds), itemClip);
            if (bounds != hitBounds)
            {
                hitBounds = bounds;
                Node.Layout = UiLayoutSpec.Absolute(
                    bounds.X,
                    bounds.Y,
                    bounds.Width,
                    bounds.Height
                );
            }
        }

        private FRect NormalArtBounds() =>
            normal is { } sprite
                ? new FRect(
                    sprite.OffsetX * Item.Scale,
                    sprite.OffsetY * Item.Scale,
                    sprite.Image.Width * Item.Scale,
                    sprite.Image.Height * Item.Scale
                )
                : FRect.Empty;

        private UiRect TransformBounds(FRect area)
        {
            var topLeft = placement.Transform(new Vector2((float)area.X, (float)area.Y));
            var topRight = placement.Transform(
                new Vector2((float)(area.X + area.Width), (float)area.Y)
            );
            var bottomLeft = placement.Transform(
                new Vector2((float)area.X, (float)(area.Y + area.Height))
            );
            var bottomRight = placement.Transform(
                new Vector2((float)(area.X + area.Width), (float)(area.Y + area.Height))
            );
            float left = MathF.Min(
                MathF.Min(topLeft.X, topRight.X),
                MathF.Min(bottomLeft.X, bottomRight.X)
            );
            float right = MathF.Max(
                MathF.Max(topLeft.X, topRight.X),
                MathF.Max(bottomLeft.X, bottomRight.X)
            );
            float top = MathF.Min(
                MathF.Min(topLeft.Y, topRight.Y),
                MathF.Min(bottomLeft.Y, bottomRight.Y)
            );
            float bottom = MathF.Max(
                MathF.Max(topLeft.Y, topRight.Y),
                MathF.Max(bottomLeft.Y, bottomRight.Y)
            );
            return new UiRect(left, top, right - left, bottom - top);
        }

        private bool Contains(UiPoint point)
        {
            if (determinant == 0 || localHitBounds.IsEmpty() || !itemClip.Contains(point))
            {
                return false;
            }
            double x = ((double)point.X - viewportTransform.OffsetX) / viewportTransform.ScaleX - placement.M02;
            double y = ((double)point.Y - viewportTransform.OffsetY) / viewportTransform.ScaleY - placement.M12;
            return localHitBounds.Contains(
                (placement.M11 * x - placement.M01 * y) / determinant,
                (placement.M00 * y - placement.M10 * x) / determinant
            );
        }

        private SpriteFrame? Sample(int index) =>
            Item.Art.Length > 0 && layer.assets.TrySampleFrame(Item.Art, index, out var value)
                ? value
                : null;

        public void Draw(DrawingContext g, bool isHovered, bool isFocusVisible)
        {
            if (itemClip.Width <= 0 || itemClip.Height <= 0)
                return;

            FRect previous = g.ClippingRectangle;
            try
            {
                g.ClipRect(itemClip.X, itemClip.Y, itemClip.Width, itemClip.Height);
                DrawItem(g, isHovered, isFocusVisible);
            }
            finally
            {
                g.ClippingRectangle = previous;
            }
        }

        private void DrawItem(DrawingContext g, bool isHovered, bool isFocusVisible)
        {
            bool active = Node.Enabled && (isHovered || isFocusVisible);
            float opacity = Math.Clamp(Item.Opacity, 0, 1);
            if (!Node.Enabled && (Item.UsesMenuButtonStyle || Item.Arcade))
                opacity *= .4f;
            Color tint = Item.Tint ?? Color.White;
            tint = new Color(
                tint.Red,
                tint.Green,
                tint.Blue,
                (int)MathF.Round(opacity * tint.Alpha)
            );
            var sprite = active ? hovered ?? normal : normal;
            if (Item.NativeButton)
            {
                g.Color = !Node.Enabled ? new Color(30, 36, 54) : active ? new Color(52, 78, 105) : new Color(33, 91, 100);
                g.FillRect(Node.GetAbsoluteBounds().ToRect());
            }
            if (sprite is SpriteFrame frame)
            {
                var previousMode = g.DrawMode;
                bool screenBlend = Item.Key == "intro-trails";
                if (screenBlend)
                    g.DrawMode = DrawMode.Screen;
                DrawArtwork(g, frame, displaySpriteTransform, itemClip, tint, artworkLayout, panelExtension);
                if (screenBlend)
                    g.DrawMode = previousMode;
            }
            if (Item.Key == "notice" && text is { } message)
            {
                var box = new UiRect(Item.X - message.Width / 2 - 12, Item.Y - message.Height / 2 - 6,
                    message.Width + 24, message.Height + 12);
                g.Color = new Color(12, 19, 34, 224);
                g.FillRect(viewportTransform.TransformRect(box).ToRect());
            }
            text?.Draw(g, displayLabelTransform, alignment, tint);
            if (isFocusVisible || (active && hovered is null))
            {
                g.Color = isFocusVisible ? new Color(255, 233, 148) : new Color(255, 255, 255, 140);
                g.DrawRect(Node.GetAbsoluteBounds().ToRect());
            }
        }

        private sealed class AuthoredButton(ItemView view) : UiButtonNode
        {
            protected override bool ContainsPoint(UiPoint point) => view.Contains(point);

            protected override bool OnPointerEvent(UiInputRouter inputRouter, UiPointerEvent e) =>
                base.OnPointerEvent(
                    inputRouter,
                    e.Phase == UiPointerPhase.Up && !ContainsPoint(e.Position)
                        ? e with
                        {
                            Phase = UiPointerPhase.Cancel,
                        }
                        : e
                );

            protected override void DrawSelf(DrawingContext g) => view.Draw(g, IsHovered, IsFocusVisible);
        }

        private sealed class Decoration(ItemView view) : UiNode
        {
            protected override void DrawSelf(DrawingContext g) => view.Draw(g, false, false);
        }
    }

    private sealed class GlyphFont(AssetBank assets, Font? fallback, Font? display, bool chinese)
    {
        public const float DisplayScaleX = 1.06f;
        public const float DisplayScaleY = .69f;
        private const float LineGap = 3;
        private const float LetterGap = 0;
        private const float SpaceWidth = 7;
        private const float ButtonSpaceWidth = 12;
        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 .?,-!:'";
        private readonly Dictionary<Rune, SpriteFrame?> glyphs = [];
        private (float Top, float Height)? metrics;

        public LabelLayout Layout(string label, ScreenItem item, float available)
        {
            // Title and settings buttons share the same glyphs and nominal size.
            bool styled = display is not null && (item.NativeLabel
                ? item.Arcade : chinese && (item.UsesMenuButtonStyle || item.Arcade || item.LabelKey is not null));
            if (styled && !chinese)
                label = label.ToUpperInvariant();
            string[] lines = label.Replace("\r", "").Split('\n');
            Font? font = styled ? display : item.NativeLabel ? fallback : null;
            float sx = styled ? (item.Arcade ? .82f : DisplayScaleX) : 1;
            float sy = styled ? DisplayScaleY : 1;
            Font? symbols = item.UsesMenuButtonStyle ? display : null;
            var (top, lineHeight) = font is not null ? (0f, (float)font.GetHeight()) : (metrics ??= MeasureFont());
            float? baseline = null;
            // The 23-pixel white button needs room for the stroke and a gap on both sides.
            if (item.IsResizableWhiteButton && lines.Length == 1 && font is TrueTypeFont face)
            {
                Rect ink = face.GetRenderBounds(label);
                if (ink.Height > 0)
                {
                    lineHeight = ink.Height;
                    baseline = -ink.Y;
                    sy = Math.Min(sy, 19f / ink.Height);
                }
            }
            else if (item.IsResizableWhiteButton && font is null)
            {
                // Keep the sprite alphabet on whole pixels, including the taller B.
                top = MathF.Floor(top + lineHeight * .5f) - lineHeight * .5f;
            }
            var rows = new LabelRow[lines.Length];
            for (int i = 0; i < lines.Length; i++)
            {
                rows[i] = font is not null
                    ? new LabelRow([], lines[i], font.StringWidth(lines[i]), lineHeight, baseline)
                    : LayoutRow(lines[i], top, symbols, item.IsResizableWhiteButton);
                lineHeight = Math.Max(lineHeight, rows[i].Height);
                if (available > 0 && rows[i].Width * sx > available)
                    sx = available / rows[i].Width;
            }
            return new LabelLayout(rows, lineHeight, LineGap, font ?? symbols ?? fallback, sx, sy);
        }

        private LabelRow LayoutRow(string line, float top, Font? symbols, bool centerInk)
        {
            List<Letter> letters = [];
            float width = 0;
            foreach (var character in line.EnumerateRunes())
            {
                SpriteFrame? frame = Sample(Rune.ToUpperInvariant(character));
                if (character.Value == ' ' && frame is null)
                {
                    width += (symbols is null ? SpaceWidth : ButtonSpaceWidth) + LetterGap;
                    continue;
                }
                // A checkmark, a percent sign or a language name should not replace
                // the original English sprites for the rest of the button.
                if (frame is null && symbols is not null)
                {
                    string symbol = character.ToString();
                    float baseline = symbols.GetAscent() - symbols.GetHeight() * .5f;
                    if (centerInk && symbols is TrueTypeFont face)
                    {
                        Rect ink = face.GetRenderBounds(symbol);
                        baseline = -ink.Y - ink.Height * .5f;
                    }
                    letters.Add(new Letter(null, width, baseline, symbol));
                    width += symbols.StringWidth(symbol) * DisplayScaleX + LetterGap;
                    continue;
                }
                if (frame is null && fallback is not null)
                {
                    return new LabelRow([], line, fallback.StringWidth(line), fallback.GetHeight());
                }
                frame ??= Sample(new Rune('?'));
                if (frame is not { } glyph)
                {
                    width += SpaceWidth + LetterGap;
                    continue;
                }

                float left = Math.Min(glyph.OffsetX, 0);
                letters.Add(new Letter(glyph, width - left, -top));
                width += Math.Max(glyph.OffsetX + glyph.Image.Width, 1) - left + LetterGap;
            }
            return new LabelRow(letters.ToArray(), null, Math.Max(0, width - LetterGap), 0);
        }

        private (float Top, float Height) MeasureFont()
        {
            float top = float.PositiveInfinity;
            float bottom = float.NegativeInfinity;
            foreach (char character in Alphabet)
            {
                if (character != ' ' && Sample(new Rune(character)) is { } glyph)
                {
                    top = Math.Min(top, glyph.OffsetY);
                    bottom = Math.Max(bottom, glyph.OffsetY + glyph.Image.Height);
                }
            }
            return float.IsFinite(top)
                ? (top, Math.Max(1, bottom - top))
                : (0, fallback?.GetHeight() ?? 15);
        }

        private SpriteFrame? Sample(Rune character)
        {
            if (!glyphs.TryGetValue(character, out var glyph))
            {
                string? suffix = character.Value switch
                {
                    >= 'A' and <= 'Z' or >= '0' and <= '9' => character.ToString(),
                    ' ' => "SPACE",
                    '.' => "STOP",
                    '?' => "QUESTION",
                    ',' => "COMMA",
                    '-' => "HYPHEN",
                    '!' => "EXCLAMATION",
                    ':' => "COLON",
                    '\'' => "APOSTROPHE",
                    _ => null,
                };
                glyph =
                    suffix is not null
                    && assets.TrySampleFrame($"Text_None_{suffix}", 0, out var sprite)
                        ? sprite
                        : null;
                glyphs.Add(character, glyph);
            }
            return glyph;
        }
    }

    private readonly record struct Letter(SpriteFrame? Glyph, float X, float Y, string? Symbol = null);

    private readonly record struct LabelRow(
        Letter[] Letters,
        string? NativeText,
        float Width,
        float Height,
        float? Baseline = null
    );

    private sealed class LabelLayout(
        LabelRow[] rows,
        float lineHeight,
        float lineGap,
        Font? fallback,
        float scaleX,
        float scaleY
    )
    {
        public float Width { get; } = rows.Max(row => row.Width) * scaleX;
        public float Height { get; } = ((rows.Length * lineHeight) + ((rows.Length - 1) * lineGap)) * scaleY;

        public void Draw(DrawingContext g, Transform2D transform, float alignment, Color tint)
        {
            if (tint.Alpha <= 0)
            {
                return;
            }
            if (scaleX != 1 || scaleY != 1)
                transform *= Transform2D.CreateScale(scaleX, scaleY);
            float top = -Height * .5f / scaleY;
            foreach (var row in rows)
            {
                float left = -row.Width * alignment;
                if (row.NativeText is { } line && fallback is not null)
                {
                    var baseline =
                        transform
                        * Transform2D.CreateTranslation(
                            left,
                            top + lineHeight - row.Height + (row.Baseline ?? fallback.GetAscent())
                        );
                    baseline.M02 += g.TransX;
                    baseline.M12 += g.TransY;
                    g.DrawStringMatrix(line, baseline, fallback, tint);
                }
                foreach (var letter in row.Letters)
                {
                    if (letter.Glyph is { } glyph)
                    {
                        glyph.Draw(g, transform * Transform2D.CreateTranslation(left + letter.X, top + letter.Y), tint);
                    }
                    else if (letter.Symbol is { } symbol && fallback is not null)
                    {
                        var baseline = transform
                            * Transform2D.CreateTranslation(left + letter.X, top + lineHeight * .5f)
                            * Transform2D.CreateScale(GlyphFont.DisplayScaleX, GlyphFont.DisplayScaleY)
                            * Transform2D.CreateTranslation(0, letter.Y);
                        baseline.M02 += g.TransX;
                        baseline.M12 += g.TransY;
                        g.DrawStringMatrix(symbol, baseline, fallback, tint);
                    }
                }
                top += lineHeight + lineGap;
            }
        }
    }
}
