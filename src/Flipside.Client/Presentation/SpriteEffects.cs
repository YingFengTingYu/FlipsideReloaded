using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Rendering;
using System.Numerics;
using System.Runtime.InteropServices;
using WindEngine;

namespace Flipside.Client.Presentation;

/// <summary>A sprite's view into a premultiplied ARGB texture page.</summary>
internal sealed class SpritePixels
{
    private readonly int[]? pixels;
    private readonly MemoryImage? memory;
    private readonly int stride;
    private readonly int origin;

    public SpritePixels(int width, int height, int[] pixels, int stride, int x, int y)
        : this(width, height, stride, x, y, pixels, null) { }

    public SpritePixels(int width, int height, MemoryImage memory, int stride, int x, int y)
        : this(width, height, stride, x, y, null, memory) { }

    private SpritePixels(int width, int height, int stride, int x, int y, int[]? pixels, MemoryImage? memory)
    {
        this.memory = memory;
        Width = width;
        Height = height;
        this.pixels = pixels;
        this.stride = stride;
        origin = y * stride + x;
        IsOpaque = true;
        for (int row = 0; row < height; row++)
        {
            foreach (uint color in Row(0, row, width))
            {
                if (color >> 24 != 255)
                {
                    IsOpaque = false;
                    return;
                }
            }
        }
    }

    public int Width { get; }
    public int Height { get; }
    public bool IsOpaque { get; }

    public ReadOnlySpan<uint> Row(int x, int y, int width) =>
        MemoryMarshal.Cast<int, uint>(Pixels.Slice(origin + y * stride + x, width));

    private ReadOnlySpan<int> Pixels => memory is null ? pixels : memory.Pixels;

    public static void ConvertFromUpload(Span<int> page)
    {
        // The engine's public readbacks are already premultiplied, in packed ABGR.
        for (int i = 0; i < page.Length; i++)
            page[i] = ToUpload((uint)page[i]);
    }

    public int[] CreateWhiteningUpload(uint white)
    {
        var upload = new int[checked(Width * Height)];
        for (int y = 0; y < Height; y++)
        {
            ReadOnlySpan<uint> row = Row(0, y, Width);
            for (int x = 0; x < row.Length; x++)
            {
                uint source = row[x];
                uint color = white == 0 ? WhiteningDelta(source) : Whiten(source, white);
                upload[y * Width + x] = ToUpload(color);
            }
        }
        return upload;
    }

    public uint Sample(float u, float v)
    {
        float x = Math.Clamp(u - 0.5f, 0, Width - 1);
        float y = Math.Clamp(v - 0.5f, 0, Height - 1);
        int left = (int)x;
        int top = (int)y;
        int right = Math.Min(left + 1, Width - 1);
        int bottom = Math.Min(top + 1, Height - 1);
        uint fx = (uint)((x - left) * 256 + 0.5f);
        uint fy = (uint)((y - top) * 256 + 0.5f);
        ReadOnlySpan<uint> upperRow = Row(0, top, Width);
        uint upper = upperRow[left];
        if (fx != 0)
            upper = Interpolate(upper, upperRow[right], fx);
        if (fy == 0)
            return upper;

        ReadOnlySpan<uint> lowerRow = Row(0, bottom, Width);
        uint lower = lowerRow[left];
        if (fx != 0)
            lower = Interpolate(lower, lowerRow[right], fx);

        return Interpolate(upper, lower, fy);
    }

    public static bool IsLight(uint pixel) => Red(pixel) > 150 && Green(pixel) > 110 && Blue(pixel) > 210;

    // Wind's packed image upload uses ABGR.
    public static int ToUpload(uint color) => (int)((color & 0xff00ff00) | (Blue(color) << 16) | Red(color));

