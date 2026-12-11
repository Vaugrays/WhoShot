using System.Windows.Input;
using WhoShot.UI.Helpers;
using System;

using System.Diagnostics;

using System.IO;

using System.Net.Http;

using System.Windows;

using System.Windows.Controls;

using Microsoft.Win32;

using WhoShot.Core.Config;

using WhoShot.Core.Native;

using MessageBox = System.Windows.MessageBox;

using Button = System.Windows.Controls.Button;



namespace WhoShot.UI.Views;



public partial class SettingsWindow : Window

{

    private const string RUN_KEY = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private bool _isInitializingCrosshairUi;

    private const string APP_NAME = "WhoShot";

    private readonly AppSettings _settings;



    public SettingsWindow(string? targetTab = null)

    {

        InitializeComponent();

        _settings = AppSettings.Load();

        BindSettingsToUi();



        if (!string.IsNullOrEmpty(targetTab))

        {

            switch (targetTab.ToLower())

            {

                case "bolge":

                case "yakala":

                case "capture":

                    NavList.SelectedIndex = 1;

                    break;

                case "hedef":

                case "destination":

                case "destinations":

                    NavList.SelectedIndex = 2;

                    break;

                case "eklentiler":

                case "plugins":

                    NavList.SelectedIndex = 3;

                    break;

                case "cikis":

                case "output":

                    NavList.SelectedIndex = 4;

                    break;

                case "efekt":

                case "effects":

                    NavList.SelectedIndex = 5;

                    break;

                case "video":

                case "record":

                    NavList.SelectedIndex = 6;

                    break;

                case "ai":

                case "rea":

                    NavList.SelectedIndex = 7;

                    break;

                case "powertools":

                case "guctool":

                case "cetvel":

                case "ruler":

                case "qr":

                case "palet":

                    NavList.SelectedIndex = 8;

                    break;

                case "bulut":

                case "cloud":

                case "discord":

                case "imgur":

                    NavList.SelectedIndex = 9;

                    break;

                case "about":

                case "surum":

                case "hakkinda":

                case "version":

                    NavList.SelectedIndex = 10;

                    break;

                default:

                    NavList.SelectedIndex = 0;

                    break;

            }

        }

    }



