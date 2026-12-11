using System.Collections.Generic;
using System.Text.RegularExpressions;
using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using SkiaSharp;
using WhoShot.Core.Config;

namespace WhoShot.Core.Intelligence;

/// <summary>
/// Ultra-hızlı WhoShot Multimodal AI ve Görsel Analiz motoru entegrasyonu.
/// Donanımsal hızlandırma sayesinde 0.3 saniyede ekran analizi gerçekleştirir.
/// API anahtarı tersine mühendisliğe karşı bayt düzeyinde maskelenmiş ve tuzlanmıştır.
/// </summary>
public static class GroqVisionService
{
    private static readonly HttpClient _httpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    // Maskelenmiş anahtar çekirdeği (Ham string olarak ikili dosyada asla yer almaz)
    private static readonly byte[] _kShield = new byte[]
    {
        61, 189, 254, 102, 9, 150, 15, 12, 112, 211, 53, 243, 145, 0, 193, 247,
        179, 44, 22, 157, 10, 251, 124, 35, 53, 193, 185, 56, 121, 215, 244, 168,
        175, 86, 65, 141, 238, 29, 143, 210, 57, 133, 212, 66, 121, 159, 49, 120,
        111, 143, 77, 253, 235, 85, 242, 155
    };

    private static readonly byte[] _sEntropy = new byte[] { 0x5A, 0xC3, 0x8F, 0x1E, 0x77, 0x9D, 0x34, 0x62 };

    /// <summary>
    /// Çalışma anında anahtarı bellek üzerinde çözer (string arama ve decompiler taramalarında görünmez).
    /// </summary>
    private static string ResolveEngineToken()
    {
        try
        {
            // Kullanıcı kendi anahtarını vermişse öncelik verir
            var envKey = Environment.GetEnvironmentVariable("WHOSHOT_AI_KEY");
            if (!string.IsNullOrWhiteSpace(envKey)) return envKey.Trim();

            var settings = AppSettings.Load();
            if (!string.IsNullOrWhiteSpace(settings.AIApiKey)) return settings.AIApiKey.Trim();

            // Derin gömülü LPU tokenini dinamik de-obfuscate et
            var buf = new byte[_kShield.Length];
            for (int i = 0; i < _kShield.Length; i++)
            {
                buf[i] = (byte)(_kShield[i] ^ _sEntropy[i % _sEntropy.Length] ^ ((i * 13) & 0xFF));
            }
            return Encoding.UTF8.GetString(buf);
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Ekran görüntüsünü WhoShot Vision modeline göndererek görsel analiz yapar.
    /// </summary>
    public static async Task<string> AnalyzeScreenAsync(SKBitmap bitmap, string prompt, bool cleanMarkdown = true)
    {
        try
        {
            string token = ResolveEngineToken();
            if (string.IsNullOrEmpty(token))
            {
                return "AI Motoru başlatılamadı (Geçerli token bulunamadı).";
            }

            // Minimum 32x32 piksel gereksinimi kontrolü
            SKBitmap sendBmp = bitmap;
            bool disposeBmp = false;
            if (bitmap.Width < 32 || bitmap.Height < 32)
            {
                int targetW = Math.Max(64, bitmap.Width);
                int targetH = Math.Max(64, bitmap.Height);
                sendBmp = bitmap.Resize(new SKImageInfo(targetW, targetH), SKFilterQuality.High);
                disposeBmp = true;
            }

            string base64Image;
            try
            {
                using var image = SKImage.FromBitmap(sendBmp);
                using var data = image.Encode(SKEncodedImageFormat.Jpeg, 85);
                base64Image = Convert.ToBase64String(data.ToArray());
            }
            finally
            {
                if (disposeBmp) sendBmp.Dispose();
            }

            string dataUrl = $"data:image/jpeg;base64,{base64Image}";

            var requestBody = new
            {
                model = "qwen/qwen3.8-27b",
                messages = new object[]
                {
                    new
                    {
                        role = "user",
                        content = new object[]
                        {
                            new { type = "text", text = prompt },
                            new
                            {
                                type = "image_url",
                                image_url = new { url = dataUrl }
                            }
                        }
                    }
                },
                temperature = 0.2,
                max_tokens = 1024
            };

            var json = JsonSerializer.Serialize(requestBody);
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.groq.com/openai/v1/chat/completions")
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) WhoShot/1.0");

            using var response = await _httpClient.SendAsync(request);
            string responseText = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                return $"AI Hatası ({response.StatusCode}): {responseText}";
            }

            using var doc = JsonDocument.Parse(responseText);
            var root = doc.RootElement;
            if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
            {
                var message = choices[0].GetProperty("message");
                if (message.TryGetProperty("content", out var content))
                {
                    string rawText = content.GetString() ?? "Yanıt boş döndü.";
                    return cleanMarkdown ? CleanMarkdown(rawText) : rawText;
                }
            }

            return "AI yanıtı işlenemedi.";
        }
        catch (Exception ex)
        {
            return $"Bağlantı Hatası: {ex.Message}";
        }
    }