    public static uint Compose(uint destination, uint source, uint opacity, uint white, DrawMode mode)
    {
        if (source == 0)
            return destination;
        if (mode == DrawMode.Normal && opacity == 255 && white == 0 && source >> 24 == 255)
            return source;

        if (mode == DrawMode.Screen)
        {
            uint whitened = white > 0 ? Whiten(source, white) : source;
            uint sourceAlpha = Scale(whitened >> 24, opacity);
            uint screenRed = Scale(Red(whitened), opacity);
            uint screenGreen = Scale(Green(whitened), opacity);
            uint screenBlue = Scale(Blue(whitened), opacity);
            uint screenAlpha = sourceAlpha + Scale(destination >> 24, 255 - sourceAlpha);
            return screenAlpha << 24 | (screenRed + Scale(Red(destination), 255 - screenRed)) << 16 |
                (screenGreen + Scale(Green(destination), 255 - screenGreen)) << 8 |
                (screenBlue + Scale(Blue(destination), 255 - screenBlue));
        }

        uint inverse = mode == DrawMode.Additive ? 255 : 255 - Scale(source >> 24, opacity);
        uint alpha = 255 - inverse + Scale(destination >> 24, inverse);
        uint delta = white == 0 ? 0 : WhiteningDelta(source);
        uint red = Math.Min(255, Scale(Red(destination), inverse) + Scale(Red(source), opacity) + Scale(Red(delta), white));
        uint green = Math.Min(255, Scale(Green(destination), inverse) + Scale(Green(source), opacity) + Scale(Green(delta), white));
        uint blue = Math.Min(255, Scale(Blue(destination), inverse) + Scale(Blue(source), opacity) + Scale(Blue(delta), white));
        return alpha << 24 | red << 16 | green << 8 | blue;
    }

    public static uint LightenForeground(uint destination, uint source, uint opacity, uint white)
    {
        if (white > 0)
            source = Whiten(source, white);

        uint sourceAlpha = Scale(source >> 24, opacity);
        if (sourceAlpha == 0)
            return 0;

        // The normal draw supplies destination outside the source coverage. Bake the
        // source-only and overlapping portions into the foreground we upload.
        uint destinationAlpha = destination >> 24;
        uint Channel(uint sourceChannel, uint destinationChannel)
        {
            uint foreground = Scale(sourceChannel, opacity);
            uint overlap = Math.Max(foreground * destinationAlpha, destinationChannel * sourceAlpha);
            return Math.Min(255, (foreground * (255 - destinationAlpha) + overlap + 127) / 255);
        }

        return sourceAlpha << 24 | Channel(Red(source), Red(destination)) << 16 |
            Channel(Green(source), Green(destination)) << 8 | Channel(Blue(source), Blue(destination));
    }

    private static uint Whiten(uint source, uint white)
    {
        uint delta = WhiteningDelta(source);
        return (source & 0xff000000) | (Red(source) + Scale(Red(delta), white)) << 16 |
            (Green(source) + Scale(Green(delta), white)) << 8 | (Blue(source) + Scale(Blue(delta), white));
    }

    private static uint WhiteningDelta(uint pixel)
    {
        uint alpha = pixel >> 24;
        return alpha << 24 | (alpha - Red(pixel)) << 16 | (alpha - Green(pixel)) << 8 | (alpha - Blue(pixel));
    }

    private static uint Interpolate(uint first, uint second, uint fraction)
    {
        uint inverse = 256 - fraction;
        uint Mix(uint a, uint b) => (a * inverse + b * fraction + 128) >> 8;
        return Mix(first >> 24, second >> 24) << 24 | Mix(Red(first), Red(second)) << 16 |
            Mix(Green(first), Green(second)) << 8 | Mix(Blue(first), Blue(second));
    }

    private static uint Red(uint color) => color >> 16 & 255;
    private static uint Green(uint color) => color >> 8 & 255;
    private static uint Blue(uint color) => color & 255;
    private static uint Scale(uint value, uint amount) => (value * amount + 127) / 255;
}

/// <summary>Composites only requested regions. Coordinates are logical pane pixels.</summary>
internal sealed class PaneSpriteSampler(AssetBank assets)
{
    private const int TileSize = 16;
    private readonly List<DrawnSprite> sprites = [];
    private uint[] composite = [];
    private int[] tileCursors = [];
    private int tileColumns;
    private int[] upload = [];
    private PixelWindow pane;
    private IGraphicsDriver driver = null!;

