using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace WhoShot.UI.Helpers;

public static class WpfImageExtensions
{
    /// <summary>
    /// SKBitmap nesnesini doğrudan WPF BitmapSource nesnesine dönüştürür.
    /// WPF yerel Bgra32 bellek düzeniyle doğrudan aktarım sağlar (Zero-Copy).
    /// </summary>
    public static BitmapSource ToBitmapSource(this SKBitmap bitmap)
    {
        if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0)
        {
            var empty = new WriteableBitmap(1, 1, 96, 96, PixelFormats.Bgra32, null);
            empty.Freeze();
            return empty;
        }

        try
        {
            // Bgra8888 formatı WPF'in yerel Bgra32/Pbgra32 bellek düzeniyle birebir aynıdır.
            if (bitmap.ColorType == SKColorType.Bgra8888)
            {
                var format = (bitmap.AlphaType == SKAlphaType.Premul) ? PixelFormats.Pbgra32 : PixelFormats.Bgra32;
                var bs = BitmapSource.Create(
                    bitmap.Width,
                    bitmap.Height,
                    96, 96,
                    format,
                    null,
                    bitmap.GetPixels(),
                    bitmap.Info.BytesSize,
                    bitmap.Info.RowBytes);

                bs.Freeze();
                return bs;
            }

            // Başka bir renk biçimindeyse Bgra8888'e dönüştürüp hızlıca aktar
            using var converted = new SKBitmap();
            if (bitmap.CopyTo(converted, SKColorType.Bgra8888))
            {
                var format = (converted.AlphaType == SKAlphaType.Premul) ? PixelFormats.Pbgra32 : PixelFormats.Bgra32;
                var bs = BitmapSource.Create(
                    converted.Width,
                    converted.Height,
                    96, 96,
                    format,
                    null,
                    converted.GetPixels(),
                    converted.Info.BytesSize,
                    converted.Info.RowBytes);

                bs.Freeze();
                return bs;
            }
        }
        catch { }

        // Güvenli yedek fallback (PNG roundtrip)
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = new MemoryStream(data.ToArray());

        var bitmapImage = new BitmapImage();
        bitmapImage.BeginInit();
        bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
        bitmapImage.StreamSource = stream;
        bitmapImage.EndInit();
        bitmapImage.Freeze();
        return bitmapImage;
    }
}

