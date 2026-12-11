using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using WhoShot.Core.Capture;
using WhoShot.Core.Config;
using WhoShot.Core.Native;
using MessageBox = System.Windows.MessageBox;

namespace WhoShot.UI.Overlays;

public partial class RecordingControlBar : Window
{
    private readonly ScreenRecorder _recorder;
    private readonly AppSettings _settings;

    public RecordingControlBar(Rectangle captureRegion)
    {
        InitializeComponent();

        _settings = AppSettings.Load();
        _recorder = new ScreenRecorder();
        _recorder.Tick += OnRecorderTick;

        // Position control bar strictly on the monitor of the recording
        var screen = System.Windows.Forms.Screen.FromRectangle(captureRegion);
        var workArea = screen.WorkingArea;

        double left = captureRegion.Left + (captureRegion.Width - Width) / 2.0;
        double top = captureRegion.Bottom + 12;

        if (top + Height > workArea.Bottom - 10)
        {
            top = captureRegion.Top - Height - 12;
            if (top < workArea.Top + 10)
            {
                top = workArea.Bottom - Height - 20;
            }
        }

        left = Math.Clamp(left, workArea.Left + 10, Math.Max(workArea.Left + 10, workArea.Right - Width - 10));
        top = Math.Clamp(top, workArea.Top + 10, Math.Max(workArea.Top + 10, workArea.Bottom - Height - 10));

        Left = left;
        Top = top;

        _recorder.Start(captureRegion, _settings.RecordFps, _settings.RecordCaptureCursor, _settings.SaveDir, _settings.RecordFormat);
        TxtRecordMeta.Text = $"{_settings.RecordFormat.ToUpperInvariant()} • {_settings.RecordFps} fps";
        BtnMic.Content = _recorder.IsMuted ? "Ses: Kapalı" : "Ses: Açık";
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            // Windows 10/11 WDA_EXCLUDEFROMCAPTURE: Ekran kaydı ve ekran görüntülerinde bu çubuğu görünmez yapar!
            var hwnd = new WindowInteropHelper(this).Handle;
            Win32.SetWindowDisplayAffinity(hwnd, Win32.WDA_EXCLUDEFROMCAPTURE);
        }
        catch { }
    }

    private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void OnRecorderTick(TimeSpan elapsed)
    {
        Dispatcher.Invoke(() =>
        {
            TxtTimer.Text = $"{elapsed.Minutes:D2}:{elapsed.Seconds:D2}";
        });
    }

    private void BtnPause_Click(object sender, RoutedEventArgs e)
    {
        if (_recorder.IsPaused)
        {
            _recorder.Resume();
            BtnPause.Content = "Duraklat";
            TxtRecStatus.Text = "KAYIT";
            TxtRecStatus.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68));
            DotCenter.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68));
        }
        else
        {
            _recorder.Pause();
            BtnPause.Content = "Devam";
            TxtRecStatus.Text = "DURAKLATILDI";
            TxtRecStatus.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 158, 11));
            DotCenter.Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 158, 11));
        }
    }

    private void BtnMic_Click(object sender, RoutedEventArgs e)
    {
        _recorder.IsMuted = !_recorder.IsMuted;
        BtnMic.Content = _recorder.IsMuted ? "Ses: Kapalı" : "Ses: Açık";
    }

    private async void BtnStop_Click(object sender, RoutedEventArgs e)
    {
        BtnStop.IsEnabled = false;
        BtnStop.Content = "Kaydediliyor...";

        string outputPath = await _recorder.StopAsync();

        if (!string.IsNullOrEmpty(outputPath) && File.Exists(outputPath))
        {
            MessageBox.Show($"Kayıt başarıyla tamamlandı ve kaydedildi:\n\n{outputPath}", "WhoShot Video Kaydı", MessageBoxButton.OK, MessageBoxImage.Information);

            // Open containing folder
            try
            {
                Process.Start("explorer.exe", $"/select,\"{outputPath}\"");
            }
            catch { }
        }

        Close();
    }

    private async void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        await _recorder.CancelAsync();
        Close();
    }
}