    public void Begin(IGraphicsDriver graphicsDriver, FRect clip, int width, int height)
    {
        driver = graphicsDriver;
        sprites.Clear();
        pane = new PixelWindow(0, 0, width, height).ClipTo(clip);
        tileColumns = (pane.Width + TileSize - 1) / TileSize;
        int tileRows = (pane.Height + TileSize - 1) / TileSize;
        int tileCount = tileColumns * tileRows;
        if (tileCursors.Length < tileCount)
            tileCursors = new int[Math.Max(tileCount, tileCursors.Length * 2)];
        Array.Fill(tileCursors, -1, 0, tileCount);
    }

    public void Remember(SpriteFrame frame, Transform2D transform, uint opacity, uint white, DrawMode mode)
    {
        if (CreateDrawnSprite(frame, transform, opacity, white, mode, lighten: false, out DrawnSprite sprite))
            sprites.Add(sprite);
    }

    public bool DrawLighten(DrawingContext graphics, SpriteFrame frame, Transform2D transform, uint opacity, uint white,
        bool remember)
    {
        if (!CreateDrawnSprite(frame, transform, opacity, white, DrawMode.Normal, lighten: true, out DrawnSprite source) ||
            !HasBackdrop(source.Window) ||
            assets.GetSourcePixels(frame, driver) is not SpritePixels pixels)
        {
            return false;
        }

        PixelWindow sample = source.Window;
        PrepareComposite(sample);
        int stride = sample.Width + 2;
        int rows = sample.Height + 2;
        int size = stride * rows;
        if (upload.Length < size)
            Array.Resize(ref upload, Math.Max(size, upload.Length * 2));

        for (int row = 0; row < sample.Height; row++)
        {
            Span<int> outputRow = upload.AsSpan((row + 1) * stride, stride);
            Span<uint> backdrop = CompositeRow(sample.Left, sample.Top + row, sample.Width);
            for (int col = 0; col < sample.Width; col++)
            {
                uint texel = source.ReadPixel(pixels, col + sample.Left, row + sample.Top);
                uint foreground = SpritePixels.LightenForeground(backdrop[col], texel, opacity, white);
                outputRow[col + 1] = SpritePixels.ToUpload(foreground);
                if (remember)
                    backdrop[col] = SpritePixels.Compose(backdrop[col], foreground, 255, 0, DrawMode.Normal);
            }

            // Repeat edge texels so bilinear sampling never crosses into a stale part of the texture.
            outputRow[0] = outputRow[1];
            outputRow[^1] = outputRow[^2];
        }

        upload.AsSpan(stride, stride).CopyTo(upload.AsSpan(0, stride));
        upload.AsSpan((rows - 2) * stride, stride).CopyTo(upload.AsSpan((rows - 1) * stride, stride));
        assets.DrawCompositeRegion(graphics, new Rect(sample.Left, sample.Top, sample.Width, sample.Height), upload);
        if (remember)
        {
            sprites.Add(source);
            // All tiles affected by the new sprite have already consumed its foreground.
            for (int y = TileY(sample.Top); y <= TileY(sample.Bottom - 1); y++)
            {
                for (int x = TileX(sample.Left); x <= TileX(sample.Right - 1); x++)
                    tileCursors[y * tileColumns + x] = sprites.Count;
            }
        }

        return true;
    }

    private bool HasBackdrop(PixelWindow window)
    {
        foreach (DrawnSprite sprite in sprites)
        {
            if (!sprite.Window.Intersection(window).IsEmpty)
                return true;
        }

        return false;
    }

    private bool CreateDrawnSprite(SpriteFrame frame, Transform2D transform, uint opacity, uint white, DrawMode mode,
        bool lighten, out DrawnSprite sprite)
    {
        sprite = default;
        float x = transform.M02 + transform.M00 * frame.OffsetX + transform.M01 * frame.OffsetY;
        float y = transform.M12 + transform.M10 * frame.OffsetX + transform.M11 * frame.OffsetY;
        var toPane = new Matrix3x2(transform.M00, transform.M10, transform.M01, transform.M11, x, y);
        if (!Matrix3x2.Invert(toPane, out Matrix3x2 inverse))
            return false;

        float ux = transform.M00 * frame.Image.Width;
        float uy = transform.M10 * frame.Image.Width;
        float vx = transform.M01 * frame.Image.Height;
        float vy = transform.M11 * frame.Image.Height;
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(ux) || !float.IsFinite(uy) ||
            !float.IsFinite(vx) || !float.IsFinite(vy))
        {
            return false;
        }

