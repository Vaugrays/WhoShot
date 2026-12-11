using WhoShot.Core.Capture;
using WhoShot.Core.Intelligence;
using System;

using System.Diagnostics;

using System.Drawing;

using System.IO;

using System.Linq;

using System.Windows;

using System.Windows.Interop;

using System.Windows.Media.Imaging;

using Microsoft.Win32;

using WhoShot.Core.Config;

using WhoShot.Core.Native;

using WhoShot.Core.ReaBridge;

using WhoShot.UI.Overlays;

using WhoShot.UI.Views;

using WhoShot.UI.Helpers;

using System.Runtime.InteropServices;

using WinForms = System.Windows.Forms;

using MessageBox = System.Windows.MessageBox;

using Clipboard = System.Windows.Clipboard;



namespace WhoShot.UI;



public partial class App : System.Windows.Application

{

    private WinForms.NotifyIcon? _trayIcon;

    private ReaHttpServer? _reaServer;

    private HwndSource? _hwndSource;
    private Window? _hotkeyHelperWindow;

    private DevConsoleWindow? _devConsole;

    private readonly List<int> _registeredHotkeyIds = new();



    private static IntPtr _hookId = IntPtr.Zero;

    private static Win32.HookProc? _hookCallback;

    private static System.Threading.Mutex? _appMutex;

    private static bool _isExiting = false;



    protected override void OnStartup(StartupEventArgs e)

