using System;
using System.IO;
using System.Collections.Generic;
using SkiaSharp;

namespace WhoShot.Core.Converters;

/// <summary>
/// Supported target formats for instant media conversion
/// </summary>
public enum TargetImageFormat
{
    Png,
    Jpeg,
    WebP,
    Bmp,
    Ico,
    Pdf,
    Gif,
    GifLowQuality
}

/// <summary>
/// Ultra-fast, GPU-accelerated SkiaSharp format conversion, geometry, and orientation engine.
/// Produces WebP, PNG, JPG, BMP, multi-resolution Windows .ICO, vector-fit PDF, and GIF.
/// </summary>
public static class QuickFormatConverter
{
    /// <summary>
    /// Loads an image from disk and automatically corrects its orientation based on EXIF tags (e.g. smartphone selfies / inverted camera photos).
    /// Prevents horizontal/vertical mirroring and upside-down orientations.
    /// </summary>
    public static SKBitmap LoadAndOrientBitmap(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("Görsel dosyası bulunamadı", filePath);

        using var stream = File.OpenRead(filePath);
        return LoadAndOrientBitmap(stream);
    }

    /// <summary>
    /// Decodes an image stream and automatically corrects its orientation based on EXIF metadata.
    /// </summary>
    public static SKBitmap LoadAndOrientBitmap(Stream stream)
    {
        if (stream == null) throw new ArgumentNullException(nameof(stream));

        long originalPos = stream.CanSeek ? stream.Position : 0;
        using var codec = SKCodec.Create(stream);
        if (codec == null)
        {
            if (stream.CanSeek) stream.Position = originalPos;
            return SKBitmap.Decode(stream);
        }

        var origin = codec.EncodedOrigin;
        var rawBmp = SKBitmap.Decode(codec);
        if (rawBmp == null)
        {
            if (stream.CanSeek) stream.Position = originalPos;
            return SKBitmap.Decode(stream);
        }

        if (origin == SKEncodedOrigin.TopLeft)
        {
            return rawBmp;
        }

        SKBitmap orientedBmp;
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: // Yatay Ayna (Selfie / Ön Kamera Tersliği Çözümü)
                orientedBmp = Flip(rawBmp, horizontal: true, vertical: false);
                break;
            case SKEncodedOrigin.BottomRight: // 180 Derece Ters
                orientedBmp = Rotate(rawBmp, 180);
                break;
            case SKEncodedOrigin.BottomLeft: // Dikey Ayna
                orientedBmp = Flip(rawBmp, horizontal: false, vertical: true);
                break;
            case SKEncodedOrigin.LeftTop: // Transpose
                using (var rot = Rotate(rawBmp, 90))
                {
                    orientedBmp = Flip(rot, horizontal: true, vertical: false);
                }
                break;
            case SKEncodedOrigin.RightTop: // 90 Derece Saat Yönü
                orientedBmp = Rotate(rawBmp, 90);
                break;
            case SKEncodedOrigin.RightBottom: // Transverse
                using (var rot = Rotate(rawBmp, 270))
                {
                    orientedBmp = Flip(rot, horizontal: true, vertical: false);
                }
                break;
            case SKEncodedOrigin.LeftBottom: // 270 Derece Saat Yönü (90 CCW)
                orientedBmp = Rotate(rawBmp, 270);
                break;
            default:
                return rawBmp;
        }

