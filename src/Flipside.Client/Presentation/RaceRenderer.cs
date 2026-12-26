using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using System.Globalization;
using Flipside.Game;
using WindEngine;
using WindEngine.Fonts;
using WindEngine.UI.Geometry;

namespace Flipside.Client.Presentation;

public sealed class RaceRenderer(AssetBank bank) : IDisposable
{
    public const int Width = 550;
    public const int Height = 400;
    public const int SplitHeight = 199;
    public const int SecondPaneY = 201;

    private readonly AssetBank assets = bank ?? throw new ArgumentNullException(nameof(bank));
    private readonly PaneSpriteSampler lighting = new(bank);
    // The frames resolve their image through AssetBank on use. Do not keep a
    // texture alive here after its scene has been swept from the bank.
    private readonly Dictionary<string, SpriteInfo> sprites = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Prefix, char Character), SpriteInfo?> font = [];
    private readonly List<SpriteInfo?> glyphs = [];
    private readonly Dictionary<string, string> hudLabels = new(StringComparer.Ordinal);
    private Font? hudFont;
    private RenderContext? effectContext;
    private RaceGpuEffects? gpuEffects;
    private bool disposed;

    private readonly struct SpriteInfo
    {
        public readonly SpriteFrame Frame;
        public readonly int Width, Height;

        public SpriteInfo(AssetBank bank, SpriteFrame frame)
        {
            Frame = frame;
            (Width, Height) = bank.SpriteSize(frame);
        }

        public bool Outside(FRect clip, in RaceDraw command, float translateX = 0, float translateY = 0)
        {
            float x = command.X + translateX;
            float y = command.Y + translateY;
            if (command.Rotation == 0 && command.LightRadius <= 0)
            {
                float left = x + Frame.OffsetX * command.ScaleX;
                float top = y + Frame.OffsetY * command.ScaleY;
                float right = left + Width * command.ScaleX;
                float bottom = top + Height * command.ScaleY;
                return OutsideClip(clip, MathF.Min(left, right), MathF.Min(top, bottom),
                    MathF.Max(left, right), MathF.Max(top, bottom));
            }
            // Include the registration point for a glow that shrinks with coverage.
            float dx = MathF.Max(MathF.Abs(Frame.OffsetX), MathF.Abs(Frame.OffsetX + Width)) * MathF.Abs(command.ScaleX);
            float dy = MathF.Max(MathF.Abs(Frame.OffsetY), MathF.Abs(Frame.OffsetY + Height)) * MathF.Abs(command.ScaleY);
            float radius = dx + dy;
            return OutsideClip(clip, x - radius, y - radius, x + radius, y + radius);
        }
    }

#if FLIPSIDE_SWITCH_REPLAY
    internal int ReplayPanes { get; private set; }
    internal int ReplayFallback { get; private set; }
    internal int ReplayGlow => gpuEffects?.ReplayGlow ?? 0;
    internal int ReplayLighten => gpuEffects?.ReplayLighten ?? 0;
