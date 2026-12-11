using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WhoShot.Core.Native;
using Clipboard = System.Windows.Clipboard;
using MessageBox = System.Windows.MessageBox;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Color = System.Windows.Media.Color;

namespace WhoShot.UI.Overlays;

public partial class PinnedWindow : Window
{
    private readonly BitmapSource _imageSource;
    private bool _isGhostMode = false;
    private bool _isFlippedH = false;
    private bool _isFlippedV = false;

    public PinnedWindow(BitmapSource image)
    {
        InitializeComponent();
        _imageSource = image;
        ImgContent.Source = _imageSource;
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isGhostMode)
        {
            DragMove();
        }
    }

    private void Window_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        // Scroll wheel smoothly adjusts opacity between 15% and 100%
        if (e.Delta > 0)
        {
            Opacity = Math.Min(1.0, Opacity + 0.08);
        }
        else
        {
            Opacity = Math.Max(0.15, Opacity - 0.08);
        }
    }

    private void Window_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        Clipboard.SetImage(_imageSource);
        MessageBox.Show("Görsel panoya kopyalandı!", "WhoShot Pin", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.G:
                ToggleGhostMode();
                break;
            case Key.H:
                ToggleFlipH();
                break;
            case Key.V:
                ToggleFlipV();
                break;
            case Key.Escape:
                Close();
                break;
        }
    }

    private void ToggleGhostMode()
    {
        _isGhostMode = !_isGhostMode;
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        int exStyle = Win32.GetWindowLong(hwnd, Win32.GWL_EXSTYLE);

        if (_isGhostMode)
        {
            // Enable click-through
            Win32.SetWindowLong(hwnd, Win32.GWL_EXSTYLE, exStyle | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_LAYERED);
            MainBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129)); // #10B981 Emerald
            BtnClosePin.Visibility = Visibility.Collapsed;
        }
        else
        {
            // Disable click-through
            Win32.SetWindowLong(hwnd, Win32.GWL_EXSTYLE, exStyle & ~Win32.WS_EX_TRANSPARENT);
            MainBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246)); // #3B82F6 Blue
            BtnClosePin.Visibility = Visibility.Visible;
        }
    }

    private void ToggleFlipH()
    {
        _isFlippedH = !_isFlippedH;
        ImgScale.ScaleX = _isFlippedH ? -1 : 1;
    }

    private void ToggleFlipV()
    {
        _isFlippedV = !_isFlippedV;
        ImgScale.ScaleY = _isFlippedV ? -1 : 1;
    }

    private void MenuGhost_Click(object sender, RoutedEventArgs e) => ToggleGhostMode();
    private void MenuFlipH_Click(object sender, RoutedEventArgs e) => ToggleFlipH();
    private void MenuFlipV_Click(object sender, RoutedEventArgs e) => ToggleFlipV();

    private void MenuCopy_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetImage(_imageSource);
        MessageBox.Show("Görsel panoya kopyalandı!", "WhoShot Pin", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
}
