using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using SkiaSharp;
using Button = System.Windows.Controls.Button;
using Clipboard = System.Windows.Clipboard;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace WhoShot.UI.Views;

public partial class ImageDiffWindow : Window
{
    private SKBitmap? _bmp1;
    private SKBitmap? _bmp2;
    private SKBitmap? _diffBmp;

    public ImageDiffWindow(SKBitmap? initialBitmap = null)
    {
        InitializeComponent();

        if (initialBitmap != null)
        {
            _bmp1 = initialBitmap.Copy();
            ImgBefore.Source = ConvertSkiaToWpf(_bmp1);
            TxtDiffStatus.Text = $"1. Görsel yüklendi ({_bmp1.Width}x{_bmp1.Height}). Şimdi 2. görseli seçin.";
        }

        DiffContainer.SizeChanged += (s, e) => UpdateSplitView();
    }

    private void BtnLoad1_Click(object sender, RoutedEventArgs e)
    {
        var ofd = new OpenFileDialog { Filter = "Görsel Dosyaları|*.png;*.jpg;*.jpeg;*.webp;*.bmp" };
        if (ofd.ShowDialog() == true)
        {
            _bmp1?.Dispose();
            _bmp1 = WhoShot.Core.Converters.QuickFormatConverter.LoadAndOrientBitmap(ofd.FileName);
            ImgBefore.Source = ConvertSkiaToWpf(_bmp1);
            OnBitmapsUpdated();
        }
    }

    private void BtnLoad2_Click(object sender, RoutedEventArgs e)
    {
        var ofd = new OpenFileDialog { Filter = "Görsel Dosyaları|*.png;*.jpg;*.jpeg;*.webp;*.bmp" };
        if (ofd.ShowDialog() == true)
        {
            _bmp2?.Dispose();
            _bmp2 = WhoShot.Core.Converters.QuickFormatConverter.LoadAndOrientBitmap(ofd.FileName);
            ImgAfter.Source = ConvertSkiaToWpf(_bmp2);
            OnBitmapsUpdated();
        }
    }

    private void BtnPaste1_Click(object sender, RoutedEventArgs e)
    {
        if (Clipboard.ContainsImage())
        {
            var src = Clipboard.GetImage();
            _bmp1?.Dispose();
            _bmp1 = ConvertWpfToSkia(src);
            ImgBefore.Source = src;
            OnBitmapsUpdated();
        }
        else
        {
            MessageBox.Show("Panoda geçerli bir görsel bulunamadı.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnPaste2_Click(object sender, RoutedEventArgs e)
    {
        if (Clipboard.ContainsImage())
        {
            var src = Clipboard.GetImage();
            _bmp2?.Dispose();
            _bmp2 = ConvertWpfToSkia(src);
            ImgAfter.Source = src;
            OnBitmapsUpdated();
        }
        else
        {
            MessageBox.Show("Panoda geçerli bir görsel bulunamadı.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void OnBitmapsUpdated()
    {
        if (_bmp1 != null && _bmp2 != null)
        {
            ComputeDiff();
            UpdateSplitView();
        }
        else if (_bmp1 != null)
        {
            TxtDiffStatus.Text = $"1. Görsel yüklendi ({_bmp1.Width}x{_bmp1.Height}). Şimdi 2. görseli seçin.";
        }
        else if (_bmp2 != null)
        {
            TxtDiffStatus.Text = $"2. Görsel yüklendi ({_bmp2.Width}x{_bmp2.Height}). Şimdi 1. görseli seçin.";
        }
    }

    private void ComputeDiff()
    {
        if (_bmp1 == null || _bmp2 == null) return;

        int w = Math.Max(_bmp1.Width, _bmp2.Width);
        int h = Math.Max(_bmp1.Height, _bmp2.Height);

        _diffBmp?.Dispose();
        _diffBmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);

        int diffPixels = 0;
        int totalPixels = w * h;

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                SKColor c1 = (x < _bmp1.Width && y < _bmp1.Height) ? _bmp1.GetPixel(x, y) : SKColors.Transparent;
                SKColor c2 = (x < _bmp2.Width && y < _bmp2.Height) ? _bmp2.GetPixel(x, y) : SKColors.Transparent;

                int dr = Math.Abs(c1.Red - c2.Red);
                int dg = Math.Abs(c1.Green - c2.Green);
                int db = Math.Abs(c1.Blue - c2.Blue);
                int da = Math.Abs(c1.Alpha - c2.Alpha);

                if (dr > 15 || dg > 15 || db > 15 || da > 15)
                {
                    diffPixels++;
                    // Highlight difference in vibrant magenta/red with neon border
                    _diffBmp.SetPixel(x, y, new SKColor(239, 68, 68, 220)); // Red highlight
                }
                else
                {
                    // Subtle muted background
                    byte avg = (byte)((c1.Red + c1.Green + c1.Blue) / 6);
                    _diffBmp.SetPixel(x, y, new SKColor(avg, avg, avg, 200));
                }
            }
        }

        ImgDiffOverlay.Source = ConvertSkiaToWpf(_diffBmp);

        double pct = (double)diffPixels / totalPixels * 100.0;
        TxtDiffStatus.Text = $"Karşılaştırma tamamlandı: %{pct:F2} fark tespit edildi ({diffPixels:N0} piksel farklı / toplam {totalPixels:N0} px).";
    }

    private void UpdateSplitView()
    {
        if (DiffContainer.ActualWidth <= 0 || DiffContainer.ActualHeight <= 0) return;

        double sliderVal = SplitSlider.Value;
        double splitX = DiffContainer.ActualWidth * sliderVal;

        BeforeClipRect.Rect = new Rect(0, 0, splitX, DiffContainer.ActualHeight);

        SplitLine.X1 = splitX;
        SplitLine.Y1 = 0;
        SplitLine.X2 = splitX;
        SplitLine.Y2 = DiffContainer.ActualHeight;
    }

    private void SplitSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateSplitView();
    }

    private void Mode_Changed(object sender, RoutedEventArgs e)
    {
        if (ImgDiffOverlay == null || DividerCanvas == null || SplitSlider == null) return;

        if (RbDiff.IsChecked == true)
        {
            ImgDiffOverlay.Visibility = Visibility.Visible;
            DividerCanvas.Visibility = Visibility.Collapsed;
            SplitSlider.Visibility = Visibility.Collapsed;
        }
        else
        {
            ImgDiffOverlay.Visibility = Visibility.Collapsed;
            DividerCanvas.Visibility = Visibility.Visible;
            SplitSlider.Visibility = Visibility.Visible;
            UpdateSplitView();
        }
    }

    private void BtnCopyDiff_Click(object sender, RoutedEventArgs e)
    {
        if (_diffBmp != null)
        {
            var wpfBmp = ConvertSkiaToWpf(_diffBmp);
            Clipboard.SetImage(wpfBmp);
            MessageBox.Show("Fark vurgu görseli panoya kopyalandı!", "WhoShot Piksel Diff", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private static BitmapSource ConvertSkiaToWpf(SKBitmap skiaBitmap)
    {
        using var image = SKImage.FromBitmap(skiaBitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = new MemoryStream(data.ToArray());

        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.StreamSource = stream;
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    private static SKBitmap ConvertWpfToSkia(BitmapSource wpfBitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(wpfBitmap));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        ms.Position = 0;
        return SKBitmap.Decode(ms);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _bmp1?.Dispose();
        _bmp2?.Dispose();
        _diffBmp?.Dispose();
    }
}
