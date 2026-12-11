using System;
using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using WhoShot.Core.Capture;
using WhoShot.Core.Intelligence;
using WhoShot.UI.Overlays;

namespace WhoShot.UI.Views;

public partial class DevConsoleWindow : Window
{
    public DevConsoleWindow()
    {
        InitializeComponent();
        Log("⚡ WhoShot Geliştirici Modu başlatıldı.");
        Log($"💻 PID: {Environment.ProcessId} • OS: Windows 64-bit • Runtime: .NET 9.0");
        Log("🤖 REA Köprüsü dinlemede: http://127.0.0.1:24682");
        Log("⌨️ Global Kısayollar devrede: [PrtSc] Bölge, [Ctrl+PrtSc] Tam Ekran");
    }

    public void Log(string message)
    {
        Dispatcher.Invoke(() =>
        {
            TxtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\n");
            TxtLog.ScrollToEnd();
        });
    }

    private void BtnTestCapture_Click(object sender, RoutedEventArgs e)
    {
        Log("Trigger: Bölge Yakalama Katmanı Açılıyor...");
        App.TriggerCapture();
    }

    private void BtnTestRecord_Click(object sender, RoutedEventArgs e)
    {
        Log("Trigger: Örnek 600x400 Bölge Video/GIF Kaydı Başlatılıyor...");
        var recBar = new RecordingControlBar(new System.Drawing.Rectangle(200, 200, 600, 400));
        recBar.Show();
        recBar.Activate();
    }

    private async void BtnTestOcr_Click(object sender, RoutedEventArgs e)
    {
        Log("Trigger: Tam Ekran Üzerinde Hızlı OCR Test Ediliyor...");
        using var fullBmp = ScreenCaptureEngine.CaptureVirtualScreen();
        string text = await WindowsOcrService.RecognizeTextAsync(fullBmp);
        Log($"OCR Sonucu:\n{text}");
    }

    private void BtnOpenSettings_Click(object sender, RoutedEventArgs e)
    {
        Log("Trigger: Ayarlar Penceresi Açılıyor...");
        var settings = new SettingsWindow();
        settings.ShowDialog();
    }

    private async void BtnPingRea_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            string res = await client.GetStringAsync("http://127.0.0.1:24682/api/status");
            Log($"REA Ping Başarılı (200 OK): {res}");
        }
        catch (Exception ex)
        {
            Log($"REA Ping Hatası: {ex.Message}");
        }
    }

    private void BtnClearLog_Click(object sender, RoutedEventArgs e)
    {
        TxtLog.Clear();
    }
}
