#if WINDOWS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SkiaSharp;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace WhoShot.Core.Intelligence;

public class OcrWordBox
{
    public string Text { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
    public SKRect Rect => new SKRect(X, Y, X + Width, Y + Height);
}

public class OcrLineBox
{
    public string Text { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
    public List<OcrWordBox> Words { get; set; } = new();
    public SKRect Rect => new SKRect(X, Y, X + Width, Y + Height);
}

public class WindowsOcrService
{
    public static bool IsSupported => OcrEngine.AvailableRecognizerLanguages.Count > 0;

    public static async Task<string> RecognizeTextAsync(SKBitmap bitmap)
    {
        var result = await RecognizeDetailedAsync(bitmap);
        return result.Text;
    }

    public static async Task<(string Text, List<OcrWordBox> Words)> RecognizeStructuredAsync(SKBitmap bitmap)
    {
        var result = await RecognizeDetailedAsync(bitmap);
        return (result.Text, result.Words);
    }

    public static async Task<(string Text, List<OcrWordBox> Words, List<OcrLineBox> Lines)> RecognizeDetailedAsync(SKBitmap bitmap)
    {
        var wordsList = new List<OcrWordBox>();
        var linesList = new List<OcrLineBox>();

        try
        {
            if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0)
            {
                return (string.Empty, wordsList, linesList);
            }

            // Küçük görsellerde OCR doğruluğunu %300 artırmak için 2x upscale yapıp koordinatları ters çeviriyoruz
            float scale = 1.0f;
            SKBitmap procBitmap = bitmap;
            bool shouldDisposeProc = false;

            if (bitmap.Width < 1000 && bitmap.Height < 1000)
            {
                scale = 2.0f;
                procBitmap = new SKBitmap((int)(bitmap.Width * scale), (int)(bitmap.Height * scale), bitmap.ColorType, bitmap.AlphaType);
                using var c = new SKCanvas(procBitmap);
                c.DrawBitmap(bitmap, new SKRect(0, 0, procBitmap.Width, procBitmap.Height), new SKPaint { FilterQuality = SKFilterQuality.High });
                shouldDisposeProc = true;
            }

            try
            {
                using var image = SKImage.FromBitmap(procBitmap);
                if (image == null) return ("OCR Hatası: Görsel işlenemedi.", wordsList, linesList);

                using var data = image.Encode(SKEncodedImageFormat.Png, 100);
                if (data == null) return ("OCR Hatası: Görsel PNG formatına aktarılamadı.", wordsList, linesList);

                using var memoryStream = new MemoryStream(data.ToArray());
                var randomAccessStream = memoryStream.AsRandomAccessStream();

                var decoder = await BitmapDecoder.CreateAsync(randomAccessStream);
                using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(
                    BitmapPixelFormat.Bgra8,
                    BitmapAlphaMode.Premultiplied,
                    new BitmapTransform(),
                    ExifOrientationMode.RespectExifOrientation,
                    ColorManagementMode.ColorManageToSRgb);

                // Motor Belirleme Stratejisi:
                // 1. Sistemde yüklü Türkçe desteği (tr veya tr-TR)
                OcrEngine? engine = null;
                if (OcrEngine.IsLanguageSupported(new Windows.Globalization.Language("tr")))
                {
                    engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("tr"));
                }
                engine ??= OcrEngine.TryCreateFromUserProfileLanguages();
                if (engine == null && OcrEngine.AvailableRecognizerLanguages.Count > 0)
                {
                    engine = OcrEngine.TryCreateFromLanguage(OcrEngine.AvailableRecognizerLanguages[0]);
                }
                if (engine == null && OcrEngine.IsLanguageSupported(new Windows.Globalization.Language("en-US")))
                {
                    engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"));
                }

                if (engine == null)
                {
                    return ("OCR Hatası: Windows OCR motoru başlatılamadı. Lütfen Windows Dil Ayarlarından OCR paketini kontrol edin.", wordsList, linesList);
                }

                var ocrResult = await engine.RecognizeAsync(softwareBitmap);
                if (ocrResult == null || string.IsNullOrWhiteSpace(ocrResult.Text))
                {
                    return (string.Empty, wordsList, linesList);
                }

                float invScale = 1.0f / scale;

                foreach (var line in ocrResult.Lines)
                {
                    var lineBox = new OcrLineBox
                    {
                        Text = line.Text
                    };

                    float minX = float.MaxValue, minY = float.MaxValue;
                    float maxX = float.MinValue, maxY = float.MinValue;

                    foreach (var word in line.Words)
                    {
                        var wb = new OcrWordBox
                        {
                            Text = word.Text,
                            X = (float)word.BoundingRect.X * invScale,
                            Y = (float)word.BoundingRect.Y * invScale,
                            Width = (float)word.BoundingRect.Width * invScale,
                            Height = (float)word.BoundingRect.Height * invScale
                        };
                        wordsList.Add(wb);
                        lineBox.Words.Add(wb);

                        minX = Math.Min(minX, wb.X);
                        minY = Math.Min(minY, wb.Y);
                        maxX = Math.Max(maxX, wb.X + wb.Width);
                        maxY = Math.Max(maxY, wb.Y + wb.Height);
                    }

                    if (lineBox.Words.Count > 0)
                    {
                        lineBox.X = minX;
                        lineBox.Y = minY;
                        lineBox.Width = maxX - minX;
                        lineBox.Height = maxY - minY;
                        linesList.Add(lineBox);
                    }
                }

                return (ocrResult.Text.Trim(), wordsList, linesList);
            }
            finally
            {
                if (shouldDisposeProc) procBitmap.Dispose();
            }
        }
        catch (Exception ex)
        {
            return ($"OCR Hatası: {ex.Message}", wordsList, linesList);
        }
    }
}
#else
using System.Collections.Generic;
using System.Threading.Tasks;
using SkiaSharp;

namespace WhoShot.Core.Intelligence;

public class OcrWordBox
{
    public string Text { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
    public SKRect Rect => new SKRect(X, Y, X + Width, Y + Height);
}

public class OcrLineBox
{
    public string Text { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
    public List<OcrWordBox> Words { get; set; } = new();
    public SKRect Rect => new SKRect(X, Y, X + Width, Y + Height);
}

public class WindowsOcrService
{
    public static bool IsSupported => false;

    public static Task<string> RecognizeTextAsync(SKBitmap bitmap)
    {
        return Task.FromResult("Windows Media OCR is available on Windows 10/11.");
    }

    public static Task<(string Text, List<OcrWordBox> Words)> RecognizeStructuredAsync(SKBitmap bitmap)
    {
        return Task.FromResult(("Windows Media OCR is available on Windows 10/11.", new List<OcrWordBox>()));
    }

    public static Task<(string Text, List<OcrWordBox> Words, List<OcrLineBox> Lines)> RecognizeDetailedAsync(SKBitmap bitmap)
    {
        return Task.FromResult(("Windows Media OCR is available on Windows 10/11.", new List<OcrWordBox>(), new List<OcrLineBox>()));
    }
}
#endif
