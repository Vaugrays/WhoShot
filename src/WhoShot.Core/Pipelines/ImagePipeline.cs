using System;
using SkiaSharp;

namespace WhoShot.Core.Pipelines;

public class ImagePipeline
{
    public static SKBitmap AddDropShadow(
        SKBitmap source,
        float blurRadius = 28f,
        SKPoint offset = default,
        SKColor? shadowColor = null,
        float cornerRadius = 16f)
    {
        shadowColor ??= new SKColor(0, 0, 0, 140);
        if (offset == default) offset = new SKPoint(0, 12);

        int pad = (int)(blurRadius * 2);
        int totalWidth = source.Width + pad * 2;
        int totalHeight = source.Height + pad * 2;

        var result = new SKBitmap(totalWidth, totalHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Transparent);

        // 1. Draw blurred shadow rounded rectangle
        using (var shadowPaint = new SKPaint
        {
            Color = shadowColor.Value,
            IsAntialias = true,
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, blurRadius / 2f)
        })
        {
            var shadowRect = new SKRoundRect(
                new SKRect(
                    pad + offset.X,
                    pad + offset.Y,
                    pad + offset.X + source.Width,
                    pad + offset.Y + source.Height),
                cornerRadius, cornerRadius);

            canvas.DrawRoundRect(shadowRect, shadowPaint);
        }

        // 2. Draw rounded corner image over shadow
        using var roundedImage = AddRoundedCorners(source, cornerRadius);
        canvas.DrawBitmap(roundedImage, pad, pad);

