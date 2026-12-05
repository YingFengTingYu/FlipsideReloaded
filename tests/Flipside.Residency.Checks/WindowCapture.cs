using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal sealed class WindowCapture(int width, int height, int[] pixels)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public int this[int x, int y] => pixels[y * Width + x] & 0xFFFFFF;

    // Allow normal window activation for race input, while keeping the scripted client
    // sizes from being overridden by the desktop's maximize command.
    public static void PreventWindowMaximization(nint window)
    {
        const int style = -16;
        const int maximizeBox = 0x00010000;
        int current = GetWindowLong(window, style);
        Check(current != 0);
        Check(SetWindowLong(window, style, current & ~maximizeBox) != 0);
    }

    public static WindowCapture Grab(nint window)
    {
        Check(GetClientRect(window, out var bounds));
        int width = bounds.Right - bounds.Left;
        int height = bounds.Bottom - bounds.Top;
        Marshal.ThrowExceptionForHR(DwmFlush());

        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            nint device = graphics.GetHdc();
            try
            {
                const uint clientAreaWithComposition = 0x0001 | 0x0002;
                Check(PrintWindow(window, device, clientAreaWithComposition));
            }
            finally
            {
                graphics.ReleaseHdc(device);
            }
        }
        var pixels = new int[width * height];
        BitmapData image = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, bitmap.PixelFormat);
        try
        {
            for (int y = 0; y < height; y++)
                Marshal.Copy(image.Scan0 + image.Stride * y, pixels, y * width, width);
        }
        finally
        {
            bitmap.UnlockBits(image);
        }
        return new WindowCapture(width, height, pixels);
    }

    public void Save(string path)
    {
        using var bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppRgb);
        BitmapData image = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.WriteOnly, bitmap.PixelFormat);
        try
        {
            for (int y = 0; y < Height; y++)
                Marshal.Copy(pixels, y * Width, image.Scan0 + image.Stride * y, Width);
        }
        finally
        {
            bitmap.UnlockBits(image);
        }
        bitmap.Save(path, ImageFormat.Png);
    }

    private static void Check(bool successful)
    {
        if (!successful)
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(nint window, out Rect bounds);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PrintWindow(nint window, nint deviceContext, uint options);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong(nint window, int index, int value);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();
}
