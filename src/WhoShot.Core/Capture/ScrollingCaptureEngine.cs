using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;

namespace WhoShot.Core.Capture;

public static class ScrollingCaptureEngine
{
    private const uint MOUSEEVENTF_WHEEL = 0x0800;

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint dwFlags, int dx, int dy, int dwData, int dwExtraInfo);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    /// <summary>
    /// Belirtilen pencere/alan üzerinde otomatik kaydırarak ve kareleri dikişleyerek kesintisiz dikey panoramik görsel üretir.
    /// </summary>
    public static async Task<SKBitmap> CaptureScrollingAsync(
        Rectangle captureArea,
        int maxPages = 6,
        int scrollDelta = -180,
        int delayMs = 280,
        IProgress<int>? progress = null)
    {
        var slices = new List<SKBitmap>();

        // Farenin merkezde olmasını sağla
        int centerX = captureArea.Left + captureArea.Width / 2;
        int centerY = captureArea.Top + captureArea.Height / 2;
        SetCursorPos(centerX, centerY);
        await Task.Delay(100);

        try
        {
            for (int page = 0; page < maxPages; page++)
            {
                progress?.Report(page + 1);

                // Ekran görüntüsü al
                var slice = ScreenCaptureEngine.CaptureRegion(captureArea);
                slices.Add(slice);

                if (page < maxPages - 1)
                {
                    // Sayfayı aşağı kaydır
                    mouse_event(MOUSEEVENTF_WHEEL, 0, 0, scrollDelta, 0);
                    await Task.Delay(delayMs);
                }
            }

            if (slices.Count == 1)
            {
                return slices[0].Copy();
            }

            return StitchSlicesVertically(slices);
        }
        finally
        {
            foreach (var s in slices) s.Dispose();
        }
    }

    /// <summary>
    /// Birden fazla dikey kareyi piksel benzerlik örtüşme analiziyle dikişsiz birleştirir.
    /// </summary>
    private static SKBitmap StitchSlicesVertically(List<SKBitmap> slices)
    {
        if (slices.Count == 0) return new SKBitmap(100, 100);
        int w = slices[0].Width;

        // Her bir sonraki karenin bir önceki kareyle kaç piksel örtüştüğünü hesapla
        var offsets = new List<int> { 0 };
        int totalHeight = slices[0].Height;

        for (int i = 0; i < slices.Count - 1; i++)
        {
            var topSlice = slices[i];
            var bottomSlice = slices[i + 1];

            int overlap = FindVerticalOverlap(topSlice, bottomSlice);
            int effectiveH = bottomSlice.Height - overlap;
            if (effectiveH < 20) effectiveH = bottomSlice.Height / 2; // Güvenlik eşiği

            offsets.Add(totalHeight - overlap);
            totalHeight += effectiveH;
        }

        // Birleştirilmiş tek dev görsel tuvali oluştur
        var stitched = new SKBitmap(w, totalHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(stitched);
        canvas.Clear(SKColors.Transparent);

        int currentY = 0;
        for (int i = 0; i < slices.Count; i++)
        {
            if (i == 0)
            {
                canvas.DrawBitmap(slices[0], 0, 0);
                currentY = slices[0].Height;
            }
            else
            {
                int overlap = FindVerticalOverlap(slices[i - 1], slices[i]);
                int srcY = Math.Max(0, overlap);
                int srcH = slices[i].Height - srcY;

                if (srcH > 0)
                {
                    var srcRect = new SKRectI(0, srcY, w, slices[i].Height);
                    using var sub = new SKBitmap(w, srcH);
                    if (slices[i].ExtractSubset(sub, srcRect))
                    {
                        canvas.DrawBitmap(sub, 0, currentY);
                        currentY += srcH;
                    }
                }
            }
        }

        return stitched;
    }

    /// <summary>
    /// İki kare arasındaki örtüşen piksel sayısını hesaplar.
    /// </summary>
    private static int FindVerticalOverlap(SKBitmap top, SKBitmap bottom)
    {
        int maxCheck = Math.Min(top.Height / 2, bottom.Height / 2);
        int bestOverlap = 0;
        int minDiff = int.MaxValue;

        int step = 2; // Hız için 2 piksel adımlarla tara
        for (int overlap = 30; overlap < maxCheck; overlap += step)
        {
            int diff = CompareStrips(top, top.Height - overlap, bottom, 0, overlap);
            if (diff < minDiff)
            {
                minDiff = diff;
                bestOverlap = overlap;
            }
        }

        return (bestOverlap > 0) ? bestOverlap : Math.Min(120, top.Height / 4);
    }

    private static int CompareStrips(SKBitmap b1, int y1, SKBitmap b2, int y2, int height)
    {
        int totalDiff = 0;
        int sampleXStep = Math.Max(1, b1.Width / 10);

        for (int dy = 0; dy < height && (y1 + dy) < b1.Height && (y2 + dy) < b2.Height; dy += 4)
        {
            for (int x = 10; x < b1.Width - 10; x += sampleXStep)
            {
                var p1 = b1.GetPixel(x, y1 + dy);
                var p2 = b2.GetPixel(x, y2 + dy);
                totalDiff += Math.Abs(p1.Red - p2.Red) + Math.Abs(p1.Green - p2.Green) + Math.Abs(p1.Blue - p2.Blue);
            }
        }

        return totalDiff;
    }
}

