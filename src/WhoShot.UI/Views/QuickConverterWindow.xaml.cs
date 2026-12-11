using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using SkiaSharp;
using WhoShot.Core.Converters;
using WhoShot.Core.Storage;

using Button = System.Windows.Controls.Button;
using MessageBox = System.Windows.MessageBox;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using Clipboard = System.Windows.Clipboard;
using DataFormats = System.Windows.DataFormats;
using DragEventArgs = System.Windows.DragEventArgs;
using DragDropEffects = System.Windows.DragDropEffects;
using RadioButton = System.Windows.Controls.RadioButton;

namespace WhoShot.UI.Views;

public class ConversionItem
{
    public string FilePath { get; set; } = string.Empty;
    public string FileName => Path.GetFileName(FilePath);
    public string StatusIcon { get; set; } = "📄";
    public string FileSizeStr { get; set; } = string.Empty;
}

public partial class QuickConverterWindow : Window
{
    private readonly ObservableCollection<ConversionItem> _items = new();
    private string? _lastOutputFilePath;

    public QuickConverterWindow(string? initialFilePath = null)
    {
        InitializeComponent();
        FileList.ItemsSource = _items;

        if (!string.IsNullOrEmpty(initialFilePath) && File.Exists(initialFilePath))
        {
            AddFile(initialFilePath);
        }

        UpdateSummary();

        try
        {
            var settings = WhoShot.Core.Config.AppSettings.Load();
            ChkSaveSameFolder.IsChecked = settings.ConverterSaveInSourceFolder;
            ChkStripMetadata.IsChecked = settings.StripMetadata;
        }
        catch { }

        // Bring immediately to top
        Loaded += (s, e) =>
        {
            Topmost = true;
            Activate();
            Focus();
            Topmost = false;
        };
    }

