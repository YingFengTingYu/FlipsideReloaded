using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using System.Numerics;
using Flipside.Game;
using WindEngine;
using WindEngine.Resources;
using WindEngine.Textures;

namespace Flipside.Client.Presentation;

/// <summary>Composites race effects from a logical-resolution pane without reading GPU pixels back.</summary>
internal sealed class RaceGpuEffects : IDisposable
{
#if FLIPSIDE_SWITCH_REPLAY
    internal int ReplayGlow { get; private set; }
    internal int ReplayLighten { get; private set; }
#endif
    private const string White = "White";
    private const string Lighten = "Lighten";
    private const string Measure = "Measure";
    private const string Coverage = "Coverage";
    private const string Present = "Present";

    private readonly ResourceLease<RenderEffectDefinition> definition;
    private readonly RenderEffect effect;
    private readonly RenderEffectAutoState passState = new();
    private RenderTargets targets;
    private Image? stagedGlow;
    private readonly PendingGlow[] glows = new PendingGlow[16];
    private int glowCount;
    private readonly int maxPaneWidth;
    private readonly int maxPaneHeight;
    private (int Width, int Height) unavailablePane;
    private int paneWidth;
    private Rect panePixels;

    private readonly record struct PendingGlow(Rect Bounds, float X, float Y, int Radius,
        Matrix3x2 Inverse, float OffsetX, float OffsetY, uint Opacity, uint White);

    public bool HasPendingGlows => glowCount > 0;

    private RaceGpuEffects(
        RenderContext context,
        ResourceLease<RenderEffectDefinition> definition,
        RenderEffect effect)
    {
        this.definition = definition;
        this.effect = effect;
        var textures = context.GraphicsDriver as IAssetTextureDriver;
        maxPaneWidth = (textures?.MaxAssetTextureWidth ?? int.MaxValue) / 2;
        maxPaneHeight = textures?.MaxAssetTextureHeight ?? int.MaxValue;
        targets = new RenderTargets(context, RaceRenderer.Width, RaceRenderer.Height);
    }

    public static RaceGpuEffects? TryCreate(AssetBank assets, DrawingContext destination, bool required = false)
    {
        if (!destination.Context.SupportsRenderEffects || !destination.RenderDevice.SupportsRenderEffects)
            return null;

        ResourceLease<RenderEffectDefinition>? lease = assets.LoadRaceEffects();
        if (lease is null)
            return null;

        try
        {
            RenderEffect effect = destination.GetEffect(lease.Value);
            if (HasTechnique(effect, White) && HasTechnique(effect, Lighten) && HasTechnique(effect, Measure) &&
                HasTechnique(effect, Coverage) && HasTechnique(effect, Present))
                return new RaceGpuEffects(destination.Context, lease, effect);
        }
        catch (NotSupportedException) when (!required)
        {
            // A backend can support effects but lack render targets.
        }
        catch (Exception error)
        {
            throw DisposalBatch.Preserve(error, lease.Dispose);
        }
        finally
        {
            // Creating the offscreen graphics changes the driver's current target.
            destination.RenderDevice.BindTargets(destination.Targets);
        }

        lease.Dispose();
        return null;
    }

    private static bool HasTechnique(RenderEffect effect, string name)
    {
        effect.SetCurrentTechnique(name);
        return effect.GetCurrentTechniqueName() == name &&
            effect.PassUsesVertexShader(0) && effect.PassUsesPixelShader(0);
    }

    private PassScope BeginPass(DrawingContext graphics)
    {
        passState.Reset(graphics, effect);
        return new PassScope(passState);
    }

    private readonly struct PassScope(RenderEffectAutoState state) : IDisposable
    {
        public void Dispose() => state.Reset();
    }

