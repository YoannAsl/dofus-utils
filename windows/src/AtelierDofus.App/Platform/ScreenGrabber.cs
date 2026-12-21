using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AtelierDofus.Core.Imaging;

namespace AtelierDofus.App.Platform;

public sealed class ScreenGrabber : IDisposable
{
    private nint memoryContext;
    private nint bitmap;
    private nint previousBitmap;
    private nint pixels;
    private PixelImage? frame;

    public PixelImage Grab(PixelRect screenArea)
    {
        if (frame is null || frame.Width != screenArea.Width || frame.Height != screenArea.Height) Resize(screenArea.Width, screenArea.Height);
        var screen = NativeMethods.GetDC(0);
        try
        {
            if (!NativeMethods.BitBlt(memoryContext, 0, 0, screenArea.Width, screenArea.Height, screen, screenArea.X, screenArea.Y, NativeMethods.SourceCopy)) throw new Win32Exception();
            NativeMethods.GdiFlush();
        }
        finally
        {
            NativeMethods.ReleaseDC(0, screen);
        }
        Marshal.Copy(pixels, frame!.Bgra, 0, frame.Bgra.Length);
        return frame;
    }

    public void Dispose() => Release();

    private void Resize(int width, int height)
    {
        Release();
        var header = new NativeMethods.BitmapInfoHeader { Size = (uint)Unsafe.SizeOf<NativeMethods.BitmapInfoHeader>(), Width = width, Height = -height, Planes = 1, BitCount = 32 };
        memoryContext = NativeMethods.CreateCompatibleDC(0);
        bitmap = NativeMethods.CreateDIBSection(memoryContext, header, 0, out pixels, 0, 0);
        if (bitmap == 0) throw new InvalidOperationException("Windows refuse de réserver l’image de la capture.");
        previousBitmap = NativeMethods.SelectObject(memoryContext, bitmap);
        frame = new PixelImage(width, height);
    }

    private void Release()
    {
        frame = null;
        if (memoryContext == 0) return;
        if (bitmap != 0)
        {
            NativeMethods.SelectObject(memoryContext, previousBitmap);
            NativeMethods.DeleteObject(bitmap);
        }
        NativeMethods.DeleteDC(memoryContext);
        (memoryContext, bitmap) = (0, 0);
    }
}