    private void Window_DragEnter(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
            foreach (string file in files)
            {
                if (File.Exists(file))
                {
                    AddFile(file);
                }
                else if (Directory.Exists(file))
                {
                    string[] extensions = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif", "*.mp4", "*.mkv", "*.webm", "*.avi" };
                    foreach (var ext in extensions)
                    {
                        foreach (var subFile in Directory.GetFiles(file, ext, SearchOption.TopDirectoryOnly))
                        {
                            AddFile(subFile);
                        }
                    }
                }
            }
            UpdateSummary();
        }
    }

    private void AddFile(string path)
    {
        if (_items.Any(i => string.Equals(i.FilePath, path, StringComparison.OrdinalIgnoreCase)))
            return;

        try
        {
            var fi = new FileInfo(path);
            long bytes = fi.Length;
            string sizeStr = bytes < 1024 * 1024
                ? $"{bytes / 1024.0:F1} KB"
                : $"{bytes / (1024.0 * 1024.0):F2} MB";

            bool isVid = VideoFormatConverter.IsVideoFile(path);

            _items.Add(new ConversionItem
            {
                FilePath = path,
                FileSizeStr = sizeStr,
                StatusIcon = isVid ? "🎬" : "🖼️"
            });
        }
        catch { }
    }

    private void BtnAddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Dönüştürülecek Medya Dosyalarını Seçin",
            Filter = "Desteklenen Medya (*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif;*.mp4;*.mkv;*.webm;*.avi)|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif;*.mp4;*.mkv;*.webm;*.avi|Tüm Dosyalar (*.*)|*.*",
            Multiselect = true
        };

        if (dlg.ShowDialog() == true)
        {
            foreach (string path in dlg.FileNames)
            {
                AddFile(path);
            }
            UpdateSummary();
        }
    }

    private void BtnPasteFromClipboard_Click(object sender, RoutedEventArgs e)
    {
        if (Clipboard.ContainsImage())
        {
            try
            {
                var imageSource = Clipboard.GetImage();
                if (imageSource != null)
                {
                    string tempDir = Path.Combine(Path.GetTempPath(), "WhoShot_Clipboard");
                    if (!Directory.Exists(tempDir)) Directory.CreateDirectory(tempDir);

                    string tempPath = Path.Combine(tempDir, $"Pano_{DateTime.Now:yyyyMMdd_HHmmss}.png");
                    using (var fs = new FileStream(tempPath, FileMode.Create))
                    {
                        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(imageSource));
                        encoder.Save(fs);
                    }

                    AddFile(tempPath);
                    UpdateSummary();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Panodan görsel alınamadı: {ex.Message}", "WhoShot", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        else
        {
            MessageBox.Show("Panoda herhangi bir resim bulunamadı.", "WhoShot", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnClearList_Click(object sender, RoutedEventArgs e)
    {
        _items.Clear();
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        PanelEmptyPlaceholder.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        bool hasVideo = _items.Any(i => VideoFormatConverter.IsVideoFile(i.FilePath));
        if (hasVideo)
        {
            PanelVideoFormats.Visibility = Visibility.Visible;
            PanelImageFormats.Visibility = Visibility.Collapsed;
            TxtHeaderSubtitle.Text = "Video dönüştürme modu: MP4, WebM, GIF, MKV veya çözünürlük ölçekleme.";
        }
        else
        {
            PanelVideoFormats.Visibility = Visibility.Collapsed;
            PanelImageFormats.Visibility = Visibility.Visible;
            TxtHeaderSubtitle.Text = "Görsel dönüştürme modu: WebP, PNG, JPG, ICO, PDF veya GIF.";
        }

        TxtQueueTitle.Text = _items.Count switch
        {
            0 => "📄 Dönüştürülecek Dosya Listesi:",
            1 => $"📄 Seçili Dosya: {_items[0].FileName}",
            _ => $"📁 {_items.Count} Adet Dosya Seçildi:"
        };
    }

    private async void BtnConvert_Click(object sender, RoutedEventArgs e)
    {
        if (_lastOutputFilePath != null && BtnConvert.Content?.ToString()?.Contains("Klasörde Göster") == true)
        {
            try
            {
                Process.Start("explorer.exe", $"/select,\"{_lastOutputFilePath}\"");
            }
            catch { }
            return;
        }

        if (_items.Count == 0)
        {
            MessageBox.Show("Lütfen önce dönüştürülecek en az 1 dosya ekleyin.", "WhoShot Dönüştürücü", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        bool isVideoMode = PanelVideoFormats.Visibility == Visibility.Visible;

        string scaleTag = "1.0";
        if (CmbScale.SelectedItem is ComboBoxItem scItem && scItem.Tag is string sTag)
        {
            scaleTag = sTag;
        }

        int rotateDegrees = 0;
        if (CmbRotate.SelectedItem is ComboBoxItem rotItem && rotItem.Tag is string rTag && int.TryParse(rTag, out int deg))
        {
            rotateDegrees = deg;
        }

        string? targetDirectory = null;
        bool saveInSameFolder = ChkSaveSameFolder.IsChecked == true;
        if (!saveInSameFolder)
        {
            var folderDlg = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Dönüştürülen dosyaların kaydedileceği klasörü seçin:"
            };
            if (folderDlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                targetDirectory = folderDlg.SelectedPath;
            }
            else
            {
                return;
            }
        }

        BtnConvert.IsEnabled = false;
        ProgConversion.Visibility = Visibility.Visible;
        ProgConversion.Minimum = 0;
        ProgConversion.Maximum = _items.Count;
        ProgConversion.Value = 0;

        int successCount = 0;

        try
        {
            if (isVideoMode)
            {
                // Video Conversion
                TargetVideoFormat vidFormat = TargetVideoFormat.Mp4;
                foreach (var child in PanelVideoFormats.Children)
                {
                    if (child is WrapPanel wp)
                    {
                        foreach (var elem in wp.Children)
                        {
                            if (elem is RadioButton rb && rb.IsChecked == true && rb.Tag is string tagStr && Enum.TryParse<TargetVideoFormat>(tagStr, out var parsedVidFmt))
                            {
                                vidFormat = parsedVidFmt;
                                break;
                            }
                        }
                    }
                }

                string targetExt = VideoFormatConverter.GetExtension(vidFormat);

                for (int i = 0; i < _items.Count; i++)
                {
                    var item = _items[i];
                    try
                    {
                        string outDir = (saveInSameFolder || string.IsNullOrEmpty(targetDirectory))
                            ? (Path.GetDirectoryName(item.FilePath) ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop))
                            : targetDirectory;
                        string baseName = Path.GetFileNameWithoutExtension(item.FilePath);
                        string outPath = Path.Combine(outDir, $"{baseName}{targetExt}");

                        if (string.Equals(outPath, item.FilePath, StringComparison.OrdinalIgnoreCase))
                        {
                            outPath = Path.Combine(outDir, $"{baseName}_converted{targetExt}");
                        }

                        bool ok = await VideoFormatConverter.ConvertVideoAsync(item.FilePath, outPath, vidFormat, scaleTag == "1.0" ? "" : scaleTag, rotateDegrees);
                        if (ok)
                        {
                            successCount++;
                            _lastOutputFilePath = outPath;
                            item.StatusIcon = "✅";
                        }
                        else
                        {
                            item.StatusIcon = "❌";
                        }
                    }
                    catch (Exception ex)
                    {
                        item.StatusIcon = "❌";
                        item.FileSizeStr = ex.Message;
                    }

                    ProgConversion.Value = i + 1;
                }
            }
            else
            {
                // Image Conversion
                TargetImageFormat imgFormat = TargetImageFormat.WebP;
                foreach (var child in PanelImageFormats.Children)
                {
                    if (child is WrapPanel wp)
                    {
                        foreach (var elem in wp.Children)
                        {
                            if (elem is RadioButton rb && rb.IsChecked == true && rb.Tag is string tagStr && Enum.TryParse<TargetImageFormat>(tagStr, out var parsedImgFmt))
                            {
                                imgFormat = parsedImgFmt;
                                break;
                            }
                        }
                    }
                }

                float floatScale = float.TryParse(scaleTag, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsedScale) ? parsedScale : 1.0f;
                bool mergeIntoSinglePdf = imgFormat == TargetImageFormat.Pdf && (ChkMergePdf.IsChecked ?? false);

                if (mergeIntoSinglePdf)
                {
                    var saveDlg = new SaveFileDialog
                    {
                        Title = "Birleştirilmiş PDF Dosyasını Kaydet",
                        Filter = "PDF Dokümanı (*.pdf)|*.pdf",
                        FileName = $"WhoShot_Birlestirilmis_{DateTime.Now:yyyyMMdd_HHmmss}.pdf"
                    };

                    if (saveDlg.ShowDialog() == true)
                    {
                        await Task.Run(() =>
                        {
                            using var ms = new FileStream(saveDlg.FileName, FileMode.Create);
                            using var doc = SKDocument.CreatePdf(ms);

                            foreach (var item in _items)
                            {
                                try
                                {
                                    using var bmp = QuickFormatConverter.LoadAndOrientBitmap(item.FilePath);
                                    if (bmp != null)
                                    {
                                        SKBitmap workingBmp = bmp;
                                        if (floatScale != 1.0f) workingBmp = QuickFormatConverter.Scale(workingBmp, floatScale);
                                        if (rotateDegrees != 0) workingBmp = QuickFormatConverter.Rotate(workingBmp, rotateDegrees);

                                        using var canvas = doc.BeginPage(workingBmp.Width, workingBmp.Height);
                                        using var paint = new SKPaint { FilterQuality = SKFilterQuality.High };
                                        canvas.DrawBitmap(workingBmp, 0, 0, paint);
                                        doc.EndPage();

                                        if (workingBmp != bmp) workingBmp.Dispose();
                                        Dispatcher.Invoke(() => item.StatusIcon = "✅");
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Dispatcher.Invoke(() =>
                                    {
                                        item.StatusIcon = "❌";
                                        item.FileSizeStr = ex.Message;
                                    });
                                }
                            }

                            doc.Close();
                        });

                        successCount = _items.Count;
                        _lastOutputFilePath = saveDlg.FileName;
                    }
                }
                else
                {
                    string targetExt = QuickFormatConverter.GetExtension(imgFormat);
                    int maxDegree = Math.Max(1, Math.Min(Environment.ProcessorCount, 8));
                    int completed = 0;

                    await Parallel.ForEachAsync(_items, new ParallelOptions { MaxDegreeOfParallelism = maxDegree }, async (item, token) =>
                    {
                        await Task.Run(() =>
                        {
                            try
                            {
                                using var bmp = QuickFormatConverter.LoadAndOrientBitmap(item.FilePath);
                                if (bmp != null)
                                {
                                    SKBitmap workingBmp = bmp;
                                    if (floatScale != 1.0f) workingBmp = QuickFormatConverter.Scale(workingBmp, floatScale);
                                    if (rotateDegrees != 0) workingBmp = QuickFormatConverter.Rotate(workingBmp, rotateDegrees);

                                    string outDir = (saveInSameFolder || string.IsNullOrEmpty(targetDirectory))
                                        ? (Path.GetDirectoryName(item.FilePath) ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop))
                                        : targetDirectory;
                                    string baseName = Path.GetFileNameWithoutExtension(item.FilePath);
                                    string outPath = Path.Combine(outDir, $"{baseName}{targetExt}");

                                    if (string.Equals(outPath, item.FilePath, StringComparison.OrdinalIgnoreCase))
                                    {
                                        outPath = Path.Combine(outDir, $"{baseName}_converted{targetExt}");
                                    }

                                    QuickFormatConverter.ConvertAndSave(workingBmp, outPath, imgFormat);

                                    if (workingBmp != bmp) workingBmp.Dispose();

                                    try
                                    {
                                        var vault = new LocalVault();
                                        vault.AddEntry(outPath, bmp.Width, bmp.Height);
                                    }
                                    catch { }

                                    Interlocked.Increment(ref successCount);
                                    _lastOutputFilePath = outPath;
                                    int done = Interlocked.Increment(ref completed);
                                    Dispatcher.Invoke(() =>
                                     {
                                         item.StatusIcon = "✅";
                                         ProgConversion.Value = done;
                                     });
                                }
                            }
                            catch (Exception ex)
                            {
                                Dispatcher.Invoke(() =>
                                {
                                    item.StatusIcon = "❌";
                                    item.FileSizeStr = ex.Message;
                                });
                            }
                        }, token);
                    });
                }
            }

            FileList.Items.Refresh();

            if (successCount > 0)
            {
                BtnConvert.Content = "📂 Başarılı! Klasörde Göster";
                BtnConvert.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 185, 129)); // Green
            }
            else
            {
                BtnConvert.Content = "❌ Dönüştürme Başarısız Oldu";
                BtnConvert.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38)); // Red
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Dönüştürme esnasında hata: {ex.Message}", "WhoShot", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            BtnConvert.IsEnabled = true;
            ProgConversion.Visibility = Visibility.Collapsed;
            App.TrimWorkingSetMemory();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        App.TrimWorkingSetMemory();
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
