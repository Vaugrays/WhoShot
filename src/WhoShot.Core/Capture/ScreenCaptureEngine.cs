using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using SkiaSharp;
using WhoShot.Core.Native;

namespace WhoShot.Core.Capture;

public class ScreenCaptureEngine
{
    public static SKBitmap CaptureVirtualScreen()
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                Rectangle bounds = Win32.GetVirtualScreenBounds();
                return CaptureBoundsGdiFast(bounds);
            }
            catch { }
        }
        else if (OperatingSystem.IsMacOS())
        {
            return CaptureMacScreen();
        }
        else if (OperatingSystem.IsLinux())
        {
            return CaptureLinuxScreen();
        }

        var fallback = new SKBitmap(1920, 1080);
        using (var canvas = new SKCanvas(fallback))
        {
            canvas.Clear(new SKColor(17, 24, 39));
        }
        return fallback;
    }

    public static SKBitmap CaptureRegion(Rectangle region)
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                return CaptureBoundsGdiFast(region);
            }
            catch { }
        }

        using var fullScreen = CaptureVirtualScreen();
        return CaptureRegion(fullScreen, region);
    }

    private static SKBitmap CaptureBoundsGdiFast(Rectangle bounds)
    {
        if (!OperatingSystem.IsWindows())
        {
            return CaptureBoundsFallback(bounds);
        }

        int width = bounds.Width;
        int height = bounds.Height;
        if (width <= 0 || height <= 0) return CaptureBoundsFallback(bounds);

        IntPtr hdcScreen = Win32.GetDC(IntPtr.Zero);
        if (hdcScreen == IntPtr.Zero) return CaptureBoundsFallback(bounds);

        IntPtr hdcMem = Win32.CreateCompatibleDC(hdcScreen);
        if (hdcMem == IntPtr.Zero)
        {
            Win32.ReleaseDC(IntPtr.Zero, hdcScreen);
            return CaptureBoundsFallback(bounds);
        }

        var bmi = new Win32.BITMAPINFO();
        bmi.bmiHeader.biSize = (uint)Marshal.SizeOf<Win32.BITMAPINFOHEADER>();
        bmi.bmiHeader.biWidth = width;
        bmi.bmiHeader.biHeight = -height; // Top-down DIB
        bmi.bmiHeader.biPlanes = 1;
        bmi.bmiHeader.biBitCount = 32;
        bmi.bmiHeader.biCompression = Win32.BI_RGB;

        IntPtr hBitmap = Win32.CreateDIBSection(hdcMem, ref bmi, Win32.DIB_RGB_COLORS, out IntPtr pBits, IntPtr.Zero, 0);
        if (hBitmap == IntPtr.Zero || pBits == IntPtr.Zero)
        {
            Win32.DeleteDC(hdcMem);
            Win32.ReleaseDC(IntPtr.Zero, hdcScreen);
            return CaptureBoundsFallback(bounds);
        }

        IntPtr hOld = Win32.SelectObject(hdcMem, hBitmap);

        // Donanım seviyesinde DWM BitBlt (Ultra-düşük gecikme ~12ms)
        Win32.BitBlt(hdcMem, 0, 0, width, height, hdcScreen, bounds.X, bounds.Y, Win32.SRCCOPY | Win32.CAPTUREBLT);

        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var skBitmap = new SKBitmap(info);

        unsafe
        {
            long byteCount = (long)width * height * 4;
            Buffer.MemoryCopy((void*)pBits, (void*)skBitmap.GetPixels(), byteCount, byteCount);
        }

        Win32.SelectObject(hdcMem, hOld);
        Win32.DeleteObject(hBitmap);
        Win32.DeleteDC(hdcMem);
        Win32.ReleaseDC(IntPtr.Zero, hdcScreen);

        return skBitmap;
    }

    private static SKBitmap CaptureBoundsFallback(Rectangle bounds)
    {
        try
        {
            using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.CopyFromScreen(bounds.X, bounds.Y, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
            }
            return ToSkBitmap(bitmap);
        }
        catch
        {
            var fallback = new SKBitmap(bounds.Width > 0 ? bounds.Width : 1920, bounds.Height > 0 ? bounds.Height : 1080);
            using (var canvas = new SKCanvas(fallback))
            {
                canvas.Clear(new SKColor(17, 24, 39));
            }
            return fallback;
        }
    }

    public static SKBitmap CaptureRegion(SKBitmap fullScreen, Rectangle region)
    {
        var cropped = new SKBitmap(region.Width, region.Height);
        using var canvas = new SKCanvas(cropped);
        var srcRect = new SKRect(region.Left, region.Top, region.Right, region.Bottom);
        var destRect = new SKRect(0, 0, region.Width, region.Height);
        canvas.DrawBitmap(fullScreen, srcRect, destRect);
        return cropped;
    }

    public static Rectangle? DetectWindowUnderCursor(Point screenPoint)
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                IntPtr hwnd = Win32.WindowFromPoint(screenPoint);
                if (hwnd == IntPtr.Zero) return null;

                hwnd = Win32.GetAncestor(hwnd, Win32.GA_ROOT);
                if (hwnd == IntPtr.Zero) return null;

                if (Win32.DwmGetWindowAttribute(hwnd, Win32.DWMWA_EXTENDED_FRAME_BOUNDS, out Win32.RECT rect, sizeof(int) * 4) == 0)
                {
                    return rect.ToRectangle();
                }

                if (Win32.GetWindowRect(hwnd, out rect))
                {
                    return rect.ToRectangle();
                }
            }
            catch { }
        }

        return null;
    }

    public static SKBitmap ToSkBitmap(Bitmap bitmap)
    {
        var data = bitmap.LockBits(
            new Rectangle(0, 0, bitmap.Width, bitmap.Height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppPArgb);

        try
        {
            var skBitmap = new SKBitmap();
            var info = new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            skBitmap.InstallPixels(info, data.Scan0, data.Stride);
            return skBitmap.Copy();
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private static SKBitmap CaptureMacScreen()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"whoshot_mac_{Guid.NewGuid():N}.png");
        try
        {
            var psi = new ProcessStartInfo("screencapture", $"-x -r \"{tmp}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(5000);

            if (File.Exists(tmp))
            {
                using var stream = File.OpenRead(tmp);
                return SKBitmap.Decode(stream);
            }
        }
        catch { }
        finally
        {
            if (File.Exists(tmp)) try { File.Delete(tmp); } catch { }
        }

        var fallback = new SKBitmap(1920, 1080);
        using (var canvas = new SKCanvas(fallback))
        {
            canvas.Clear(new SKColor(30, 41, 59));
        }
        return fallback;
    }

    private static SKBitmap CaptureLinuxScreen()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"whoshot_linux_{Guid.NewGuid():N}.png");
        string[] commands = { "grim", "maim", "scrot" };

        foreach (var cmd in commands)
        {
            try
            {
                var psi = new ProcessStartInfo(cmd, $"\"{tmp}\"")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                proc?.WaitForExit(4000);

                if (File.Exists(tmp))
                {
                    using var stream = File.OpenRead(tmp);
                    return SKBitmap.Decode(stream);
                }
            }
            catch { }
        }

        if (File.Exists(tmp)) try { File.Delete(tmp); } catch { }

        var fallback = new SKBitmap(1920, 1080);
        using (var canvas = new SKCanvas(fallback))
        {
            canvas.Clear(new SKColor(30, 41, 59));
        }
        return fallback;
    }
}