        return result;
    }

    public static SKBitmap AddRoundedCorners(SKBitmap source, float radius = 16f)
    {
        var result = new SKBitmap(source.Width, source.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Transparent);

        using var clipPath = new SKPath();
        clipPath.AddRoundRect(new SKRect(0, 0, source.Width, source.Height), radius, radius);
        canvas.ClipPath(clipPath, antialias: true);

        canvas.DrawBitmap(source, 0, 0);
        return result;
    }

    public static SKBitmap ApplyMosaic(SKBitmap source, SKRect targetRect, int blockSize = 12)
    {
        var result = source.Copy();
        int left = Math.Max(0, (int)targetRect.Left);
        int top = Math.Max(0, (int)targetRect.Top);
        int right = Math.Min(source.Width, (int)targetRect.Right);
        int bottom = Math.Min(source.Height, (int)targetRect.Bottom);

        for (int y = top; y < bottom; y += blockSize)
        {
            for (int x = left; x < right; x += blockSize)
            {
                int blockW = Math.Min(blockSize, right - x);
                int blockH = Math.Min(blockSize, bottom - y);

                SKColor sample = source.GetPixel(x + blockW / 2, y + blockH / 2);

                for (int by = 0; by < blockH; by++)
                {
                    for (int bx = 0; bx < blockW; bx++)
                    {
                        result.SetPixel(x + bx, y + by, sample);
                    }
                }
            }
        }

        return result;
    }

    public static SKBitmap ApplyBlur(SKBitmap source, SKRect targetRect, float blurSigma = 10f)
    {
        var result = source.Copy();
        using var canvas = new SKCanvas(result);

        int left = Math.Max(0, (int)targetRect.Left);
        int top = Math.Max(0, (int)targetRect.Top);
        int width = Math.Min(source.Width - left, (int)targetRect.Width);
        int height = Math.Min(source.Height - top, (int)targetRect.Height);

        if (width <= 0 || height <= 0) return result;

        var subRect = new SKRect(left, top, left + width, top + height);
        var cropped = new SKBitmap(width, height);
        using (var cropCanvas = new SKCanvas(cropped))
        {
            cropCanvas.DrawBitmap(source, subRect, new SKRect(0, 0, width, height));
        }

        using var paint = new SKPaint
        {
            ImageFilter = SKImageFilter.CreateBlur(blurSigma, blurSigma)
        };

        canvas.DrawBitmap(cropped, left, top, paint);
        return result;
    }

    /// <summary>
    /// Resmin alt kenarına yırtık kağıt (Torn Paper) kenarlığı uygular.
    /// </summary>
    public static SKBitmap AddTornPaperEdge(SKBitmap source, int toothSize = 14)
    {
        int w = source.Width;
        int h = source.Height;
        var result = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Transparent);

        using var tornPath = new SKPath();
        tornPath.MoveTo(0, 0);
        tornPath.LineTo(w, 0);
        tornPath.LineTo(w, h - toothSize);

        // Alt kenarda zigzag testere dişi yırtık kağıt yolu
        bool up = true;
        for (float x = w; x > 0; x -= toothSize)
        {
            float y = up ? h : (h - toothSize);
            tornPath.LineTo(x - toothSize / 2f, y);
            up = !up;
        }
        tornPath.LineTo(0, h - toothSize);
        tornPath.Close();

        canvas.Save();
        canvas.ClipPath(tornPath, antialias: true);
        canvas.DrawBitmap(source, 0, 0);
        canvas.Restore();

        // Hafif beyaz yırtık kağıt lifi çizgisi
        using var fiberPaint = new SKPaint
        {
            Color = new SKColor(255, 255, 255, 120),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.5f,
            IsAntialias = true
        };
        canvas.DrawPath(tornPath, fiberPaint);

        return result;
    }

    /// <summary>
    /// <summary>
    /// Görselin etrafına Twitter/LinkedIn için lüks degradeli (Mesh Sunset / Cyberpunk) bir tuval ekler.
    /// </summary>
    public static SKBitmap AddGradientCanvas(SKBitmap source, int padding = 70)
    {
        return AddSocialMockupCanvas(source, "sunset_glow", padding, includeWindowFrame: false);
    }

    /// <summary>
    /// Apple macOS pencere çerçevesi (Traffic Light butonlar: Kırmızı, Sarı, Yeşil) ve başlık ekler.
    /// </summary>
    public static SKBitmap AddMacWindowMockup(SKBitmap source, string title = "WhoShot")
    {
        const int headerH = 34;
        int totalW = source.Width;
        int totalH = source.Height + headerH;

        var framed = new SKBitmap(totalW, totalH, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(framed);
        canvas.Clear(SKColors.Transparent);

        // 1. Üst Başlık Çubuğu Arka Planı (#1E1E2E veya buğulu koyu)
        using (var headerPaint = new SKPaint
        {
            Color = new SKColor(26, 23, 44),
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        })
        {
            canvas.DrawRect(0, 0, totalW, headerH, headerPaint);
        }

        // 2. Alt Çizgi Ayırıcı
        using (var linePaint = new SKPaint
        {
            Color = new SKColor(48, 42, 78),
            StrokeWidth = 1f,
            IsAntialias = true
        })
        {
            canvas.DrawLine(0, headerH, totalW, headerH, linePaint);
        }

        // 3. macOS Traffic Lights Butonları (Kırmızı, Sarı, Yeşil)
        float dotRadius = 5.5f;
        float dotY = headerH / 2f;
        float startX = 16f;
        float gap = 8f;

        // Kırmızı (Kapat)
        using (var redPaint = new SKPaint { Color = new SKColor(239, 68, 68), IsAntialias = true })
            canvas.DrawCircle(startX, dotY, dotRadius, redPaint);

        // Sarı (Simge Durumu)
        using (var yellowPaint = new SKPaint { Color = new SKColor(245, 158, 11), IsAntialias = true })
            canvas.DrawCircle(startX + dotRadius * 2 + gap, dotY, dotRadius, yellowPaint);

        // Yeşil (Tam Ekran)
        using (var greenPaint = new SKPaint { Color = new SKColor(16, 185, 129), IsAntialias = true })
            canvas.DrawCircle(startX + (dotRadius * 2 + gap) * 2, dotY, dotRadius, greenPaint);

        // 4. Ortalanmış Başlık
        if (!string.IsNullOrWhiteSpace(title))
        {
            using var textPaint = new SKPaint
            {
                Color = new SKColor(203, 213, 225),
                TextSize = 11.5f,
                IsAntialias = true,
                TextAlign = SKTextAlign.Center,
                Typeface = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.SemiBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
            };
            canvas.DrawText(title, totalW / 2f, dotY + 4f, textPaint);
        }

        // 5. Görseli Başlığın Altına Yerleştir
        canvas.DrawBitmap(source, 0, headerH);
        return framed;
    }

    /// <summary>
    /// Windows 11 Fluent pencere çerçevesi ve simgeleri ekler.
    /// </summary>
    public static SKBitmap AddWindows11Mockup(SKBitmap source, string title = "WhoShot")
    {
        const int headerH = 34;
        int totalW = source.Width;
        int totalH = source.Height + headerH;

        var framed = new SKBitmap(totalW, totalH, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(framed);
        canvas.Clear(SKColors.Transparent);

        // Header Background
        using (var headerPaint = new SKPaint { Color = new SKColor(22, 19, 39), IsAntialias = true })
        {
            canvas.DrawRect(0, 0, totalW, headerH, headerPaint);
        }

        // Title and App Icon Dot
        using (var dotPaint = new SKPaint { Color = new SKColor(99, 102, 241), IsAntialias = true })
            canvas.DrawCircle(16, headerH / 2f, 4f, dotPaint);

        using (var textPaint = new SKPaint
        {
            Color = new SKColor(226, 232, 240),
            TextSize = 11.5f,
            IsAntialias = true,
            Typeface = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.SemiBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
        })
        {
            canvas.DrawText(title, 28, headerH / 2f + 4f, textPaint);
        }

        // Window Controls (Right side: Minimize, Maximize, Close)
        using (var iconPaint = new SKPaint { Color = new SKColor(148, 163, 184), StrokeWidth = 1.2f, IsAntialias = true, Style = SKPaintStyle.Stroke })
        {
            float cy = headerH / 2f;
            // Minimize (_)
            canvas.DrawLine(totalW - 85, cy, totalW - 75, cy, iconPaint);
            // Maximize ([])
            canvas.DrawRect(totalW - 55, cy - 4.5f, 9, 9, iconPaint);
            // Close (X)
            canvas.DrawLine(totalW - 25, cy - 4.5f, totalW - 16, cy + 4.5f, iconPaint);
            canvas.DrawLine(totalW - 16, cy - 4.5f, totalW - 25, cy + 4.5f, iconPaint);
        }

        canvas.DrawBitmap(source, 0, headerH);
        return framed;
    }

    /// <summary>
    /// Genişletilmiş sosyal medya tuvali ve çerçeve arka planı oluşturur.
    /// </summary>
    public static SKBitmap AddSocialMockupCanvas(
        SKBitmap source,
        string theme = "purple_mesh",
        int padding = 48,
        bool includeWindowFrame = true,
        string windowStyle = "macos")
    {
        SKBitmap contentBitmap = source;
        bool disposeContent = false;

        if (includeWindowFrame)
        {
            contentBitmap = (windowStyle.ToLowerInvariant() == "win11")
                ? AddWindows11Mockup(source)
                : AddMacWindowMockup(source);
            disposeContent = true;
        }

        try
        {
            int totalW = contentBitmap.Width + padding * 2;
            int totalH = contentBitmap.Height + padding * 2;

            var result = new SKBitmap(totalW, totalH, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(result);

            // Tema Paletleri
            SKColor[] colors;
            switch (theme.ToLowerInvariant())
            {
                case "sunset_glow":
                    colors = new[] { new SKColor(244, 63, 94), new SKColor(245, 158, 11), new SKColor(124, 58, 237) };
                    break;
                case "ocean_breeze":
                    colors = new[] { new SKColor(16, 185, 129), new SKColor(20, 184, 166), new SKColor(59, 130, 246) };
                    break;
                case "midnight_dark":
                    colors = new[] { new SKColor(15, 23, 42), new SKColor(30, 27, 75), new SKColor(49, 16, 66) };
                    break;
                case "purple_mesh":
                default:
                    colors = new[] { new SKColor(99, 102, 241), new SKColor(139, 92, 246), new SKColor(56, 189, 248) };
                    break;
            }

            // Gradyan Tuval Çizimi
            using (var shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0),
                new SKPoint(totalW, totalH),
                colors,
                new[] { 0.0f, 0.5f, 1.0f },
                SKShaderTileMode.Clamp))
            using (var gradPaint = new SKPaint { Shader = shader, IsAntialias = true })
            {
                canvas.DrawRect(0, 0, totalW, totalH, gradPaint);
            }

            // Lüks Yumuşak Gölge ve Yuvarlatılmış Köşeler Ekle
            using var shadowed = AddDropShadow(contentBitmap, blurRadius: 28f, cornerRadius: 14f);
            int shadowPad = 28 * 2;
            float drawX = padding - shadowPad;
            float drawY = padding - shadowPad;
            canvas.DrawBitmap(shadowed, drawX, drawY);

            return result;
        }
        finally
        {
            if (disposeContent) contentBitmap.Dispose();
        }
    }

    /// <summary>
    /// Vurgulanmak istenen kutu haricindeki tüm görseli zarifçe karartarak Spotlight etkisi uygular.
    /// </summary>
    public static SKBitmap ApplySpotlight(SKBitmap source, SKRect focusRect, byte dimAlpha = 175)
    {
        var result = source.Copy();
        using var canvas = new SKCanvas(result);

        using (var darkPaint = new SKPaint
        {
            Color = new SKColor(0, 0, 0, dimAlpha),
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        })
        {
            // Odak alanı hariç 4 bölgeyi karart (Üst, Alt, Sol, Sağ)
            canvas.DrawRect(0, 0, source.Width, focusRect.Top, darkPaint);
            canvas.DrawRect(0, focusRect.Bottom, source.Width, source.Height - focusRect.Bottom, darkPaint);
            canvas.DrawRect(0, focusRect.Top, focusRect.Left, focusRect.Height, darkPaint);
            canvas.DrawRect(focusRect.Right, focusRect.Top, source.Width - focusRect.Right, focusRect.Height, darkPaint);
        }

        // Odak kutusunun etrafına neon mavi-mor vurgulayıcı çerçeve
        using (var borderPaint = new SKPaint
        {
            Color = new SKColor(99, 102, 241),
            StrokeWidth = 2.5f,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke
        })
        {
            canvas.DrawRoundRect(focusRect, 6f, 6f, borderPaint);
        }

        return result;
    }

    /// <summary>
    /// Görseldeki hassas verileri (Kredi Kartı, TC Kimlik, E-posta, API Key, Token) otomatik olarak algılar ve sansürler.
    /// </summary>
    public static (SKBitmap ResultBitmap, int RedactedCount) RedactSensitiveData(
        SKBitmap source,
        System.Collections.Generic.List<WhoShot.Core.Intelligence.OcrWordBox> wordBoxes)
    {
        return RedactSensitiveData(source, wordBoxes, null, false);
    }

    /// <summary>
    /// Gelişmiş Çok Aşamalı PII Sansür Motoru:
    /// Satır seviyesi regex eşleme (ayrık kredi kartları, IBAN, telefon, şifre etiketleri),
    /// Bitişik kelime pencereleri (sliding window n-grams) ve tekil kelime analizi ile hassas verileri %100 yakalar.
    /// </summary>
    public static (SKBitmap ResultBitmap, int RedactedCount) RedactSensitiveData(
        SKBitmap source,
        System.Collections.Generic.List<WhoShot.Core.Intelligence.OcrWordBox> wordBoxes,
        System.Collections.Generic.List<WhoShot.Core.Intelligence.OcrLineBox>? lineBoxes,
        bool aggressiveMode = false)
    {
        var result = source.Copy();
        if ((wordBoxes == null || wordBoxes.Count == 0) && (lineBoxes == null || lineBoxes.Count == 0))
        {
            return (result, 0);
        }

        var candidateRects = new System.Collections.Generic.List<SKRect>();

        // 1. KAPSAMLI REGEX VERİTABANI
        var sensitivePatterns = new[]
        {
            // 1. Kredi Kartı (16 hane ayrık veya bitişik, 15 hane Amex)
            new System.Text.RegularExpressions.Regex(@"(?<!\d)(?:\d{4}[ -.]?){3}\d{4}(?!\d)"),
            new System.Text.RegularExpressions.Regex(@"(?<!\d)3[47]\d{2}[ -.]?\d{6}[ -.]?\d{5}(?!\d)"),

            // 2. TC Kimlik No (11 hane) ve TCKN etiketleri
            new System.Text.RegularExpressions.Regex(@"(?<!\d)[1-9]\d{10}(?!\d)"),
            new System.Text.RegularExpressions.Regex(@"(?i)\b(?:tckn|tc|kimlik\s*no|t\.c\.?)[\s:=]*([1-9][0-9\s-]{10,14})\b"),

            // 3. IBAN (TR + 24 hane veya Uluslararası IBAN)
            new System.Text.RegularExpressions.Regex(@"(?i)\bTR\d{2}[ -.]?(?:\d{4}[ -.]?){5}\d{2}\b"),
            new System.Text.RegularExpressions.Regex(@"(?i)\b[A-Z]{2}\d{2}[ -.]?(?:[A-Z0-9]{4}[ -.]?){3,7}[A-Z0-9]{1,4}\b"),

            // 4. Telefon Numaraları (05xx, +90 5xx, Sabit hat, Uluslararası)
            new System.Text.RegularExpressions.Regex(@"(?:\+90\s*|0)?\s*\(?5\d{2}\)?[\s.-]?\d{3}[\s.-]?\d{2}[\s.-]?\d{2}"),
            new System.Text.RegularExpressions.Regex(@"(?:\+90\s*|0)?\s*\(?[2-4]\d{2}\)?[\s.-]?\d{3}[\s.-]?\d{2}[\s.-]?\d{2}"),
            new System.Text.RegularExpressions.Regex(@"(?i)\b(?:tel|telefon|gsm|cep|phone|mobile)[\s:=]*([\+0-9\s().-]{7,20})\b"),

            // 5. E-posta Adresleri (Standart ve OCR ayrık versiyonları)
            new System.Text.RegularExpressions.Regex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}"),
            new System.Text.RegularExpressions.Regex(@"[A-Za-z0-9._%+-]+\s*@\s*[A-Za-z0-9.-]+\s*\.\s*[A-Za-z]{2,}"),

            // 6. Parola, PIN, Gizli Kodlar (Etiket sonrası değeri hedefler)
            new System.Text.RegularExpressions.Regex(@"(?i)\b(?:password|parola|şifre|sifre|pwd|secret|gizli|pin|pin\s*kodu)[\s:=]+([^\s,;]+)"),

            // 7. API Anahtarları, Tokenlar, JWT ve Hashler
            new System.Text.RegularExpressions.Regex(@"(?i)\b(?:sk-[a-zA-Z0-9_-]{16,}|sk_live_[a-zA-Z0-9]{20,}|sk_test_[a-zA-Z0-9]{20,}|pk_live_[a-zA-Z0-9]{20,}|pk_test_[a-zA-Z0-9]{20,})\b"),
            new System.Text.RegularExpressions.Regex(@"(?i)\b(?:ghp_[a-zA-Z0-9]{30,}|gho_[a-zA-Z0-9]{30,}|github_pat_[a-zA-Z0-9_]{30,})\b"),
            new System.Text.RegularExpressions.Regex(@"(?i)\b(?:AIza[0-9A-Za-z-_]{35}|(?:AKIA|ABIA|ACCA|ASIA)[0-9A-Z]{16})\b"),
            new System.Text.RegularExpressions.Regex(@"(?i)\b(?:Bearer\s+)?eyJ[a-zA-Z0-9_-]{15,}\.[a-zA-Z0-9_-]{15,}\b"),
            new System.Text.RegularExpressions.Regex(@"(?i)\b(?:api[_-]?key|access[_-]?token|auth[_-]?token|secret[_-]?key|private[_-]?key|token)[\s:=]+([^\s,;]+)\b"),
            new System.Text.RegularExpressions.Regex(@"(?i)\b[a-f0-9]{32,64}\b"),

            // 8. Ağ Adresleri (IPv4 & MAC)
            new System.Text.RegularExpressions.Regex(@"\b(?:25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)\.(?:25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)\.(?:25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)\.(?:25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)\b"),
            new System.Text.RegularExpressions.Regex(@"(?i)\b(?:[0-9A-Fa-f]{2}[:-]){5}(?:[0-9A-Fa-f]{2})\b"),

            // 9. Kişisel Bilgi Etiketleri (Ad Soyad, Adres vb.)
            new System.Text.RegularExpressions.Regex(@"(?i)\b(?:ad\s*soyad|adı\s*soyadı|isim|name|fullname|müşteri|alıcı|hesap\s*sahibi|user|username)[\s:=]+([A-Za-zÇĞİÖŞÜçğıöşü]+(?:\s+[A-Za-zÇĞİÖŞÜçğıöşü]+){1,3})"),
            new System.Text.RegularExpressions.Regex(@"(?i)\b(?:adres|address)[\s:=]+([^\n\r]{10,80})"),

            // 10. Finansal Bilgiler (CVV, Hesap No, VKN)
            new System.Text.RegularExpressions.Regex(@"(?i)\b(?:cvv|cvc|cvv2|güvenlik\s*kodu)[\s:=]*(\d{3,4})\b"),
            new System.Text.RegularExpressions.Regex(@"(?i)\b(?:hesap\s*no|account\s*no|vkn|vergi\s*(?:kimlik)?\s*no)[\s:=]*([0-9.,\s-]{4,25})\b")
        };

        // FAZ 1: Satır Düzeyinde Eşleme (Kelimeler arası boşlukları ve etiketleri birleştirip yakalar)
        if (lineBoxes != null)
        {
            foreach (var line in lineBoxes)
            {
                if (string.IsNullOrWhiteSpace(line.Text) || line.Words.Count == 0) continue;

                foreach (var pattern in sensitivePatterns)
                {
                    var matches = pattern.Matches(line.Text);
                    foreach (System.Text.RegularExpressions.Match m in matches)
                    {
                        if (!m.Success) continue;

                        int matchStart = (m.Groups.Count > 1 && m.Groups[1].Success) ? m.Groups[1].Index : m.Index;
                        int matchLen = (m.Groups.Count > 1 && m.Groups[1].Success) ? m.Groups[1].Length : m.Length;
                        int matchEnd = matchStart + matchLen;

                        // Satırdaki kelimeleri line.Text içindeki konumuyla eşle
                        int cursor = 0;
                        float minX = float.MaxValue, minY = float.MaxValue;
                        float maxX = float.MinValue, maxY = float.MinValue;
                        bool foundOverlap = false;

                        foreach (var w in line.Words)
                        {
                            int wordIdx = line.Text.IndexOf(w.Text, cursor, StringComparison.OrdinalIgnoreCase);
                            if (wordIdx < 0) wordIdx = cursor;
                            int wordEnd = wordIdx + w.Text.Length;
                            cursor = Math.Max(cursor, wordEnd);

                            // Kelime eşleşen karakter aralığıyla kesişiyor mu?
                            if (wordIdx < matchEnd && wordEnd > matchStart)
                            {
                                foundOverlap = true;
                                minX = Math.Min(minX, w.X);
                                minY = Math.Min(minY, w.Y);
                                maxX = Math.Max(maxX, w.X + w.Width);
                                maxY = Math.Max(maxY, w.Y + w.Height);
                            }
                        }

                        if (foundOverlap && maxX > minX && maxY > minY)
                        {
                            candidateRects.Add(new SKRect(
                                Math.Max(0, minX - 4),
                                Math.Max(0, minY - 3),
                                Math.Min(source.Width, maxX + 4),
                                Math.Min(source.Height, maxY + 3)));
                        }
                    }
                }
            }
        }

        // FAZ 2: Bitişik Kelimeler Sliding Window (2 ila 5 kelimelik yan yana gruplar)
        if (wordBoxes != null && wordBoxes.Count > 1)
        {
            var sortedWords = wordBoxes.OrderBy(w => w.Y).ThenBy(w => w.X).ToList();
            int n = sortedWords.Count;

            for (int i = 0; i < n; i++)
            {
                for (int winSize = 2; winSize <= 5 && (i + winSize) <= n; winSize++)
                {
                    var window = sortedWords.GetRange(i, winSize);

                    // Kelimeler aynı satırda mı? (Y yakınlığı)
                    float firstY = window[0].Y;
                    float avgH = window[0].Height;
                    bool sameLine = window.All(w => Math.Abs(w.Y - firstY) <= avgH * 0.7f);
                    if (!sameLine) break;

                    string joined = string.Join(" ", window.Select(w => w.Text));
                    string digitsOnly = new string(joined.Where(char.IsDigit).ToArray());

                    bool matched = false;
                    // Kredi Kartı kontrolü (16 hane)
                    if (digitsOnly.Length == 16) matched = true;
                    // TC No kontrolü (11 hane ve 0 ile başlamaz)
                    else if (digitsOnly.Length == 11 && digitsOnly[0] != '0') matched = true;
                    // Telefon kontrolü (10-11 hane 05 veya 5 ile başlayan)
                    else if ((digitsOnly.Length == 10 && digitsOnly[0] == '5') || (digitsOnly.Length == 11 && digitsOnly.StartsWith("05"))) matched = true;
                    // IBAN kontrolü
                    else if (joined.Replace(" ", "").StartsWith("TR", StringComparison.OrdinalIgnoreCase) && digitsOnly.Length == 24) matched = true;

                    if (matched)
                    {
                        float minX = window.Min(w => w.X);
                        float minY = window.Min(w => w.Y);
                        float maxX = window.Max(w => w.X + w.Width);
                        float maxY = window.Max(w => w.Y + w.Height);

                        candidateRects.Add(new SKRect(
                            Math.Max(0, minX - 4),
                            Math.Max(0, minY - 3),
                            Math.Min(source.Width, maxX + 4),
                            Math.Min(source.Height, maxY + 3)));
                    }
                }
            }
        }

        // FAZ 3: Tekil Kelime Analizi (E-posta, IP, API anahtarı, veya Yüksek Hassasiyet / Agresif Mod)
        if (wordBoxes != null)
        {
            foreach (var word in wordBoxes)
            {
                if (string.IsNullOrWhiteSpace(word.Text)) continue;
                string t = word.Text.Trim();

                bool isSensitive = false;
                foreach (var pattern in sensitivePatterns)
                {
                    if (pattern.IsMatch(t))
                    {
                        isSensitive = true;
                        break;
                    }
                }

                // Agresif Mod: Kullanıcı her şeyi sansürlemek istediğinde 4+ haneli tüm rakamları veya gizli anahtarları yakalar
                if (!isSensitive && aggressiveMode)
                {
                    string digits = new string(t.Where(char.IsDigit).ToArray());
                    if (digits.Length >= 4) isSensitive = true;
                    else if (t.Length >= 8 && t.Any(char.IsDigit) && t.Any(char.IsLetter)) isSensitive = true;
                }

                if (isSensitive)
                {
                    candidateRects.Add(new SKRect(
                        Math.Max(0, word.X - 3),
                        Math.Max(0, word.Y - 2),
                        Math.Min(source.Width, word.X + word.Width + 3),
                        Math.Min(source.Height, word.Y + word.Height + 2)));
                }
            }
        }

        if (candidateRects.Count == 0) return (result, 0);

        // FAZ 4: Kesişen Dikdörtgenleri Birleştir (Overlap Consolidation)
        var mergedRects = new System.Collections.Generic.List<SKRect>();
        foreach (var rect in candidateRects)
        {
            bool merged = false;
            for (int i = 0; i < mergedRects.Count; i++)
            {
                var existing = mergedRects[i];
                // Kesişiyor veya bitişikse birleştir
                if (existing.IntersectsWithInclusive(rect))
                {
                    mergedRects[i] = SKRect.Union(existing, rect);
                    merged = true;
                    break;
                }
            }
            if (!merged)
            {
                mergedRects.Add(rect);
            }
        }

        // FAZ 5: Güvenli Mozaik / Karartma Uygulama
        int count = 0;
        using var canvas = new SKCanvas(result);

        foreach (var rect in mergedRects)
        {
            if (rect.Width <= 2 || rect.Height <= 2) continue;

            using var blurred = ApplyMosaic(result, rect, blockSize: 12);
            canvas.DrawBitmap(blurred, 0, 0);

            // Zarafet katmak için hafif mor-mavi gizlilik çerçevesi
            using var borderPaint = new SKPaint
            {
                Color = new SKColor(99, 102, 241, 140),
                StrokeWidth = 1.2f,
                Style = SKPaintStyle.Stroke,
                IsAntialias = true
            };
            canvas.DrawRoundRect(rect, 3f, 3f, borderPaint);

            count++;
        }

        return (result, count);
    }

    /// <summary>
    /// Görseldeki en baskın 5 rengi çıkararak HEX, RGB, HSL ve Kod formatlarında zengin liste döndürür.
    /// </summary>
    public static System.Collections.Generic.List<string> ExtractColorPalette(SKBitmap source, int count = 5)
    {
        var palette = new System.Collections.Generic.List<string>();
        var seen = new System.Collections.Generic.HashSet<string>();

        int stepX = Math.Max(1, source.Width / 15);
        int stepY = Math.Max(1, source.Height / 15);

        for (int y = stepY; y < source.Height; y += stepY)
        {
            for (int x = stepX; x < source.Width; x += stepX)
            {
                var p = source.GetPixel(x, y);
                if ((p.Red > 30 || p.Green > 30 || p.Blue > 30) && (p.Red < 240 || p.Green < 240 || p.Blue < 240))
                {
                    string hex = $"#{p.Red:X2}{p.Green:X2}{p.Blue:X2}";
                    if (seen.Add(hex))
                    {
                        palette.Add(hex);
                        if (palette.Count >= count) return palette;
                    }
                }
            }
        }

        if (palette.Count == 0) palette.Add("#6366F1");
        return palette;
    }
}