    public bool TryFit(DrawingContext destination, int width, int height)
    {
        if (width <= targets.Scene.Width && height <= targets.Scene.Height)
            return true;
        if (width > maxPaneWidth || height > maxPaneHeight || unavailablePane == (width, height))
            return false;

        int capacityWidth = Grow(width, targets.Scene.Width, maxPaneWidth);
        int capacityHeight = Grow(height, targets.Scene.Height, maxPaneHeight);
        int minimumHeight = Math.Max(height, RaceRenderer.Height);
        try
        {
            RenderTargets? replacement = TryAllocate(destination.Context, capacityWidth, capacityHeight);
            if (replacement is null && (capacityWidth != width || capacityHeight != minimumHeight))
            {
                destination.RenderDevice.BindTargets(destination.Targets);
                replacement = TryAllocate(destination.Context, width, minimumHeight);
            }
            if (replacement is null)
            {
                unavailablePane = (width, height);
                return false;
            }

            RenderTargets previous = targets;
            targets = replacement;
            previous.Dispose();
            return true;
        }
        finally
        {
            destination.RenderDevice.BindTargets(destination.Targets);
        }

        static int Grow(int requested, int current, int limit) => requested <= current ? current
            : (int)Math.Min(limit, Math.Max(requested, current * 5L / 4));
    }

