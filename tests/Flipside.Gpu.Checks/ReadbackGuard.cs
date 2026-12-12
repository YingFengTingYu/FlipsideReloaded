using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using WindEngine;
using WindEngine.Textures;

internal sealed class ReadbackGuard(IGraphicsDriver inner, bool disableEffects = false) : IGraphicsDriver, IAssetTextureDriver
{
    private Image? measurement;
    private IAssetTextureDriver TextureDriver => (IAssetTextureDriver)inner;

    internal int SourceReads { get; private set; }
    internal int Measurements { get; private set; }
    internal int RenderTargetsCreated { get; private set; }

    internal void ReadMeasurement(Image target, int[] pixels)
    {
        measurement = target;
        try
        {
            GetImageData(target, pixels);
        }
        finally
        {
            measurement = null;
        }
    }

    private void ObserveRead(Image image)
    {
        if (ReferenceEquals(image, measurement))
        {
            Measurements++;
            return;
        }

        SourceReads++;
        throw new InvalidOperationException($"The effect renderer read back a source image ({image.Width}x{image.Height}).");
    }

    public RenderDevice RenderDevice => inner.RenderDevice;
    public int MaxColorTargets => inner.MaxColorTargets;
    public int BackBufferWidth => inner.BackBufferWidth;
    public int BackBufferHeight => inner.BackBufferHeight;
    public int DisplayWidth => inner.DisplayWidth;
    public int DisplayHeight => inner.DisplayHeight;
    public bool IsFullScreen => inner.IsFullScreen;
    public int PreferredBackBufferWidth => inner.PreferredBackBufferWidth;
    public int PreferredBackBufferHeight => inner.PreferredBackBufferHeight;
    public int ViewportWidth => inner.ViewportWidth;
    public int ViewportHeight => inner.ViewportHeight;
    public bool SupportsRenderEffects => !disableEffects && inner.SupportsRenderEffects;

    public DeviceImage CreateImage(int width, int height) => inner.CreateImage(width, height);
    public DeviceImage CreateImage(ReadOnlySpan<ushort> pixels, int width, int height, PixelFormat format) =>
        inner.CreateImage(pixels, width, height, format);
    public DeviceImage CreateRenderTarget(int width, int height)
    {
        DeviceImage result = inner.CreateRenderTarget(width, height);
        RenderTargetsCreated++;
        return result;
    }
    public ImageView CreateImage(Image parent, int s, int t, int width, int height) => inner.CreateImage(parent, s, t, width, height);
    public DeviceImage CreateImageCopy(Image image) => inner.CreateImageCopy(image);

    public void GetImageData(Image image, int[] data)
    {
        ObserveRead(image);
        inner.GetImageData(image, data);
    }

    public ValueTask GetImageDataAsync(Image image, int[] data)
    {
        ObserveRead(image);
        return inner.GetImageDataAsync(image, data);
    }

    public void SetImageData(Image image, int[] data) => inner.SetImageData(image, data);
    public void SetImageData(Image image, Rect? destination, Array data) => inner.SetImageData(image, destination, data);
    public void SetPreferredBackBufferSize(int width, int height) => inner.SetPreferredBackBufferSize(width, height);
    public void SetFullScreen(bool isFullScreen) => inner.SetFullScreen(isFullScreen);
    public void SetHardwareModeSwitch(bool hardwareModeSwitch) => inner.SetHardwareModeSwitch(hardwareModeSwitch);
    public void SetSupportedOrientations(RenderDisplayOrientation supportedOrientations) => inner.SetSupportedOrientations(supportedOrientations);
    public void ApplyScreenChanges() => inner.ApplyScreenChanges();
    public void ToggleFullScreen() => inner.ToggleFullScreen();
    public void BeginFrame(int drawMode, RenderSortMode sortMode, RenderRasterizerMode rasterizerMode, Transform2D? transform) =>
        inner.BeginFrame(drawMode, sortMode, rasterizerMode, transform);
    public void EndFrame() => inner.EndFrame();
    public void FlushDraws() => inner.FlushDraws();

    public bool ConsumesUploadBeforeReturn => TextureDriver.ConsumesUploadBeforeReturn;
    public int MaxAssetTextureWidth => TextureDriver.MaxAssetTextureWidth;
    public int MaxAssetTextureHeight => TextureDriver.MaxAssetTextureHeight;
    public bool NeedsAssetPixelSource(string encoding) => TextureDriver.NeedsAssetPixelSource(encoding);
    public bool SupportsAssetTexture(string encoding, IReadOnlyList<AssetMip> mips) => TextureDriver.SupportsAssetTexture(encoding, mips);
    public DeviceImage CreateAssetTexture(string encoding, IReadOnlyList<AssetMip> mips, ReadOnlyMemory<byte> data) =>
        TextureDriver.CreateAssetTexture(encoding, mips, data);
    public void Dispose() => inner.Dispose();
}
