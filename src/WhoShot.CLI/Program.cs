using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using SkiaSharp;
using WhoShot.Core.Capture;
using WhoShot.Core.Config;
using WhoShot.Core.Intelligence;
using WhoShot.Core.ReaBridge;
using WhoShot.Core.Converters;

namespace WhoShot.CLI;

public class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        if (args.Length == 0 || args[0] == "-h" || args[0] == "--help" || args[0] == "help")
        {
            PrintHelp();
            return 0;
        }

        string command = args[0].ToLowerInvariant();

        try
        {
            switch (command)
            {
                case "capture":
                case "shot":
                    return HandleCapture(args);

                case "region":
                    return HandleRegion(args);

                case "server":
                case "daemon":
                case "bridge":
                    return await HandleServer(args);

                case "status":
                case "info":
                    return HandleStatus();

                case "ai":
                case "analyze":
                    return await HandleAi(args);

                case "ocr":
                    return await HandleOcr(args);

                case "convert":
                    return HandleConvert(args);

                default:
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"[WhoShot] Bilinmeyen komut: '{command}'");
                    Console.ResetColor();
                    PrintHelp();
                    return 1;
            }
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[WhoShot Hata] {ex.Message}");
            Console.ResetColor();
            return 1;
        }
    }

    private static void PrintHelp()
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine(@"
 __          ___             _____ _           _   
 \ \        / / |           / ____| |         | |  
  \ \  /\  / /| |__   ___  | (___ | |__   ___ | |_ 
   \ \/  \/ / | '_ \ / _ \  \___ \| '_ \ / _ \| __|
    \  /\  /  | | | | (_) | ____) | | | | (_) | |_ 
     \/  \/   |_| |_|\___/ |_____/|_| |_|\___/ \__|
        Cross-Platform Capture, AI Vision & REA Bridge
        Supports: Windows, macOS (Darwin), Linux
");
        Console.ResetColor();
        Console.WriteLine("Kullanım: whoshot <komut> [parametreler]\n");
        Console.WriteLine("Komutlar:");
        Console.WriteLine("  capture [dosya_yolu]              Tam ekran görüntüsü alır (varsayılan: whoshot_<zaman>.png)");
        Console.WriteLine("  region <x> <y> <g> <y> [dosya]    Belirtilen koordinat ve boyutta ekran parçası alır");
        Console.WriteLine("  server [--port <port>]            REA REST API ve Bridge arka plan sunucusunu başlatır");
        Console.WriteLine("  ai <resim_yolu> [soru]            AI Multimodal Vision ile görseli analiz eder / açıklar");
        Console.WriteLine("  ocr <resim_yolu>                  Görseldeki yazıları çıkarır (OCR)");
        Console.WriteLine("  status                            Sistem, işletim sistemi ve ayar durumunu görüntüler");
        Console.WriteLine("  help                              Bu yardım menüsünü görüntüler\n");
    }

    private static int HandleCapture(string[] args)
    {
        string outputPath = args.Length > 1 
            ? args[1] 
            : $"whoshot_{DateTime.Now:yyyyMMdd_HHmmss}.png";

        Console.WriteLine($"[WhoShot] Ekran görüntüsü alınıyor ({RuntimeInformation.OSDescription})...");
        using var bitmap = ScreenCaptureEngine.CaptureVirtualScreen();

        SaveBitmap(bitmap, outputPath);
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[WhoShot] Görüntü başarıyla kaydedildi: {Path.GetFullPath(outputPath)} ({bitmap.Width}x{bitmap.Height})");
        Console.ResetColor();
        return 0;
    }

    private static int HandleRegion(string[] args)
    {
        if (args.Length < 5)
        {
            Console.WriteLine("Kullanım: whoshot region <x> <y> <genişlik> <yükseklik> [çıktı.png]");
            return 1;
        }

        if (!int.TryParse(args[1], out int x) ||
            !int.TryParse(args[2], out int y) ||
            !int.TryParse(args[3], out int width) ||
            !int.TryParse(args[4], out int height))
        {
            Console.WriteLine("[Hata] Koordinat ve boyutlar tamsayı olmalıdır.");
            return 1;
        }

        string outputPath = args.Length > 5 
            ? args[5] 
            : $"whoshot_region_{DateTime.Now:yyyyMMdd_HHmmss}.png";

        Console.WriteLine($"[WhoShot] Bölge yakalanıyor: X={x}, Y={y}, {width}x{height}...");
        using var fullScreen = ScreenCaptureEngine.CaptureVirtualScreen();
        using var cropped = ScreenCaptureEngine.CaptureRegion(fullScreen, new Rectangle(x, y, width, height));

        SaveBitmap(cropped, outputPath);
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[WhoShot] Bölge kaydedildi: {Path.GetFullPath(outputPath)}");
        Console.ResetColor();
        return 0;
    }

    private static async Task<int> HandleServer(string[] args)
    {
        int port = 24682;
        for (int i = 1; i < args.Length; i++)
        {
            if ((args[i] == "--port" || args[i] == "-p") && i + 1 < args.Length)
            {
                int.TryParse(args[i + 1], out port);
            }
        }

        var server = new ReaHttpServer(port);
        server.Start();

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[WhoShot REA Bridge] Sunucu http://127.0.0.1:{port}/ adresinde başlatıldı.");
        Console.WriteLine($"[İşletim Sistemi] {RuntimeInformation.OSDescription} ({RuntimeInformation.ProcessArchitecture})");
        Console.WriteLine("Durdurmak için Ctrl+C tuşlarına basın...");
        Console.ResetColor();

        var tcs = new TaskCompletionSource();
        Console.CancelKeyPress += (s, e) =>
        {
            e.Cancel = true;
            Console.WriteLine("\n[WhoShot] Sunucu kapatılıyor...");
            server.Stop();
            tcs.SetResult();
        };

        AppDomain.CurrentDomain.ProcessExit += (s, e) =>
        {
            server.Stop();
        };

        await tcs.Task;
        return 0;
    }

    private static int HandleStatus()
    {
        var settings = AppSettings.Load();

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("=== WhoShot Sistem ve Yapılandırma Durumu ===");
        Console.ResetColor();
        Console.WriteLine($"İşletim Sistemi      : {RuntimeInformation.OSDescription}");
        Console.WriteLine($"Mimari               : {RuntimeInformation.ProcessArchitecture}");
        Console.WriteLine($".NET Runtime         : {RuntimeInformation.FrameworkDescription}");
        Console.WriteLine($"Arayüz Menüsü        : Modern Radial Çark (Aktif)");
        Console.WriteLine($"Kaydetme Klasörü     : {settings.SaveDir}");
        Console.WriteLine($"Varsayılan Format    : {settings.FileFormat}");
        Console.WriteLine($"Geliştirici Günlüğü  : {(settings.DevModeLogging ? "Açık" : "Kapalı")}");
        Console.WriteLine($"REA Bridge Portu     : {settings.ReaBridgePort}");
        Console.WriteLine($"Otomatik Başlatma    : {(settings.AutoStartWindows ? "Açık" : "Kapalı")}");
        Console.WriteLine($"AI Vision API Key    : {(string.IsNullOrEmpty(settings.AIApiKey) ? "Hazır (Entegre Hızlandırılmış Model)" : "Özel Anahtar Tanımlı")}");
        return 0;
    }

    private static async Task<int> HandleAi(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("Kullanım: whoshot ai <resim_yolu> [özel soru/istek]");
            return 1;
        }

        string imagePath = args[1];
        if (!File.Exists(imagePath))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[Hata] Dosya bulunamadı: {imagePath}");
            Console.ResetColor();
            return 1;
        }

        using var bitmap = QuickFormatConverter.LoadAndOrientBitmap(imagePath);
        if (bitmap == null)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("[Hata] Resim dosyası çözümlenemedi.");
            Console.ResetColor();
            return 1;
        }

        string prompt = args.Length > 2 
            ? string.Join(" ", args[2..]) 
            : "Bu görselde ne var? İçeriğini, önemli detayları ve varsa metinleri detaylıca açıkla.";

        Console.WriteLine($"[WhoShot AI] Görsel analiz ediliyor ({imagePath})...");
        string response = await GroqVisionService.AnalyzeScreenAsync(bitmap, prompt);

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("\n--- AI Analiz Sonucu ---");
        Console.ResetColor();
        Console.WriteLine(response);
        return 0;
    }

    private static async Task<int> HandleOcr(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("Kullanım: whoshot ocr <resim_yolu>");
            return 1;
        }

        string imagePath = args[1];
        if (!File.Exists(imagePath))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[Hata] Dosya bulunamadı: {imagePath}");
            Console.ResetColor();
            return 1;
        }

        using var bitmap = QuickFormatConverter.LoadAndOrientBitmap(imagePath);
        if (bitmap == null)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("[Hata] Resim dosyası okunamadı veya format desteklenmiyor.");
            Console.ResetColor();
            return 1;
        }

        Console.WriteLine($"[WhoShot OCR] Metinler taranıyor...");
        string text = await WindowsOcrService.RecognizeTextAsync(bitmap);

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("\n--- OCR Çıkarılan Metin ---");
        Console.ResetColor();
        Console.WriteLine(string.IsNullOrWhiteSpace(text) ? "(Metin tespit edilemedi)" : text);
        return 0;
    }

    private static void SaveBitmap(SKBitmap bitmap, string outputPath)
    {
        string? dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = File.OpenWrite(outputPath);
        data.SaveTo(stream);
    }

    private static int HandleConvert(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("Kullanım: whoshot convert <dosya_yolu> [hedef_format: webp|png|jpg|ico|pdf|gif] [--scale <oran>] [-o <çıktı_yolu>]");
            return 1;
        }

        string inputPath = args[1];
        if (!File.Exists(inputPath))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"[Hata] Dosya bulunamadı: {inputPath}");
            Console.ResetColor();
            return 1;
        }

        TargetImageFormat format = TargetImageFormat.WebP;
        string? customOutput = null;
        float scale = 1.0f;

        for (int i = 2; i < args.Length; i++)
        {
            string a = args[i].ToLowerInvariant();
            if (a is "webp" or "png" or "jpg" or "jpeg" or "ico" or "pdf" or "gif" or "bmp")
            {
                format = a switch
                {
                    "webp" => TargetImageFormat.WebP,
                    "png" => TargetImageFormat.Png,
                    "jpg" or "jpeg" => TargetImageFormat.Jpeg,
                    "ico" => TargetImageFormat.Ico,
                    "pdf" => TargetImageFormat.Pdf,
                    "gif" => TargetImageFormat.Gif,
                    "bmp" => TargetImageFormat.Bmp,
                    _ => TargetImageFormat.WebP
                };
            }
            else if (a == "-o" && i + 1 < args.Length)
            {
                customOutput = args[++i];
            }
            else if (a == "--scale" && i + 1 < args.Length && float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float s))
            {
                scale = s;
                i++;
            }
        }

        using var srcBitmap = QuickFormatConverter.LoadAndOrientBitmap(inputPath);
        if (srcBitmap == null)
        {
            Console.WriteLine("[Hata] Görsel dosyası okunamadı veya format desteklenmiyor.");
            return 1;
        }

        using var workingBmp = scale != 1.0f ? QuickFormatConverter.Scale(srcBitmap, scale) : srcBitmap.Copy();
        string ext = QuickFormatConverter.GetExtension(format);
        string outputPath = customOutput ?? Path.Combine(Path.GetDirectoryName(inputPath) ?? "", $"{Path.GetFileNameWithoutExtension(inputPath)}{ext}");

        QuickFormatConverter.ConvertAndSave(workingBmp, outputPath, format);

        var fi = new FileInfo(outputPath);
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[WhoShot Dönüştürücü] Başarılı!");
        Console.ResetColor();
        Console.WriteLine($"  Girdi  : {inputPath}");
        Console.WriteLine($"  Çıktı  : {outputPath} ({fi.Length / 1024.0:F1} KB)");
        Console.WriteLine($"  Format : {format} | Boyut: {workingBmp.Width}x{workingBmp.Height} px");
        return 0;
    }
}
