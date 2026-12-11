using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using SkiaSharp;
using WhoShot.Core.Intelligence;
using WhoShot.Core.Pipelines;
using WhoShot.Core.Storage;
using WhoShot.Core.Converters;
using WhoShot.UI.Helpers;
using Rectangle = System.Windows.Shapes.Rectangle;
using Color = System.Windows.Media.Color;
using TextBox = System.Windows.Controls.TextBox;
using Button = System.Windows.Controls.Button;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using FontFamily = System.Windows.Media.FontFamily;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using PrintDialog = System.Windows.Controls.PrintDialog;
using Brushes = System.Windows.Media.Brushes;
using MessageBox = System.Windows.MessageBox;
using Clipboard = System.Windows.Clipboard;
using Cursors = System.Windows.Input.Cursors;
using ColorConverter = System.Windows.Media.ColorConverter;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace WhoShot.UI.Views;

public partial class ImageEditorWindow : Window
{
    private SKBitmap _currentBitmap;
    private double _zoomFactor = 1.0;
    private string _activeTool = "Select";
    private SolidColorBrush _activeBrush = new(Color.FromRgb(239, 68, 68)); // Red default
    private double _strokeThickness = 3.0;
    private double _opacity = 1.0;
    private int _stepPinIndex = 1;

    private bool _isDrawing = false;
    private Point _drawStart;
    private UIElement? _currentElement = null;
    private readonly Stack<UIElement> _undoStack = new();
    private readonly Stack<UIElement> _redoStack = new();
    private readonly Stack<SKBitmap> _undoBitmapStack = new();
    private readonly Stack<SKBitmap> _redoBitmapStack = new();

    // Interactive cropping state
    private bool _isCropping = false;
    private Point _cropStart;
    private Rect _cropRect = Rect.Empty;
    private Rectangle? _cropOverlay = null;
    private Border? _cropControlPill = null;

    public ImageEditorWindow(SKBitmap initialBitmap)
    {
        App.FixMenuDropAlignment();
        InitializeComponent();
        _currentBitmap = initialBitmap.Copy();
        LoadBitmapIntoStage();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        while (_undoBitmapStack.Count > 0) _undoBitmapStack.Pop().Dispose();
        while (_redoBitmapStack.Count > 0) _redoBitmapStack.Pop().Dispose();
        _currentBitmap?.Dispose();
    }

    private void LoadBitmapIntoStage()
    {
        var src = ToBitmapSource(_currentBitmap);
        StageImage.Source = src;
        StageImage.Width = _currentBitmap.Width;
        StageImage.Height = _currentBitmap.Height;

        StudioCanvas.Width = _currentBitmap.Width;
        StudioCanvas.Height = _currentBitmap.Height;

        StatusResolution.Text = $"Boyut: {_currentBitmap.Width} x {_currentBitmap.Height} px";
        ApplyZoom();
    }

    private void ApplyZoom()
    {
        var transform = new ScaleTransform(_zoomFactor, _zoomFactor);
        ImageWrapper.LayoutTransform = transform;
        TxtZoomLevel.Text = $"{(int)(_zoomFactor * 100)}%";
    }