    private static RenderTargets? TryAllocate(RenderContext context, int width, int height)
    {
        try
        {
            return new RenderTargets(context, width, height);
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    public DrawingContext BeginPane(FRect clip, int width, int height)
    {
        glowCount = 0;
        stagedGlow = null;
        targets.SceneGraphics.SetClipRect(clip);
        targets.SceneGraphics.Clear(Color.Transparent);
        paneWidth = width;
        panePixels = PixelBounds(clip, new Rect(0, 0, width, height));
        effect.SetVector4("PaneSize", width, height, targets.Scene.TextureWidth, targets.Scene.TextureHeight);
        effect.SetVector2("AtlasSize", targets.Atlas.TextureWidth, targets.Atlas.TextureHeight);
        effect.SetVector4("CoverageClip", panePixels.X, panePixels.Y,
            panePixels.X + panePixels.Width, panePixels.Y + panePixels.Height);
        return targets.SceneGraphics;
    }

    public void PresentPane(DrawingContext destination, int height, bool requirePass = false)
    {
        stagedGlow = null;
        var pane = new Rect(0, 0, paneWidth, height);
        DeviceImage scene = targets.Scene;
        if (!requirePass && paneWidth == scene.TextureWidth && height == scene.TextureHeight)
        {
            DrawRegion(destination, scene, pane, 0, 0, DrawMode.Normal, Color.White);
            return;
        }

        effect.SetCurrentTechnique(Present);
        using var pass = BeginPass(destination);
        DrawRegion(destination, scene, pane, 0, 0, DrawMode.Normal, Color.White);
    }

    public void DrawWhite(DrawingContext graphics, SpriteFrame frame, Transform2D transform, uint opacity, uint white)
    {
        effect.SetCurrentTechnique(White);
        effect.SetFloat("WhiteAmount", white / 255f);
        using var pass = BeginPass(graphics);
        frame.Draw(graphics, transform, new Color(255, 255, 255, (int)opacity));
    }

    public void DrawLighten(SpriteFrame frame, Transform2D transform, uint opacity, uint white)
    {
        Rect region = PixelBounds(SpriteBounds(frame, transform), panePixels);
        if (region.Width == 0 || region.Height == 0)
            return;

        stagedGlow = null;
        CopyBackdrop(region);
        DrawingContext atlasGraphics = targets.AtlasGraphics;
        var right = new Rect(paneWidth + region.X, region.Y, region.Width, region.Height);
        atlasGraphics.ClearRect(right);
        atlasGraphics.SetClipRect(right);
        try
        {
            Transform2D sourceTransform = transform;
            sourceTransform.M02 += paneWidth;
            atlasGraphics.SetDrawMode(DrawMode.Normal);
            if (white > 0)
                DrawWhite(atlasGraphics, frame, sourceTransform, opacity, white);
            else
                frame.Draw(atlasGraphics, sourceTransform, new Color(255, 255, 255, (int)opacity));
        }
        finally
        {
            atlasGraphics.ClearClipRect();
        }

        effect.SetCurrentTechnique(Lighten);
        DrawingContext sceneGraphics = targets.SceneGraphics;
        using var pass = BeginPass(sceneGraphics);
        DrawRegion(sceneGraphics, targets.Atlas, region, region.X, region.Y, DrawMode.Normal, Color.White);
#if FLIPSIDE_SWITCH_REPLAY
        ReplayLighten++;
#endif
    }

    public void DrawGlow(SpriteFrame frame, Transform2D transform, RaceDraw command, uint opacity, uint white)
    {
        float x = command.X;
        float y = command.Y;
        if (x < panePixels.X || x >= panePixels.X + panePixels.Width ||
            y < panePixels.Y || y >= panePixels.Y + panePixels.Height)
            return;

        var direction = new Matrix3x2(transform.M00, transform.M10, transform.M01, transform.M11, 0, 0);
        if (!Matrix3x2.Invert(direction, out Matrix3x2 inverse))
            return;

        FRect expanded = SpriteBounds(frame, transform);
        // As coverage tends toward zero, the sprite bounds tend toward the registration point.
        double left = Math.Min(expanded.X, x);
        double top = Math.Min(expanded.Y, y);
        double right = Math.Max(expanded.X + expanded.Width, x);
        double bottom = Math.Max(expanded.Y + expanded.Height, y);
        Rect drawBounds = PixelBounds(new FRect(left, top, right - left, bottom - top), panePixels);
        if (drawBounds.Width == 0 || drawBounds.Height == 0)
            return;

        // Keep the atlas bound for consecutive independent measurements. The
        // first light whose sample could see a pending draw needs the new scene.
        Image sprite = frame.Image;
        if (glowCount > 0 && (!ReferenceEquals(sprite, stagedGlow) || glowCount == glows.Length ||
            SamplesPendingGlow((int)x, (int)y, command.LightRadius)))
            FlushGlows();

        DrawingContext atlasGraphics = targets.AtlasGraphics;
        effect.SetCurrentTechnique(Measure);
        effect.SetVector4("LightInfo", x, y, command.LightRadius, glowCount);
        using (BeginPass(atlasGraphics))
            DrawRegion(atlasGraphics, targets.Scene, new Rect(0, 0, 1, 1), glowCount, 0, DrawMode.Normal, Color.White);

        if (!ReferenceEquals(sprite, stagedGlow))
        {
            atlasGraphics.ClearRect(new Rect(paneWidth, 0, sprite.Width, sprite.Height));
            DrawRegion(atlasGraphics, sprite, new Rect(0, 0, sprite.Width, sprite.Height), paneWidth, 0,
                DrawMode.Normal, Color.White);
            stagedGlow = sprite;
        }

        glows[glowCount++] = new(drawBounds, x, y, command.LightRadius, inverse, frame.OffsetX, frame.OffsetY,
            opacity, white);
    }

    private bool SamplesPendingGlow(int x, int y, long radius)
    {
        for (int i = 0; i < glowCount; i++)
        {
            Rect r = glows[i].Bounds;
            if (x + radius >= r.X && x - radius < r.X + r.Width &&
                y + radius >= r.Y && y - radius < r.Y + r.Height)
                return true;
        }
        return false;
    }

    public void FlushGlows()
    {
        if (glowCount == 0)
            return;

        Image sprite = stagedGlow!;
        DrawingContext sceneGraphics = targets.SceneGraphics;
        effect.SetCurrentTechnique(Coverage);
        for (int i = 0; i < glowCount; i++)
        {
            ref readonly PendingGlow glow = ref glows[i];
            Rect bounds = glow.Bounds;
            Matrix3x2 inverse = glow.Inverse;
            if (glowCount > 1)
                effect.SetVector4("LightInfo", glow.X, glow.Y, glow.Radius, i);
            effect.SetFloat("WhiteAmount", glow.White / 255f);
            effect.SetVector4("LightSprite", glow.OffsetX, glow.OffsetY, sprite.Width, sprite.Height);
            effect.SetVector4("LightTransform", inverse.M11, inverse.M21, inverse.M12, inverse.M22);
            using var pass = BeginPass(sceneGraphics);
            DrawRegion(sceneGraphics, targets.Atlas, bounds, bounds.X, bounds.Y, DrawMode.Screen,
                new Color(255, 255, 255, (int)glow.Opacity));
        }
#if FLIPSIDE_SWITCH_REPLAY
        ReplayGlow += glowCount;
#endif
        glowCount = 0;
    }

    private void CopyBackdrop(Rect region)
    {
        // A separate texture avoids binding the active render target as a shader input.
        DrawingContext atlasGraphics = targets.AtlasGraphics;
        atlasGraphics.ClearRect(region);
        DrawRegion(atlasGraphics, targets.Scene, region, region.X, region.Y, DrawMode.Normal, Color.White);
    }

    private static void DrawRegion(DrawingContext graphics, Image image, Rect source, int x, int y, DrawMode mode, Color tint)
    {
        var transform = Transform2D.Identity;
        transform.M02 = graphics.TransX + x + source.Width * 0.5f;
        transform.M12 = graphics.TransY + y + source.Height * 0.5f;
        graphics.BltMatrix(image, ref transform, graphics.ClippingRectangle, tint, mode, source);
    }

    private static FRect SpriteBounds(SpriteFrame frame, Transform2D transform)
    {
        float x = transform.M02 + transform.M00 * frame.OffsetX + transform.M01 * frame.OffsetY;
        float y = transform.M12 + transform.M10 * frame.OffsetX + transform.M11 * frame.OffsetY;
        Image image = frame.Image;
        float ux = transform.M00 * image.Width;
        float uy = transform.M10 * image.Width;
        float vx = transform.M01 * image.Height;
        float vy = transform.M11 * image.Height;
        return new FRect(x + MathF.Min(ux, 0) + MathF.Min(vx, 0), y + MathF.Min(uy, 0) + MathF.Min(vy, 0),
            MathF.Abs(ux) + MathF.Abs(vx), MathF.Abs(uy) + MathF.Abs(vy));
    }

    private static Rect PixelBounds(FRect bounds, Rect clip)
    {
        if (!double.IsFinite(bounds.X) || !double.IsFinite(bounds.Y) ||
            !double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height))
            return default;

        int left = (int)Math.Clamp(Math.Ceiling(bounds.X - 0.5), clip.X, clip.X + clip.Width);
        int top = (int)Math.Clamp(Math.Ceiling(bounds.Y - 0.5), clip.Y, clip.Y + clip.Height);
        int right = (int)Math.Clamp(Math.Ceiling(bounds.X + bounds.Width - 0.5), left, clip.X + clip.Width);
        int bottom = (int)Math.Clamp(Math.Ceiling(bounds.Y + bounds.Height - 0.5), top, clip.Y + clip.Height);
        return new Rect(left, top, right - left, bottom - top);
    }

    public void Dispose()
    {
        var cleanup = new DisposalBatch();
        cleanup.Dispose(passState);
        cleanup.Dispose(targets);
        cleanup.Dispose(definition);
        cleanup.ThrowIfFailed("Failed to release race effects.");
    }

    private sealed class RenderTargets : IDisposable
    {
        public DeviceImage Scene { get; }
        public DeviceImage Atlas { get; }
        public DrawingContext SceneGraphics { get; }
        public DrawingContext AtlasGraphics { get; }

        public RenderTargets(RenderContext context, int width, int height)
        {
            try
            {
                Scene = context.GraphicsDriver.CreateRenderTarget(width, height);
                Atlas = context.GraphicsDriver.CreateRenderTarget(width * 2, height);
                SceneGraphics = context.CreateGraphics(Scene);
                AtlasGraphics = context.CreateGraphics(Atlas);
            }
            catch (Exception error)
            {
                throw DisposalBatch.Preserve(error, Dispose);
            }
        }

        public void Dispose()
        {
            var cleanup = new DisposalBatch();
            if (SceneGraphics is not null)
                cleanup.Run(() => SceneGraphics.Context.FlushDraws());
            if (AtlasGraphics is not null)
                cleanup.Run(AtlasGraphics.PrepareForReuse);
            if (SceneGraphics is not null)
                cleanup.Run(SceneGraphics.PrepareForReuse);
            cleanup.Dispose(Atlas);
            cleanup.Dispose(Scene);
            cleanup.ThrowIfFailed("Failed to release race effect targets.");
        }
    }
}
