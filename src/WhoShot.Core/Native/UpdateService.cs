using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

namespace WhoShot.Core.Native;

public sealed class UpdateCheckResult
{
    public bool Success { get; init; }
    public bool UpdateAvailable { get; init; }
    public bool RequiresAuth { get; init; }
    public string CurrentVersion { get; init; } = "1.0.0";
    public string LatestVersion { get; init; } = "1.0.0";
    public string ReleaseNotes { get; init; } = "";
    public string ReleasePageUrl { get; init; } = "";
    public string? AssetApiUrl { get; init; }
    public string? BrowserDownloadUrl { get; init; }
    public string? AssetName { get; init; }
    public string ErrorMessage { get; init; } = "";
}

public static class UpdateService
{
    private static readonly HttpClient _http = new()
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    public static Version GetCurrentVersion()
    {
        var v = Assembly.GetEntryAssembly()?.GetName().Version;
        if (v == null) return new Version(1, 0, 0);
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    public static async Task<UpdateCheckResult> CheckForUpdatesAsync(string repo, string? token = null)
    {
        var current = GetCurrentVersion();
        string currentStr = $"{current.Major}.{current.Minor}.{current.Build}";

        if (string.IsNullOrWhiteSpace(repo) || !repo.Contains('/'))
        {
            return new UpdateCheckResult
            {
                Success = false,
                CurrentVersion = currentStr,
                ErrorMessage = "Geçersiz GitHub depo adı (örnek: Kullanici/WhoShot)."
            };
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repo.Trim()}/releases/latest");
            req.Headers.UserAgent.ParseAdd("WhoShot-Updater/1.0");
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            if (!string.IsNullOrWhiteSpace(token))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
            }

            using var res = await _http.SendAsync(req);
            if (res.StatusCode == HttpStatusCode.NotFound || res.StatusCode == HttpStatusCode.Unauthorized)
            {
                return new UpdateCheckResult
                {
                    Success = false,
                    RequiresAuth = true,
                    CurrentVersion = currentStr,
                    ErrorMessage = "Sürüm bulunamadı veya depo gizli (Private). Gizli depo için Ayarlar > Hakkında bölümünden GitHub Token girin."
                };
            }

            if (!res.IsSuccessStatusCode)
            {
                return new UpdateCheckResult
                {
                    Success = false,
                    CurrentVersion = currentStr,
                    ErrorMessage = $"GitHub API hatası: {(int)res.StatusCode} {res.ReasonPhrase}"
                };
            }

            string json = await res.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? "1.0.0") : "1.0.0";
            string cleanTag = tag.Trim().TrimStart('v', 'V');
            string htmlUrl = root.TryGetProperty("html_url", out var urlEl) ? (urlEl.GetString() ?? "") : "";
            string body = root.TryGetProperty("body", out var bodyEl) ? (bodyEl.GetString() ?? "") : "";

            string? assetApiUrl = null;
            string? browserUrl = null;
            string? assetName = null;

            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? "") : "";
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                        name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                    {
                        assetName = name;
                        assetApiUrl = asset.TryGetProperty("url", out var aEl) ? aEl.GetString() : null;
                        browserUrl = asset.TryGetProperty("browser_download_url", out var bEl) ? bEl.GetString() : null;
                        break;
                    }
                }
            }

            bool updateAvailable = false;
            if (Version.TryParse(cleanTag, out var latest))
            {
                var normalizedLatest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
                updateAvailable = normalizedLatest > current;
            }

            return new UpdateCheckResult
            {
                Success = true,
                UpdateAvailable = updateAvailable,
                CurrentVersion = currentStr,
                LatestVersion = cleanTag,
                ReleaseNotes = body,
                ReleasePageUrl = htmlUrl,
                AssetApiUrl = assetApiUrl,
                BrowserDownloadUrl = browserUrl,
                AssetName = assetName
            };
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult
            {
                Success = false,
                CurrentVersion = currentStr,
                ErrorMessage = $"Güncelleme kontrolü başarısız: {ex.Message}"
            };
        }
    }

    public static async Task<bool> DownloadAndRunInstallerAsync(UpdateCheckResult update, string? token = null)
    {
        string? downloadUrl = !string.IsNullOrWhiteSpace(token) && !string.IsNullOrWhiteSpace(update.AssetApiUrl)
            ? update.AssetApiUrl
            : update.BrowserDownloadUrl;

        if (string.IsNullOrWhiteSpace(downloadUrl)) return false;

        string tempDir = Path.Combine(Path.GetTempPath(), "WhoShot_Update");
        Directory.CreateDirectory(tempDir);
        string exePath = Path.Combine(tempDir, string.IsNullOrWhiteSpace(update.AssetName) ? "WhoShot_Setup.exe" : update.AssetName);

        using var req = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
        req.Headers.UserAgent.ParseAdd("WhoShot-Updater/1.0");
        if (!string.IsNullOrWhiteSpace(token))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/octet-stream"));
        }

        using var downloadClient = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        using var res = await downloadClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
        if (!res.IsSuccessStatusCode) return false;

        await using (var src = await res.Content.ReadAsStreamAsync())
        await using (var dst = File.Create(exePath))
        {
            await src.CopyToAsync(dst);
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = exePath,
            Arguments = "/SILENT /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS",
            UseShellExecute = true
        });

        return true;
    }
}