#endif

    internal bool RequireGpuEffects { get; init; }
    internal bool EnableGpuEffects { get; init; } = true;

    /// <summary>Whether the renderer found the GPU techniques for its render context.</summary>
    public bool UsesGpuEffects => gpuEffects is not null;

    // Keep the simulation and its recorded draw commands independent of the UI language.
    internal void SetHudLanguage(OnlineStrings strings, Font? displayFont)
    {
        hudFont = displayFont;
        hudLabels.Clear();
        if (displayFont is null) return;

        hudLabels[RaceSession.StartBanner] = strings["hud.start"];
        hudLabels[RaceSession.FinalLapBanner] = strings["hud.final-lap"];
        hudLabels[RaceSession.FinishBanner] = strings["hud.finish"];
        for (int lap = 2; lap <= MatchLimits.MaximumLaps; lap++)
            hudLabels[RaceSession.LapBanner(lap)] = strings.Format("hud.lap", lap);
        for (int rank = 1; rank <= 4; rank++)
            hudLabels[RaceSession.RankLabel(rank)] = strings.Format("hud.rank", rank);
    }

    internal string? LocalizedHudLabel(string text) => hudLabels.GetValueOrDefault(text);

    public void Draw(DrawingContext graphics, RaceSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        Draw(graphics, session.DrawList(0), session.PlayerViews == 2 ? session.DrawList(1) : null);
    }

    internal void PrepareOpening(RacePreload preload, RaceSession session, GameViewport viewport)
    {
        // Use the same camera, culling and numbered sprite/glyph resolution as Draw.
        // The world list also contains off-screen scenery that must stay lazy.
        bool split = session.PlayerViews == 2;
        for (int seat = 0; seat < session.PlayerViews; seat++)
        {
            Rect pane = viewport.GetRacePane(seat, split);
            var clip = new FRect(0, 0, pane.Width, pane.Height);
            var (commands, hud, _) = session.DrawLayers(seat, 1, pane.Width, split ? pane.Height + 1 : pane.Height);
            for (int i = 0; i < commands.Count; i++)
            {
                RaceDraw command = commands[i];
                if (command.IsLine || !(command.Opacity > 0)) continue;
                if (command.Text is string text)
                {
                    if (LocalizedHudLabel(text) is not null) continue;
                    foreach (char character in text)
                        if (GetGlyph(command.Sprite, character) is { } glyph)
                            assets.PreloadSprite(preload, glyph.Frame);
                }
                else if (TryGetSprite(command.Sprite, out var sprite) && (i >= hud || !sprite.Outside(clip, command)))
                    assets.PreloadSprite(preload, sprite.Frame);
            }
        }
    }

    internal void Draw(DrawingContext graphics, RaceSession session, GameViewport viewport, float interpolation = 1)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(session);
        RaceGpuEffects? effects = GetGpuEffects(graphics);
        assets.BeginCompositeDraw();

        bool split = session.PlayerViews == 2;
        for (int seat = 0; seat < session.PlayerViews; seat++)
        {
            Rect pane = viewport.GetRacePane(seat, split);
            // Each split view contributes one logical pixel to the original divider.
            int cameraHeight = split ? pane.Height + 1 : pane.Height;
            var (commands, statisticsStart, promptStart) = session.DrawLayers(seat, interpolation, pane.Width, cameraHeight);
            DrawPane(graphics, commands, statisticsStart, pane, effects);
            DrawHud(graphics, commands, statisticsStart, promptStart, viewport.GetSafePane(seat, split),
                split ? SplitHeight : Height, effects);
        }

        if (split)
            DrawDivider(graphics, viewport.Divider);
    }

    /// <summary>Draws ordered commands whose coordinates are relative to their pane.</summary>
    public void Draw(DrawingContext graphics, IReadOnlyList<RaceDraw> primary, IReadOnlyList<RaceDraw>? secondary = null) =>
        Draw(graphics, primary, secondary, 0, Width);

    /// <summary>Draws pane-relative commands in a wider viewport positioned in stage coordinates.</summary>
    public void Draw(DrawingContext graphics, IReadOnlyList<RaceDraw> primary, IReadOnlyList<RaceDraw>? secondary,
        int left, int width) => Draw(graphics, primary, secondary, new Rect(left, 0, width, Height));

    internal void DrawTitle(DrawingContext graphics, IReadOnlyList<RaceDraw> commands, Rect bounds) =>
        Draw(graphics, commands, null, bounds);

    private void Draw(DrawingContext graphics, IReadOnlyList<RaceDraw> primary, IReadOnlyList<RaceDraw>? secondary, Rect bounds)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentOutOfRangeException.ThrowIfLessThan(bounds.Width, Width);
        RaceGpuEffects? effects = GetGpuEffects(graphics);
        assets.BeginCompositeDraw();
        if (secondary is null)
        {
            DrawPane(graphics, primary, primary.Count, bounds, effects);
            return;
        }

        DrawPane(graphics, primary, primary.Count, new Rect(bounds.X, 0, bounds.Width, SplitHeight), effects);
        DrawPane(graphics, secondary, secondary.Count, new Rect(bounds.X, SecondPaneY, bounds.Width, SplitHeight), effects);
        DrawDivider(graphics, new Rect(bounds.X, SplitHeight, bounds.Width, SecondPaneY - SplitHeight));
    }

    private static void DrawDivider(DrawingContext graphics, Rect divider)
    {
        graphics.PushState();
        try
        {
            graphics.DrawMode = DrawMode.Normal;
            graphics.Color = Color.Black;
            graphics.FillRect(divider.X, divider.Y, divider.Width, divider.Height);
        }
        finally
        {
            graphics.PopState();
        }
    }

    private RaceGpuEffects? GetGpuEffects(DrawingContext graphics)
    {
        if (!EnableGpuEffects || !graphics.Is3DEnabled)
        {
            if (RequireGpuEffects) throw new NotSupportedException("Race rendering requires GPU effects.");
            return null;
        }

        if (!ReferenceEquals(effectContext, graphics.Context))
        {
            gpuEffects?.Dispose();
            gpuEffects = null;
            effectContext = null;
            gpuEffects = RaceGpuEffects.TryCreate(assets, graphics, RequireGpuEffects);
            if (RequireGpuEffects && gpuEffects is null)
                throw new NotSupportedException("RaceSpriteEffects requires White, Lighten, Measure, Coverage and Present on this backend.");
            effectContext = graphics.Context;
        }

        return gpuEffects;
    }

    private void DrawPane(DrawingContext graphics, IReadOnlyList<RaceDraw> commands, int count, Rect bounds,
        RaceGpuEffects? effects)
    {
        graphics.PushState();
        try
        {
            int width = bounds.Width, height = bounds.Height;
            graphics.Translate(bounds.X, bounds.Y);
            graphics.ClipRect(0, 0, width, height);
            if (graphics.ClippingRectangle.IsEmpty())
                return;

            int lastSample = count - 1;
            while (lastSample >= 0 && !SamplesPane(commands[lastSample]))
                lastSample--;
            if (lastSample < 0)
            {
                DrawCommands(graphics, commands, 0, count, lastSample, effects);
                return;
            }

            FRect clip = graphics.ClippingRectangle;
            clip.Offset(-graphics.TransX, -graphics.TransY);
            if (effects is not null && CanStagePane(commands, lastSample, width, height) && effects.TryFit(graphics, width, height))
            {
                DrawingContext pane = effects.BeginPane(clip, width, height);
                DrawCommands(pane, commands, 0, lastSample + 1, lastSample, effects);
                effects.PresentPane(graphics, height, RequireGpuEffects);
#if FLIPSIDE_SWITCH_REPLAY
                ReplayPanes++;
#endif
                DrawCommands(graphics, commands, lastSample + 1, count, -1, effects);
            }
            else
            {
                if (RequireGpuEffects)
                    throw new NotSupportedException($"Unable to stage GPU race pane {width}x{height}.");
#if FLIPSIDE_SWITCH_REPLAY
                ReplayFallback++;
#endif
                lighting.Begin(graphics.Context.GraphicsDriver, clip, width, height);
                DrawCommands(graphics, commands, 0, count, lastSample, null);
            }
        }
        finally
        {
            graphics.PopState();
        }
    }

    private readonly struct HudColumns(float safeWidth)
    {
        // The three icons share one strip. These cuts fall in its transparent gaps.
        public const int LapStart = 140, RankStart = 280;
        // The rank uses up to three 26px glyphs. Pause starts at x=485 before doubling.
        private const int RankRight = 346 + 3 * 26;
        private const int ButtonsWidth = (Width - 485) * 2;
        private const int Clearance = 24;

        // Below stage width, the statistics and corner buttons already scale together.
        private readonly float reduction = Math.Max(0,
            MathF.Ceiling((RankRight + Clearance + ButtonsWidth - Math.Max(Width, safeWidth)) / 2));

        public bool Compact => reduction > 0;
        public float Position(float x) => x >= RankStart ? x - 2 * reduction : x >= LapStart ? x - reduction : x;
    }

    private void DrawHud(DrawingContext graphics, IReadOnlyList<RaceDraw> commands, int statisticsStart, int promptStart,
        UiRect safePane, int paneHeight, RaceGpuEffects? effects)
    {
        if (statisticsStart == commands.Count || safePane.Width <= 0 || safePane.Height <= 0)
            return;

        float scale = GameViewport.HudScale(safePane);
        var columns = new HudColumns(safePane.Width);
        graphics.PushState();
        try
        {
            graphics.ClipRect(safePane.X, safePane.Y, safePane.Width, safePane.Height);
            if (columns.Compact && statisticsStart < promptStart &&
                TryGetSprite(commands[statisticsStart].Sprite, out var strip) && strip.Width > HudColumns.RankStart)
            {
                DrawIcons(strip.Frame, 0, HudColumns.LapStart);
                DrawIcons(strip.Frame, HudColumns.LapStart, HudColumns.RankStart);
                DrawIcons(strip.Frame, HudColumns.RankStart, strip.Width);
                statisticsStart++;
            }
            DrawHudRange(statisticsStart, promptStart, safePane.Left, safePane.Top);
            DrawHudRange(promptStart, commands.Count,
                safePane.Center.X - Width * 0.5f * scale, safePane.Center.Y - paneHeight * 0.5f * scale);
        }
        finally
        {
            graphics.PopState();
        }

        void DrawIcons(SpriteFrame frame, int left, int right)
        {
            Image image = frame.Image;
            var source = new Rect(left, 0, right - left, image.Height);
            float x = safePane.Left + (frame.OffsetX + columns.Position(left) + source.Width * .5f) * scale;
            float y = safePane.Top + (frame.OffsetY + image.Height * .5f) * scale;
            var transform = SpriteFrame.SpriteTransform(x + graphics.TransX, y + graphics.TransY, 0, scale, scale);
            graphics.BltMatrix(image, ref transform, graphics.ClippingRectangle, Color.White, DrawMode.Normal, source);
        }

        void DrawHudRange(int start, int end, float x, float y)
        {
            for (int i = start; i < end; i++)
            {
                RaceDraw command = commands[i];
                float localX = i < promptStart ? columns.Position(command.X) : command.X;
                DrawCommand(graphics, command with
                {
                    X = x + localX * scale,
                    Y = y + command.Y * scale,
                    ScaleX = command.ScaleX * scale,
                    ScaleY = command.ScaleY * scale,
                }, remember: false, effects);
            }
        }
    }

    private bool CanStagePane(IReadOnlyList<RaceDraw> commands, int lastSample, int width, int height)
    {
        for (int i = 0; i <= lastSample; i++)
        {
            RaceDraw command = commands[i];
            if (IsLight(command) && TryGetSprite(command.Sprite, out SpriteInfo sprite) &&
                (sprite.Width > width || sprite.Height > Math.Max(height, Height)))
                return false;
        }

        return true;
    }

    private void DrawCommands(DrawingContext graphics, IReadOnlyList<RaceDraw> commands, int start, int end,
        int lastSample, RaceGpuEffects? effects)
    {
        for (int i = start; i < end; i++)
        {
            RaceDraw command = commands[i];
            if (effects is { HasPendingGlows: true } && !IsLight(command))
                effects.FlushGlows();
            DrawCommand(graphics, command, i < lastSample, effects);
        }
        effects?.FlushGlows();
    }

    private void DrawCommand(DrawingContext graphics, RaceDraw command, bool remember, RaceGpuEffects? effects)
    {
        if (!(command.Opacity > 0) || !float.IsFinite(command.X) || !float.IsFinite(command.Y))
            return;

        DrawMode mode = command.Screen ? DrawMode.Screen : command.Additive ? DrawMode.Additive : DrawMode.Normal;
        graphics.DrawMode = mode;
        if (command.IsLine)
        {
            DrawLine(graphics, command);
        }
        else if (command.Text is string text)
        {
            DrawText(graphics, command, text, remember || command.Lighten, effects);
        }
        else if (TryGetSprite(command.Sprite, out SpriteInfo sprite) &&
            !sprite.Outside(graphics.ClippingRectangle, command, graphics.TransX, graphics.TransY))
        {
            if (command.LightRadius > 0 && effects is null)
            {
                float intensity = lighting.Coverage(command.X, command.Y, command.LightRadius);
                if (!(intensity > 0))
                    return;

                command = command with { ScaleX = command.ScaleX * intensity, ScaleY = command.ScaleY * intensity };
                graphics.DrawMode = DrawMode.Screen;
            }
            DrawSprite(graphics, sprite.Frame, command, remember, effects);
        }
    }

    private static bool IsLight(RaceDraw command) => command.LightRadius > 0 && !command.IsLine && command.Text is null;
    private static bool SamplesPane(RaceDraw command) => IsLight(command) || (command.Lighten && !command.IsLine);

    private void DrawSprite(DrawingContext graphics, SpriteFrame frame, RaceDraw command, bool remember,
        RaceGpuEffects? effects)
    {
        if (!float.IsFinite(command.Rotation) || command.ScaleX == 0 || command.ScaleY == 0 ||
            !float.IsFinite(command.ScaleX) || !float.IsFinite(command.ScaleY))
        {
            return;
        }

        uint opacity = UnitByte(command.Opacity);
        if (opacity == 0)
            return;

        uint white = UnitByte(command.White);
        Transform2D transform = SpriteFrame.SpriteTransform(command.X, command.Y, command.Rotation, command.ScaleX, command.ScaleY);
        Color tint = new(255, 255, 255, (int)opacity);
        if (effects is not null)
        {
            if (IsLight(command))
                effects.DrawGlow(frame, transform, command, opacity, white);
            else if (command.Lighten)
                effects.DrawLighten(frame, transform, opacity, white);
            else if (white > 0)
                effects.DrawWhite(graphics, frame, transform, opacity, white);
            else
                frame.Draw(graphics, transform, tint);

            return;
        }

        DrawMode mode = graphics.DrawMode;
        if (command.Lighten && !IsLight(command))
        {
            if (lighting.DrawLighten(graphics, frame, transform, opacity, white, remember))
                return;

            // Over an empty backdrop this is the regular source-over draw.
            mode = DrawMode.Normal;
            graphics.DrawMode = mode;
        }

        if (mode == DrawMode.Screen && white > 0 && assets.TryGetWhiteningFrame(frame, graphics, white, out SpriteFrame screened))
        {
            screened.Draw(graphics, transform, tint);
        }
        else
        {
            frame.Draw(graphics, transform, tint);
            uint delta = (white * opacity + 127) / 255;
            white = 0;
            if (mode != DrawMode.Screen && delta > 0 && assets.TryGetWhiteningFrame(frame, graphics, 0, out SpriteFrame whitening))
            {
                // Wind's additive blend adds the color delta while retaining destination alpha.
                graphics.DrawMode = DrawMode.Additive;
                whitening.Draw(graphics, transform, new Color(255, 255, 255, (int)delta));
                graphics.DrawMode = mode;
                white = delta;
            }
        }

        if (remember)
            lighting.Remember(frame, transform, opacity, white, mode);
    }

    private static uint UnitByte(float value) => value > 0 ? (uint)MathF.Round(MathF.Min(value, 1) * 255) : 0;

    private bool TryGetSprite(string name, out SpriteInfo sprite)
    {
        sprite = default;
        if (string.IsNullOrEmpty(name))
            return false;
        if (sprites.TryGetValue(name, out sprite))
            return true;
        if (!ResolveSprite(name, out SpriteFrame frame))
            return false;
        sprites.Add(name, sprite = new SpriteInfo(assets, frame));
        return true;
    }

    private bool ResolveSprite(string name, out SpriteFrame frame)
    {
        if (assets.TryDescribeFrame(name, 0, out frame))
            return true;

        int dash = name.LastIndexOf('-');
        if (dash <= 0 || !int.TryParse(name.AsSpan(dash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ||
            number <= 0)
        {
            return false;
        }

        string prefix = name[..dash];
        return number <= assets.FrameCount(prefix) && assets.TryDescribeFrame(prefix, number - 1, out frame);
    }

    private void DrawText(DrawingContext graphics, RaceDraw command, string text, bool remember, RaceGpuEffects? effects)
    {
        if (text.Length == 0 || !float.IsFinite(command.Rotation) ||
            !float.IsFinite(command.ScaleX) || !float.IsFinite(command.ScaleY) ||
            command.ScaleX == 0 || command.ScaleY == 0)
        {
            return;
        }

        if (hudFont is not null && LocalizedHudLabel(text) is { } label)
        {
            float left = command.TextLeft ? 0 : -hudFont.StringWidth(label) * .5f;
            float baselineY = hudFont.GetAscent() - hudFont.GetHeight() * .5f;
            var transform = Transform2D.CreateTranslation(command.X + graphics.TransX, command.Y + graphics.TransY)
                * Transform2D.CreateScale(command.ScaleX * 1.06f, command.ScaleY * .69f)
                * Transform2D.CreateTranslation(left, baselineY);
            graphics.DrawStringMatrix(label, transform, hudFont, Color.White);
            return;
        }

        const float spaceWidth = 7;
        glyphs.Clear();
        glyphs.EnsureCapacity(text.Length);
        float minY = float.PositiveInfinity;
        float maxY = float.NegativeInfinity;
        float textWidth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char character = text[i];
            if (GetGlyph(command.Sprite, character) is SpriteInfo glyph)
            {
                glyphs.Add(glyph);
                textWidth += glyph.Width;
                if (character != ' ')
                {
                    minY = MathF.Min(minY, glyph.Frame.OffsetY);
                    maxY = MathF.Max(maxY, glyph.Frame.OffsetY + glyph.Height);
                }
            }
            else
            {
                glyphs.Add(null);
                if (character == ' ')
                    textWidth += spaceWidth;
            }
        }

        if (!float.IsFinite(minY))
            return;

        float cursor = command.TextLeft ? 0 : -textWidth * 0.5f;
        float baseline = -(minY + maxY) * 0.5f * command.ScaleY;
        var (sin, cos) = command.Rotation == 0 ? (0f, 1f) : MathF.SinCos(command.Rotation);
        for (int i = 0; i < glyphs.Count; i++)
        {
            if (glyphs[i] is SpriteInfo glyph)
            {
                float left = (cursor - glyph.Frame.OffsetX) * command.ScaleX;
                DrawSprite(graphics, glyph.Frame, command with
                {
                    X = command.X + cos * left - sin * baseline,
                    Y = command.Y + sin * left + cos * baseline
                }, remember, effects);
                cursor += glyph.Width;
            }
            else if (text[i] == ' ')
            {
                cursor += spaceWidth;
            }
        }
    }

    private SpriteInfo? GetGlyph(string prefix, char character)
    {
        if (string.IsNullOrEmpty(prefix) || character > 127)
            return null;
        var key = (prefix, character);
        if (!font.TryGetValue(key, out var glyph))
        {
            glyph = ResolveGlyph(prefix, character, out var frame) ? new SpriteInfo(assets, frame) : null;
            if (glyph.HasValue || prefix == "Text_None_")
                font.Add(key, glyph);
        }
        return glyph;
    }

    private bool ResolveGlyph(string prefix, char character, out SpriteFrame glyph)
    {
        if (assets.TryDescribeFrame(prefix + character, 0, out glyph) ||
            assets.TryDescribeFrame(prefix + ((int)character).ToString(CultureInfo.InvariantCulture), 0, out glyph))
        {
            return true;
        }

        string? alias = character switch
        {
            >= 'a' and <= 'z' => char.ToUpperInvariant(character).ToString(),
            ' ' => "SPACE",
            '.' => "STOP",
            '?' => "QUESTION",
            ',' => "COMMA",
            '-' => "HYPHEN",
            '!' => "EXCLAMATION",
            ':' => "COLON",
            '\'' => "APOSTROPHE",
            _ => null
        };
        return alias is not null && assets.TryDescribeFrame(prefix + alias, 0, out glyph);
    }

    // Keep a pixel of slack for fractional coordinates at the clip boundary.
    private static bool OutsideClip(FRect clip, float left, float top, float right, float bottom) =>
        right < clip.X - 1 || bottom < clip.Y - 1 ||
        left > clip.X + clip.Width + 1 || top > clip.Y + clip.Height + 1;

    private static void DrawLine(DrawingContext graphics, RaceDraw command)
    {
        if (!(command.LineWidth > 0) || !float.IsFinite(command.LineWidth) ||
            !float.IsFinite(command.EndX) || !float.IsFinite(command.EndY))
        {
            return;
        }

        float padding = command.LineWidth * 0.5f;
        if (OutsideClip(graphics.ClippingRectangle,
            MathF.Min(command.X, command.EndX) + graphics.TransX - padding,
            MathF.Min(command.Y, command.EndY) + graphics.TransY - padding,
            MathF.Max(command.X, command.EndX) + graphics.TransX + padding,
            MathF.Max(command.Y, command.EndY) + graphics.TransY + padding))
            return;

        float dx = command.EndX - command.X;
        float dy = command.EndY - command.Y;
        float length = float.Hypot(dx, dy);
        if (!float.IsFinite(length))
            return;

        Image white = graphics.Context.WhiteImage;
        float directionX = length > 0 ? dx / length : 1;
        float directionY = length > 0 ? dy / length : 0;
        float thickness = command.LineWidth / white.Height;
        float width = (length > 0 ? length : command.LineWidth) / white.Width;
        var transform = Transform2D.Identity;
        transform.M00 = directionX * width;
        transform.M01 = -directionY * thickness;
        transform.M10 = directionY * width;
        transform.M11 = directionX * thickness;
        transform.M02 = command.X + dx * 0.5f + graphics.TransX;
        transform.M12 = command.Y + dy * 0.5f + graphics.TransY;
        uint rgb = command.Rgb;
        var color = new Color((int)(rgb >> 16 & 255), (int)(rgb >> 8 & 255), (int)(rgb & 255),
            (int)MathF.Round(MathF.Min(command.Opacity, 1) * 255));
        graphics.BltMatrix(white, ref transform, graphics.ClippingRectangle, color, graphics.DrawMode,
            new Rect(0, 0, white.Width, white.Height));
    }

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;
        gpuEffects?.Dispose();
        gpuEffects = null;
        effectContext = null;
    }
}