    private void ToolButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tool)
        {
            if (_activeTool == "Crop" && tool != "Crop")
            {
                CancelCrop();
            }
            _activeTool = tool;
            StatusActiveTool.Text = $"Aktif Araç: {_activeTool}";
            ResetToolHighlights(btn);
        }
    }

    private void ResetToolHighlights(Button activeBtn)
    {
        var buttons = new[] { ToolSelect, ToolRect, ToolEllipse, ToolLine, ToolArrow, ToolPen, ToolText, ToolCallout, ToolStepPin, ToolHighlight, ToolBlur };
        foreach (var b in buttons)
        {
            if (b != null)
            {
                b.Background = (b == activeBtn) ? new SolidColorBrush(Color.FromRgb(30, 41, 59)) : Brushes.Transparent;
            }
        }
    }

    private void ColorButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string hex)
        {
            try
            {
                var c = (Color)ColorConverter.ConvertFromString(hex);
                _activeBrush = new SolidColorBrush(c);
            }
            catch { }
        }
    }

    private void SliderThickness_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _strokeThickness = e.NewValue;
        if (TxtStrokeVal != null) TxtStrokeVal.Text = $"{(int)_strokeThickness} px";
    }

    private void SliderOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _opacity = e.NewValue / 100.0;
        if (TxtOpacityVal != null) TxtOpacityVal.Text = $"{(int)(_opacity * 100)}%";
    }

    private void DrawingStage_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        Point pos = e.GetPosition(StudioCanvas);

        if (_activeTool == "Crop")
        {
            if (_cropOverlay != null)
            {
                StudioCanvas.Children.Remove(_cropOverlay);
                _cropOverlay = null;
            }
            if (_cropControlPill != null)
            {
                StudioCanvas.Children.Remove(_cropControlPill);
                _cropControlPill = null;
            }

            _isCropping = true;
            _cropStart = pos;
            DrawingStage.CaptureMouse();
            _cropOverlay = new Rectangle
            {
                Stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                StrokeThickness = 2,
                StrokeDashArray = new DoubleCollection { 4, 2 },
                Fill = new SolidColorBrush(Color.FromArgb(40, 56, 189, 248)),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(_cropOverlay, pos.X);
            Canvas.SetTop(_cropOverlay, pos.Y);
            StudioCanvas.Children.Add(_cropOverlay);
            return;
        }

        if (_activeTool == "Pin")
        {
            PlaceStepBadge(pos);
            return;
        }

        if (_activeTool == "Text")
        {
            PlaceTextBox(pos);
            return;
        }

        if (_activeTool != "Select")
        {
            if (_currentElement != null)
            {
                StudioCanvas.Children.Remove(_currentElement);
                _currentElement = null;
            }

            _isDrawing = true;
            _drawStart = pos;
            DrawingStage.CaptureMouse();
            StartDrawingShape(pos);
        }
    }

    private void DrawingStage_MouseMove(object sender, MouseEventArgs e)
    {
        Point pos = e.GetPosition(StudioCanvas);
        StatusCoordinates.Text = $"İmleç: ({(int)pos.X}, {(int)pos.Y})";

        if (_isCropping && _cropOverlay != null)
        {
            double x = Math.Min(_cropStart.X, pos.X);
            double y = Math.Min(_cropStart.Y, pos.Y);
            double w = Math.Abs(_cropStart.X - pos.X);
            double h = Math.Abs(_cropStart.Y - pos.Y);

            x = Math.Max(0, Math.Min(x, _currentBitmap.Width - 1));
            y = Math.Max(0, Math.Min(y, _currentBitmap.Height - 1));
            w = Math.Min(w, _currentBitmap.Width - x);
            h = Math.Min(h, _currentBitmap.Height - y);

            _cropRect = new Rect(x, y, w, h);
            Canvas.SetLeft(_cropOverlay, x);
            Canvas.SetTop(_cropOverlay, y);
            _cropOverlay.Width = Math.Max(1, w);
            _cropOverlay.Height = Math.Max(1, h);
            return;
        }

        if (_isDrawing && _currentElement != null)
        {
            UpdateDrawingShape(pos);
        }
    }

    private void DrawingStage_MouseUp(object sender, MouseButtonEventArgs? e)
    {
        if (DrawingStage.IsMouseCaptured)
        {
            DrawingStage.ReleaseMouseCapture();
        }

        if (_isCropping)
        {
            _isCropping = false;
            if (_cropRect.Width > 10 && _cropRect.Height > 10)
            {
                ShowCropControls();
            }
            return;
        }

        if (_isDrawing)
        {
            _isDrawing = false;
            if (_currentElement != null)
            {
                _redoStack.Clear();
                if (_activeTool == "Blur" && _currentElement is Rectangle r)
                {
                    double l = Canvas.GetLeft(r);
                    double t = Canvas.GetTop(r);
                    double w = double.IsNaN(r.Width) ? 0 : r.Width;
                    double h = double.IsNaN(r.Height) ? 0 : r.Height;
                    StudioCanvas.Children.Remove(r);

                    if (w > 4 && h > 4)
                    {
                        var patch = CreateMosaicPatch(new Rect(l, t, w, h));
                        if (patch != null)
                        {
                            StudioCanvas.Children.Add(patch);
                            _undoStack.Push(patch);
                        }
                    }
                }
                else
                {
                    _currentElement.IsHitTestVisible = true;
                    _undoStack.Push(_currentElement);
                }
                _currentElement = null;
            }
        }
    }

    private void Window_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDrawing || _isCropping)
        {
            DrawingStage_MouseUp(DrawingStage, e);
        }
    }

    private void DrawingStage_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_isDrawing || _isCropping)
        {
            DrawingStage_MouseUp(DrawingStage, null);
        }
    }

    private void StartDrawingShape(Point p)
    {
        switch (_activeTool)
        {
            case "Pen":
                var poly = new Polyline
                {
                    Stroke = _activeBrush,
                    StrokeThickness = _strokeThickness,
                    Opacity = _opacity,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round
                };
                poly.Points.Add(p);
                _currentElement = poly;
                StudioCanvas.Children.Add(poly);
                break;

            case "Line":
                var line = new Line
                {
                    X1 = p.X, Y1 = p.Y, X2 = p.X, Y2 = p.Y,
                    Stroke = _activeBrush,
                    StrokeThickness = _strokeThickness,
                    Opacity = _opacity,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                _currentElement = line;
                StudioCanvas.Children.Add(line);
                break;

            case "Arrow":
                var arrow = new System.Windows.Shapes.Path
                {
                    Stroke = _activeBrush,
                    Fill = _activeBrush,
                    StrokeThickness = _strokeThickness,
                    Opacity = _opacity,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                _currentElement = arrow;
                StudioCanvas.Children.Add(arrow);
                break;

            case "Rect":
                var rect = new Rectangle
                {
                    Stroke = _activeBrush,
                    StrokeThickness = _strokeThickness,
                    Opacity = _opacity,
                    RadiusX = 4, RadiusY = 4,
                    Fill = Brushes.Transparent
                };
                Canvas.SetLeft(rect, p.X);
                Canvas.SetTop(rect, p.Y);
                _currentElement = rect;
                StudioCanvas.Children.Add(rect);
                break;

            case "Ellipse":
                var ellipse = new Ellipse
                {
                    Stroke = _activeBrush,
                    StrokeThickness = _strokeThickness,
                    Opacity = _opacity,
                    Fill = Brushes.Transparent
                };
                Canvas.SetLeft(ellipse, p.X);
                Canvas.SetTop(ellipse, p.Y);
                _currentElement = ellipse;
                StudioCanvas.Children.Add(ellipse);
                break;

            case "Highlight":
                var hl = new Rectangle
                {
                    Fill = new SolidColorBrush(Color.FromArgb(110, _activeBrush.Color.R, _activeBrush.Color.G, _activeBrush.Color.B)),
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(hl, p.X);
                Canvas.SetTop(hl, p.Y);
                _currentElement = hl;
                StudioCanvas.Children.Add(hl);
                break;

            case "Blur":
                var blurPreview = new Rectangle
                {
                    Stroke = Brushes.DeepPink,
                    StrokeThickness = 1.5,
                    StrokeDashArray = new DoubleCollection { 3, 2 },
                    Fill = new SolidColorBrush(Color.FromArgb(60, 244, 114, 182)),
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(blurPreview, p.X);
                Canvas.SetTop(blurPreview, p.Y);
                _currentElement = blurPreview;
                StudioCanvas.Children.Add(blurPreview);
                break;
        }
    }

    private void UpdateDrawingShape(Point p)
    {
        switch (_activeTool)
        {
            case "Pen":
                if (_currentElement is Polyline poly) poly.Points.Add(p);
                break;

            case "Line":
                if (_currentElement is Line line)
                {
                    line.X2 = p.X;
                    line.Y2 = p.Y;
                }
                break;

            case "Arrow":
                if (_currentElement is System.Windows.Shapes.Path arrow)
                {
                    UpdateArrowGeometry(arrow, _drawStart, p);
                }
                break;

            case "Rect":
            case "Ellipse":
            case "Highlight":
            case "Blur":
                if (_currentElement is FrameworkElement elem)
                {
                    double x = Math.Min(_drawStart.X, p.X);
                    double y = Math.Min(_drawStart.Y, p.Y);
                    double w = Math.Abs(_drawStart.X - p.X);
                    double h = Math.Abs(_drawStart.Y - p.Y);
                    elem.Width = Math.Max(1, w);
                    elem.Height = Math.Max(1, h);
                    Canvas.SetLeft(elem, x);
                    Canvas.SetTop(elem, y);
                }
                break;
        }
    }

    private static void UpdateArrowGeometry(System.Windows.Shapes.Path path, Point p1, Point p2)
    {
        var geom = new PathGeometry();
        var lineFig = new PathFigure { StartPoint = p1, IsClosed = false };
        lineFig.Segments.Add(new LineSegment(p2, true));

        double theta = Math.Atan2(p1.Y - p2.Y, p1.X - p2.X);
        double headLen = 14;
        double headAngle = Math.PI / 6;

        var headP1 = new Point(p2.X + headLen * Math.Cos(theta - headAngle), p2.Y + headLen * Math.Sin(theta - headAngle));
        var headP2 = new Point(p2.X + headLen * Math.Cos(theta + headAngle), p2.Y + headLen * Math.Sin(theta + headAngle));

        var headFig = new PathFigure { StartPoint = headP1, IsClosed = true, IsFilled = true };
        headFig.Segments.Add(new LineSegment(p2, true));
        headFig.Segments.Add(new LineSegment(headP2, true));

        geom.Figures.Add(lineFig);
        geom.Figures.Add(headFig);
        path.Data = geom;
    }

    private void PlaceStepBadge(Point p)
    {
        var badge = new Border
        {
            Width = 26, Height = 26,
            CornerRadius = new CornerRadius(13),
            Background = _activeBrush,
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(1.5),
            Child = new TextBlock
            {
                Text = _stepPinIndex.ToString(),
                Foreground = Brushes.White,
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            }
        };
        Canvas.SetLeft(badge, p.X - 13);
        Canvas.SetTop(badge, p.Y - 13);
        StudioCanvas.Children.Add(badge);
        _undoStack.Push(badge);
        _redoStack.Clear();
        _stepPinIndex++;
    }

    private void PlaceTextBox(Point p)
    {
        var tb = new TextBox
        {
            Text = "Metin",
            Foreground = _activeBrush,
            Background = new SolidColorBrush(Color.FromArgb(140, 15, 23, 42)),
            BorderBrush = _activeBrush,
            BorderThickness = new Thickness(1),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            FontFamily = new FontFamily("Segoe UI"),
            Padding = new Thickness(4)
        };
        Canvas.SetLeft(tb, p.X);
        Canvas.SetTop(tb, p.Y);
        StudioCanvas.Children.Add(tb);
        _undoStack.Push(tb);
        _redoStack.Clear();
        tb.Focus();
        tb.SelectAll();
    }

    private System.Windows.Controls.Image? CreateMosaicPatch(Rect r)
    {
        try
        {
            int rx = Math.Max(0, (int)r.Left);
            int ry = Math.Max(0, (int)r.Top);
            int rw = Math.Min((int)r.Width, _currentBitmap.Width - rx);
            int rh = Math.Min((int)r.Height, _currentBitmap.Height - ry);

            if (rw <= 4 || rh <= 4) return null;

            using var sub = new SKBitmap(rw, rh, _currentBitmap.ColorType, _currentBitmap.AlphaType);
            using (var canvas = new SKCanvas(sub))
            {
                var srcRect = new SKRect(rx, ry, rx + rw, ry + rh);
                var destRect = new SKRect(0, 0, rw, rh);
                canvas.DrawBitmap(_currentBitmap, srcRect, destRect);
            }

            using var mosaic = ImagePipeline.ApplyMosaic(sub, new SKRect(0, 0, rw, rh), blockSize: 12);
            var src = ToBitmapSource(mosaic);

            var img = new System.Windows.Controls.Image
            {
                Source = src,
                Width = rw, Height = rh,
                Stretch = Stretch.Fill
            };
            Canvas.SetLeft(img, rx);
            Canvas.SetTop(img, ry);
            return img;
        }
        catch { return null; }
    }

    private SKBitmap RenderCompositedBitmap()
    {
        int w = _currentBitmap.Width;
        int h = _currentBitmap.Height;

        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var brush = new VisualBrush(DrawingStage)
            {
                Viewbox = new Rect(0, 0, w, h),
                ViewboxUnits = BrushMappingMode.Absolute
            };
            dc.DrawRectangle(brush, null, new Rect(0, 0, w, h));
        }
        rtb.Render(dv);

        var skBmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        rtb.CopyPixels(new Int32Rect(0, 0, w, h), skBmp.GetPixels(), w * h * 4, w * 4);
        return skBmp;
    }

    private void PushBitmapState()
    {
        _undoBitmapStack.Push(_currentBitmap.Copy());
        while (_redoBitmapStack.Count > 0)
        {
            _redoBitmapStack.Pop().Dispose();
        }
        _redoStack.Clear();
    }

    private async void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        using var finalBmp = RenderCompositedBitmap();
        var dlg = new SaveFileDialog
        {
            Filter = "PNG Görseli (*.png)|*.png|JPEG Görseli (*.jpg;*.jpeg)|*.jpg;*.jpeg|WebP Görseli (*.webp)|*.webp",
            FileName = $"WhoShot_Studio_{DateTime.Now:yyyyMMdd_HHmmss}.png"
        };
        if (dlg.ShowDialog() == true)
        {
            string ext = System.IO.Path.GetExtension(dlg.FileName).ToLowerInvariant();
            SKEncodedImageFormat format = SKEncodedImageFormat.Png;
            int quality = 100;
            if (ext == ".jpg" || ext == ".jpeg")
            {
                format = SKEncodedImageFormat.Jpeg;
                quality = 95;
            }
            else if (ext == ".webp")
            {
                format = SKEncodedImageFormat.Webp;
                quality = 95;
            }

            using var img = SKImage.FromBitmap(finalBmp);
            using var data = img.Encode(format, quality);
            await File.WriteAllBytesAsync(dlg.FileName, data.ToArray());

            try
            {
                var vault = new LocalVault();
                vault.AddEntry(dlg.FileName, finalBmp.Width, finalBmp.Height);
            }
            catch { }

            MessageBox.Show("Görsel başarıyla kaydedildi!", "WhoShot Studio", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnSaveAs_Click(object sender, RoutedEventArgs e) => BtnSave_Click(sender, e);

    #region Quick Converter & Actions Engine
    private async void QuickExport(TargetImageFormat format)
    {
        using var finalBmp = RenderCompositedBitmap();
        string ext = QuickFormatConverter.GetExtension(format);
        string filter = format switch
        {
            TargetImageFormat.Png => "PNG Görseli (*.png)|*.png",
            TargetImageFormat.Jpeg => "JPEG Görseli (*.jpg;*.jpeg)|*.jpg;*.jpeg",
            TargetImageFormat.WebP => "WebP Görseli (*.webp)|*.webp",
            TargetImageFormat.Bmp => "BMP Bitmap (*.bmp)|*.bmp",
            TargetImageFormat.Ico => "Windows İkon Dosyası (*.ico)|*.ico",
            TargetImageFormat.Pdf => "PDF Dokümanı (*.pdf)|*.pdf",
            TargetImageFormat.Gif => "GIF Görseli (*.gif)|*.gif",
            TargetImageFormat.GifLowQuality => "GIF (Düşük Boyut) (*.gif)|*.gif",
            _ => "Görsel Dosyası|*" + ext
        };

        var dlg = new SaveFileDialog
        {
            Filter = filter,
            FileName = $"WhoShot_{DateTime.Now:yyyyMMdd_HHmmss}{ext}"
        };

        if (dlg.ShowDialog() == true)
        {
            try
            {
                byte[] bytes = QuickFormatConverter.Convert(finalBmp, format);
                await File.WriteAllBytesAsync(dlg.FileName, bytes);

                try
                {
                    var vault = new LocalVault();
                    vault.AddEntry(dlg.FileName, finalBmp.Width, finalBmp.Height);
                }
                catch { }

                MessageBox.Show($"Görsel başarıyla {ext.ToUpperInvariant().TrimStart('.')} formatında dışa aktarıldı!\n\nKonum: {dlg.FileName}", "WhoShot Hızlı Dönüştürücü", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Dışa aktarma hatası: {ex.Message}", "WhoShot Hata", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void QuickScale(float factor)
    {
        PushBitmapState();
        var scaled = QuickFormatConverter.Scale(_currentBitmap, factor);
        _currentBitmap.Dispose();
        _currentBitmap = scaled;
        StudioCanvas.Children.Clear();
        LoadBitmapIntoStage();
        StatusResolution.Text = $"Boyut: {_currentBitmap.Width} x {_currentBitmap.Height} px";
    }

    private void BtnQuickToGif_Click(object sender, RoutedEventArgs e) => QuickExport(TargetImageFormat.Gif);
    private void BtnQuickToGifLow_Click(object sender, RoutedEventArgs e) => QuickExport(TargetImageFormat.GifLowQuality);
    private void BtnQuickToPng_Click(object sender, RoutedEventArgs e) => QuickExport(TargetImageFormat.Png);
    
    private void BtnQuickToWebp_Click(object sender, RoutedEventArgs e) => QuickExport(TargetImageFormat.WebP);
    private void BtnQuickToJpg_Click(object sender, RoutedEventArgs e) => QuickExport(TargetImageFormat.Jpeg);
    private void BtnQuickToIco_Click(object sender, RoutedEventArgs e) => QuickExport(TargetImageFormat.Ico);
    private void BtnQuickToPdf_Click(object sender, RoutedEventArgs e) => QuickExport(TargetImageFormat.Pdf);

    private void BtnScale_MenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement elem && elem.Tag is string tagStr && float.TryParse(tagStr, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float factor))
        {
            QuickScale(factor);
        }
    }

    private void BtnRotate180_Click(object sender, RoutedEventArgs e) => RotateBitmap(180);
    #endregion

    private void BtnResize_Click(object sender, RoutedEventArgs e)
    {
        using var currentComposited = RenderCompositedBitmap();
        var dlg = new ImageResizeWindow(currentComposited)
        {
            Owner = this
        };

        if (dlg.ShowDialog() == true && dlg.ResultBitmap != null)
        {
            PushBitmapState();
            _currentBitmap.Dispose();
            _currentBitmap = dlg.ResultBitmap;

            StudioCanvas.Children.Clear();
            _undoStack.Clear();
            LoadBitmapIntoStage();
        }
    }

    private void BtnCopy_Click(object sender, RoutedEventArgs e)
    {
        using var finalBmp = RenderCompositedBitmap();
        Clipboard.SetImage(ToBitmapSource(finalBmp));
        MessageBox.Show("Görsel panoya kopyalandı!", "WhoShot Studio", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnPrint_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new PrintDialog();
        if (dlg.ShowDialog() == true)
        {
            using var finalBmp = RenderCompositedBitmap();
            var img = new System.Windows.Controls.Image { Source = ToBitmapSource(finalBmp) };
            dlg.PrintVisual(img, "WhoShot Studio Yazdır");
        }
    }

    private void BtnUndo_Click(object sender, RoutedEventArgs e)
    {
        if (_undoStack.Count > 0)
        {
            var elem = _undoStack.Pop();
            StudioCanvas.Children.Remove(elem);
            _redoStack.Push(elem);
            if (elem is Border && _stepPinIndex > 1) _stepPinIndex--;
        }
        else if (_undoBitmapStack.Count > 0)
        {
            _redoBitmapStack.Push(_currentBitmap);
            _currentBitmap = _undoBitmapStack.Pop();
            StudioCanvas.Children.Clear();
            LoadBitmapIntoStage();
        }
    }

    private void BtnRedo_Click(object sender, RoutedEventArgs e)
    {
        if (_redoStack.Count > 0)
        {
            var elem = _redoStack.Pop();
            if (!StudioCanvas.Children.Contains(elem))
            {
                StudioCanvas.Children.Add(elem);
            }
            _undoStack.Push(elem);
            if (elem is Border) _stepPinIndex++;
        }
        else if (_redoBitmapStack.Count > 0)
        {
            _undoBitmapStack.Push(_currentBitmap);
            _currentBitmap = _redoBitmapStack.Pop();
            StudioCanvas.Children.Clear();
            LoadBitmapIntoStage();
        }
    }

    private void BtnRotate_Click(object sender, RoutedEventArgs e) => RotateBitmap(90);

    private void BtnRotateLeft_Click(object sender, RoutedEventArgs e) => RotateBitmap(270);

    private void BtnFlipH_Click(object sender, RoutedEventArgs e)
    {
        PushBitmapState();
        var flipped = new SKBitmap(_currentBitmap.Width, _currentBitmap.Height);
        using (var canvas = new SKCanvas(flipped))
        {
            canvas.Scale(-1, 1, _currentBitmap.Width / 2f, _currentBitmap.Height / 2f);
            canvas.DrawBitmap(_currentBitmap, 0, 0);
        }
        _currentBitmap.Dispose();
        _currentBitmap = flipped;
        StudioCanvas.Children.Clear();
        LoadBitmapIntoStage();
    }

    private void BtnFlipV_Click(object sender, RoutedEventArgs e)
    {
        PushBitmapState();
        var flipped = new SKBitmap(_currentBitmap.Width, _currentBitmap.Height);
        using (var canvas = new SKCanvas(flipped))
        {
            canvas.Scale(1, -1, _currentBitmap.Width / 2f, _currentBitmap.Height / 2f);
            canvas.DrawBitmap(_currentBitmap, 0, 0);
        }
        _currentBitmap.Dispose();
        _currentBitmap = flipped;
        StudioCanvas.Children.Clear();
        LoadBitmapIntoStage();
    }

    private void RotateBitmap(float degrees)
    {
        PushBitmapState();
        bool is90or270 = ((int)degrees % 180) != 0;
        int newW = is90or270 ? _currentBitmap.Height : _currentBitmap.Width;
        int newH = is90or270 ? _currentBitmap.Width : _currentBitmap.Height;

        var rotated = new SKBitmap(newW, newH);
        using (var canvas = new SKCanvas(rotated))
        {
            if (degrees == 90)
            {
                canvas.Translate(newW, 0);
                canvas.RotateDegrees(90);
            }
            else if (degrees == 270)
            {
                canvas.Translate(0, newH);
                canvas.RotateDegrees(270);
            }
            else if (degrees == 180)
            {
                canvas.Translate(newW, newH);
                canvas.RotateDegrees(180);
            }
            canvas.DrawBitmap(_currentBitmap, 0, 0);
        }
        _currentBitmap.Dispose();
        _currentBitmap = rotated;
        StudioCanvas.Children.Clear();
        LoadBitmapIntoStage();
    }

    private void BtnEffectShadow_Click(object sender, RoutedEventArgs e)
    {
        PushBitmapState();
        var shadowed = ImagePipeline.AddDropShadow(_currentBitmap, blurRadius: 28f, cornerRadius: 16f);
        _currentBitmap.Dispose();
        _currentBitmap = shadowed;
        StudioCanvas.Children.Clear();
        LoadBitmapIntoStage();
    }

    private void BtnEffectTorn_Click(object sender, RoutedEventArgs e)
    {
        PushBitmapState();
        var torn = ImagePipeline.AddTornPaperEdge(_currentBitmap, toothSize: 14);
        _currentBitmap.Dispose();
        _currentBitmap = torn;
        StudioCanvas.Children.Clear();
        LoadBitmapIntoStage();
    }

    private void BtnEffectMesh_Click(object sender, RoutedEventArgs e)
    {
        PushBitmapState();
        var mesh = ImagePipeline.AddGradientCanvas(_currentBitmap, padding: 60);
        _currentBitmap.Dispose();
        _currentBitmap = mesh;
        StudioCanvas.Children.Clear();
        LoadBitmapIntoStage();
    }

    private void BtnEffectGrayscale_Click(object sender, RoutedEventArgs e)
    {
        PushBitmapState();
        var copy = new SKBitmap(_currentBitmap.Width, _currentBitmap.Height);
        using (var canvas = new SKCanvas(copy))
        {
            var paint = new SKPaint
            {
                ColorFilter = SKColorFilter.CreateColorMatrix(new float[]
                {
                    0.21f, 0.72f, 0.07f, 0, 0,
                    0.21f, 0.72f, 0.07f, 0, 0,
                    0.21f, 0.72f, 0.07f, 0, 0,
                    0,     0,     0,     1, 0
                })
            };
            canvas.DrawBitmap(_currentBitmap, 0, 0, paint);
        }
        _currentBitmap.Dispose();
        _currentBitmap = copy;
        StudioCanvas.Children.Clear();
        LoadBitmapIntoStage();
    }

    private void BtnEffectInvert_Click(object sender, RoutedEventArgs e)
    {
        PushBitmapState();
        var copy = new SKBitmap(_currentBitmap.Width, _currentBitmap.Height);
        using (var canvas = new SKCanvas(copy))
        {
            var paint = new SKPaint
            {
                ColorFilter = SKColorFilter.CreateColorMatrix(new float[]
                {
                    -1,  0,  0, 0, 255,
                     0, -1,  0, 0, 255,
                     0,  0, -1, 0, 255,
                     0,  0,  0, 1,   0
                })
            };
            canvas.DrawBitmap(_currentBitmap, 0, 0, paint);
        }
        _currentBitmap.Dispose();
        _currentBitmap = copy;
        StudioCanvas.Children.Clear();
        LoadBitmapIntoStage();
    }

    private void BtnCrop_Click(object sender, RoutedEventArgs e)
    {
        CancelCrop();
        _activeTool = "Crop";
        StatusActiveTool.Text = "Aktif Araç: ✂️ Kırpma (Alanı seçin, Enter: Kırp, Esc: İptal)";
        StudioCanvas.Cursor = Cursors.Cross;
    }

    private void ShowCropControls()
    {
        if (_cropControlPill != null)
        {
            StudioCanvas.Children.Remove(_cropControlPill);
        }

        var pill = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(8, 4, 8, 4),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 10,
                ShadowDepth = 2,
                Opacity = 0.5,
                Color = Colors.Black
            }
        };

        var sp = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };

        var txtDim = new TextBlock
        {
            Text = $"{(int)_cropRect.Width} x {(int)_cropRect.Height} px",
            Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0)
        };
        sp.Children.Add(txtDim);

        var btnConfirm = new Button
        {
            Content = "✂️ Kırp (Enter)",
            Background = new SolidColorBrush(Color.FromRgb(2, 132, 199)),
            Foreground = Brushes.White,
            FontWeight = FontWeights.SemiBold,
            FontSize = 11,
            Padding = new Thickness(8, 2, 8, 2),
            Cursor = Cursors.Hand,
            Margin = new Thickness(2, 0, 4, 0)
        };
        btnConfirm.Click += (s, e) => ApplyCrop();
        sp.Children.Add(btnConfirm);

        var btnCancel = new Button
        {
            Content = "✕ İptal (Esc)",
            Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
            Foreground = Brushes.White,
            FontSize = 11,
            Padding = new Thickness(8, 2, 8, 2),
            Cursor = Cursors.Hand,
            Margin = new Thickness(2, 0, 2, 0)
        };
        btnCancel.Click += (s, e) => CancelCrop();
        sp.Children.Add(btnCancel);

        pill.Child = sp;

        double pillLeft = Math.Max(10, Math.Min(_cropRect.Left + (_cropRect.Width - 220) / 2, _currentBitmap.Width - 230));
        double pillTop = _cropRect.Bottom + 10;
        if (pillTop + 40 > _currentBitmap.Height)
        {
            pillTop = Math.Max(10, _cropRect.Top - 40);
        }

        Canvas.SetLeft(pill, pillLeft);
        Canvas.SetTop(pill, pillTop);

        _cropControlPill = pill;
        StudioCanvas.Children.Add(pill);
    }

    private void ApplyCrop()
    {
        if (_cropRect.Width <= 4 || _cropRect.Height <= 4)
        {
            CancelCrop();
            return;
        }

        PushBitmapState();

        int rx = (int)Math.Max(0, _cropRect.Left);
        int ry = (int)Math.Max(0, _cropRect.Top);
        int rw = (int)Math.Min(_cropRect.Width, _currentBitmap.Width - rx);
        int rh = (int)Math.Min(_cropRect.Height, _currentBitmap.Height - ry);

        if (rw > 4 && rh > 4)
        {
            var cropped = new SKBitmap(rw, rh, _currentBitmap.ColorType, _currentBitmap.AlphaType);
            using (var canvas = new SKCanvas(cropped))
            {
                var srcRect = new SKRect(rx, ry, rx + rw, ry + rh);
                var destRect = new SKRect(0, 0, rw, rh);
                canvas.DrawBitmap(_currentBitmap, srcRect, destRect);
            }
            _currentBitmap.Dispose();
            _currentBitmap = cropped;
        }

        CancelCrop();
        StudioCanvas.Children.Clear();
        _undoStack.Clear();
        LoadBitmapIntoStage();
    }

    private void CancelCrop()
    {
        if (_cropOverlay != null)
        {
            StudioCanvas.Children.Remove(_cropOverlay);
            _cropOverlay = null;
        }
        if (_cropControlPill != null)
        {
            StudioCanvas.Children.Remove(_cropControlPill);
            _cropControlPill = null;
        }
        _isCropping = false;
        _cropRect = Rect.Empty;
        _activeTool = "Select";
        StudioCanvas.Cursor = Cursors.Arrow;
        StatusActiveTool.Text = "Aktif Araç: Seçim";
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return;

        if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
            {
                BtnRedo_Click(this, new RoutedEventArgs());
            }
            else
            {
                BtnUndo_Click(this, new RoutedEventArgs());
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Y && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            BtnRedo_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
            {
                BtnSaveAs_Click(this, new RoutedEventArgs());
            }
            else
            {
                BtnSave_Click(this, new RoutedEventArgs());
            }
            e.Handled = true;
        }
        else if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            BtnCopy_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.R && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            BtnResize_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.P && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            BtnPrint_Click(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            if (_activeTool == "Crop" && _cropRect.Width > 5 && _cropRect.Height > 5)
            {
                ApplyCrop();
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Escape)
        {
            if (_activeTool == "Crop")
            {
                CancelCrop();
                e.Handled = true;
            }
            else
            {
                Close();
                e.Handled = true;
            }
        }
    }

    private void BtnZoomIn_Click(object sender, RoutedEventArgs e)
    {
        if (_zoomFactor < 4.0)
        {
            _zoomFactor += 0.25;
            ApplyZoom();
        }
    }

    private void BtnZoomOut_Click(object sender, RoutedEventArgs e)
    {
        if (_zoomFactor > 0.25)
        {
            _zoomFactor -= 0.25;
            ApplyZoom();
        }
    }

    private void BtnZoomReset_Click(object sender, RoutedEventArgs e)
    {
        _zoomFactor = 1.0;
        ApplyZoom();
    }

    private void BtnZoomFit_Click(object sender, RoutedEventArgs e)
    {
        _zoomFactor = 0.75;
        ApplyZoom();
    }

    private async void BtnAiExplain_Click(object sender, RoutedEventArgs e)
    {
        Cursor = Cursors.Wait;
        using var bmp = RenderCompositedBitmap();
        string analysis = await GroqVisionService.ExplainScreenAsync(bmp);
        Cursor = Cursors.Arrow;

        if (!string.IsNullOrWhiteSpace(analysis))
        {
            Clipboard.SetText(analysis);
            MessageBox.Show($"WhoShot AI Görsel Analizi (Panoya Kopyalandı):\n\n{analysis}", "WhoShot Studio AI", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private async void BtnAiTranslate_Click(object sender, RoutedEventArgs e)
    {
        Cursor = Cursors.Wait;
        using var bmp = RenderCompositedBitmap();
        string tr = await GroqVisionService.TranslateScreenTextAsync(bmp, "Türkçe");
        Cursor = Cursors.Arrow;

        if (!string.IsNullOrWhiteSpace(tr))
        {
            Clipboard.SetText(tr);
            MessageBox.Show($"WhoShot AI Türkçe Çeviri (Panoya Kopyalandı):\n\n{tr}", "WhoShot Studio AI Çevirici", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private async void BtnAiTable_Click(object sender, RoutedEventArgs e)
    {
        Cursor = Cursors.Wait;
        using var bmp = RenderCompositedBitmap();
        string table = await GroqVisionService.ExtractTableAsync(bmp);
        Cursor = Cursors.Arrow;

        if (!string.IsNullOrWhiteSpace(table))
        {
            Clipboard.SetText(table);
            MessageBox.Show($"WhoShot AI Tablo Çıktısı (Panoya Kopyalandı):\n\n{table}", "WhoShot Studio AI Tablo", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnMockupMac_Click(object sender, RoutedEventArgs e)
    {
        PushBitmapState();
        StudioCanvas.Children.Clear();
        var mocked = ImagePipeline.AddMacWindowMockup(_currentBitmap, "WhoShot");
        var shadowed = ImagePipeline.AddDropShadow(mocked, blurRadius: 28f, cornerRadius: 14f);
        mocked.Dispose();
        _currentBitmap.Dispose();
        _currentBitmap = shadowed;
        LoadBitmapIntoStage();
    }

    private void BtnMockupWin_Click(object sender, RoutedEventArgs e)
    {
        PushBitmapState();
        StudioCanvas.Children.Clear();
        var mocked = ImagePipeline.AddWindows11Mockup(_currentBitmap, "WhoShot");
        var shadowed = ImagePipeline.AddDropShadow(mocked, blurRadius: 28f, cornerRadius: 14f);
        mocked.Dispose();
        _currentBitmap.Dispose();
        _currentBitmap = shadowed;
        LoadBitmapIntoStage();
    }

    private void BtnSpotlight_Click(object sender, RoutedEventArgs e)
    {
        PushBitmapState();
        StudioCanvas.Children.Clear();
        // Central spotlight rectangle (middle 60% of canvas)
        float left = _currentBitmap.Width * 0.2f;
        float top = _currentBitmap.Height * 0.2f;
        float right = _currentBitmap.Width * 0.8f;
        float bottom = _currentBitmap.Height * 0.8f;

        var spotlight = ImagePipeline.ApplySpotlight(_currentBitmap, new SKRect(left, top, right, bottom), dimAlpha: 180);
        _currentBitmap.Dispose();
        _currentBitmap = spotlight;
        LoadBitmapIntoStage();
    }

    private void BtnColorPalette_Click(object sender, RoutedEventArgs e)
    {
        BtnEffectPalette_Click(sender, e);
    }

    private async void BtnAiCode_Click(object sender, RoutedEventArgs e)
    {
        Cursor = Cursors.Wait;
        using var bmp = RenderCompositedBitmap();
        string code = await GroqVisionService.ExtractCodeFromScreenAsync(bmp);
        Cursor = Cursors.Arrow;

        if (!string.IsNullOrWhiteSpace(code))
        {
            Clipboard.SetText(code);
            MessageBox.Show($"WhoShot AI Çıkarılan Kod (Panoya Kopyalandı):\n\n{code}", "WhoShot Studio AI Kod Çıkarıcı", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private async void BtnAutoPii_Click(object sender, RoutedEventArgs e)
    {
        Cursor = Cursors.Wait;
        using var bmp = RenderCompositedBitmap();
        var (ocrText, wordBoxes, lineBoxes) = await WhoShot.Core.Intelligence.WindowsOcrService.RecognizeDetailedAsync(bmp);

        // 1. Standart Çok Katmanlı Tarama (Kredi Kartı, TC No, Telefon, IBAN, E-posta, Şifre, API Token)
        var (redacted, count) = ImagePipeline.RedactSensitiveData(bmp, wordBoxes, lineBoxes, aggressiveMode: false);
        Cursor = Cursors.Arrow;

        if (count > 0)
        {
            PushBitmapState();
            StudioCanvas.Children.Clear();
            _currentBitmap.Dispose();
            _currentBitmap = redacted;
            LoadBitmapIntoStage();
            MessageBox.Show($"🛡️ Güvenlik Sansürü Başarıyla Uygulandı!\n\nOtomatik tespit edilen ve sansürlenen hassas alan sayısı: {count}\n(İstediğiniz an Ctrl+Z ile geri alabilirsiniz)", "WhoShot PII Sansür", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        redacted.Dispose();

        // 2. Standart kalıp bulunamadığında kullanıcıya tüm rakam/kodları sansürleme veya manuel sansür seçeneği sun
        var choice = MessageBox.Show(
            "Görselde açık bir kimlik/kart kalıbı standart taramada eşleşmedi.\n\n" +
            "Görseldeki TÜM rakamsal değerleri, şifre/kod benzeri alanları ve özel belirteçleri sansürlemek istiyor musunuz?\n\n" +
            "• EVET: Yüksek hassasiyetle tüm rakam ve özel anahtarları sansürler.\n" +
            "• HAYIR: Manuel mozaikleme aracına geçer (elle çizip sansürleyebilirsiniz).",
            "WhoShot Gelişmiş PII Koruması",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question);

        if (choice == MessageBoxResult.Yes)
        {
            Cursor = Cursors.Wait;
            var (aggRedacted, aggCount) = ImagePipeline.RedactSensitiveData(bmp, wordBoxes, lineBoxes, aggressiveMode: true);
            Cursor = Cursors.Arrow;

            if (aggCount > 0)
            {
                PushBitmapState();
                StudioCanvas.Children.Clear();
                _currentBitmap.Dispose();
                _currentBitmap = aggRedacted;
                LoadBitmapIntoStage();
                MessageBox.Show($"🛡️ Yüksek Hassasiyetli Güvenlik Sansürü Uygulandı!\n\nSansürlenen alan sayısı: {aggCount}\n(İstediğiniz an Ctrl+Z ile geri alabilirsiniz)", "WhoShot PII Sansür", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                aggRedacted.Dispose();
                MessageBox.Show("Görsel üzerinde okunabilir metin veya rakamsal veri bulunamadı.\n\nSol araç çubuğundaki 'Mozaik / Sansürleme' aracını seçerek gizlemek istediğiniz bölgeyi fare ile anında sansürleyebilirsiniz.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
                _activeTool = "Blur";
                StatusActiveTool.Text = "Aktif Araç: Bölgesel Mozaik / Sansürleme";
                ResetToolHighlights(ToolBlur);
            }
        }
        else if (choice == MessageBoxResult.No)
        {
            _activeTool = "Blur";
            StatusActiveTool.Text = "Aktif Araç: Bölgesel Mozaik / Sansürleme";
            ResetToolHighlights(ToolBlur);
            MessageBox.Show("Manuel Sansürleme Modu açıldı. Farenizle görselin üzerinde gizlemek istediğiniz alanın üzerini çizerek anında sansürleyebilirsiniz.", "WhoShot", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnOpenDiff_Click(object sender, RoutedEventArgs e)
    {
        using var bmp = RenderCompositedBitmap();
        var diffWin = new ImageDiffWindow(bmp);
        diffWin.Show();
    }

    private void BtnEffectPalette_Click(object sender, RoutedEventArgs e)
    {
        using var bmp = RenderCompositedBitmap();
        var palette = ImagePipeline.ExtractColorPalette(bmp, 6);
        if (palette.Count > 0)
        {
            string hexList = string.Join(", ", palette);
            string cssTokens = string.Join("\n", palette.Select((hex, i) => $"--color-token-{i + 1}: {hex};"));
            Clipboard.SetText(cssTokens);
            MessageBox.Show($"Baskın Renk Paleti Çıkarıldı (CSS Değişkenleri Panoya Kopyalandı):\n\nHEX Renkleri:\n{hexList}\n\nCSS Token Formatı:\n{cssTokens}", "Renk Paleti Çıkarıcı", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show("Renk paleti çıkarılamadı.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnAbout_Click(object sender, RoutedEventArgs e)
    {
        MessageBox.Show("WhoShot Görsel Düzenleyici", "Hakkında", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    private static BitmapSource ToBitmapSource(SKBitmap bitmap) => WpfImageExtensions.ToBitmapSource(bitmap);
}
