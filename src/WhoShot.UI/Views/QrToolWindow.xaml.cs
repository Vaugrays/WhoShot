using System;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SkiaSharp;
using WhoShot.Core.Intelligence;
using WhoShot.UI.Helpers;
using Clipboard = System.Windows.Clipboard;
using MessageBox = System.Windows.MessageBox;

namespace WhoShot.UI.Views;

public partial class QrToolWindow : Window
{
    private SKBitmap? _currentQrBitmap;

    public QrToolWindow(SKBitmap? initialBitmapToRead = null)
    {
        InitializeComponent();
        if (initialBitmapToRead != null)
        {
            SwitchToReadMode(initialBitmapToRead);
        }
        else
        {
            UpdateQrPreview();
        }
    }

    private void UpdateQrPreview()
    {
        try
        {
            _currentQrBitmap?.Dispose();
            string text = TxtInput.Text.Trim();
            if (string.IsNullOrEmpty(text)) text = "https://github.com";

            _currentQrBitmap = QrCodeService.GenerateQrCode(text, pixelsPerModule: 10);
            ImgQrPreview.Source = WpfImageExtensions.ToBitmapSource(_currentQrBitmap);
        }
        catch { }
    }

    private void TxtInput_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        UpdateQrPreview();
    }

    private void BtnModeGenerate_Click(object sender, RoutedEventArgs e)
    {
        BtnModeGenerate.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(99, 102, 241));
        BtnModeGenerate.Foreground = System.Windows.Media.Brushes.White;
        BtnModeRead.Background = System.Windows.Media.Brushes.Transparent;
        BtnModeRead.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));

        ViewGenerate.Visibility = Visibility.Visible;
        ViewRead.Visibility = Visibility.Collapsed;
        BtnSaveQr.Visibility = Visibility.Visible;
        BtnCopyQr.Visibility = Visibility.Visible;
    }

    private void BtnModeRead_Click(object sender, RoutedEventArgs e)
    {
        // Check clipboard first
        if (Clipboard.ContainsImage())
        {
            var src = Clipboard.GetImage();
            using var bmp = BitmapSourceToSKBitmap(src);
            SwitchToReadMode(bmp);
        }
        else
        {
            SwitchToReadMode(null);
        }
    }

    private void SwitchToReadMode(SKBitmap? bitmap)
    {
        BtnModeRead.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(99, 102, 241));
        BtnModeRead.Foreground = System.Windows.Media.Brushes.White;
        BtnModeGenerate.Background = System.Windows.Media.Brushes.Transparent;
        BtnModeGenerate.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));

        ViewGenerate.Visibility = Visibility.Collapsed;
        ViewRead.Visibility = Visibility.Visible;
        BtnSaveQr.Visibility = Visibility.Collapsed;
        BtnCopyQr.Visibility = Visibility.Collapsed;

        if (bitmap != null)
        {
            string? decoded = QrCodeService.DecodeQrCode(bitmap);
            if (!string.IsNullOrWhiteSpace(decoded))
            {
                TxtReadStatus.Text = "✅ QR Kod / Barkod Başarıyla Okundu:";
                TxtReadResult.Text = decoded;
            }
            else
            {
                TxtReadStatus.Text = "❌ Görselde geçerli bir QR kod tespit edilemedi.";
                TxtReadResult.Text = "";
            }
        }
        else
        {
            TxtReadStatus.Text = "Panoda görsel bulunamadı. Lütfen bir görsel kopyalayın.";
            TxtReadResult.Text = "";
        }
    }

    private void BtnCopyReadResult_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(TxtReadResult.Text))
        {
            Clipboard.SetText(TxtReadResult.Text);
            MessageBox.Show("QR içerik metni panoya kopyalandı!", "WhoShot", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnSaveQr_Click(object sender, RoutedEventArgs e)
    {
        if (_currentQrBitmap == null) return;
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "PNG Image (*.png)|*.png",
            FileName = $"WhoShot_QRCode_{DateTime.Now:yyyyMMdd_HHmmss}.png"
        };
        if (dlg.ShowDialog() == true)
        {
            using var img = SKImage.FromBitmap(_currentQrBitmap);
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(dlg.FileName, data.ToArray());
            MessageBox.Show("QR Kod başarıyla kaydedildi!", "WhoShot", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnCopyQr_Click(object sender, RoutedEventArgs e)
    {
        if (_currentQrBitmap != null)
        {
            Clipboard.SetImage(WpfImageExtensions.ToBitmapSource(_currentQrBitmap));
            MessageBox.Show("QR Kod görseli panoya kopyalandı!", "WhoShot", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape) Close();
    }

    private static SKBitmap BitmapSourceToSKBitmap(BitmapSource src)
    {
        int w = src.PixelWidth;
        int h = src.PixelHeight;
        var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        src.CopyPixels(new Int32Rect(0, 0, w, h), bmp.GetPixels(), w * h * 4, w * 4);
        return bmp;
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _currentQrBitmap?.Dispose();
    }
}

