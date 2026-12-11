using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using SkiaSharp;
using WhoShot.UI.Helpers;
using WhoShot.UI.Views;
using Point = System.Windows.Point;
using Clipboard = System.Windows.Clipboard;
using MessageBox = System.Windows.MessageBox;
using DataObject = System.Windows.DataObject;
using DragDrop = System.Windows.DragDrop;
using DragDropEffects = System.Windows.DragDropEffects;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace WhoShot.UI.Overlays;

public partial class FloatingThumbnailWindow : Window
{
    private readonly SKBitmap _bitmap;
    private readonly BitmapSource _wpfSource;
    private readonly DispatcherTimer _autoCloseTimer;
    private Point _dragStartPoint;
    private bool _isDragging = false;
    private string? _tempFilePath = null;

    public FloatingThumbnailWindow(SKBitmap bitmap)
    {
        InitializeComponent();
        _bitmap = bitmap.Copy();
        _wpfSource = ToBitmapSource(_bitmap);
        ThumbnailImage.Source = _wpfSource;

        // Position at bottom-right corner of work area
        Left = SystemParameters.WorkArea.Right - Width - 16;
        Top = SystemParameters.WorkArea.Bottom - Height - 16;

        // Auto-close after 6 seconds unless hovered
        _autoCloseTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(6)
        };
        _autoCloseTimer.Tick += (s, e) =>
        {
            _autoCloseTimer.Stop();
            Close();
        };
        _autoCloseTimer.Start();
    }

    private void Window_MouseEnter(object sender, MouseEventArgs e)
    {
        _autoCloseTimer.Stop(); // Pause timer while user is interacting
    }

    private void Window_MouseLeave(object sender, MouseEventArgs e)
    {
        if (!_isDragging)
        {
            _autoCloseTimer.Interval = TimeSpan.FromSeconds(3);
            _autoCloseTimer.Start();
        }
    }

    private void Thumbnail_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            _dragStartPoint = e.GetPosition(this);
        }
    }

    private void Thumbnail_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && !_isDragging)
        {
            Point current = e.GetPosition(this);
            var diff = _dragStartPoint - current;

            if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
            {
                _isDragging = true;
                _autoCloseTimer.Stop();

                try
                {
                    // Create temporary PNG file for system Drag & Drop (Discord, Slack, Explorer, Browser)
                    if (string.IsNullOrEmpty(_tempFilePath) || !File.Exists(_tempFilePath))
                    {
                        string tempDir = Path.Combine(Path.GetTempPath(), "WhoShot");
                        Directory.CreateDirectory(tempDir);
                        _tempFilePath = Path.Combine(tempDir, $"WhoShot_Quick_{DateTime.Now:yyyyMMdd_HHmmss}.png");

                        using var img = SKImage.FromBitmap(_bitmap);
                        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
                        File.WriteAllBytes(_tempFilePath, data.ToArray());
                    }

                    var dataObj = new DataObject();
                    dataObj.SetData(System.Windows.DataFormats.FileDrop, new string[] { _tempFilePath });
                    dataObj.SetData(System.Windows.DataFormats.Bitmap, _wpfSource);

                    DragDrop.DoDragDrop(this, dataObj, DragDropEffects.Copy);
                }
                catch { }
                finally
                {
                    _isDragging = false;
                    Close(); // Close thumbnail after dropping
                }
            }
        }
    }

    private void BtnEdit_Click(object sender, RoutedEventArgs e)
    {
        _autoCloseTimer.Stop();
        var studio = new ImageEditorWindow(_bitmap);
        studio.Show();
        Close();
    }

    private void BtnCopy_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetImage(_wpfSource);
        MessageBox.Show("Görsel panoya kopyalandı!", "WhoShot", MessageBoxButton.OK, MessageBoxImage.Information);
        Close();
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        _autoCloseTimer.Stop();
        var dlg = new SaveFileDialog
        {
            Filter = "PNG Image (*.png)|*.png|JPEG Image (*.jpg)|*.jpg",
            FileName = $"WhoShot_{DateTime.Now:yyyyMMdd_HHmmss}.png"
        };
        if (dlg.ShowDialog() == true)
        {
            using var img = SKImage.FromBitmap(_bitmap);
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(dlg.FileName, data.ToArray());
            Close();
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    private static BitmapSource ToBitmapSource(SKBitmap bitmap) => WpfImageExtensions.ToBitmapSource(bitmap);
}