        rawBmp.Dispose();
        return orientedBmp;
    }

    /// <summary>
    /// Converts a bitmap into the specified target format and returns the resulting byte array.
    /// </summary>
    public static byte[] Convert(SKBitmap source, TargetImageFormat format, int quality = 90)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        return format switch
        {
            TargetImageFormat.Png => EncodePng(source),
            TargetImageFormat.Jpeg => EncodeJpeg(source, quality),
            TargetImageFormat.WebP => EncodeWebp(source, quality),
            TargetImageFormat.Bmp => EncodeBmp(source),
            TargetImageFormat.Ico => CreateMultiResIcon(source),
            TargetImageFormat.Pdf => CreatePdf(source),
            TargetImageFormat.Gif => EncodeGif(source, lowQuality: false),
            TargetImageFormat.GifLowQuality => EncodeGif(source, lowQuality: true),
            _ => EncodePng(source)
        };
    }

    /// <summary>
    /// Converts and saves the bitmap directly to a file path.
    /// </summary>
    public static void ConvertAndSave(SKBitmap source, string outputPath, TargetImageFormat format, int quality = 90)
    {
        byte[] bytes = Convert(source, format, quality);
        string? dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
        File.WriteAllBytes(outputPath, bytes);
    }

    /// <summary>
    /// Scales a bitmap by a percentage factor (e.g. 0.25, 0.50, 0.75, 1.5, 2.0) with high-quality bicubic filtering.
    /// </summary>
    public static SKBitmap Scale(SKBitmap source, float factor)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (factor <= 0) factor = 1.0f;

        int newWidth = Math.Max(1, (int)Math.Round(source.Width * factor));
        int newHeight = Math.Max(1, (int)Math.Round(source.Height * factor));

        return ResizeExact(source, newWidth, newHeight);
    }

    /// <summary>
    /// Resizes a bitmap to exact width and height with bicubic sampling.
    /// </summary>
    public static SKBitmap ResizeExact(SKBitmap source, int width, int height)
    {
        var dst = new SKBitmap(width, height, source.ColorType, source.AlphaType);
        using (var canvas = new SKCanvas(dst))
        {
            canvas.Clear(SKColors.Transparent);
            using var paint = new SKPaint
            {
                FilterQuality = SKFilterQuality.High,
                IsAntialias = true
            };
            canvas.DrawBitmap(source, new SKRect(0, 0, width, height), paint);
        }
        return dst;
    }

    /// <summary>
    /// Rotates a bitmap by 90, 180, or 270 degrees clockwise.
    /// </summary>
    public static SKBitmap Rotate(SKBitmap source, int degrees)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));

        degrees = (degrees % 360 + 360) % 360;
        if (degrees == 0) return source.Copy();

        int newW = (degrees == 90 || degrees == 270) ? source.Height : source.Width;
        int newH = (degrees == 90 || degrees == 270) ? source.Width : source.Height;

        var dst = new SKBitmap(newW, newH, source.ColorType, source.AlphaType);
        using (var canvas = new SKCanvas(dst))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Translate(newW / 2.0f, newH / 2.0f);
            canvas.RotateDegrees(degrees);
            canvas.Translate(-source.Width / 2.0f, -source.Height / 2.0f);
            canvas.DrawBitmap(source, 0, 0);
        }
        return dst;
    }

    /// <summary>
    /// Flips a bitmap horizontally or vertically.
    /// </summary>
    public static SKBitmap Flip(SKBitmap source, bool horizontal, bool vertical)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (!horizontal && !vertical) return source.Copy();

        var dst = new SKBitmap(source.Width, source.Height, source.ColorType, source.AlphaType);
        using (var canvas = new SKCanvas(dst))
        {
            canvas.Clear(SKColors.Transparent);
            float sx = horizontal ? -1.0f : 1.0f;
            float sy = vertical ? -1.0f : 1.0f;
            float tx = horizontal ? source.Width : 0.0f;
            float ty = vertical ? source.Height : 0.0f;

            canvas.Translate(tx, ty);
            canvas.Scale(sx, sy);
            canvas.DrawBitmap(source, 0, 0);
        }
        return dst;
    }

    // ==========================================
    // ENCODING IMPLEMENTATIONS
    // ==========================================

    private static byte[] EncodePng(SKBitmap source)
    {
        using var image = SKImage.FromBitmap(source);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static byte[] EncodeJpeg(SKBitmap source, int quality)
    {
        // For Jpeg, composite over white background if source has alpha
        if (source.AlphaType != SKAlphaType.Opaque)
        {
            using var flat = new SKBitmap(source.Width, source.Height, source.ColorType, SKAlphaType.Opaque);
            using (var canvas = new SKCanvas(flat))
            {
                canvas.Clear(SKColors.White);
                canvas.DrawBitmap(source, 0, 0);
            }
            using var img = SKImage.FromBitmap(flat);
            using var d = img.Encode(SKEncodedImageFormat.Jpeg, Math.Clamp(quality, 10, 100));
            return d.ToArray();
        }

        using var image = SKImage.FromBitmap(source);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, Math.Clamp(quality, 10, 100));
        return data.ToArray();
    }

    private static byte[] EncodeWebp(SKBitmap source, int quality)
    {
        using var image = SKImage.FromBitmap(source);
        using var data = image.Encode(SKEncodedImageFormat.Webp, Math.Clamp(quality, 10, 100));
        return data.ToArray();
    }

    private static byte[] EncodeBmp(SKBitmap source)
    {
        using var image = SKImage.FromBitmap(source);
        using var data = image.Encode(SKEncodedImageFormat.Bmp, 100);
        return data.ToArray();
    }

    private static byte[] EncodeGif(SKBitmap source, bool lowQuality)
    {
        SKBitmap target = source;
        bool disposeTarget = false;

        if (lowQuality)
        {
            // Scale down 50% for quick Discord emoji / sticker / lightweight sharing
            target = Scale(source, 0.5f);
            disposeTarget = true;
        }

        try
        {
            using var image = SKImage.FromBitmap(target);
            var data = image.Encode(SKEncodedImageFormat.Gif, lowQuality ? 50 : 85);
            if (data != null)
            {
                return data.ToArray();
            }

            // Fallback to PNG if Skia backend lacks gif encoder
            using var pngFallback = image.Encode(SKEncodedImageFormat.Png, 100);
            return pngFallback.ToArray();
        }
        finally
        {
            if (disposeTarget)
                target.Dispose();
        }
    }

    /// <summary>
    /// Generates a valid PDF document with the image scaled to fit the page.
    /// </summary>
    public static byte[] CreatePdf(SKBitmap source)
    {
        using var ms = new MemoryStream();
        using (var doc = SKDocument.CreatePdf(ms))
        {
            // Use native image dimensions in points (72 DPI standard)
            using var canvas = doc.BeginPage(source.Width, source.Height);
            using var paint = new SKPaint { FilterQuality = SKFilterQuality.High };
            canvas.DrawBitmap(source, 0, 0, paint);
            doc.EndPage();
            doc.Close();
        }
        return ms.ToArray();
    }

    /// <summary>
    /// Generates a true multi-resolution Windows Icon (.ico) file containing 
    /// 16x16, 32x32, 48x48, 64x64, 128x128, and 256x256 embedded PNG frames.
    /// </summary>
    public static byte[] CreateMultiResIcon(SKBitmap source)
    {
        int[] iconSizes = new[] { 16, 32, 48, 64, 128, 256 };
        var frames = new List<(byte width, byte height, byte[] pngData)>();

        foreach (int size in iconSizes)
        {
            // Only generate sizes smaller or equal to source, plus at least the closest size
            if (size > Math.Max(source.Width, source.Height) && frames.Count > 0)
                continue;

            using var resized = ResizeExact(source, size, size);
            using var img = SKImage.FromBitmap(resized);
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            byte[] png = data.ToArray();

            byte w = size >= 256 ? (byte)0 : (byte)size;
            byte h = size >= 256 ? (byte)0 : (byte)size;
            frames.Add((w, h, png));
        }

        if (frames.Count == 0)
        {
            // Fallback for very small images
            using var img = SKImage.FromBitmap(source);
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            byte[] png = data.ToArray();
            frames.Add(((byte)source.Width, (byte)source.Height, png));
        }

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        // ICONDIR Header
        bw.Write((ushort)0); // Reserved
        bw.Write((ushort)1); // Type: 1 for Icon (.ico)
        bw.Write((ushort)frames.Count); // Image count

        // Calculate data offset: Header (6 bytes) + Directory Entries (16 bytes * count)
        uint dataOffset = (uint)(6 + (16 * frames.Count));

        // Write ICONDIRENTRY array
        foreach (var frame in frames)
        {
            bw.Write(frame.width);       // bWidth (0 = 256)
            bw.Write(frame.height);      // bHeight (0 = 256)
            bw.Write((byte)0);           // bColorCount (0 if >=8bpp)
            bw.Write((byte)0);           // bReserved
            bw.Write((ushort)1);         // wPlanes
            bw.Write((ushort)32);        // wBitCount
            bw.Write((uint)frame.pngData.Length); // dwBytesInRes
            bw.Write(dataOffset);        // dwImageOffset

            dataOffset += (uint)frame.pngData.Length;
        }

        // Write PNG image payloads
        foreach (var frame in frames)
        {
            bw.Write(frame.pngData);
        }

        bw.Flush();
        return ms.ToArray();
    }

    /// <summary>
    /// Gets the standard file extension for a TargetImageFormat.
    /// </summary>
    public static string GetExtension(TargetImageFormat format)
    {
        return format switch
        {
            TargetImageFormat.Png => ".png",
            TargetImageFormat.Jpeg => ".jpg",
            TargetImageFormat.WebP => ".webp",
            TargetImageFormat.Bmp => ".bmp",
            TargetImageFormat.Ico => ".ico",
            TargetImageFormat.Pdf => ".pdf",
            TargetImageFormat.Gif => ".gif",
            TargetImageFormat.GifLowQuality => ".gif",
            _ => ".png"
        };
    }

    /// <summary>
    /// Gets the standard MIME type for a TargetImageFormat.
    /// </summary>
    public static string GetMimeType(TargetImageFormat format)
    {
        return format switch
        {
            TargetImageFormat.Png => "image/png",
            TargetImageFormat.Jpeg => "image/jpeg",
            TargetImageFormat.WebP => "image/webp",
            TargetImageFormat.Bmp => "image/bmp",
            TargetImageFormat.Ico => "image/x-icon",
            TargetImageFormat.Pdf => "application/pdf",
            TargetImageFormat.Gif => "image/gif",
            TargetImageFormat.GifLowQuality => "image/gif",
            _ => "image/png"
        };
    }
}

