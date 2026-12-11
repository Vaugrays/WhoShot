using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Forms;
using Point = System.Windows.Point;
using Clipboard = System.Windows.Clipboard;
using MessageBox = System.Windows.MessageBox;

namespace WhoShot.UI.Overlays;

public partial class PixelRulerWindow : Window
{
    private bool _isDragging = false;
    private Point _dragStart;
    private Rect _currentRect = Rect.Empty;

    public PixelRulerWindow()
    {
        InitializeComponent();

        // Encompass all monitors
        double minX = double.MaxValue, minY = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue;

        foreach (var screen in Screen.AllScreens)
        {
            minX = Math.Min(minX, screen.Bounds.Left);
            minY = Math.Min(minY, screen.Bounds.Top);
            maxX = Math.Max(maxX, screen.Bounds.Right);
            maxY = Math.Max(maxY, screen.Bounds.Bottom);
        }

        Left = minX;
        Top = minY;
        Width = maxX - minX;
        Height = maxY - minY;

        GuidelineV.Y1 = 0;
        GuidelineV.Y2 = Height;
        GuidelineH.X1 = 0;
        GuidelineH.X2 = Width;
    }

    private void Window_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        Point p = e.GetPosition(this);

        // Update crosshair guidelines
        GuidelineV.X1 = p.X;
        GuidelineV.X2 = p.X;
        GuidelineH.Y1 = p.Y;
        GuidelineH.Y2 = p.Y;

        TxtHudCoords.Text = $"X: {(int)p.X} px  •  Y: {(int)p.Y} px";

        if (_isDragging)
        {
            double x = Math.Min(_dragStart.X, p.X);
            double y = Math.Min(_dragStart.Y, p.Y);
            double w = Math.Abs(_dragStart.X - p.X);
            double h = Math.Abs(_dragStart.Y - p.Y);

            _currentRect = new Rect(x, y, w, h);

            Canvas.SetLeft(MeasureRect, x);
            Canvas.SetTop(MeasureRect, y);
            MeasureRect.Width = w;
            MeasureRect.Height = h;
            MeasureRect.Visibility = Visibility.Visible;

            double ratio = (h > 0) ? (w / h) : 0;
            TxtHudDim.Text = $"G: {(int)w} px  •  Y: {(int)h} px (Oran: {ratio:F2})";
        }

        // Position HUD near cursor without clipping screen edges
        double hudX = p.X + 20;
        double hudY = p.Y + 20;

        if (hudX + 200 > Width) hudX = p.X - 210;
        if (hudY + 90 > Height) hudY = p.Y - 100;

        Canvas.SetLeft(HudBadge, Math.Max(10, hudX));
        Canvas.SetTop(HudBadge, Math.Max(10, hudY));
    }

    private void Window_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            _isDragging = true;
            _dragStart = e.GetPosition(this);
            _currentRect = new Rect(_dragStart.X, _dragStart.Y, 0, 0);
            MeasureRect.Visibility = Visibility.Visible;
        }
        else if (e.RightButton == MouseButtonState.Pressed)
        {
            Close();
        }
    }

    private void Window_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDragging)
        {
            _isDragging = false;
        }
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
        else if (e.Key == Key.C)
        {
            string copyText;
            if (_currentRect.Width > 0 && _currentRect.Height > 0)
            {
                copyText = $"Genişlik: {(int)_currentRect.Width}px, Yükseklik: {(int)_currentRect.Height}px";
            }
            else
            {
                copyText = TxtHudCoords.Text;
            }
            Clipboard.SetText(copyText);
            TxtHudTitle.Text = "✅ Kopyalandı!";
        }
    }
}

