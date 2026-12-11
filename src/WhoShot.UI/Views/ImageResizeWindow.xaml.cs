using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using SkiaSharp;
using WhoShot.Core.Storage;
using Button = System.Windows.Controls.Button;
using MessageBox = System.Windows.MessageBox;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace WhoShot.UI.Views;

public partial class ImageResizeWindow : Window
{
    private readonly SKBitmap _sourceBitmap;
    private readonly int _origWidth;
    private readonly int _origHeight;
    private readonly double _aspectRatio;
    private bool _isUpdating = false;

    public SKBitmap? ResultBitmap { get; private set; }

    public ImageResizeWindow(SKBitmap sourceBitmap)
    {
        InitializeComponent();

        _sourceBitmap = sourceBitmap;
        _origWidth = Math.Max(1, sourceBitmap.Width);
        _origHeight = Math.Max(1, sourceBitmap.Height);
        _aspectRatio = (double)_origWidth / _origHeight;

        TxtOriginalInfo.Text = $"Orijinal Çözünürlük: {_origWidth} x {_origHeight} px";

        _isUpdating = true;
        TxtWidth.Text = _origWidth.ToString();
        TxtHeight.Text = _origHeight.ToString();
        _isUpdating = false;

        UpdateQualityVisibility();
    }

    private void TxtWidth_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdating) return;

        if (int.TryParse(TxtWidth.Text.Trim(), out int newW) && newW > 0)
        {
            if (ChkLockRatio.IsChecked == true)
            {
                _isUpdating = true;
                int newH = Math.Max(1, (int)Math.Round(newW / _aspectRatio));
                TxtHeight.Text = newH.ToString();
                _isUpdating = false;
            }
        }
    }

    private void TxtHeight_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdating) return;

        if (int.TryParse(TxtHeight.Text.Trim(), out int newH) && newH > 0)
        {
            if (ChkLockRatio.IsChecked == true)
            {
                _isUpdating = true;
                int newW = Math.Max(1, (int)Math.Round(newH * _aspectRatio));
                TxtWidth.Text = newW.ToString();
                _isUpdating = false;
            }
        }
    }

    private void BtnScale_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag && double.TryParse(tag, System.Globalization.CultureInfo.InvariantCulture, out double factor))
        {
            int targetW = Math.Max(1, (int)Math.Round(_origWidth * factor));
            int targetH = Math.Max(1, (int)Math.Round(_origHeight * factor));

            _isUpdating = true;
            TxtWidth.Text = targetW.ToString();
            TxtHeight.Text = targetH.ToString();
            _isUpdating = false;
        }
    }

    private void CmbPresets_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdating) return;

        if (CmbPresets.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            var parts = tag.Split('x');
            if (parts.Length == 2 && int.TryParse(parts[0], out int pw) && int.TryParse(parts[1], out int ph))
            {
                _isUpdating = true;
                ChkLockRatio.IsChecked = false; // Preset dimensions can have custom aspect ratios
                TxtWidth.Text = pw.ToString();
                TxtHeight.Text = ph.ToString();
                _isUpdating = false;
            }
        }
    }

    private void CmbFormat_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateQualityVisibility();
    }

    private void SliderQuality_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (TxtQualityVal != null)
        {
            TxtQualityVal.Text = $"%{(int)e.NewValue}";
        }
    }

    private void UpdateQualityVisibility()
    {
        if (PanelQuality == null) return;

        string format = GetSelectedFormatExtension();
        bool hasQuality = format == ".jpg" || format == ".webp";
        PanelQuality.Visibility = hasQuality ? Visibility.Visible : Visibility.Collapsed;
    }

    private string GetSelectedFormatExtension()
    {
        if (CmbFormat?.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            return tag.ToLowerInvariant() switch
            {
                "jpg" or "jpeg" => ".jpg",
                "webp" => ".webp",
                "bmp" => ".bmp",
                _ => ".png"
            };
        }
        return ".png";
    }

    private SKFilterQuality GetSelectedFilterQuality()
    {
        if (CmbFilter?.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            return tag.ToLowerInvariant() switch
            {
                "nearest" => SKFilterQuality.None,
                "medium" => SKFilterQuality.Medium,
                _ => SKFilterQuality.High
            };
        }
        return SKFilterQuality.High;
    }

    private SKBitmap GenerateResizedBitmap()
    {
        int targetW = _origWidth;
        int targetH = _origHeight;

        if (int.TryParse(TxtWidth.Text.Trim(), out int w) && w > 0) targetW = Math.Clamp(w, 1, 16384);
        if (int.TryParse(TxtHeight.Text.Trim(), out int h) && h > 0) targetH = Math.Clamp(h, 1, 16384);

        SKBitmap working;
        if (targetW == _origWidth && targetH == _origHeight)
        {
            working = _sourceBitmap.Copy();
        }
        else
        {
            var filter = GetSelectedFilterQuality();
            working = new SKBitmap(targetW, targetH, _sourceBitmap.ColorType, _sourceBitmap.AlphaType);

            if (!_sourceBitmap.ScalePixels(working, filter))
            {
                using var canvas = new SKCanvas(working);
                canvas.Clear(SKColors.Transparent);
                var destRect = new SKRect(0, 0, targetW, targetH);
                canvas.DrawBitmap(_sourceBitmap, destRect);
            }
        }


        return working;
    }

    private void BtnApply_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ResultBitmap = GenerateResizedBitmap();
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Boyutlandırma hatası: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void BtnSaveAs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using var resized = GenerateResizedBitmap();
            string ext = GetSelectedFormatExtension();
            int quality = (int)SliderQuality.Value;

            var dlg = new SaveFileDialog
            {
                Title = "Yeniden Boyutlandırılmış Görseli Kaydet",
                Filter = ext switch
                {
                    ".jpg" => "JPEG Fotoğrafı (*.jpg)|*.jpg",
                    ".webp" => "WebP Görseli (*.webp)|*.webp",
                    ".bmp" => "BMP Bitmap (*.bmp)|*.bmp",
                    _ => "PNG Görseli (*.png)|*.png"
                },
                FileName = $"WhoShot_Resized_{resized.Width}x{resized.Height}_{DateTime.Now:yyyyMMdd_HHmmss}{ext}"
            };

            if (dlg.ShowDialog() == true)
            {
                SKEncodedImageFormat fmt = ext switch
                {
                    ".jpg" => SKEncodedImageFormat.Jpeg,
                    ".webp" => SKEncodedImageFormat.Webp,
                    ".bmp" => SKEncodedImageFormat.Bmp,
                    _ => SKEncodedImageFormat.Png
                };

                using var img = SKImage.FromBitmap(resized);
                using var data = img.Encode(fmt, quality);
                await File.WriteAllBytesAsync(dlg.FileName, data.ToArray());

                MessageBox.Show($"Görsel başarıyla kaydedildi:\n{dlg.FileName}\n\nBoyut: {resized.Width} x {resized.Height} px\nFormat: {ext.ToUpper()}", "Kaydedildi", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Kaydetme hatası: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