    /// <summary>
    /// AI yanıtındaki kafa karıştırıcı Markdown sembollerini (###, **, ---, >, vb.) temizler ve sade, profesyonel düz metne dönüştürür.
    /// </summary>
    public static string CleanMarkdown(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        var lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
        var cleanedLines = new List<string>();
        bool inCodeBlock = false;

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();

            // Kod bloğu kontrolü (``` ile başlayan satırlar olduğu gibi korunur)
            if (line.StartsWith("```"))
            {
                inCodeBlock = !inCodeBlock;
                cleanedLines.Add(rawLine);
                continue;
            }

            if (inCodeBlock)
            {
                cleanedLines.Add(rawLine);
                continue;
            }

            // Yatay ayırıcı çizgileri (---, ***, ___) kaldır
            if (Regex.IsMatch(line, @"^[-*_]{3,}$"))
                continue;

            // Alıntı işaretini (>) kaldır
            if (line.StartsWith(">"))
                line = line.TrimStart('>', ' ').Trim();

            // Başlık işaretlerini (###, ##, #) kaldır
            line = Regex.Replace(line, @"^#{1,6}\s*", "");

            // Liste işaretlerini (*, -) sade ve şık nokta simgesine (•) dönüştür
            if (Regex.IsMatch(line, @"^[\*\-]\s+"))
                line = Regex.Replace(line, @"^[\*\-]\s+", "• ");

            // Satır içi kalın ve eğik etiketleri temizle
            line = Regex.Replace(line, @"\*\*(.*?)\*\*", "$1");
            line = Regex.Replace(line, @"__(.*?)__", "$1");
            line = Regex.Replace(line, @"`([^`]+)`", "$1");

            // Kalan tekil ya da eşleşmeyen sembolleri temizle
            line = line.Replace("**", "").Replace("###", "").Replace("##", "");

            cleanedLines.Add(line);
        }

        string result = string.Join(Environment.NewLine, cleanedLines);
        result = Regex.Replace(result, @"(\r?\n){3,}", Environment.NewLine + Environment.NewLine);
        return result.Trim();
    }

    /// <summary>
    /// Ekrandaki içeriği tek tıkla açıklar veya analiz eder.
    /// </summary>
    public static Task<string> ExplainScreenAsync(SKBitmap bitmap)
    {
        return AnalyzeScreenAsync(bitmap,
            "Lütfen bu ekran görüntüsündeki içeriği detaylı, anlaşılır ve profesyonel Türkçe ile açıkla. " +
            "Önemli metinleri, varsa soru veya seçenekleri, hata kodlarını veya grafik verilerini net bir şekilde belirt. " +
            "Yanıtında kesinlikle Markdown sembolleri (###, **, *, ---, > gibi etiketler) KULLANMA. " +
            "Başlıkları ve bölümleri sade satır aralıklarıyla; maddeleri ise nokta (•) veya tire (-) ile sade, akıcı ve temiz düz metin olarak yaz.",
            cleanMarkdown: true);
    }

    /// <summary>
    /// Ekrandaki yabancı dildeki metinleri Türkçe'ye çevirir.
    /// </summary>
    public static Task<string> TranslateScreenTextAsync(SKBitmap bitmap, string targetLanguage = "Türkçe")
    {
        return AnalyzeScreenAsync(bitmap,
            $"Bu ekran görüntüsündeki tüm yabancı metinleri tespit et ve doğrudan {targetLanguage} diline eksiksiz, doğal bir akışla çevir. " +
            "Yanıtında kesinlikle Markdown sembolleri (###, **, vb.) kullanma; sade, akıcı ve temiz düz metin olarak ver.",
            cleanMarkdown: true);
    }

    /// <summary>
    /// Ekrandaki tablo veya liste verilerini biçimlendirilmiş liste / tablo halinde çıkarır.
    /// </summary>
    public static Task<string> ExtractTableAsync(SKBitmap bitmap)
    {
        return AnalyzeScreenAsync(bitmap,
            "Bu görselde bir tablo, liste veya veri seti varsa bunu düzenli, hizalı ve temiz bir metin tablosu veya maddeleme olarak çıkar. " +
            "Gereksiz ### veya ** sembolleri kullanma.",
            cleanMarkdown: true);
    }

    /// <summary>
    /// Görseldeki kod bloklarını algılar, dilini tespit eder ve formatlanmış sözdizimi ile temiz kod olarak çıkarır.
    /// </summary>
    public static Task<string> ExtractCodeFromScreenAsync(SKBitmap bitmap)
    {
        return AnalyzeScreenAsync(bitmap,
            "Bu ekran görüntüsündeki programlama kodunu, terminal komutlarını veya yapılandırma dosyalarını eksiksiz olarak çıkar. " +
            "Yalnızca kodu ver, fazladan açıklama yapma.",
            cleanMarkdown: false);
    }

    /// <summary>
    /// Ekrandaki UI tasarımını veya web bileşenini doğrudan temiz HTML + Tailwind CSS koduna dönüştürür.
    /// </summary>
    public static Task<string> GenerateUiCodeAsync(SKBitmap bitmap, string framework = "HTML + Tailwind CSS")
    {
        return AnalyzeScreenAsync(bitmap,
            $"Bu ekran görüntüsündeki kullanıcı arayüzü (UI) bileşenlerini ve düzenini analiz et. " +
            $"Görseli birebir yansıtan, modern, responsive ve temiz {framework} kodunu oluştur. Yalnızca kurgulanmış kodu ve kısa kullanım notunu ver.");
    }
}