    private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PageGeneral == null) return;

        PageGeneral.Visibility = Visibility.Collapsed;
        PageCapture.Visibility = Visibility.Collapsed;
        PageDestinations.Visibility = Visibility.Collapsed;
        PagePlugins.Visibility = Visibility.Collapsed;
        PageOutput.Visibility = Visibility.Collapsed;
        PageEffects.Visibility = Visibility.Collapsed;
        PageVideo.Visibility = Visibility.Collapsed;
        PageRea.Visibility = Visibility.Collapsed;
        PagePowerTools.Visibility = Visibility.Collapsed;
        PageCloudShare.Visibility = Visibility.Collapsed;
        PageAbout.Visibility = Visibility.Collapsed;

        switch (NavList.SelectedIndex)
        {
            case 0: PageGeneral.Visibility = Visibility.Visible; break;
            case 1: PageCapture.Visibility = Visibility.Visible; break;
            case 2: PageDestinations.Visibility = Visibility.Visible; break;
            case 3: PagePlugins.Visibility = Visibility.Visible; break;
            case 4: PageOutput.Visibility = Visibility.Visible; break;
            case 5: PageEffects.Visibility = Visibility.Visible; break;
            case 6: PageVideo.Visibility = Visibility.Visible; break;
            case 7: PageRea.Visibility = Visibility.Visible; break;
            case 8: PagePowerTools.Visibility = Visibility.Visible; break;
            case 9: PageCloudShare.Visibility = Visibility.Visible; break;
            case 10: PageAbout.Visibility = Visibility.Visible; break;
        }
    }

    private void BindSettingsToUi()

    {

        // 1. Genel (General)

        CmbLanguage.SelectedIndex = _settings.Language == "en" ? 1 : 0;

        CmbTheme.SelectedIndex = _settings.Theme switch

        {

            "light" => 1,

            "system" => 2,

            _ => 0 // dark

        };

        CmbIconSize.SelectedIndex = _settings.TrayIconSize switch

        {

            16 => 0,

            32 => 2,

            _ => 1 // 24px default

        };

        using (var key = Registry.CurrentUser.OpenSubKey(RUN_KEY, false))

        {

            ChkAutoStart.IsChecked = key?.GetValue(APP_NAME) != null;

        }

        ChkStartMinimized.IsChecked = _settings.StartMinimizedToTray;

        ChkShellIntegration.IsChecked = _settings.EnableShellContextMenu;

        ChkSingleInstance.IsChecked = _settings.SingleInstanceOnly;

        ChkAutoCloseOverlay.IsChecked = _settings.AutoCloseOverlay;

        ChkShutterSound.IsChecked = _settings.PlayShutterSound;

        SldShutterVolume.Value = Math.Clamp(_settings.ShutterSoundVolume, 10, 100);

        ChkNotifications.IsChecked = _settings.ShowNotificationBubbles;

        ChkNotificationPreview.IsChecked = _settings.ShowPreviewInNotification;

        ChkFloatingThumbnail.IsChecked = _settings.ShowFloatingThumbnail;

        CmbNotificationClick.SelectedIndex = _settings.NotificationClickAction switch

        {

            "open_folder" => 1,

            "open_editor" => 2,

            "none" => 3,

            _ => 0 // open_file

        };

        ChkAutoCopy.IsChecked = _settings.AutoCopyToClipboard;

        CmbClipboardFormat.SelectedIndex = _settings.ClipboardFormat switch

        {

            "png" => 1,

            "bitmap" => 2,

            _ => 0 // all

        };

        ChkAutoCheckUpdates.IsChecked = _settings.AutoCheckUpdates;

        ChkSystemProxy.IsChecked = _settings.UseSystemProxy;

        TxtUpdateDays.Text = _settings.UpdateCheckIntervalDays.ToString();
        TxtGitHubUpdateRepo.Text = string.IsNullOrWhiteSpace(_settings.GitHubUpdateRepo) ? "Vaugrays/WhoShot" : _settings.GitHubUpdateRepo;
        TxtGitHubUpdateToken.Password = _settings.GitHubUpdateToken ?? "";

        CheckPrtScnStatus();

        // Global Klavye Kısayolları (Hotkeys)
        BtnHkRegion.Content = string.IsNullOrWhiteSpace(_settings.HotkeyRegion) ? "PrtScn" : _settings.HotkeyRegion;
        BtnHkLastRegion.Content = string.IsNullOrWhiteSpace(_settings.HotkeyLastRegion) ? "Shift + PrtScn" : _settings.HotkeyLastRegion;
        BtnHkWindow.Content = string.IsNullOrWhiteSpace(_settings.HotkeyWindow) ? "Alt + PrtScn" : _settings.HotkeyWindow;
        BtnHkFullscreen.Content = string.IsNullOrWhiteSpace(_settings.HotkeyFullscreen) ? "Ctrl + PrtScn" : _settings.HotkeyFullscreen;
        BtnHkRecord.Content = string.IsNullOrWhiteSpace(_settings.HotkeyRecord) ? "Ctrl + Shift + R" : _settings.HotkeyRecord;
        BtnHkOcr.Content = string.IsNullOrWhiteSpace(_settings.HotkeyOcr) ? "Ctrl + Shift + O" : _settings.HotkeyOcr;
        BtnHkAiVision.Content = string.IsNullOrWhiteSpace(_settings.HotkeyAiVision) ? "Ctrl + Shift + A" : _settings.HotkeyAiVision;
        BtnHkPin.Content = string.IsNullOrWhiteSpace(_settings.HotkeyPin) ? "Ctrl + Alt + P" : _settings.HotkeyPin;
        BtnHkCommandPalette.Content = string.IsNullOrWhiteSpace(_settings.HotkeyCommandPalette) ? "Ctrl + Shift + P" : _settings.HotkeyCommandPalette;



        // 2. Bölge & Yakalama (Capture)

        CmbMenuStyle.SelectedIndex = _settings.MenuStyle switch
        {
            "dock" => 1,
            "classic" => 2,
            _ => 0 // "zen" / default
        };

        CmbRadialScale.SelectedIndex = _settings.RadialWheelScale switch

        {

            80 => 0,

            120 => 2,

            _ => 1 // 100%

        };

        CmbDoubleClickAction.SelectedIndex = _settings.DoubleClickAction switch

        {

            "save" => 1,

            "editor" => 2,

            "close" => 3,

            _ => 0 // copy

        };

        ChkRadialAutoShow.IsChecked = _settings.RadialAutoShow;

        ChkFreezeScreen.IsChecked = _settings.FreezeScreenOnCapture;

        ChkCaptureCursor.IsChecked = _settings.CaptureMouseCursor;



        _isInitializingCrosshairUi = true;
        ChkCrosshairs.IsChecked = _settings.ShowCrosshairLines;
        CmbCrosshairDisplayMode.SelectedIndex = _settings.CrosshairDisplayMode switch
        {
            "before_drag" => 1,
            "during_drag" => 2,
            _ => 0
        };
        CmbCrosshairStyle.SelectedIndex = _settings.CrosshairStyle switch
        {
            "solid" => 0,
            "dotted" => 2,
            "dashdot" => 3,
            _ => 1
        };
        TxtCrosshairHex.Text = string.IsNullOrWhiteSpace(_settings.CrosshairColor) ? "#E4E4E7" : _settings.CrosshairColor;
        SliderCrosshairThickness.Value = Math.Clamp(_settings.CrosshairThickness, 0.5, 3.0);
        SliderCrosshairOpacity.Value = Math.Clamp(_settings.CrosshairOpacity * 100.0, 10, 100);
        SliderCrosshairGap.Value = Math.Clamp(_settings.CrosshairCenterGap, 0, 36);
        ChkCrosshairContrast.IsChecked = _settings.CrosshairContrastOutline;
        ChkCrosshairEdgeFade.IsChecked = _settings.CrosshairEdgeFade;
        ChkCrosshairSyncLoupe.IsChecked = _settings.CrosshairSyncLoupe;
        _isInitializingCrosshairUi = false;
        UpdateCrosshairPreview();

        ChkShowRulers.IsChecked = _settings.ShowRulers;

        ChkCenterDimension.IsChecked = _settings.ShowCenterDimension;

        ChkShowCoordinates.IsChecked = _settings.ShowCoordinates;

        ChkCursorGuide.IsChecked = _settings.ShowCursorGuideBadge;



        ChkShowGrips.IsChecked = _settings.ShowResizeGrips;

        CmbGripSize.SelectedIndex = _settings.ResizeGripSize switch

        {

            6 => 0,

            10 => 2,

            _ => 1 // 8px

        };

        ChkEdgeSnapping.IsChecked = _settings.EnableEdgeSnapping;

        CmbSnapDist.SelectedIndex = _settings.EdgeSnappingDistance switch

        {

            5 => 0,

            15 => 2,

            _ => 1 // 10px

        };

        TxtCaptureDelay.Text = _settings.CaptureDelayMs.ToString();



        ChkShowLoupe.IsChecked = _settings.ShowMagnifierLoupe;

        CmbLoupeZoom.SelectedIndex = _settings.LoupeZoomLevel switch

        {

            2 => 0,

            4 => 1,

            8 => 3,

            _ => 2 // 6x

        };

        CmbLoupeSize.SelectedIndex = _settings.LoupeSize switch

        {

            80 => 0,

            120 => 2,

            _ => 1 // 100px

        };

        ChkLoupeHex.IsChecked = _settings.LoupeShowHex;

        ChkLoupeRgb.IsChecked = _settings.LoupeShowRgb;

        ChkLoupeCoord.IsChecked = _settings.LoupeShowCoord;



        RbInteractiveWindow.IsChecked = _settings.InteractiveWindowCapture;

        RbAutoWindow.IsChecked = !_settings.InteractiveWindowCapture;

        SldDimming.Value = Math.Clamp(_settings.DimmingOpacity * 100.0, 15, 90);

        SldToolThickness.Value = Math.Clamp(_settings.DefaultToolStrokeWidth, 1, 10);



        // 3. Yakalama Hedefleri (Destinations)

        ChkDynamicDestination.IsChecked = _settings.DestinationDynamic;

        ChkDestClipboard.IsChecked = _settings.DestClipboard;

        ChkDestSaveAs.IsChecked = _settings.DestSaveAs;

        ChkDestSaveDirect.IsChecked = _settings.DestSaveDirect;

        ChkDestImageEditor.IsChecked = _settings.DestImageEditor;

        ChkDestPin.IsChecked = _settings.DestPin;

        ChkDestOcr.IsChecked = _settings.DestOcr;

        ChkDestAiVision.IsChecked = _settings.DestAiVision;

        ChkDestPrint.IsChecked = _settings.DestPrint;

        ChkDestShadow.IsChecked = _settings.DestShadow;

        ChkDestAutoFolder.IsChecked = _settings.DestAutoShowInFolder;

        ChkDestPlaySound.IsChecked = _settings.DestPlaySoundOnSave;



        // 4. Eklentiler (Plugins)

        ChkPluginOcr.IsChecked = _settings.PluginOcrEnabled;

        CmbOcrLang.SelectedIndex = _settings.OcrDefaultLanguage switch

        {

            "en" => 1,

            "auto" => 2,

            _ => 0 // tr

        };

        ChkOcrAutoCopy.IsChecked = _settings.OcrAutoCopyText;

        ChkOcrNotification.IsChecked = _settings.OcrShowNotification;

        ChkOcrStripLines.IsChecked = _settings.OcrStripLineBreaks;



        ChkStreamDeckApi.IsChecked = _settings.StreamDeckApiEnabled;

        TxtStreamDeckToken.Text = _settings.StreamDeckApiToken;

        ChkWebhook.IsChecked = _settings.WebhookEnabled;

        TxtWebhookUrl.Text = _settings.WebhookUrl;



        ChkPluginCommands.IsChecked = _settings.PluginExternalCommandsEnabled;

        TxtExternalCommand.Text = _settings.ExternalCommandPath;

        TxtExternalArgs.Text = _settings.ExternalCommandArgs;

        ChkCommandSilent.IsChecked = _settings.ExternalCommandSilent;



        CmbVaultRetention.SelectedIndex = _settings.VaultRetentionDays switch

        {

            30 => 1,

            90 => 2,

            180 => 3,

            _ => 0 // forever

        };



        // 5. Çıkış & Dosya (Output & Files)

        TxtSaveDir.Text = _settings.SaveDir;

        CmbImageFormat.SelectedIndex = _settings.FileFormat.ToLower() switch

        {

            "jpg" or "jpeg" => 1,

            "webp" => 2,

            "bmp" => 3,

            _ => 0 // png

        };

        SldJpegQuality.Value = Math.Clamp(_settings.JpegQuality, 50, 100);

        SldPngCompression.Value = Math.Clamp(_settings.PngCompressionLevel, 1, 9);

        ChkSaveRawBackup.IsChecked = _settings.SaveRawBackup;

        TxtNamingPattern.Text = _settings.NamingPattern;

        CmbConflict.SelectedIndex = _settings.ConflictResolution switch

        {

            "overwrite" => 1,

            "ask" => 2,

            _ => 0 // rename

        };

        ChkAutoSelectExplorer.IsChecked = _settings.AutoSelectInExplorer;

        ChkStripMetadata.IsChecked = _settings.StripMetadata;

        ChkAutoOrientExif.IsChecked = _settings.AutoOrientExif;

        ChkConverterSaveSameFolder.IsChecked = _settings.ConverterSaveInSourceFolder;



        // 6. Efekt Pipeline'ı (Effects)

        ChkDefaultShadow.IsChecked = _settings.DefaultApplyShadow;

        SldShadowRadius.Value = Math.Clamp(_settings.ShadowRadius, 8, 80);

        SldShadowOffsetY.Value = Math.Clamp(_settings.ShadowOffsetY, 0, 40);

        SldShadowOpacity.Value = Math.Clamp(_settings.ShadowOpacity, 30, 255);

        CmbShadowColor.SelectedIndex = _settings.ShadowColor switch

        {

            "#0F172A" => 1,

            "#1E1B4B" => 2,

            _ => 0 // #000000

        };

        SldCorners.Value = Math.Clamp(_settings.CornerRadius, 0, 36);

        CmbCanvasPadding.SelectedIndex = _settings.CanvasPadding switch

        {

            0 => 0,

            16 => 1,

            36 => 3,

            48 => 4,

            _ => 2 // 24px

        };

        CmbBackgroundStyle.SelectedIndex = _settings.BackgroundStyle switch

        {

            "gradient_purple" => 1,

            "gradient_sunset" => 2,

            "gradient_ocean" => 3,

            "solid_dark" => 4,

            _ => 0 // transparent

        };

        SldBlurBlock.Value = Math.Clamp(_settings.BlurBlockSize, 6, 36);

        CmbBlurType.SelectedIndex = _settings.BlurType == "gaussian" ? 1 : 0;

        ChkWatermark.IsChecked = _settings.WatermarkEnabled;

        TxtWatermarkText.Text = _settings.WatermarkText;

        CmbWatermarkPos.SelectedIndex = _settings.WatermarkPosition switch

        {

            "bottom_left" => 1,

            "top_right" => 2,

            "top_left" => 3,

            _ => 0 // bottom_right

        };

        SldWatermarkOpacity.Value = Math.Clamp(_settings.WatermarkOpacity, 10, 100);



        // 7. Video & GIF Kaydı (Video)

        CmbVideoFormat.SelectedIndex = _settings.RecordFormat.ToLower() == "mp4" ? 1 : 0;

        CmbFps.SelectedIndex = _settings.RecordFps switch

        {

            15 => 0,

            30 => 2,

            60 => 3,

            _ => 1 // 24

        };

        CmbMaxRecord.SelectedIndex = _settings.MaxRecordSeconds switch

        {

            15 => 0,

            30 => 1,

            120 => 3,

            300 => 4,

            0 => 5,

            _ => 2 // 60s

        };

        CmbGifQuality.SelectedIndex = _settings.GifQualityPreset switch

        {

            "fast" => 0,

            "balanced" => 1,

            _ => 2 // high

        };

        ChkRecordCursor.IsChecked = _settings.RecordCaptureCursor;

        ChkRecordClicks.IsChecked = _settings.RecordShowClicks;

        ChkRecordCountdown.IsChecked = _settings.RecordCountdown;

        ChkRecordAudio.IsChecked = _settings.RecordAudio;



        // 8. REA AI & Multimodal (AI)

        CmbAiModel.SelectedIndex = _settings.AIModel switch

        {

            "meta-llama/llama-4-scout-vision" => 1,

            "deepseek-vl2" => 2,

            _ => 0 // qwen

        };

        PbAiApiKey.Password = _settings.AIApiKey;

        CmbAiLang.SelectedIndex = _settings.AiResponseLanguage switch

        {

            "en" => 1,

            "auto" => 2,

            _ => 0 // tr

        };

        CmbAiDetail.SelectedIndex = _settings.AiDetailLevel switch

        {

            "summary" => 0,

            "code" => 2,

            _ => 1 // detailed

        };

        SldAiTemp.Value = Math.Clamp(_settings.AiTemperature, 0.0, 1.0);

        TxtAiCustomPrompt.Text = _settings.AiCustomPrompt;

        ChkAiAutoCopy.IsChecked = _settings.AiAutoCopyToClipboard;

        ChkAiFloating.IsChecked = _settings.AiShowFloatingWindow;

        ChkAiMarkdown.IsChecked = _settings.AiFormatMarkdown;

        ChkDevLogging.IsChecked = _settings.DevModeLogging;



        // 9. v2.5 Güç Araçları & Resim Optimizatörü

        ChkEnableOptimizer.IsChecked = _settings.EnableImageOptimizer;

        CmbOptimizerFormat.SelectedIndex = _settings.OptimizerFormatMode switch

        {

            "png_lossless" => 1,

            "discord_budget" => 2,

            _ => 0 // webp_smart

        };

        CmbOptimizerQuality.SelectedIndex = _settings.OptimizerQuality switch

        {

            95 => 0,

            78 => 2,

            _ => 1 // 88

        };

        CmbOptimizerMaxDim.SelectedIndex = _settings.OptimizerMaxDimension switch

        {

            0 => 0,

            2 => 2560,

            _ => 1 // 1920

        };



        CmbQrEcc.SelectedIndex = _settings.QrDefaultEccLevel switch

        {

            "L" => 0,

            "Q" => 2,

            "H" => 3,

            _ => 1 // M

        };

        CmbQrPixels.SelectedIndex = _settings.QrDefaultPixelsPerModule switch

        {

            8 => 0,

            16 => 2,

            _ => 1 // 12

        };

        CmbScrollMaxPages.SelectedIndex = _settings.ScrollCaptureMaxPages switch

        {

            3 => 0,

            8 => 2,

            12 => 3,

            _ => 1 // 5

        };

        CmbScrollDelay.SelectedIndex = _settings.ScrollCaptureDelayMs switch

        {

            200 => 0,

            500 => 2,

            800 => 3,

            _ => 1 // 350

        };

        ChkPiiTc.IsChecked = _settings.PiiMaskTc;

        ChkPiiCard.IsChecked = _settings.PiiMaskCreditCard;

        ChkPiiIban.IsChecked = _settings.PiiMaskIban;

        ChkPiiApiKey.IsChecked = _settings.PiiMaskApiKey;

        ChkPiiEmail.IsChecked = _settings.PiiMaskEmail;

        ChkPiiPhone.IsChecked = _settings.PiiMaskPhone;

        CmbPiiStyle.SelectedIndex = _settings.PiiRedactStyle switch

        {

            "blur" => 1,

            "blackout" => 2,

            _ => 0 // mosaic

        };



        // 10. Bulut & Paylaşım

        TxtDiscordWebhookUrl.Text = _settings.DiscordWebhookUrl;

        TxtImgurClientId.Text = _settings.ImgurClientId;

        ChkCloudAutoUpload.IsChecked = _settings.CloudAutoUpload;

        CmbCloudDefaultTarget.SelectedIndex = _settings.CloudUploadTarget == "imgur" ? 1 : 0;

    }



    private void BtnSaveSettings_Click(object sender, RoutedEventArgs e)

    {
        string pinShortcut = BtnHkPin.Content?.ToString()?.Replace(" ", "") ?? "";
        string paletteShortcut = BtnHkCommandPalette.Content?.ToString()?.Replace(" ", "") ?? "";
        if (!string.IsNullOrEmpty(pinShortcut) && string.Equals(pinShortcut, paletteShortcut, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show("İğneleme ve komut paleti aynı kısayolu kullanamaz. Farklı kısayollar seçin.", "Kısayol çakışması", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 1. Genel

        _settings.Language = CmbLanguage.SelectedIndex == 1 ? "en" : "tr";

        _settings.Theme = CmbTheme.SelectedIndex switch

        {

            1 => "light",

            2 => "system",

            _ => "dark"

        };
        ThemeManager.ApplyTheme(_settings.Theme);

        _settings.TrayIconSize = CmbIconSize.SelectedIndex switch

        {

            0 => 16,

            2 => 32,

            _ => 24

        };

        _settings.AutoStartWindows = ChkAutoStart.IsChecked ?? false;

        _settings.StartMinimizedToTray = ChkStartMinimized.IsChecked ?? true;

        _settings.EnableShellContextMenu = ChkShellIntegration.IsChecked ?? true;

        WhoShot.UI.Helpers.ShellIntegrationHelper.UpdateShellIntegration(_settings.EnableShellContextMenu);

        _settings.SingleInstanceOnly = ChkSingleInstance.IsChecked ?? true;

        _settings.AutoCloseOverlay = ChkAutoCloseOverlay.IsChecked ?? true;

        _settings.PlayShutterSound = ChkShutterSound.IsChecked ?? true;

        _settings.ShutterSoundVolume = (int)SldShutterVolume.Value;

        _settings.ShowNotificationBubbles = ChkNotifications.IsChecked ?? true;

        _settings.ShowPreviewInNotification = ChkNotificationPreview.IsChecked ?? true;

        _settings.ShowFloatingThumbnail = ChkFloatingThumbnail.IsChecked ?? false;

        _settings.NotificationClickAction = CmbNotificationClick.SelectedIndex switch

        {

            1 => "open_folder",

            2 => "open_editor",

            3 => "none",

            _ => "open_file"

        };

        _settings.AutoCopyToClipboard = ChkAutoCopy.IsChecked ?? true;

        _settings.ClipboardFormat = CmbClipboardFormat.SelectedIndex switch

        {

            1 => "png",

            2 => "bitmap",

            _ => "all"

        };

        _settings.AutoCheckUpdates = ChkAutoCheckUpdates.IsChecked ?? true;

        _settings.UseSystemProxy = ChkSystemProxy.IsChecked ?? true;

        if (int.TryParse(TxtUpdateDays.Text, out int upd)) _settings.UpdateCheckIntervalDays = upd;
        _settings.GitHubUpdateRepo = string.IsNullOrWhiteSpace(TxtGitHubUpdateRepo.Text) ? "Vaugrays/WhoShot" : TxtGitHubUpdateRepo.Text.Trim();
        _settings.GitHubUpdateToken = TxtGitHubUpdateToken.Password.Trim();

        // Global Klavye Kısayolları (Hotkeys)
        _settings.HotkeyRegion = BtnHkRegion.Content?.ToString() ?? "PrtScn";
        _settings.HotkeyLastRegion = BtnHkLastRegion.Content?.ToString() ?? "Shift + PrtScn";
        _settings.HotkeyWindow = BtnHkWindow.Content?.ToString() ?? "Alt + PrtScn";
        _settings.HotkeyFullscreen = BtnHkFullscreen.Content?.ToString() ?? "Ctrl + PrtScn";
        _settings.HotkeyRecord = BtnHkRecord.Content?.ToString() ?? "Ctrl + Shift + R";
        _settings.HotkeyOcr = BtnHkOcr.Content?.ToString() ?? "Ctrl + Shift + O";
        _settings.HotkeyAiVision = BtnHkAiVision.Content?.ToString() ?? "Ctrl + Shift + A";
        _settings.HotkeyPin = BtnHkPin.Content?.ToString() ?? "Ctrl + Alt + P";
        _settings.HotkeyCommandPalette = BtnHkCommandPalette.Content?.ToString() ?? "Ctrl + Shift + P";



        // 2. Bölge & Yakalama

        _settings.MenuStyle = CmbMenuStyle.SelectedIndex switch
        {
            1 => "dock",
            2 => "classic",
            _ => "zen"
        };

        _settings.RadialWheelScale = CmbRadialScale.SelectedIndex switch

        {

            0 => 80,

            2 => 120,

            _ => 100

        };

        _settings.DoubleClickAction = CmbDoubleClickAction.SelectedIndex switch

        {

            1 => "save",

            2 => "editor",

            3 => "close",

            _ => "copy"

        };

        _settings.RadialAutoShow = ChkRadialAutoShow.IsChecked ?? true;

        _settings.FreezeScreenOnCapture = ChkFreezeScreen.IsChecked ?? true;

        _settings.CaptureMouseCursor = ChkCaptureCursor.IsChecked ?? true;



        _settings.ShowCrosshairLines = ChkCrosshairs.IsChecked ?? true;
        _settings.CrosshairDisplayMode = CmbCrosshairDisplayMode.SelectedIndex switch
        {
            1 => "before_drag",
            2 => "during_drag",
            _ => "always"
        };
        _settings.CrosshairStyle = CmbCrosshairStyle.SelectedIndex switch
        {
            0 => "solid",
            2 => "dotted",
            3 => "dashdot",
            _ => "dashed"
        };
        _settings.CrosshairColor = IsValidHexColor(TxtCrosshairHex.Text) ? TxtCrosshairHex.Text.Trim() : "#E4E4E7";
        _settings.CrosshairThickness = SliderCrosshairThickness.Value;
        _settings.CrosshairOpacity = SliderCrosshairOpacity.Value / 100.0;
        _settings.CrosshairCenterGap = (int)SliderCrosshairGap.Value;
        _settings.CrosshairContrastOutline = ChkCrosshairContrast.IsChecked ?? true;
        _settings.CrosshairEdgeFade = ChkCrosshairEdgeFade.IsChecked ?? false;
        _settings.CrosshairSyncLoupe = ChkCrosshairSyncLoupe.IsChecked ?? true;

        _settings.ShowRulers = ChkShowRulers.IsChecked ?? true;

        _settings.ShowCenterDimension = ChkCenterDimension.IsChecked ?? true;

        _settings.ShowCoordinates = ChkShowCoordinates.IsChecked ?? true;

        _settings.ShowCursorGuideBadge = ChkCursorGuide.IsChecked ?? true;



        _settings.ShowResizeGrips = ChkShowGrips.IsChecked ?? true;

        _settings.ResizeGripSize = CmbGripSize.SelectedIndex switch

        {

            0 => 6,

            2 => 10,

            _ => 8

        };

        _settings.EnableEdgeSnapping = ChkEdgeSnapping.IsChecked ?? true;

        _settings.EdgeSnappingDistance = CmbSnapDist.SelectedIndex switch

        {

            0 => 5,

            2 => 15,

            _ => 10

        };

        if (int.TryParse(TxtCaptureDelay.Text, out int delay)) _settings.CaptureDelayMs = delay;



        _settings.ShowMagnifierLoupe = ChkShowLoupe.IsChecked ?? true;

        _settings.LoupeZoomLevel = CmbLoupeZoom.SelectedIndex switch

        {

            0 => 2,

            1 => 4,

            3 => 8,

            _ => 6

        };

        _settings.LoupeSize = CmbLoupeSize.SelectedIndex switch

        {

            0 => 80,

            2 => 120,

            _ => 100

        };

        _settings.LoupeShowHex = ChkLoupeHex.IsChecked ?? true;

        _settings.LoupeShowRgb = ChkLoupeRgb.IsChecked ?? true;

        _settings.LoupeShowCoord = ChkLoupeCoord.IsChecked ?? true;



        _settings.InteractiveWindowCapture = RbInteractiveWindow.IsChecked ?? true;

        _settings.DimmingOpacity = SldDimming.Value / 100.0;

        _settings.DefaultToolStrokeWidth = (int)SldToolThickness.Value;



        // 3. Yakalama Hedefleri

        _settings.DestinationDynamic = ChkDynamicDestination.IsChecked ?? true;

        _settings.DestClipboard = ChkDestClipboard.IsChecked ?? true;

        _settings.DestSaveAs = ChkDestSaveAs.IsChecked ?? true;

        _settings.DestSaveDirect = ChkDestSaveDirect.IsChecked ?? false;

        _settings.DestImageEditor = ChkDestImageEditor.IsChecked ?? false;

        _settings.DestPin = ChkDestPin.IsChecked ?? false;

        _settings.DestOcr = ChkDestOcr.IsChecked ?? false;

        _settings.DestAiVision = ChkDestAiVision.IsChecked ?? false;

        _settings.DestPrint = ChkDestPrint.IsChecked ?? false;

        _settings.DestShadow = ChkDestShadow.IsChecked ?? true;

        _settings.DestAutoShowInFolder = ChkDestAutoFolder.IsChecked ?? false;

        _settings.DestPlaySoundOnSave = ChkDestPlaySound.IsChecked ?? true;



        // 4. Eklentiler

        _settings.PluginOcrEnabled = ChkPluginOcr.IsChecked ?? true;

        _settings.OcrDefaultLanguage = CmbOcrLang.SelectedIndex switch

        {

            1 => "en",

            2 => "auto",

            _ => "tr"

        };

        _settings.OcrAutoCopyText = ChkOcrAutoCopy.IsChecked ?? true;

        _settings.OcrShowNotification = ChkOcrNotification.IsChecked ?? true;

        _settings.OcrStripLineBreaks = ChkOcrStripLines.IsChecked ?? false;



        _settings.StreamDeckApiEnabled = ChkStreamDeckApi.IsChecked ?? true;

        _settings.StreamDeckApiToken = TxtStreamDeckToken.Text.Trim();

        _settings.WebhookEnabled = ChkWebhook.IsChecked ?? false;

        _settings.WebhookUrl = TxtWebhookUrl.Text.Trim();



        _settings.PluginExternalCommandsEnabled = ChkPluginCommands.IsChecked ?? true;

        _settings.ExternalCommandPath = TxtExternalCommand.Text;

        _settings.ExternalCommandArgs = TxtExternalArgs.Text;

        _settings.ExternalCommandSilent = ChkCommandSilent.IsChecked ?? true;



        _settings.VaultRetentionDays = CmbVaultRetention.SelectedIndex switch

        {

            1 => 30,

            2 => 90,

            3 => 180,

            _ => 0

        };



        // 5. Çıkış & Dosya

        _settings.SaveDir = TxtSaveDir.Text;

        _settings.FileFormat = CmbImageFormat.SelectedIndex switch

        {

            1 => "jpg",

            2 => "webp",

            3 => "bmp",

            _ => "png"

        };

        _settings.JpegQuality = (int)SldJpegQuality.Value;

        _settings.PngCompressionLevel = (int)SldPngCompression.Value;

        _settings.SaveRawBackup = ChkSaveRawBackup.IsChecked ?? false;

        _settings.NamingPattern = TxtNamingPattern.Text;

        _settings.ConflictResolution = CmbConflict.SelectedIndex switch

        {

            1 => "overwrite",

            2 => "ask",

            _ => "rename"

        };

        _settings.AutoSelectInExplorer = ChkAutoSelectExplorer.IsChecked ?? false;

        _settings.StripMetadata = ChkStripMetadata.IsChecked ?? true;

        _settings.AutoOrientExif = ChkAutoOrientExif.IsChecked ?? true;

        _settings.ConverterSaveInSourceFolder = ChkConverterSaveSameFolder.IsChecked ?? true;



        // 6. Efekt Pipeline'ı

        _settings.DefaultApplyShadow = ChkDefaultShadow.IsChecked ?? true;

        _settings.ShadowRadius = (float)SldShadowRadius.Value;

        _settings.ShadowOffsetY = (int)SldShadowOffsetY.Value;

        _settings.ShadowOpacity = (int)SldShadowOpacity.Value;

        _settings.ShadowColor = CmbShadowColor.SelectedIndex switch

        {

            1 => "#0F172A",

            2 => "#1E1B4B",

            _ => "#000000"

        };

        _settings.CornerRadius = (float)SldCorners.Value;

        _settings.CanvasPadding = CmbCanvasPadding.SelectedIndex switch

        {

            0 => 0,

            1 => 16,

            3 => 36,

            4 => 48,

            _ => 24

        };

        _settings.BackgroundStyle = CmbBackgroundStyle.SelectedIndex switch

        {

            1 => "gradient_purple",

            2 => "gradient_sunset",

            3 => "gradient_ocean",

            4 => "solid_dark",

            _ => "transparent"

        };

        _settings.BlurBlockSize = (int)SldBlurBlock.Value;

        _settings.BlurType = CmbBlurType.SelectedIndex == 1 ? "gaussian" : "mosaic";

        _settings.WatermarkEnabled = ChkWatermark.IsChecked ?? false;

        _settings.WatermarkText = TxtWatermarkText.Text.Trim();

        _settings.WatermarkPosition = CmbWatermarkPos.SelectedIndex switch

        {

            1 => "bottom_left",

            2 => "top_right",

            3 => "top_left",

            _ => "bottom_right"

        };

        _settings.WatermarkOpacity = (int)SldWatermarkOpacity.Value;



        // 7. Video & GIF

        _settings.RecordFormat = CmbVideoFormat.SelectedIndex == 1 ? "mp4" : "gif";

        _settings.RecordFps = CmbFps.SelectedIndex switch

        {

            0 => 15,

            2 => 30,

            3 => 60,

            _ => 24

        };

        _settings.MaxRecordSeconds = CmbMaxRecord.SelectedIndex switch

        {

            0 => 15,

            1 => 30,

            3 => 120,

            4 => 300,

            5 => 0,

            _ => 60

        };

        _settings.GifQualityPreset = CmbGifQuality.SelectedIndex switch

        {

            0 => "fast",

            1 => "balanced",

            _ => "high"

        };

        _settings.RecordCaptureCursor = ChkRecordCursor.IsChecked ?? true;

        _settings.RecordShowClicks = ChkRecordClicks.IsChecked ?? true;

        _settings.RecordCountdown = ChkRecordCountdown.IsChecked ?? true;

        _settings.RecordAudio = ChkRecordAudio.IsChecked ?? false;



        // 8. REA AI & Multimodal

        _settings.AIModel = CmbAiModel.SelectedIndex switch

        {

            1 => "meta-llama/llama-4-scout-vision",

            2 => "deepseek-vl2",

            _ => "qwen/qwen3.8-27b"

        };

        _settings.AIApiKey = PbAiApiKey.Password.Trim();

        _settings.AiResponseLanguage = CmbAiLang.SelectedIndex switch

        {

            1 => "en",

            2 => "auto",

            _ => "tr"

        };

        _settings.AiDetailLevel = CmbAiDetail.SelectedIndex switch

        {

            0 => "summary",

            2 => "code",

            _ => "detailed"

        };

        _settings.AiTemperature = SldAiTemp.Value;

        _settings.AiCustomPrompt = TxtAiCustomPrompt.Text;

        _settings.AiAutoCopyToClipboard = ChkAiAutoCopy.IsChecked ?? true;

        _settings.AiShowFloatingWindow = ChkAiFloating.IsChecked ?? true;

        _settings.AiFormatMarkdown = ChkAiMarkdown.IsChecked ?? true;

        _settings.DevModeLogging = ChkDevLogging.IsChecked ?? false;



        // 9. v2.5 Güç Araçları & Resim Optimizatörü

        _settings.EnableImageOptimizer = ChkEnableOptimizer.IsChecked ?? true;

        _settings.OptimizerFormatMode = CmbOptimizerFormat.SelectedIndex switch

        {

            1 => "png_lossless",

            2 => "discord_budget",

            _ => "webp_smart"

        };

        _settings.OptimizerQuality = CmbOptimizerQuality.SelectedIndex switch

        {

            0 => 95,

            2 => 78,

            _ => 88

        };

        _settings.OptimizerMaxDimension = CmbOptimizerMaxDim.SelectedIndex switch

        {

            0 => 0,

            2 => 2560,

            _ => 1920

        };



        _settings.QrDefaultEccLevel = CmbQrEcc.SelectedIndex switch

        {

            0 => "L",

            2 => "Q",

            3 => "H",

            _ => "M"

        };

        _settings.QrDefaultPixelsPerModule = CmbQrPixels.SelectedIndex switch

        {

            0 => 8,

            2 => 16,

            _ => 12

        };

        _settings.ScrollCaptureMaxPages = CmbScrollMaxPages.SelectedIndex switch

        {

            0 => 3,

            2 => 8,

            3 => 12,

            _ => 5

        };

        _settings.ScrollCaptureDelayMs = CmbScrollDelay.SelectedIndex switch

        {

            0 => 200,

            2 => 500,

            3 => 800,

            _ => 350

        };

        _settings.PiiMaskTc = ChkPiiTc.IsChecked ?? true;

        _settings.PiiMaskCreditCard = ChkPiiCard.IsChecked ?? true;

        _settings.PiiMaskIban = ChkPiiIban.IsChecked ?? true;

        _settings.PiiMaskApiKey = ChkPiiApiKey.IsChecked ?? true;

        _settings.PiiMaskEmail = ChkPiiEmail.IsChecked ?? true;

        _settings.PiiMaskPhone = ChkPiiPhone.IsChecked ?? true;

        _settings.PiiRedactStyle = CmbPiiStyle.SelectedIndex switch

        {

            1 => "blur",

            2 => "blackout",

            _ => "mosaic"

        };



        // 10. Bulut & Paylaşım

        _settings.DiscordWebhookUrl = TxtDiscordWebhookUrl.Text.Trim();

        _settings.ImgurClientId = TxtImgurClientId.Text.Trim();

        _settings.CloudAutoUpload = ChkCloudAutoUpload.IsChecked ?? false;

        _settings.CloudUploadTarget = CmbCloudDefaultTarget.SelectedIndex == 1 ? "imgur" : "discord";



        _settings.Save();

        // Anında kısayolları yeniden yükle (Hot-reload)
        WhoShot.UI.App.ReloadHotkeys();



        // Update Windows Run Key in Registry

        try

        {

            using var key = Registry.CurrentUser.OpenSubKey(RUN_KEY, true);

            if (key != null)

            {

                if (_settings.AutoStartWindows)

                {

                    string exePath = Environment.ProcessPath ?? "";

                    if (!string.IsNullOrEmpty(exePath))

                    {

                        key.SetValue(APP_NAME, $"\"{exePath}\" --minimized");

                    }

                }

                else

                {

                    key.DeleteValue(APP_NAME, false);

                }

            }

        }

        catch { }



        MessageBox.Show("Tüm ayarlar başarıyla kaydedildi ve sisteme anında uygulandı!", "WhoShot Ayarlar", MessageBoxButton.OK, MessageBoxImage.Information);

        Close();

    }



    private void BtnBrowse_Click(object sender, RoutedEventArgs e)

    {

        var dlg = new OpenFolderDialog

        {

            Title = "WhoShot - Kayıt Klasörünü Seçin",

            InitialDirectory = TxtSaveDir.Text

        };



        if (dlg.ShowDialog() == true)

        {

            TxtSaveDir.Text = dlg.FolderName;

        }

    }



    private void BtnBrowseCommand_Click(object sender, RoutedEventArgs e)

    {

        var dlg = new Microsoft.Win32.OpenFileDialog

        {

            Title = "Çalıştırılacak Script / Komut Dosyasını Seçin",

            Filter = "Çalıştırılabilir Dosyalar (*.bat;*.cmd;*.ps1;*.exe;*.py)|*.bat;*.cmd;*.ps1;*.exe;*.py|Tüm Dosyalar (*.*)|*.*"

        };

        if (dlg.ShowDialog() == true)

        {

            TxtExternalCommand.Text = dlg.FileName;

        }

    }



    private void BtnOpenVault_Click(object sender, RoutedEventArgs e)

    {

        try

        {

            string vaultDir = _settings.SaveDir;

            if (!Directory.Exists(vaultDir)) Directory.CreateDirectory(vaultDir);

            Process.Start(new ProcessStartInfo { FileName = vaultDir, UseShellExecute = true });

        }

        catch { }

    }



    private async void BtnTestRea_Click(object sender, RoutedEventArgs e)

    {

        try

        {

            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };

            string res = await client.GetStringAsync("http://127.0.0.1:24682/api/status");

            MessageBox.Show($"REA AI Köprüsü Aktif ve Yanıt Verdi:\n\n{res}", "REA AI Bridge Test", MessageBoxButton.OK, MessageBoxImage.Information);

        }

        catch (Exception ex)

        {

            MessageBox.Show($"REA AI Köprüsü Bağlantı Uyarısı:\n\n{ex.Message}\n\n(Uygulama arka planda dinlemede olduğundan emin olun)", "REA AI Bridge", MessageBoxButton.OK, MessageBoxImage.Warning);

        }

    }



    private void BtnOpenDevConsole_Click(object sender, RoutedEventArgs e)

    {

        var dev = new DevConsoleWindow();

        dev.Show();

        dev.Activate();

    }



    private void BtnPatternTemplate_Click(object sender, RoutedEventArgs e)

    {

        if (sender is Button btn && btn.Tag is string tag)

        {

            TxtNamingPattern.Text = tag;

        }

    }



    private void CheckPrtScnStatus()

    {

        try

        {

            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard", false);

            var val = key?.GetValue("PrintScreenKeyForSnippingEnabled");

            if (val is int intVal && intVal == 1)

            {

                TxtPrtScnStatus.Text = "ÇAKIŞMA VAR";

                BadgePrtScnStatus.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(249, 115, 22)); // Orange

                BtnFixPrtScn.Content = "🛠️ Çakışmayı Çöz";

                BtnFixPrtScn.IsEnabled = true;

            }

            else

            {

                TxtPrtScnStatus.Text = "ÇÖZÜLDÜ (UYUMLU)";

                BadgePrtScnStatus.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 185, 129)); // Green

                BtnFixPrtScn.Content = "✅ Yeniden Eşitle & Onar";

                BtnFixPrtScn.IsEnabled = true;

            }

        }

        catch

        {

            TxtPrtScnStatus.Text = "UYUMLU";

        }

    }



    private void BtnFixPrtScn_Click(object sender, RoutedEventArgs e)

    {

        try

        {

            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard", true);

            if (key != null)

            {

                key.SetValue("PrintScreenKeyForSnippingEnabled", 0, RegistryValueKind.DWord);

                Win32.NotifyShellSettingsChanged();

                CheckPrtScnStatus();

                MessageBox.Show(

                    "Windows 11 Ekran Alıntısı Aracı yönlendirmesi başarıyla devre dışı bırakıldı ve sistem anında güncellendi!\n\n" +

                    "• PrtScn tuşu artık doğrudan WhoShot tarafından donanım seviyesinde yakalanmaktadır.\n" +

                    "• Alternatif olarak Ctrl+Shift+S veya Alt+A kısayollarını da dilediğiniz gibi kullanabilirsiniz.",

                    "PrtScn Çakışması Çözüldü",

                    MessageBoxButton.OK,

                    MessageBoxImage.Information);

            }

        }

        catch (Exception ex)

        {

            MessageBox.Show($"Kayıt defteri güncellenemedi:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);

        }

    }



    private void BtnTestOptimizer_Click(object sender, RoutedEventArgs e)

    {

        try

        {

            using var sample = new SkiaSharp.SKBitmap(1920, 1080);

            using (var canvas = new SkiaSharp.SKCanvas(sample))

            {

                canvas.Clear(new SkiaSharp.SKColor(20, 18, 38));

                using var p1 = new SkiaSharp.SKPaint { Color = new SkiaSharp.SKColor(99, 102, 241), StrokeWidth = 4, IsAntialias = true };

                for (int i = 0; i < 100; i += 10)

                {

                    canvas.DrawLine(i * 19, 0, i * 19, 1080, p1);

                }

                using var textPaint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.White, TextSize = 48, IsAntialias = true };

                canvas.DrawText("WhoShot 1080p Desktop Capture Sample", 300, 540, textPaint);

            }



            string mode = CmbOptimizerFormat.SelectedIndex switch

            {

                1 => "png_lossless",

                2 => "discord_budget",

                _ => "webp_smart"

            };

            int quality = CmbOptimizerQuality.SelectedIndex switch

            {

                0 => 95,

                2 => 78,

                _ => 88

            };

            int maxDim = CmbOptimizerMaxDim.SelectedIndex switch

            {

                0 => 0,

                2 => 2560,

                _ => 1920

            };



            var opt = WhoShot.Core.Storage.ImageOptimizerService.Optimize(sample, true, mode, maxDim, quality);

            TxtOptimizerTestResult.Text = $"🎉 Sonuç: {opt.FormatSummary()} · Format: {opt.Extension.ToUpper()} ({opt.Width}x{opt.Height}px)";

        }

        catch (Exception ex)

        {

            TxtOptimizerTestResult.Text = $"Hata: {ex.Message}";

        }

    }



    private void BtnOpenQr_Click(object sender, RoutedEventArgs e)

    {

        App.OpenQrTool();

    }



    private void BtnStartScroll_Click(object sender, RoutedEventArgs e)

    {

        App.StartScrollingCapture();

    }



    private async void BtnTestDiscordWebhook_Click(object sender, RoutedEventArgs e)

    {

        string url = TxtDiscordWebhookUrl.Text.Trim();

        if (string.IsNullOrWhiteSpace(url))

        {

            MessageBox.Show("Lütfen önce geçerli bir Discord Webhook URL'si girin.", "WhoShot Discord", MessageBoxButton.OK, MessageBoxImage.Warning);

            return;

        }



        try

        {

            using var bmp = new SkiaSharp.SKBitmap(260, 120);

            using (var canvas = new SkiaSharp.SKCanvas(bmp))

            {

                canvas.Clear(new SkiaSharp.SKColor(99, 102, 241));

                using var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.White, TextSize = 16, IsAntialias = true };

                canvas.DrawText("WhoShot v2.5 Test", 50, 65, paint);

            }



            var result = await WhoShot.Core.Storage.CloudShareService.UploadToDiscordWebhookAsync(bmp, url, "WhoShot Discord Bağlantı Testi");

            if (result.Success)

            {

                MessageBox.Show("Discord Webhook testi BAŞARILI!\nMesaj Discord kanalınıza ulaştı.", "WhoShot Discord", MessageBoxButton.OK, MessageBoxImage.Information);

            }

            else

            {

                MessageBox.Show($"Discord Webhook Hatası:\n{result.Message}", "WhoShot Discord", MessageBoxButton.OK, MessageBoxImage.Error);

            }

        }

        catch (Exception ex)

        {

            MessageBox.Show($"Bağlantı hatası: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);

        }

    }



    private async void BtnTestImgur_Click(object sender, RoutedEventArgs e)

    {

        try

        {

            using var bmp = new SkiaSharp.SKBitmap(260, 120);

            using (var canvas = new SkiaSharp.SKCanvas(bmp))

            {

                canvas.Clear(new SkiaSharp.SKColor(27, 183, 110));

                using var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.White, TextSize = 16, IsAntialias = true };

                canvas.DrawText("WhoShot Imgur", 50, 65, paint);

            }



            string clientId = string.IsNullOrWhiteSpace(TxtImgurClientId.Text) ? "4e58b88d22dfb2b" : TxtImgurClientId.Text.Trim();

            var result = await WhoShot.Core.Storage.CloudShareService.UploadToImgurAsync(bmp, clientId);

            if (result.Success && !string.IsNullOrEmpty(result.Url))

            {

                System.Windows.Clipboard.SetText(result.Url);

                MessageBox.Show($"Imgur yüklemesi BAŞARILI!\nBağlantı panoya kopyalandı:\n{result.Url}", "WhoShot Imgur", MessageBoxButton.OK, MessageBoxImage.Information);

            }

            else

            {

                MessageBox.Show($"Imgur yükleme hatası:\n{result.Message}", "WhoShot Imgur", MessageBoxButton.OK, MessageBoxImage.Error);

            }

        }

        catch (Exception ex)

        {

            MessageBox.Show($"Imgur bağlantı hatası: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);

        }

    }





    private async void BtnCheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        string repo = string.IsNullOrWhiteSpace(TxtGitHubUpdateRepo?.Text) ? _settings.GitHubUpdateRepo : TxtGitHubUpdateRepo.Text.Trim();
        string token = string.IsNullOrWhiteSpace(TxtGitHubUpdateToken?.Password) ? _settings.GitHubUpdateToken : TxtGitHubUpdateToken.Password.Trim();

        if (BtnCheckUpdates != null)
        {
            BtnCheckUpdates.IsEnabled = false;
            BtnCheckUpdates.Content = "Denetleniyor...";
        }

        try
        {
            var res = await UpdateService.CheckForUpdatesAsync(repo, token);
            if (!res.Success)
            {
                MessageBox.Show(res.ErrorMessage, "Güncelleme Denetimi", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!res.UpdateAvailable)
            {
                MessageBox.Show($"Güncel sürüm kullanıyorsunuz (v{res.CurrentVersion}).", "Güncelleme Denetimi", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var choice = MessageBox.Show(
                $"Yeni sürüm mevcut: v{res.LatestVersion} (Mevcut: v{res.CurrentVersion})\n\n{res.ReleaseNotes}\n\nŞimdi indirip güncellemek ister misiniz?",
                "Güncelleme Mevcut",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (choice == MessageBoxResult.Yes)
            {
                if (BtnCheckUpdates != null) BtnCheckUpdates.Content = "İndiriliyor...";
                bool started = await UpdateService.DownloadAndRunInstallerAsync(res, token);
                if (started)
                {
                    System.Windows.Application.Current.Shutdown();
                }
                else if (!string.IsNullOrWhiteSpace(res.ReleasePageUrl))
                {
                    Process.Start(new ProcessStartInfo(res.ReleasePageUrl) { UseShellExecute = true });
                }
            }
        }
        finally
        {
            if (BtnCheckUpdates != null)
            {
                BtnCheckUpdates.IsEnabled = true;
                BtnCheckUpdates.Content = "Güncellemeleri Denetle";
            }
        }
    }



    private void BtnOpenSaveDir_Click(object sender, RoutedEventArgs e)

    {

        try

        {

            Directory.CreateDirectory(_settings.SaveDir);

            Process.Start(new ProcessStartInfo { FileName = _settings.SaveDir, UseShellExecute = true });

        }

        catch (Exception ex)

        {

            MessageBox.Show($"Klasör açılamadı: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);

        }

    }



    private void BtnOpenSettingsJson_Click(object sender, RoutedEventArgs e)

    {

        try

        {

            string localFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WhoShot");

            string settingsFile = Path.Combine(localFolder, "settings.json");

            if (File.Exists(settingsFile))

            {

                Process.Start(new ProcessStartInfo { FileName = "notepad.exe", Arguments = $"\"{settingsFile}\"", UseShellExecute = true });

            }

            else

            {

                Process.Start(new ProcessStartInfo { FileName = localFolder, UseShellExecute = true });

            }

        }

        catch (Exception ex)

        {

            MessageBox.Show($"Dosya açılamadı: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);

        }

    }



    private void BtnOpenLogs_Click(object sender, RoutedEventArgs e)

    {

        try

        {

            string logsFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WhoShot", "Logs");

            Directory.CreateDirectory(logsFolder);

            Process.Start(new ProcessStartInfo { FileName = logsFolder, UseShellExecute = true });

        }

        catch (Exception ex)

        {

            MessageBox.Show($"Günlük klasörü açılamadı: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);

        }

    }



    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();


    // ==========================================
    // KLAVYE KISAYOLLARI (HOTKEYS) ETKİLEŞİMİ
    // ==========================================
    private Button? _activeRecordingButton = null;
    private string _previousHotkeyText = "";

    private void HotkeyButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;

        if (_activeRecordingButton != null && _activeRecordingButton != btn)
        {
            CancelCurrentHotkeyRecording();
        }

        _activeRecordingButton = btn;
        _previousHotkeyText = btn.Content?.ToString() ?? "";
        btn.Content = "⌨️ Tuşa basın...";
        btn.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(49, 46, 129));
        btn.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(129, 140, 248));
        btn.Focus();
    }

    private void HotkeyButton_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (_activeRecordingButton == null || sender != _activeRecordingButton) return;

        e.Handled = true;

        if (e.Key == Key.Escape)
        {
            CancelCurrentHotkeyRecording();
            return;
        }

        ModifierKeys modifiers = Keyboard.Modifiers;
        Key key = (e.Key == Key.System) ? e.SystemKey : e.Key;

        // Salt niteleyici tuş basımlarını (tek başına Ctrl, Shift, Alt, Windows) yoksay
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or
                   Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
        {
            return;
        }

        string hotkey = HotkeyManager.FormatHotkey(key, modifiers);
        if (!string.IsNullOrEmpty(hotkey))
        {
            _activeRecordingButton.Content = hotkey;
            RestoreButtonVisual(_activeRecordingButton);
            _activeRecordingButton = null;
        }
    }

    private void HotkeyButton_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_activeRecordingButton != null && sender == _activeRecordingButton)
        {
            CancelCurrentHotkeyRecording();
        }
    }

    private void CancelCurrentHotkeyRecording()
    {
        if (_activeRecordingButton != null)
        {
            if (_activeRecordingButton.Content?.ToString() == "⌨️ Tuşa basın...")
            {
                _activeRecordingButton.Content = _previousHotkeyText;
            }
            RestoreButtonVisual(_activeRecordingButton);
            _activeRecordingButton = null;
        }
    }

    private void RestoreButtonVisual(Button btn)
    {
        btn.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(37, 31, 66));
        btn.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(62, 56, 96));
    }

    private void BtnResetSingleHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;

        switch (tag)
        {
            case "Region": BtnHkRegion.Content = "PrtScn"; break;
            case "LastRegion": BtnHkLastRegion.Content = "Shift + PrtScn"; break;
            case "Window": BtnHkWindow.Content = "Alt + PrtScn"; break;
            case "Fullscreen": BtnHkFullscreen.Content = "Ctrl + PrtScn"; break;
            case "Record": BtnHkRecord.Content = "Ctrl + Shift + R"; break;
            case "Ocr": BtnHkOcr.Content = "Ctrl + Shift + O"; break;
            case "AiVision": BtnHkAiVision.Content = "Ctrl + Shift + A"; break;
            case "Pin": BtnHkPin.Content = "Ctrl + Alt + P"; break;
            case "CommandPalette": BtnHkCommandPalette.Content = "Ctrl + Shift + P"; break;
        }
    }

    private void BtnResetAllHotkeys_Click(object sender, RoutedEventArgs e)
    {
        BtnHkRegion.Content = "PrtScn";
        BtnHkLastRegion.Content = "Shift + PrtScn";
        BtnHkWindow.Content = "Alt + PrtScn";
        BtnHkFullscreen.Content = "Ctrl + PrtScn";
        BtnHkRecord.Content = "Ctrl + Shift + R";
        BtnHkOcr.Content = "Ctrl + Shift + O";
        BtnHkAiVision.Content = "Ctrl + Shift + A";
        BtnHkPin.Content = "Ctrl + Alt + P";
        BtnHkCommandPalette.Content = "Ctrl + Shift + P";
    }

    private void CrosshairPreviewCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!IsInitialized) return;
        UpdateCrosshairPreview();
    }

    private void CrosshairSetting_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || _isInitializingCrosshairUi) return;
        UpdateCrosshairPreview();
    }

    private void CrosshairSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized || _isInitializingCrosshairUi) return;
        UpdateCrosshairPreview();
    }

    private void CrosshairPresetColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string hex)
        {
            TxtCrosshairHex.Text = hex;
        }
    }

    private void TxtCrosshairHex_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized || _isInitializingCrosshairUi) return;
        UpdateCrosshairPreview();
    }

    private void BtnResetCrosshair_Click(object sender, RoutedEventArgs e)
    {
        _isInitializingCrosshairUi = true;
        ChkCrosshairs.IsChecked = true;
        CmbCrosshairDisplayMode.SelectedIndex = 0;
        CmbCrosshairStyle.SelectedIndex = 1;
        TxtCrosshairHex.Text = "#E4E4E7";
        SliderCrosshairThickness.Value = 1.0;
        SliderCrosshairOpacity.Value = 75;
        SliderCrosshairGap.Value = 14;
        ChkCrosshairContrast.IsChecked = true;
        ChkCrosshairEdgeFade.IsChecked = false;
        ChkCrosshairSyncLoupe.IsChecked = true;
        _isInitializingCrosshairUi = false;
        UpdateCrosshairPreview();
    }

    private static bool IsValidHexColor(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        try
        {
            System.Windows.Media.ColorConverter.ConvertFromString(text.Trim());
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void UpdateCrosshairPreview()
    {
        if (!IsInitialized || CrosshairPreviewCanvas == null || TxtCrosshairThicknessVal == null ||
            TxtCrosshairOpacityVal == null || TxtCrosshairGapVal == null ||
            SliderCrosshairThickness == null || SliderCrosshairOpacity == null || SliderCrosshairGap == null ||
            TxtCrosshairHex == null || CmbCrosshairStyle == null || ChkCrosshairs == null ||
            ChkCrosshairContrast == null || ChkCrosshairEdgeFade == null) return;

        double thickness = SliderCrosshairThickness.Value;
        double opacity = SliderCrosshairOpacity.Value / 100.0;
        int gap = (int)SliderCrosshairGap.Value;

        TxtCrosshairThicknessVal.Text = $"{thickness:0.0} px";
        TxtCrosshairOpacityVal.Text = $"%{(int)SliderCrosshairOpacity.Value}";
        TxtCrosshairGapVal.Text = $"{gap} px";

        var mainColor = System.Windows.Media.Color.FromRgb(0xE4, 0xE4, 0xE7);
        if (IsValidHexColor(TxtCrosshairHex.Text))
        {
            mainColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(TxtCrosshairHex.Text.Trim());
        }
        var mainBrush = new System.Windows.Media.SolidColorBrush(mainColor);
        CrosshairColorPreviewDot.Background = mainBrush;

        double luma = (0.299 * mainColor.R + 0.587 * mainColor.G + 0.114 * mainColor.B) / 255.0;
        var shadowBrush = new System.Windows.Media.SolidColorBrush(luma > 0.45
            ? System.Windows.Media.Color.FromArgb(140, 0, 0, 0)
            : System.Windows.Media.Color.FromArgb(140, 255, 255, 255));

        System.Windows.Media.DoubleCollection? dashArray = CmbCrosshairStyle.SelectedIndex switch
        {
            1 => new System.Windows.Media.DoubleCollection { 6, 4 },
            2 => new System.Windows.Media.DoubleCollection { 1.5, 3 },
            3 => new System.Windows.Media.DoubleCollection { 8, 3, 2, 3 },
            _ => null
        };

        double w = CrosshairPreviewCanvas.ActualWidth;
        double h = CrosshairPreviewCanvas.ActualHeight;
        if (w <= 0 || h <= 0) return;

        double cx = w / 2.0;
        double cy = h / 2.0;
        double leftEnd = Math.Max(0, cx - gap);
        double rightStart = Math.Min(w, cx + gap);
        double topEnd = Math.Max(0, cy - gap);
        double bottomStart = Math.Min(h, cy + gap);

        bool show = ChkCrosshairs.IsChecked ?? true;
        bool contrast = ChkCrosshairContrast.IsChecked ?? true;
        bool edgeFade = ChkCrosshairEdgeFade.IsChecked ?? false;

        System.Windows.Media.Brush? fadeH = null;
        System.Windows.Media.Brush? fadeV = null;
        if (edgeFade)
        {
            var stops = new System.Windows.Media.GradientStopCollection
            {
                new System.Windows.Media.GradientStop(System.Windows.Media.Colors.Transparent, 0.0),
                new System.Windows.Media.GradientStop(System.Windows.Media.Colors.Black, 0.12),
                new System.Windows.Media.GradientStop(System.Windows.Media.Colors.Black, 0.88),
                new System.Windows.Media.GradientStop(System.Windows.Media.Colors.Transparent, 1.0)
            };
            fadeH = new System.Windows.Media.LinearGradientBrush(stops, new System.Windows.Point(0, 0), new System.Windows.Point(1, 0));
            fadeV = new System.Windows.Media.LinearGradientBrush(stops, new System.Windows.Point(0, 0), new System.Windows.Point(0, 1));
        }

        Canvas.SetLeft(PrevCenterReticle, cx - 3.5);
        Canvas.SetTop(PrevCenterReticle, cy - 3.5);
        PrevCenterReticle.Stroke = mainBrush;

        var mainLines = new[] { PrevCrossHLeft, PrevCrossHRight, PrevCrossVTop, PrevCrossVBottom };
        var shadowLines = new[] { PrevCrossHLeftShadow, PrevCrossHRightShadow, PrevCrossVTopShadow, PrevCrossVBottomShadow };

        PrevCrossHLeft.X1 = 0; PrevCrossHLeft.Y1 = cy; PrevCrossHLeft.X2 = leftEnd; PrevCrossHLeft.Y2 = cy;
        PrevCrossHRight.X1 = rightStart; PrevCrossHRight.Y1 = cy; PrevCrossHRight.X2 = w; PrevCrossHRight.Y2 = cy;
        PrevCrossVTop.X1 = cx; PrevCrossVTop.Y1 = 0; PrevCrossVTop.X2 = cx; PrevCrossVTop.Y2 = topEnd;
        PrevCrossVBottom.X1 = cx; PrevCrossVBottom.Y1 = bottomStart; PrevCrossVBottom.X2 = cx; PrevCrossVBottom.Y2 = h;

        PrevCrossHLeftShadow.X1 = 0; PrevCrossHLeftShadow.Y1 = cy; PrevCrossHLeftShadow.X2 = leftEnd; PrevCrossHLeftShadow.Y2 = cy;
        PrevCrossHRightShadow.X1 = rightStart; PrevCrossHRightShadow.Y1 = cy; PrevCrossHRightShadow.X2 = w; PrevCrossHRightShadow.Y2 = cy;
        PrevCrossVTopShadow.X1 = cx; PrevCrossVTopShadow.Y1 = 0; PrevCrossVTopShadow.X2 = cx; PrevCrossVTopShadow.Y2 = topEnd;
        PrevCrossVBottomShadow.X1 = cx; PrevCrossVBottomShadow.Y1 = bottomStart; PrevCrossVBottomShadow.X2 = cx; PrevCrossVBottomShadow.Y2 = h;

        for (int i = 0; i < 4; i++)
        {
            mainLines[i].Stroke = mainBrush;
            mainLines[i].StrokeThickness = thickness;
            mainLines[i].StrokeDashArray = dashArray;
            mainLines[i].Opacity = opacity;
            mainLines[i].OpacityMask = i < 2 ? fadeH : fadeV;
            mainLines[i].Visibility = show ? Visibility.Visible : Visibility.Collapsed;

            shadowLines[i].Stroke = shadowBrush;
            shadowLines[i].StrokeThickness = thickness + 1.5;
            shadowLines[i].StrokeDashArray = dashArray;
            shadowLines[i].Opacity = opacity;
            shadowLines[i].OpacityMask = i < 2 ? fadeH : fadeV;
            shadowLines[i].Visibility = (show && contrast) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

}