        var bounds = new FRect(x + Math.Min(ux, 0) + Math.Min(vx, 0), y + Math.Min(uy, 0) + Math.Min(vy, 0),
            Math.Abs(ux) + Math.Abs(vx), Math.Abs(uy) + Math.Abs(vy));
        PixelWindow window = pane.ClipTo(bounds);
        if (window.IsEmpty)
            return false;

        sprite = new(frame, inverse, window, opacity, white, mode, lighten);
        return true;
    }

    public float Coverage(float x, float y, int radius)
    {
        if (x < pane.Left || x >= pane.Right || y < pane.Top || y >= pane.Bottom)
            return 0;

        int cx = (int)MathF.Floor(x);
        int cy = (int)MathF.Floor(y);
        if (!SpritePixels.IsLight(SampleCenter(cx, cy)))
            return 0;

        PixelWindow sample = new((int)Math.Max(pane.Left, (long)cx - radius),
            (int)Math.Max(pane.Top, (long)cy - radius), (int)Math.Min(pane.Right, (long)cx + radius + 1),
            (int)Math.Min(pane.Bottom, (long)cy + radius + 1));
        PrepareComposite(sample);
        int qualifying = 0;
        for (int yPixel = sample.Top; yPixel < sample.Bottom; yPixel++)
        {
            foreach (uint color in CompositeRow(sample.Left, yPixel, sample.Width))
            {
                if (SpritePixels.IsLight(color))
                    qualifying++;
            }
        }

        double side = 2d * radius + 1;
        return (float)(qualifying / (side * side));
    }

    private void PrepareComposite(PixelWindow sample)
    {
        int size = pane.Width * pane.Height;
        if (composite.Length < size)
            composite = new uint[Math.Max(size, composite.Length * 2)];
        for (int y = TileY(sample.Top); y <= TileY(sample.Bottom - 1); y++)
        {
            for (int x = TileX(sample.Left); x <= TileX(sample.Right - 1); x++)
                CompositeTile(x, y);
        }
    }

    private void CompositeTile(int x, int y)
    {
        int tileIndex = y * tileColumns + x;
        int cursor = tileCursors[tileIndex];
        if (cursor == sprites.Count)
            return;

        int left = pane.Left + x * TileSize;
        int top = pane.Top + y * TileSize;
        PixelWindow tile = new(left, top, Math.Min(left + TileSize, pane.Right), Math.Min(top + TileSize, pane.Bottom));
        if (cursor < 0)
        {
            for (int row = tile.Top; row < tile.Bottom; row++)
                CompositeRow(tile.Left, row, tile.Width).Clear();
            cursor = 0;
        }
        for (int i = cursor; i < sprites.Count; i++)
        {
            DrawnSprite sprite = sprites[i];
            PixelWindow overlap = tile.Intersection(sprite.Window);
            if (overlap.IsEmpty || assets.GetSourcePixels(sprite.Frame, driver) is not SpritePixels pixels)
                continue;

            if (sprite.TryGetPixelShift(out int offsetX, out int offsetY))
            {
                ComposeShiftedRows(sprite, pixels, overlap, offsetX, offsetY);
                continue;
            }
            for (int row = overlap.Top; row < overlap.Bottom; row++)
            {
                Span<uint> colors = CompositeRow(overlap.Left, row, overlap.Width);
                for (int col = 0; col < colors.Length; col++)
                    colors[col] = sprite.ComposeAt(pixels, overlap.Left + col, row, colors[col]);
            }
        }
        tileCursors[tileIndex] = sprites.Count;
    }

    private void ComposeShiftedRows(DrawnSprite sprite, SpritePixels pixels, PixelWindow overlap, int dx, int dy)
    {
        bool copy = pixels.IsOpaque && sprite.Mode == DrawMode.Normal && sprite.Opacity == 255 && sprite.White == 0;
        for (int y = overlap.Top; y < overlap.Bottom; y++)
        {
            Span<uint> colors = CompositeRow(overlap.Left, y, overlap.Width);
            ReadOnlySpan<uint> source = pixels.Row(overlap.Left + dx, y + dy, overlap.Width);
            if (copy)
            {
                source.CopyTo(colors);
                continue;
            }
            for (int x = 0; x < colors.Length; x++)
                colors[x] = SpritePixels.Compose(colors[x], source[x], sprite.Opacity, sprite.White, sprite.Mode);
        }
    }

    private uint SampleCenter(int x, int y)
    {
        int cursor = tileCursors[TileY(y) * tileColumns + TileX(x)];
        uint color = cursor >= 0 ? CompositeRow(x, y, 1)[0] : 0;
        for (int i = Math.Max(cursor, 0); i < sprites.Count; i++)
        {
            DrawnSprite sprite = sprites[i];
            if (sprite.Window.Contains(x, y) && assets.GetSourcePixels(sprite.Frame, driver) is SpritePixels pixels)
                color = sprite.ComposeAt(pixels, x, y, color);
        }
        return color;
    }

    private int TileX(int x) => (x - pane.Left) / TileSize;
    private int TileY(int y) => (y - pane.Top) / TileSize;
    private Span<uint> CompositeRow(int x, int y, int width) =>
        composite.AsSpan((y - pane.Top) * pane.Width + x - pane.Left, width);

    private readonly record struct DrawnSprite(SpriteFrame Frame, Matrix3x2 Inverse, PixelWindow Window,
        uint Opacity, uint White, DrawMode Mode, bool Lighten)
    {
        public bool TryGetPixelShift(out int x, out int y)
        {
            x = (int)Inverse.M31;
            y = (int)Inverse.M32;
            return !Lighten && Inverse.M11 == 1 && Inverse.M22 == 1 && Inverse.M12 == 0 && Inverse.M21 == 0 &&
                Inverse.M31 == x && Inverse.M32 == y && MathF.Abs(Inverse.M31) < 1 << 20 && MathF.Abs(Inverse.M32) < 1 << 20;
        }

        public uint ComposeAt(SpritePixels pixels, int x, int y, uint destination)
        {
            uint pixel = ReadPixel(pixels, x, y);
            if (Lighten)
            {
                uint result = SpritePixels.LightenForeground(destination, pixel, Opacity, White);
                return SpritePixels.Compose(destination, result, 255, 0, DrawMode.Normal);
            }

            return SpritePixels.Compose(destination, pixel, Opacity, White, Mode);
        }

        public uint ReadPixel(SpritePixels pixels, int x, int y)
        {
            float cx = x + 0.5f;
            float cy = y + 0.5f;
            float u = cx * Inverse.M11 + cy * Inverse.M21 + Inverse.M31;
            float v = cx * Inverse.M12 + cy * Inverse.M22 + Inverse.M32;
            if (!(u >= 0 && v >= 0 && u < pixels.Width && v < pixels.Height))
                return 0;

            return pixels.Sample(u, v);
        }
    }

    private readonly record struct PixelWindow(int Left, int Top, int Right, int Bottom)
    {
        public int Width => Right - Left;
        public int Height => Bottom - Top;
        public bool IsEmpty => Left >= Right || Top >= Bottom;
        public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;

        public PixelWindow ClipTo(FRect bounds) => new(
            (int)Math.Clamp(Math.Ceiling(bounds.X - 0.5), Left, Right),
            (int)Math.Clamp(Math.Ceiling(bounds.Y - 0.5), Top, Bottom),
            (int)Math.Clamp(Math.Ceiling(bounds.X + bounds.Width - 0.5), Left, Right),
            (int)Math.Clamp(Math.Ceiling(bounds.Y + bounds.Height - 0.5), Top, Bottom));

        public PixelWindow Intersection(PixelWindow other) => new(Math.Max(Left, other.Left), Math.Max(Top, other.Top),
            Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));
    }
}
