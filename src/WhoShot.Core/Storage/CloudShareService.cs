using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using SkiaSharp;

namespace WhoShot.Core.Storage;

public static class CloudShareService
{
    private static readonly HttpClient _httpClient = new();

    /// <summary>
    /// Görseli Discord Webhook'una zengin bir içerik kartı (embed) olarak yükler.
    /// </summary>
    public static async Task<(bool Success, string Message)> UploadToDiscordWebhookAsync(
        SKBitmap bitmap,
        string webhookUrl,
        string messageTitle = "WhoShot Ekran Görüntüsü Paylaşımı")
    {
        try
        {
            if (string.IsNullOrWhiteSpace(webhookUrl))
            {
                return (false, "Discord Webhook URL adresi boş olamaz.");
            }

            var opt = ImageOptimizerService.Optimize(bitmap, true, "webp_smart", 1920, 88);
            byte[] fileBytes = opt.Data;
            string fileName = $"whoshot_capture{opt.Extension}";
            string mimeType = opt.Extension == ".webp" ? "image/webp" : "image/png";

            using var form = new MultipartFormDataContent();
            var fileContent = new ByteArrayContent(fileBytes);
            fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse(mimeType);
            form.Add(fileContent, "files[0]", fileName);

            var payload = new
            {
                content = $"📸 **{messageTitle}**\n*WhoShot v2.5 Desktop Suite*",
                embeds = new[]
                {
                    new
                    {
                        title = messageTitle,
                        color = 0x6366F1, // Purple-indigo
                        image = new { url = $"attachment://{fileName}" },
                        footer = new { text = $"Boyut: {opt.Width}x{opt.Height} px • {opt.FormatSummary()} • {DateTime.Now:yyyy-MM-dd HH:mm}" }
                    }
                }
            };

            string jsonPayload = JsonSerializer.Serialize(payload);
            form.Add(new StringContent(jsonPayload), "payload_json");

            var response = await _httpClient.PostAsync(webhookUrl, form);
            if (response.IsSuccessStatusCode)
            {
                return (true, "Görsel Discord kanalına başarıyla gönderildi!");
            }

            string err = await response.Content.ReadAsStringAsync();
            return (false, $"Discord Gönderim Hatası: {response.StatusCode}");
        }
        catch (Exception ex)
        {
            return (false, $"Hata: {ex.Message}");
        }
    }

    /// <summary>
    /// Görseli Imgur'a anonim olarak yükler ve doğrudan herkese açık bağlantısını (link) döner.
    /// </summary>
    public static async Task<(bool Success, string? Url, string Message)> UploadToImgurAsync(
        SKBitmap bitmap,
        string clientId = "4e58b88d22dfb2b") // Public fallback client id
    {
        try
        {
            var opt = ImageOptimizerService.Optimize(bitmap, true, "webp_smart", 1920, 88);
            byte[] fileBytes = opt.Data;
            string mimeType = opt.Extension == ".webp" ? "image/webp" : "image/png";

            using var form = new MultipartFormDataContent();
            var fileContent = new ByteArrayContent(fileBytes);
            fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse(mimeType);
            form.Add(fileContent, "image");

            var request = new HttpRequestMessage(HttpMethod.Post, "https://api.imgur.com/3/image")
            {
                Content = form
            };
            request.Headers.Add("Authorization", $"Client-ID {clientId}");

            var response = await _httpClient.SendAsync(request);
            string responseText = await response.Content.ReadAsStringAsync();

            if (response.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(responseText);
                if (doc.RootElement.TryGetProperty("data", out var dataElem) &&
                    dataElem.TryGetProperty("link", out var linkElem))
                {
                    string link = linkElem.GetString() ?? "";
                    return (true, link, "Görsel Imgur'a yüklendi ve bağlantı panoya kopyalandı!");
                }
            }

            return (false, null, "Imgur API yanıtı çözümlenemedi.");
        }
        catch (Exception ex)
        {
            return (false, null, $"Imgur Yükleme Hatası: {ex.Message}");
        }
    }
}