    {

        base.OnStartup(e);

        DispatcherUnhandledException += (s, args) =>
        {
            try
            {
                string logDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WhoShot");
                System.IO.Directory.CreateDirectory(logDir);
                System.IO.File.AppendAllText(System.IO.Path.Combine(logDir, "crash.log"), $"[{DateTime.Now}] Dispatcher Unhandled: {args.Exception}\n");
            }
            catch { }
            args.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (s, args) =>
        {
            try
            {
                string logDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WhoShot");
                System.IO.Directory.CreateDirectory(logDir);
                System.IO.File.AppendAllText(System.IO.Path.Combine(logDir, "crash.log"), $"[{DateTime.Now}] Domain Unhandled: {args.ExceptionObject}\n");
            }
            catch { }
        };



        string? convertTarget = null;

        for (int i = 0; i < e.Args.Length; i++)

        {

            var arg = e.Args[i];

            if ((arg.Equals("--convert", StringComparison.OrdinalIgnoreCase) ||

                 arg.Equals("-c", StringComparison.OrdinalIgnoreCase)) && i + 1 < e.Args.Length)

            {

                convertTarget = e.Args[i + 1];

                break;

            }

        }



        // Single instance check to prevent multiple tray icons and port conflicts

        _appMutex = new System.Threading.Mutex(true, "Global\\WhoShot_Desktop_Suite_Mutex", out bool createdNew);

        if (!createdNew)

        {

            if (convertTarget != null)

            {

                // Another instance of WhoShot is already running in background!

                // Forward conversion request to running instance via local HTTP bridge:

                try

                {

                    using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(2) };

                    var url = $"http://127.0.0.1:24682/api/convert?path={Uri.EscapeDataString(convertTarget)}";

                    var resp = client.GetAsync(url).GetAwaiter().GetResult();

                    if (resp.IsSuccessStatusCode)

                    {

                        Shutdown();

                        return;

                    }

                }

                catch { }



                // If bridge wasn't reachable, open standalone converter window directly in this process

                Win32.SetProcessDpiAwarenessContext(Win32.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

                OpenQuickConverter(convertTarget);

                return;

            }



            Shutdown();

            return;

        }



        // Register ConvertRequested listener so running instance handles external Explorer clicks

        ReaHttpServer.ConvertRequested += (filePath) =>

        {

            Current.Dispatcher.Invoke(() =>

            {

                OpenQuickConverter(string.IsNullOrEmpty(filePath) ? null : filePath);

            });

        };



        // Ensure Per-Monitor V2 DPI awareness
        Win32.SetProcessDpiAwarenessContext(Win32.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

        // Apply configured Studio Dark / Light / System theme
        ThemeManager.ApplyTheme(AppSettings.Current.Theme);



        // Windows Tablet / Sağ el menü hizalama hatasını gider (Menülerin sola doğru pencere dışına taşmasını engeller)

        FixMenuDropAlignment();

        SystemParameters.StaticPropertyChanged += (s, ev) =>

        {

            if (ev.PropertyName == nameof(SystemParameters.MenuDropAlignment))

            {

                FixMenuDropAlignment();

            }

        };



        // Automatically disable Windows 11 Snipping Tool PrintScreen hijack in Registry

        DisableWindowsSnippingToolPrtScnHijack();



        // Start REA AI Agent Bridge (port 24682)

        try

        {

            _reaServer = new ReaHttpServer(24682);

            _reaServer.Start();

        }

        catch { }



        // Setup System Tray

        SetupTrayIcon();



        // Setup Low-Level Keyboard Hook (Intercepts PrtScn before Windows 11 Snipping Tool)

        SetupLowLevelKeyboardHook();



        // Setup invisible message window for Hotkeys

        SetupHotkeyListener();



        // JIT & XAML Pre-warming for <15ms instant hotkey response

        PrewarmVisualPipeline();



        // Check for --dev flag and --convert flag

        for (int i = 0; i < e.Args.Length; i++)

        {

            var arg = e.Args[i];

            if (arg.Equals("--dev", StringComparison.OrdinalIgnoreCase) ||

                arg.Equals("-d", StringComparison.OrdinalIgnoreCase))

            {

                OpenDevConsole();

            }

            else if ((arg.Equals("--convert", StringComparison.OrdinalIgnoreCase) ||

                      arg.Equals("-c", StringComparison.OrdinalIgnoreCase)) && i + 1 < e.Args.Length)

            {

                OpenQuickConverter(e.Args[i + 1]);

            }

        }



        // Sync Windows Explorer Context Menu integration

        try

        {

            var appSettings = AppSettings.Load();

            if (appSettings.EnableShellContextMenu)

            {

                ShellIntegrationHelper.UpdateShellIntegration(true);

            }

        }

        catch { }



        // Phase 1: Proaktif arka plan bellek kırpıcı ve ilk açılış temizliği
        MemoryOptimizer.StartBackgroundTrimmer(10);
        MemoryOptimizer.TrimMemoryDebounced(1500);

        // Arka planda GitHub Releases güncelleme denetimi
        _ = CheckForUpdatesBackgroundAsync();
    }



    private static void DisableWindowsSnippingToolPrtScnHijack()

    {

        try

        {

            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard", true);

            if (key != null)

            {

                var val = key.GetValue("PrintScreenKeyForSnippingEnabled");

                if (val is int intVal && intVal == 1)

                {

                    key.SetValue("PrintScreenKeyForSnippingEnabled", 0, RegistryValueKind.DWord);

                    Win32.NotifyShellSettingsChanged();

                }

            }

        }

        catch { }

    }



    private void PrewarmVisualPipeline()
    {
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
        {
            try
            {
                // JIT ve XAML/BAML ön ısıtması (<15ms anlık PrintScreen tepkisi)
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(WhoShot.UI.Overlays.SnippingWindow).TypeHandle);
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(WhoShot.Core.Converters.QuickFormatConverter).TypeHandle);
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(WhoShot.Core.Capture.ScreenCaptureEngine).TypeHandle);

                // SkiaSharp yerel C++ motoru ön ısıtması (İlk yakalama donmasını engeller)
                using var dummy = new SkiaSharp.SKBitmap(1, 1);
            }
            catch { }
        }));
    }



    private void SetupTrayIcon()

    {

        _trayIcon = new WinForms.NotifyIcon

        {

            Text = "WhoShot - Kompakt Tasarım, Sınırsız Güç",

            Visible = true

        };



        // Load icon if available, otherwise use default application icon

        string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "icons", "whoshot.ico");

        if (File.Exists(iconPath))

        {

            _trayIcon.Icon = new Icon(iconPath);

        }

        else

        {

            _trayIcon.Icon = SystemIcons.Application;

        }



        var contextMenu = new WinForms.ContextMenuStrip();



        // Turkish Tray Menu

        contextMenu.Items.Add("Bölge yakala (PrtScn)", null, (s, ev) => TriggerCapture());

        contextMenu.Items.Add("Son bölgeyi yakala (Shift + PrtScn)", null, (s, ev) => TriggerLastCapture());

        contextMenu.Items.Add("Pencere yakala (Alt + PrtScn)", null, (s, ev) => TriggerWindowCapture());

        contextMenu.Items.Add("Tam ekranı yakala (Ctrl + PrtScn)", null, (s, ev) => TriggerFullscreenCapture());



        var timerMenu = new WinForms.ToolStripMenuItem("⏱️ Gecikmeli yakala (Timer)");

        timerMenu.DropDownItems.Add("⏱️ 3 saniye sonra yakala", null, (s, ev) => TriggerDelayedCapture(3));

        timerMenu.DropDownItems.Add("⏱️ 5 saniye sonra yakala", null, (s, ev) => TriggerDelayedCapture(5));

        timerMenu.DropDownItems.Add("⏱️ 10 saniye sonra yakala", null, (s, ev) => TriggerDelayedCapture(10));

        contextMenu.Items.Add(timerMenu);



        var winListMenu = new WinForms.ToolStripMenuItem("Listeden pencere yakala");

        winListMenu.DropDownOpening += (s, ev) => PopulateWindowListMenu(winListMenu);

        contextMenu.Items.Add(winListMenu);



        contextMenu.Items.Add("-");

        contextMenu.Items.Add($"Hızlı Komut Paleti ({AppSettings.Current.HotkeyCommandPalette})", null, (s, ev) => OpenCommandPalette());

        contextMenu.Items.Add("📐 Piksel Cetveli & Boşluk Ölçer", null, (s, ev) => OpenPixelRuler());

        contextMenu.Items.Add("📱 QR Kod Stüdyosu", null, (s, ev) => OpenQrTool());

        contextMenu.Items.Add("📜 Kaydırmalı Yakalama (Panoramic)", null, (s, ev) => StartScrollingCapture());

        contextMenu.Items.Add("-");

        contextMenu.Items.Add("🗄️ Kasa & Galeri (Vault Browser)", null, (s, ev) => OpenVaultBrowser());

        contextMenu.Items.Add("⚖️ Görsel Karşılaştır (Piksel Diff)", null, (s, ev) => OpenImageDiff());

        contextMenu.Items.Add("Panodaki resmi aç", null, (s, ev) => OpenImageFromClipboard());

        contextMenu.Items.Add("Dosyadan resim aç (Ekrana Sabitle)...", null, (s, ev) => OpenImageFromFile());

        contextMenu.Items.Add("📐 Resmi Düzenle, Boyutlandır & Format Dönüştür...", null, (s, ev) => OpenImageInEditorFromFile());

        contextMenu.Items.Add("⚡ Hızlı & Toplu Medya Dönüştürücü (Converter Suite)...", null, (s, ev) => OpenQuickConverter());

        contextMenu.Items.Add("📁 Kayıt klasörünü aç", null, (s, ev) => OpenLastCaptureLocation());



        contextMenu.Items.Add("-");

        contextMenu.Items.Add("Dış komutları yapılandır...", null, (s, ev) => OpenSettings("Eklentiler"));



        var quickPrefs = new WinForms.ToolStripMenuItem("Hızlı tercihler");

        quickPrefs.DropDownOpening += (s, ev) => PopulateQuickPreferences(quickPrefs);

        contextMenu.Items.Add(quickPrefs);



        contextMenu.Items.Add("Ayarlar (Tercihler)...", null, (s, ev) => OpenSettings());



        contextMenu.Items.Add("-");

        contextMenu.Items.Add("Geliştirici Modu (Dev Console)", null, (s, ev) => OpenDevConsole());

        contextMenu.Items.Add("Güncellemeleri Denetle", null, (s, ev) => _ = CheckForUpdatesInteractiveAsync());

        contextMenu.Items.Add("Yardım & Hakkında", null, (s, ev) => ShowAbout());

        contextMenu.Items.Add("-");

        contextMenu.Items.Add("Çıkış", null, (s, ev) => ExitApp());



        _trayIcon.ContextMenuStrip = contextMenu;

        _trayIcon.DoubleClick += (s, ev) => TriggerCapture();

    }



    private void PopulateWindowListMenu(WinForms.ToolStripMenuItem parent)

    {

        parent.DropDownItems.Clear();

        try

        {

            var procs = Process.GetProcesses()

                .Where(p => p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrWhiteSpace(p.MainWindowTitle))

                .OrderBy(p => p.MainWindowTitle)

                .Take(15)

                .ToList();



            foreach (var p in procs)

            {

                string title = p.MainWindowTitle;

                if (title.Length > 42) title = title[..39] + "...";

                IntPtr handle = p.MainWindowHandle;



                parent.DropDownItems.Add(title, null, (s, ev) =>

                {

                    Win32.SetForegroundWindow(handle);

                    System.Threading.Thread.Sleep(200);

                    TriggerCapture();

                });

            }



            if (parent.DropDownItems.Count == 0)

            {

                parent.DropDownItems.Add("(Açık pencere bulunamadı)");

            }

        }

        catch

        {

            parent.DropDownItems.Add("(Pencere listesi alınamadı)");

        }

    }



    private void PopulateQuickPreferences(WinForms.ToolStripMenuItem parent)

    {

        parent.DropDownItems.Clear();

        var settings = AppSettings.Load();



        var itemCursor = new WinForms.ToolStripMenuItem("Fare imlecini yakala") { Checked = settings.CaptureMouseCursor, CheckOnClick = true };

        itemCursor.CheckedChanged += (s, ev) => { settings.CaptureMouseCursor = itemCursor.Checked; settings.Save(); };

        parent.DropDownItems.Add(itemCursor);



        var itemSound = new WinForms.ToolStripMenuItem("Kamera / Deklanşör sesi") { Checked = settings.PlayShutterSound, CheckOnClick = true };

        itemSound.CheckedChanged += (s, ev) => { settings.PlayShutterSound = itemSound.Checked; settings.Save(); };

        parent.DropDownItems.Add(itemSound);



        var itemToast = new WinForms.ToolStripMenuItem("Bildirim balonlarını göster") { Checked = settings.ShowNotificationBubbles, CheckOnClick = true };

        itemToast.CheckedChanged += (s, ev) => { settings.ShowNotificationBubbles = itemToast.Checked; settings.Save(); };

        parent.DropDownItems.Add(itemToast);



        var itemLoupe = new WinForms.ToolStripMenuItem("Büyüteci ve Kılavuzları göster") { Checked = settings.ShowMagnifierLoupe, CheckOnClick = true };

        itemLoupe.CheckedChanged += (s, ev) => { settings.ShowMagnifierLoupe = itemLoupe.Checked; settings.Save(); };

        parent.DropDownItems.Add(itemLoupe);



        var itemShadow = new WinForms.ToolStripMenuItem("Lüks yumuşak gölge efekti ekle") { Checked = settings.DefaultApplyShadow, CheckOnClick = true };

        itemShadow.CheckedChanged += (s, ev) => { settings.DefaultApplyShadow = itemShadow.Checked; settings.Save(); };

        parent.DropDownItems.Add(itemShadow);

    }



    private void OpenImageFromClipboard()

    {

        Current.Dispatcher.Invoke(() =>

        {

            if (Clipboard.ContainsImage())

            {

                var img = Clipboard.GetImage();

                if (img != null)

                {

                    var pinned = new PinnedWindow(img);

                    pinned.Show();

                    return;

                }

            }

            MessageBox.Show("Panoda herhangi bir resim bulunamadı.", "WhoShot", MessageBoxButton.OK, MessageBoxImage.Information);

        });

    }



    private void OpenImageFromFile()

    {

        Current.Dispatcher.Invoke(() =>

        {

            var dlg = new Microsoft.Win32.OpenFileDialog

            {

                Filter = "Resim Dosyaları (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Tüm Dosyalar (*.*)|*.*",

                Title = "Resim Aç - WhoShot"

            };

            if (dlg.ShowDialog() == true)

            {

                var bitmap = new BitmapImage(new Uri(dlg.FileName));

                var pinned = new PinnedWindow(bitmap);

                pinned.Show();

            }

        });

    }



    private void OpenImageInEditorFromFile()

    {

        Current.Dispatcher.Invoke(() =>

        {

            var dlg = new Microsoft.Win32.OpenFileDialog

            {

                Filter = "Resim Dosyaları (*.png;*.jpg;*.jpeg;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Tüm Dosyalar (*.*)|*.*",

                Title = "Resim Seç - WhoShot Düzenleyici & Format Dönüştürücü"

            };

            if (dlg.ShowDialog() == true)

            {

                try

                {

                    var skiaBitmap = WhoShot.Core.Converters.QuickFormatConverter.LoadAndOrientBitmap(dlg.FileName);

                    if (skiaBitmap != null)

                    {

                        var editor = new ImageEditorWindow(skiaBitmap);

                        editor.Show();

                        editor.Activate();

                    }

                }

                catch (Exception ex)

                {

                    MessageBox.Show($"Görsel açılamadı: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);

                }

            }

        });

    }



    public void OpenQuickConverter(string? filePath = null)

    {

        Current.Dispatcher.Invoke(() =>

        {

            var win = new QuickConverterWindow(filePath);

            win.Topmost = true;

            win.Show();

            win.Activate();

            win.Focus();

            win.Topmost = false;

        });

    }



    private async System.Threading.Tasks.Task CheckForUpdatesBackgroundAsync()
    {
        try
        {
            await System.Threading.Tasks.Task.Delay(5000);
            var settings = AppSettings.Current;
            if (!settings.AutoCheckUpdates) return;

            if (DateTime.TryParse(settings.LastUpdateCheckUtc, out var lastCheck) &&
                (DateTime.UtcNow - lastCheck).TotalDays < Math.Max(1, settings.UpdateCheckIntervalDays))
            {
                return;
            }

            var res = await UpdateService.CheckForUpdatesAsync(settings.GitHubUpdateRepo, settings.GitHubUpdateToken);
            if (!res.Success) return;

            settings.LastUpdateCheckUtc = DateTime.UtcNow.ToString("O");
            settings.Save();

            if (res.UpdateAvailable)
            {
                _ = Current.Dispatcher.BeginInvoke(new Action(() => _ = PromptAndInstallUpdateAsync(res, settings.GitHubUpdateToken)));
            }
        }
        catch { }
    }

    private async System.Threading.Tasks.Task CheckForUpdatesInteractiveAsync()
    {
        var settings = AppSettings.Current;
        var res = await UpdateService.CheckForUpdatesAsync(settings.GitHubUpdateRepo, settings.GitHubUpdateToken);
        if (!res.Success)
        {
            MessageBox.Show(res.ErrorMessage, "WhoShot Güncelleme", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!res.UpdateAvailable)
        {
            MessageBox.Show($"Güncel sürüm kullanıyorsunuz (v{res.CurrentVersion}).", "WhoShot Güncelleme", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        await PromptAndInstallUpdateAsync(res, settings.GitHubUpdateToken);
    }

    private static async System.Threading.Tasks.Task PromptAndInstallUpdateAsync(UpdateCheckResult res, string? token)
    {
        var choice = MessageBox.Show(
            $"Yeni sürüm mevcut: v{res.LatestVersion} (Mevcut: v{res.CurrentVersion})\n\n{res.ReleaseNotes}\n\nŞimdi indirip güncellemek ister misiniz?",
            "WhoShot Güncelleme Mevcut",
            MessageBoxButton.YesNo,
            MessageBoxImage.Information);

        if (choice == MessageBoxResult.Yes)
        {
            bool started = await UpdateService.DownloadAndRunInstallerAsync(res, token);
            if (started)
            {
                Current?.Shutdown();
            }
            else if (!string.IsNullOrWhiteSpace(res.ReleasePageUrl))
            {
                Process.Start(new ProcessStartInfo(res.ReleasePageUrl) { UseShellExecute = true });
            }
        }
    }

    private void OpenLastCaptureLocation()

    {

        var settings = AppSettings.Load();

        string dir = settings.SaveDir;

        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

        try

        {

            Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });

        }

        catch { }

    }



    private void ShowAbout()

    {

        Current.Dispatcher.Invoke(() =>

        {

            MessageBox.Show(

                "WhoShot v1.0.0\n" +

                "Düşük Gecikmeli Ekran Süiti\n\n" +

                "Yüksek Performanslı Ekran Yakalama ve Açıklama Aracı\n\n" +

                "• ⚡ Anında Ekran Yakalama (PrtScn, Ctrl+Shift+S veya Alt+A)\n" +

                "• 🧭 Hassas Kılavuz Çizgileri ve Canlı Koordinat Rozeti\n" +

                "• 🔍 Piksel Büyüteci (4x canlı RGB ve HEX renk tarayıcı)\n" +

                "• 🎬 Akıcı MP4 Video & Animasyonlu GIF Kaydedici\n" +

                "• 🗄️ Sıfır Sızıntılı (Zero-Leak) Yerel SQLite Kasa\n" +

                "• 🔠 Windows 10/11 Yerel Makine Öğrenimi OCR\n" +

                "• 🤖 morluto/rea AI Köprüsü (Port 24682 REST API)\n\n" +

                "Telif Hakkı © 2026 WhoShot Suite",

                "WhoShot Hakkında",

                MessageBoxButton.OK,

                MessageBoxImage.Information);

        });

    }



    private void OpenDevConsole()

    {

        if (_devConsole == null || !_devConsole.IsLoaded)

        {

            _devConsole = new DevConsoleWindow();

        }

        _devConsole.Show();

        _devConsole.Activate();

    }



    private static DateTime _lastCaptureTrigger = DateTime.MinValue;

    private static readonly object _triggerLock = new();

    public static System.Drawing.Rectangle? LastCaptureRegion { get; private set; }

    public static void RememberCaptureRegion(System.Drawing.Rectangle region) => LastCaptureRegion = region;



    private static void SetupLowLevelKeyboardHook()

    {

        try

        {

            _hookCallback = LowLevelKeyboardHookProc;

            IntPtr moduleHandle = Marshal.GetHINSTANCE(typeof(App).Module);

            if (moduleHandle == IntPtr.Zero)

            {

                using var curProcess = Process.GetCurrentProcess();

                using var curModule = curProcess.MainModule;

                moduleHandle = Win32.GetModuleHandle(curModule?.ModuleName);

            }

            if (moduleHandle == IntPtr.Zero)

            {

                moduleHandle = Win32.GetModuleHandle(null);

            }

            _hookId = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, _hookCallback, moduleHandle, 0);

        }

        catch { }

    }



    private static IntPtr LowLevelKeyboardHookProc(int nCode, IntPtr wParam, IntPtr lParam)

    {

        if (nCode >= 0)

        {

            var kbd = Marshal.PtrToStructure<Win32.KBDLLHOOKSTRUCT>(lParam);

            if (kbd.vkCode == Win32.VK_SNAPSHOT)

            {

                int msg = wParam.ToInt32();

                if (msg == Win32.WM_KEYDOWN || msg == Win32.WM_SYSKEYDOWN)

                {

                    bool isCtrl = (Win32.GetAsyncKeyState(Win32.VK_CONTROL) & 0x8000) != 0;

                    bool isShift = (Win32.GetAsyncKeyState(Win32.VK_SHIFT) & 0x8000) != 0;

                    bool isAlt = (Win32.GetAsyncKeyState(Win32.VK_MENU) & 0x8000) != 0;



                    if (isAlt)

                    {

                        TriggerWindowCapture();

                    }

                    else if (isCtrl)

                    {

                        TriggerFullscreenCapture();

                    }

                    else

                    {

                        TriggerCapture();

                    }

                }



                // Return 1 to suppress the key event completely (Windows 11 Snipping Tool will NOT receive it)

                return (IntPtr)1;

            }

        }



        return Win32.CallNextHookEx(_hookId, nCode, wParam, lParam);

    }



    public static void ReloadHotkeys()

    {

        Current?.Dispatcher.Invoke(() =>

        {

            (Current as App)?.RegisterAllHotkeys();

        });

    }



    private void UnregisterAllHotkeys()

    {

        if (_hwndSource == null) return;

        IntPtr handle = _hwndSource.Handle;



        foreach (var id in _registeredHotkeyIds)

        {

            try { Win32.UnregisterHotKey(handle, id); } catch { }

        }

        _registeredHotkeyIds.Clear();

    }



    private void RegisterAllHotkeys()

    {

        if (_hwndSource == null) return;

        IntPtr handle = _hwndSource.Handle;



        UnregisterAllHotkeys();



        var settings = AppSettings.Load();



        // 1. Bölge yakala (Region)

        RegisterSingleHotkey(handle, HotkeyManager.HOTKEY_ID_REGION, settings.HotkeyRegion);

        // Alternatif / varsayılan çakışmasız kısayol (Alt + A)

        RegisterSingleHotkey(handle, HotkeyManager.HOTKEY_ID_FALLBACK_REGION, "Alt + A");



        // 2. Son bölgeyi tekrar yakala (Last Region)

        RegisterSingleHotkey(handle, HotkeyManager.HOTKEY_ID_LAST, settings.HotkeyLastRegion);



        // 3. Aktif pencereyi yakala (Window)

        RegisterSingleHotkey(handle, HotkeyManager.HOTKEY_ID_WINDOW, settings.HotkeyWindow);



        // 4. Tam ekranı yakala (Fullscreen)

        RegisterSingleHotkey(handle, HotkeyManager.HOTKEY_ID_FULL, settings.HotkeyFullscreen);



        // 5. Video / GIF ekran kaydı (Record)

        RegisterSingleHotkey(handle, HotkeyManager.HOTKEY_ID_RECORD, settings.HotkeyRecord);



        // 6. Hızlı OCR Metin Tanıma (OCR)

        RegisterSingleHotkey(handle, HotkeyManager.HOTKEY_ID_OCR, settings.HotkeyOcr);



        // 7. WhoShot AI Ekran Analizi (AI Vision)

        RegisterSingleHotkey(handle, HotkeyManager.HOTKEY_ID_AIVISION, settings.HotkeyAiVision);



        // 8. Ekrana iğnele

        RegisterSingleHotkey(handle, HotkeyManager.HOTKEY_ID_PIN, settings.HotkeyPin);

        // Komut paleti için ayrı, ayarlanabilir kısayol
        RegisterSingleHotkey(handle, HotkeyManager.HOTKEY_ID_COMMAND_PALETTE, settings.HotkeyCommandPalette);

    }



    private void RegisterSingleHotkey(IntPtr handle, int id, string hotkeyStr)

    {

        var (modifiers, vk, success) = HotkeyManager.ParseHotkey(hotkeyStr);

        if (success && vk != 0)

        {

            if (Win32.RegisterHotKey(handle, id, modifiers, vk))

            {

                _registeredHotkeyIds.Add(id);

            }

        }

    }



    private void SetupHotkeyListener()
    {
        var helperWindow = new Window
        {
            Width = 0,
            Height = 0,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = System.Windows.Media.Brushes.Transparent,
            ShowInTaskbar = false,
            ShowActivated = false
        };

        // Pencereyi ekrana hiç göstermeden (Show/Hide beyaz ekran çakması olmadan) HWND oluştur
        IntPtr handle = new WindowInteropHelper(helperWindow).EnsureHandle();
        _hotkeyHelperWindow = helperWindow;

        _hwndSource = HwndSource.FromHwnd(handle);
        _hwndSource?.AddHook(HwndHook);

        RegisterAllHotkeys();
    }



    private IntPtr HwndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)

    {

        if (msg == Win32.WM_HOTKEY)

        {

            int id = wParam.ToInt32();

            if (id == HotkeyManager.HOTKEY_ID_REGION || id == HotkeyManager.HOTKEY_ID_FALLBACK_REGION)

            {

                TriggerCapture();

                handled = true;

            }

            else if (id == HotkeyManager.HOTKEY_ID_LAST)

            {

                TriggerLastCapture();

                handled = true;

            }

            else if (id == HotkeyManager.HOTKEY_ID_FULL)

            {

                TriggerFullscreenCapture();

                handled = true;

            }

            else if (id == HotkeyManager.HOTKEY_ID_WINDOW)

            {

                TriggerWindowCapture();

                handled = true;

            }

            else if (id == HotkeyManager.HOTKEY_ID_RECORD)

            {

                TriggerRecordCapture();

                handled = true;

            }

            else if (id == HotkeyManager.HOTKEY_ID_OCR)

            {

                TriggerOcrCapture();

                handled = true;

            }

            else if (id == HotkeyManager.HOTKEY_ID_AIVISION)

            {

                TriggerAiVisionCapture();

                handled = true;

            }

            else if (id == HotkeyManager.HOTKEY_ID_PIN)

            {

                TriggerPinCapture();

                handled = true;

            }
            else if (id == HotkeyManager.HOTKEY_ID_COMMAND_PALETTE)
            {
                OpenCommandPalette();
                handled = true;
            }

        }

        return IntPtr.Zero;

    }



    public static void TriggerOcrCapture()

    {

        lock (_triggerLock)

        {

            if ((DateTime.Now - _lastCaptureTrigger).TotalMilliseconds < 350)

                return;

            _lastCaptureTrigger = DateTime.Now;

        }



        Current?.Dispatcher.BeginInvoke(new Action(async () =>

        {

            try

            {

                using var bmp = ScreenCaptureEngine.CaptureVirtualScreen();

                string text = await WindowsOcrService.RecognizeTextAsync(bmp);

                if (!string.IsNullOrWhiteSpace(text))

                {

                    Clipboard.SetText(text);

                    MessageBox.Show($"OCR ile okunan metin panoya kopyalandı:\n\n{text}", "WhoShot Hızlı OCR", MessageBoxButton.OK, MessageBoxImage.Information);

                }

                else

                {

                    MessageBox.Show("Ekran üzerinde okunabilir metin bulunamadı.", "WhoShot OCR", MessageBoxButton.OK, MessageBoxImage.Warning);

                }

            }

            catch (Exception ex)

            {

                MessageBox.Show($"Hızlı OCR Hatası: {ex.Message}", "WhoShot OCR", MessageBoxButton.OK, MessageBoxImage.Error);

            }

        }));

    }



    public static void TriggerAiVisionCapture()

    {

        lock (_triggerLock)

        {

            if ((DateTime.Now - _lastCaptureTrigger).TotalMilliseconds < 350)

                return;

            _lastCaptureTrigger = DateTime.Now;

        }



        Current?.Dispatcher.BeginInvoke(new Action(() =>

        {

            try

            {

                var bmp = ScreenCaptureEngine.CaptureVirtualScreen();

                var aiWin = new AiResultWindow();

                aiWin.StartAnalysis(bmp, b => GroqVisionService.ExplainScreenAsync(b), "WhoShot Multimodal AI Ekran Analizi");

                aiWin.Show();

                aiWin.Activate();

            }

            catch (Exception ex)

            {

                MessageBox.Show($"AI Analiz Başlatma Hatası: {ex.Message}", "WhoShot AI", MessageBoxButton.OK, MessageBoxImage.Error);

            }

        }));

    }



    public static void TriggerLastCapture()
    {
        var region = LastCaptureRegion;
        if (region == null)
        {
            TriggerCapture();
            return;
        }

        Current?.Dispatcher.BeginInvoke(new Action(() =>
        {
            var overlay = new SnippingWindow(initialRegion: region);
            overlay.Show();
            overlay.Activate();
        }));
    }

    public static void TriggerRecordCapture() => TriggerSelectionAction(SnippingWindow.FollowUpAction.Record);

    public static void TriggerPinCapture() => TriggerSelectionAction(SnippingWindow.FollowUpAction.Pin);

    private static void TriggerSelectionAction(SnippingWindow.FollowUpAction action)
    {
        lock (_triggerLock)
        {
            if ((DateTime.Now - _lastCaptureTrigger).TotalMilliseconds < 350) return;
            _lastCaptureTrigger = DateTime.Now;
        }

        Current?.Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                var overlay = new SnippingWindow(selectionCompletion: action);
                overlay.Show();
                overlay.Activate();
            }
            catch (Exception ex)
            {
                string logDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WhoShot");
                System.IO.Directory.CreateDirectory(logDir);
                System.IO.File.AppendAllText(System.IO.Path.Combine(logDir, "crash.log"), $"[{DateTime.Now}] Selection action launch error: {ex}\\n");
            }
        }));
    }

    public static void TriggerCapture()

    {

        lock (_triggerLock)

        {

            if ((DateTime.Now - _lastCaptureTrigger).TotalMilliseconds < 350)

                return;

            _lastCaptureTrigger = DateTime.Now;

        }



        Current?.Dispatcher.BeginInvoke(new Action(() =>

        {

            foreach (Window win in Current.Windows.OfType<SnippingWindow>().ToList())

            {

                if (win.IsVisible)

                {

                    win.Activate();

                    return;

                }

                win.Close();

            }

            try
            {
                var overlay = new SnippingWindow();
                overlay.Show();
                overlay.Activate();
            }
            catch (Exception ex)
            {
                string logDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WhoShot");
                System.IO.Directory.CreateDirectory(logDir);
                System.IO.File.AppendAllText(System.IO.Path.Combine(logDir, "crash.log"), $"[{DateTime.Now}] SnippingWindow launch error: {ex}\n");
            }

        }));

    }



    public static void TriggerFullscreenCapture()

    {

        lock (_triggerLock)

        {

            if ((DateTime.Now - _lastCaptureTrigger).TotalMilliseconds < 350)

                return;

            _lastCaptureTrigger = DateTime.Now;

        }



        Current?.Dispatcher.BeginInvoke(new Action(() =>

        {

            foreach (Window win in Current.Windows.OfType<SnippingWindow>().ToList())

            {

                if (win.IsVisible)

                {

                    win.Activate();

                    return;

                }

                win.Close();

            }

            try
            {
                var overlay = new SnippingWindow(isFullImmediate: true);
                overlay.Show();
                overlay.Activate();
            }
            catch (Exception ex)
            {
                string logDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WhoShot");
                System.IO.Directory.CreateDirectory(logDir);
                System.IO.File.AppendAllText(System.IO.Path.Combine(logDir, "crash.log"), $"[{DateTime.Now}] Fullscreen SnippingWindow launch error: {ex}\n");
            }

        }));

    }



    public static void TriggerWindowCapture()

    {

        lock (_triggerLock)

        {

            if ((DateTime.Now - _lastCaptureTrigger).TotalMilliseconds < 350)

                return;

            _lastCaptureTrigger = DateTime.Now;

        }



        Current?.Dispatcher.BeginInvoke(new Action(() =>

        {

            foreach (Window win in Current.Windows.OfType<SnippingWindow>().ToList())

            {

                if (win.IsVisible)

                {

                    win.Activate();

                    return;

                }

                win.Close();

            }

            var overlay = new SnippingWindow(isFullImmediate: false, isWindowMode: true);

            overlay.Show();

            overlay.Activate();

        }));

    }



    public static async void TriggerDelayedCapture(int delaySeconds)

    {

        await System.Threading.Tasks.Task.Delay(delaySeconds * 1000);

        TriggerCapture();

    }



    private void OpenVaultBrowser()

    {

        Current?.Dispatcher.Invoke(() =>

        {

            var vault = new WhoShot.UI.Views.VaultBrowserWindow();

            vault.Show();

            vault.Activate();

        });

    }



    private void OpenImageDiff()

    {

        Current?.Dispatcher.Invoke(() =>

        {

            var diff = new WhoShot.UI.Views.ImageDiffWindow();

            diff.Show();

            diff.Activate();

        });

    }



    public static void OpenCommandPalette()

    {

        Current?.Dispatcher.Invoke(() =>

        {

            var commands = new List<CommandItem>

            {

                new CommandItem

                {

                    Id = "region_capture",

                    Title = "Bölge Yakalama (Snipping Tool)",

                    Description = "Ekrandan serbest alan seçerek alıntı yapın.",

                    Icon = "📸",

                    Shortcut = "PrtScn / Ctrl+Shift+S",

                    Action = () => TriggerCapture()

                },

                new CommandItem

                {

                    Id = "fullscreen_capture",

                    Title = "Tam Ekran Yakalama",

                    Description = "Tüm aktif monitörleri anında yakalayın ve kaydedin.",

                    Icon = "🖥️",

                    Shortcut = "Ctrl + PrtScn",

                    Action = () => TriggerFullscreenCapture()

                },

                new CommandItem

                {

                    Id = "pixel_ruler",

                    Title = "Piksel Cetveli & Akıllı Boşluk Ölçer",

                    Description = "Figma tarzı ekrandaki UI elemanları arası mesafeyi canlı ölçün.",

                    Icon = "📐",

                    Shortcut = "Alt + R",

                    Action = () => OpenPixelRuler()

                },

                new CommandItem

                {

                    Id = "qr_studio",

                    Title = "QR Kod Stüdyosu (Üret & Oku)",

                    Description = "Anında özel QR kod oluşturun veya ekrandaki QR kodları okuyun.",

                    Icon = "📱",

                    Shortcut = "Alt + Q",

                    Action = () => OpenQrTool()

                },

                new CommandItem

                {

                    Id = "scrolling_capture",

                    Title = "Kaydırmalı Dikişsiz Yakalama (Panoramic)",

                    Description = "Uzun web sayfalarını ve sohbetleri tek dikey görselde birleştirin.",

                    Icon = "📜",

                    Shortcut = "Alt + S",

                    Action = () => StartScrollingCapture()

                },

                new CommandItem

                {

                    Id = "vault_browser",

                    Title = "Kasa & Galeri (SQLite FTS5 Arama)",

                    Description = "Geçmişte alınan tüm ekran alıntıları ve milisaniyelik metin araması.",

                    Icon = "🗄️",

                    Shortcut = "Alt + V",

                    Action = () => (Current as App)?.OpenVaultBrowser()

                },

                new CommandItem

                {

                    Id = "image_diff",

                    Title = "Görsel Karşılaştır (Piksel Diff)",

                    Description = "İki görsel arasındaki piksel farklılıklarını tespit edin.",

                    Icon = "⚖️",

                    Shortcut = "Alt + D",

                    Action = () => (Current as App)?.OpenImageDiff()

                },

                new CommandItem

                {

                    Id = "image_resize",

                    Title = "Görsel Boyutlandır & Format Dönüştür (Resize / Convert)",

                    Description = "Mevcut veya yeni bir resmi yeniden boyutlandırın, JPEG/PNG/WebP/BMP formatına dönüştürün.",

                    Icon = "📐",

                    Shortcut = "Ctrl + R",

                    Action = () => (Current as App)?.OpenImageInEditorFromFile()

                },

                new CommandItem

                {

                    Id = "quick_convert",

                    Title = "Hızlı & Toplu Medya Dönüştürücü (Converter Suite)",

                    Description = "Görselleri topluca WebP, çok katmanlı Windows .ICO, PDF, PNG veya GIF'e dönüştürün.",

                    Icon = "⚡",

                    Shortcut = "",

                    Action = () => (Current as App)?.OpenQuickConverter()

                },

                new CommandItem

                {

                    Id = "settings",

                    Title = "Ayarlar & Yapılandırma",

                    Description = "WhoShot ayarları, kısayollar ve depolama tercihleri.",

                    Icon = "⚙️",

                    Shortcut = "Ctrl + ,",

                    Action = () => (Current as App)?.OpenSettings()

                },

                new CommandItem

                {

                    Id = "settings_powertools",

                    Title = "Ayarlar: v2.5 Güç Araçları (Cetvel, QR, Palet, PII)",

                    Description = "Piksel cetveli, QR stüdyosu, kaydırma ve hassas veri sansür ayarları.",

                    Icon = "⚡",

                    Shortcut = "",

                    Action = () => (Current as App)?.OpenSettings("powertools")

                },

                new CommandItem

                {

                    Id = "settings_cloud",

                    Title = "Ayarlar: Bulut & Webhook Paylaşımı (Discord, Imgur)",

                    Description = "Discord Webhook ve Imgur entegrasyonu ve otomatik yükleme ayarları.",

                    Icon = "☁️",

                    Shortcut = "",

                    Action = () => (Current as App)?.OpenSettings("bulut")

                },

                new CommandItem

                {

                    Id = "settings_about",

                    Title = "WhoShot Hakkında & Sürüm Bilgisi (v2.5.0 Pro)",

                    Description = "Sürüm detayları, yüklü motorlar (.NET 9, SkiaSharp), güncelleme ve lisans.",

                    Icon = "ℹ️",

                    Shortcut = "",

                    Action = () => (Current as App)?.OpenSettings("about")

                },

                new CommandItem

                {

                    Id = "dev_console",

                    Title = "Geliştirici Konsolu (Dev Console)",

                    Description = "REA Bridge HTTP/WebSocket API ve sistem günlüklerini izleyin.",

                    Icon = "💻",

                    Shortcut = "F12",

                    Action = () => (Current as App)?.OpenDevConsole()

                },

                new CommandItem

                {

                    Id = "exit",

                    Title = "WhoShot'tan Çıkış",

                    Description = "Uygulamayı kapatın ve arka plan servisini sonlandırın.",

                    Icon = "❌",

                    Shortcut = "Alt + F4",

                    Action = () => (Current as App)?.ExitApp()

                }

            };



            var palette = new CommandPaletteWindow(commands);

            palette.Show();

            palette.Activate();

        });

    }



    public static void OpenPixelRuler()

    {

        Current?.Dispatcher.Invoke(() =>

        {

            var ruler = new PixelRulerWindow();

            ruler.Show();

            ruler.Activate();

        });

    }



    public static void OpenQrTool(SkiaSharp.SKBitmap? bmp = null)

    {

        Current?.Dispatcher.Invoke(() =>

        {

            var qr = new QrToolWindow(bmp);

            qr.Show();

            qr.Activate();

        });

    }



    public static async void StartScrollingCapture()

    {

        try

        {

            var bounds = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);

            var stitched = await WhoShot.Core.Capture.ScrollingCaptureEngine.CaptureScrollingAsync(bounds, maxPages: 4, scrollDelta: -160, delayMs: 250);



            Current?.Dispatcher.Invoke(() =>

            {

                var editor = new ImageEditorWindow(stitched);

                editor.Show();

                stitched.Dispose();

            });

        }

        catch (Exception ex)

        {

            MessageBox.Show($"Kaydırmalı yakalama hatası: {ex.Message}", "WhoShot", MessageBoxButton.OK, MessageBoxImage.Error);

        }

    }



    private void OpenSettings(string? targetTab = null)

    {

        var settings = new SettingsWindow(targetTab);

        settings.ShowDialog();

        MemoryOptimizer.TrimMemoryDebounced(600);

    }



    private void ExitApp()

    {

        if (_isExiting) return;

        _isExiting = true;



        try

        {

            if (_hookId != IntPtr.Zero)

            {

                Win32.UnhookWindowsHookEx(_hookId);

                _hookId = IntPtr.Zero;

            }

        }

        catch { }



        try

        {

            if (_hwndSource != null)
            {
                UnregisterAllHotkeys();
            }
            _hotkeyHelperWindow?.Close();
            _hotkeyHelperWindow = null;

        }

        catch { }



        try

        {

            _reaServer?.Stop();

            _reaServer = null;

        }

        catch { }



        try

        {

            if (_trayIcon != null)

            {

                _trayIcon.Visible = false;

                _trayIcon.Dispose();

                _trayIcon = null;

            }

        }

        catch { }



        try

        {

            if (_appMutex != null)

            {

                _appMutex.ReleaseMutex();

                _appMutex.Dispose();

                _appMutex = null;

            }

        }

        catch { }



        Shutdown();

    }



    [System.Runtime.InteropServices.DllImport("psapi.dll")]

    private static extern int EmptyWorkingSet(IntPtr hwProc);



    /// <summary>

    /// Boşta bellek tüketimini minimize eder (~15-25 MB RAM).

    /// Pencereler kapandığında ve işlem tamamlandığında kullanılmayan sayfaları Windows çekirdeğine iade eder.

    /// </summary>

    public static void TrimWorkingSetMemory()

    {

        try

        {

            GC.Collect(2, GCCollectionMode.Aggressive, true, true);

            GC.WaitForPendingFinalizers();

            if (OperatingSystem.IsWindows())

            {

                EmptyWorkingSet(Process.GetCurrentProcess().Handle);

            }

        }

        catch { }

    }



    public static void FixMenuDropAlignment()

    {

        try

        {

            // Önce property'e erişerek WPF'in dahili önbelleğini başlatmaya zorla

            var _ = SystemParameters.MenuDropAlignment;

            var field = typeof(SystemParameters).GetField(

                "_menuDropAlignment",

                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

            field?.SetValue(null, false);

        }

        catch { }

    }



    protected override void OnExit(ExitEventArgs e)

    {

        ExitApp();

        base.OnExit(e);

    }

}

