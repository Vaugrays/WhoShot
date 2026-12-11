using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using SkiaSharp;
using WhoShot.Core.Config;
using Clipboard = System.Windows.Clipboard;

namespace WhoShot.UI.Views;

public partial class AiResultWindow : Window
{
    private readonly AppSettings _settings;
    private string _currentResult = "";

    public AiResultWindow()
    {
        InitializeComponent();
        _settings = AppSettings.Load();

        KeyDown += (s, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
    }

    public void StartAnalysis(SKBitmap bitmap, Func<SKBitmap, Task<string>> analyzeFunc, string windowTitle)
    {
        TxtTitle.Text = windowTitle;
        LoadingPanel.Visibility = Visibility.Visible;
        ResultPanel.Visibility = Visibility.Collapsed;
        TxtFooterStatus.Visibility = Visibility.Collapsed;

        Task.Run(async () =>
        {
            string result = "";
            try
            {
                result = await analyzeFunc(bitmap);
            }
            catch (Exception ex)
            {
                result = $"AI Analiz Hatası: {ex.Message}";
            }
            finally
            {
                bitmap.Dispose();
            }

            Dispatcher.Invoke(() =>
            {
                string cleanText = WhoShot.Core.Intelligence.GroqVisionService.CleanMarkdown(result);
                _currentResult = cleanText;
                LoadingPanel.Visibility = Visibility.Collapsed;
                ResultPanel.Visibility = Visibility.Visible;
                TxtResult.Text = string.IsNullOrWhiteSpace(cleanText) ? "(AI yanıtı alınamadı veya boş döndü)" : cleanText;

                if (!string.IsNullOrWhiteSpace(cleanText) && _settings.AiAutoCopyToClipboard)
                {
                    try
                    {
                        Clipboard.SetText(cleanText);
                        TxtFooterStatus.Text = "✅ Sonuç panoya kopyalandı";
                        TxtFooterStatus.Visibility = Visibility.Visible;
                    }
                    catch { }
                }
            });
        });
    }

    private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void BtnCopy_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_currentResult))
        {
            Clipboard.SetText(_currentResult);
            TxtFooterStatus.Text = "✅ Panoya kopyalandı!";
            TxtFooterStatus.Visibility = Visibility.Visible;
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
}

