using System;
using System.IO;
using SkiaSharp;

namespace WhoShot.Core.Storage;

public class OptimizationResult
{
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public string Extension { get; set; } = ".png";
    public long OriginalBytes { get; set; }
    public long OptimizedBytes { get; set; }
    public double SavedPercentage { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }

    public string FormatSummary()
    {
        double origMb = OriginalBytes / (1024.0 * 1024.0);
        double optMb = OptimizedBytes / (1024.0 * 1024.0);
        string origText = origMb >= 1.0 ? $"{origMb:F2} MB" : $"{OriginalBytes / 1024.0:F1} KB";
        string optText = optMb >= 1.0 ? $"{optMb:F2} MB" : $"{OptimizedBytes / 1024.0:F1} KB";

        return $"{origText} ➔ {optText} (%{SavedPercentage:F1} Tasarruf)";
    }
}

public static class ImageOptimizerService
{
    /// <summary>
    /// Ekran görüntüsünü kalite kaybını hissettirmeden Discord, Web ve depolama için optimize eder.
    /// </summary>
    public static OptimizationResult Optimize(
        SKBitmap bitmap,
        bool enableOptimizer = true,
        string formatMode = "webp_smart",
        int maxDimension = 1920,
        int quality = 88)
    {
        if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0)
        {
            return new OptimizationResult();
        }

        // 1. Orijinal PNG referans boyutunu hesapla
        using var rawImg = SKImage.FromBitmap(bitmap);
        using var rawData = rawImg.Encode(SKEncodedImageFormat.Png, 100);
        long originalBytes = rawData.Size;

        if (!enableOptimizer)
        {
            return new OptimizationResult
            {
                Data = rawData.ToArray(),
                Extension = ".png",
                OriginalBytes = originalBytes,
                OptimizedBytes = originalBytes,
                SavedPercentage = 0,
                Width = bitmap.Width,
                Height = bitmap.Height
            };
        }

        // 2. Boyut Ölçekleme (4K / dev ekran sınırlayıcı)
        SKBitmap targetBmp = bitmap;
        bool shouldDisposeTarget = false;

        if (maxDimension > 0 && (bitmap.Width > maxDimension || bitmap.Height > maxDimension))
        {
            double scale = Math.Min((double)maxDimension / bitmap.Width, (double)maxDimension / bitmap.Height);
            int targetW = Math.Max(1, (int)(bitmap.Width * scale));
            int targetH = Math.Max(1, (int)(bitmap.Height * scale));

            var scaled = new SKBitmap(targetW, targetH, bitmap.ColorType, bitmap.AlphaType);
            bitmap.ScalePixels(scaled, SKFilterQuality.High);
            targetBmp = scaled;
            shouldDisposeTarget = true;
        }

        try
        {
            byte[] optBytes;
            string extension;

            if (formatMode == "png_lossless")
            {
                using var optImg = SKImage.FromBitmap(targetBmp);
                using var optData = optImg.Encode(SKEncodedImageFormat.Png, 100);
                optBytes = optData.ToArray();
                extension = ".png";
            }
            else if (formatMode == "discord_budget")
            {
                // Discord 8MB / 10MB hedefi için optimize edilmiş WebP
                int q = 85;
                using var optImg = SKImage.FromBitmap(targetBmp);
                using var optData = optImg.Encode(SKEncodedImageFormat.Webp, q);
                optBytes = optData.ToArray();
                extension = ".webp";

                // Eğer hala 8MB'dan büyükse kaliteyi kademeli indir
                long maxBudget = 8 * 1024 * 1024;
                while (optBytes.Length > maxBudget && q > 50)
                {
                    q -= 15;
                    using var subData = optImg.Encode(SKEncodedImageFormat.Webp, q);
                    optBytes = subData.ToArray();
                }
            }
            else // "webp_smart" (Varsayılan - Gözle ayırt edilemez kayıpsız algı kalitesi)
            {
                using var optImg = SKImage.FromBitmap(targetBmp);
                int q = Math.Clamp(quality, 60, 100);
                using var optData = optImg.Encode(SKEncodedImageFormat.Webp, q);
                optBytes = optData.ToArray();
                extension = ".webp";
            }

            long optimizedBytes = optBytes.Length;
            double savedPct = originalBytes > 0 
                ? Math.Max(0, (1.0 - (double)optimizedBytes / originalBytes) * 100.0) 
                : 0;

            return new OptimizationResult
            {
                Data = optBytes,
                Extension = extension,
                OriginalBytes = originalBytes,
                OptimizedBytes = optimizedBytes,
                SavedPercentage = Math.Round(savedPct, 1),
                Width = targetBmp.Width,
                Height = targetBmp.Height
            };
        }
        finally
        {
            if (shouldDisposeTarget)
            {
                targetBmp.Dispose();
            }
        }
    }
}
