using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;
using WhoShot.Core.Config;
using WhoShot.Core.Storage;
using Button = System.Windows.Controls.Button;
using Clipboard = System.Windows.Clipboard;
using MessageBox = System.Windows.MessageBox;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using Image = System.Windows.Controls.Image;
using Orientation = System.Windows.Controls.Orientation;

namespace WhoShot.UI.Views;

public partial class VaultBrowserWindow : Window
{
    private readonly LocalVault _vault;
    private readonly string _vaultDir;
    private List<HistoryRecord> _records = new();
    private readonly HashSet<HistoryRecord> _selectedRecords = new();

    public VaultBrowserWindow()
    {
        InitializeComponent();
        _vault = new LocalVault();
        _vaultDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WhoShot");
        Loaded += (s, e) => LoadRecords();
    }

    private void LoadRecords(string? search = null)
    {
        if (PnlGallery == null) return;
        PnlGallery.Children.Clear();
        _selectedRecords.Clear();
        UpdateBulkActionBar();

        try
        {
            string query = search?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(query))
            {
                _records = _vault.GetRecent(150);
            }
            else
            {
                _records = _vault.Search(query, 150);
            }

            // Also merge any existing images from screenshots directory that might not be in DB
            string defaultSaveDir = string.IsNullOrWhiteSpace(AppSettings.Current.SaveDir)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "WhoShot")
                : AppSettings.Current.SaveDir;
            if (Directory.Exists(defaultSaveDir) && string.IsNullOrWhiteSpace(query))
            {
                var files = Directory.GetFiles(defaultSaveDir, "*.png")
                    .Concat(Directory.GetFiles(defaultSaveDir, "*.jpg"))
                    .OrderByDescending(f => new FileInfo(f).LastWriteTime)
                    .Take(50);

                var existingPaths = new HashSet<string>(_records.Select(r => r.FilePath), StringComparer.OrdinalIgnoreCase);
                foreach (var file in files)
                {
                    if (!existingPaths.Contains(file))
                    {
                        var fi = new FileInfo(file);
                        _records.Add(new HistoryRecord
                        {
                            Id = 0,
                            FilePath = file,
                            Timestamp = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"),
                            Width = 0,
                            Height = 0
                        });
                    }
                }
            }

            // Filter out non-existent files, favorites, and date window
            bool onlyFav = ChkFilterFavorites?.IsChecked == true;
            int dateIdx = CmbDateFilter?.SelectedIndex ?? 0;
            DateTime? minDate = dateIdx switch
            {
                1 => DateTime.Today,
                2 => DateTime.Now.AddDays(-7),
                3 => DateTime.Now.AddDays(-30),
                _ => null
            };

            _records = _records
                .Where(r => File.Exists(r.FilePath))
                .Where(r => !onlyFav || r.IsFavorite)
                .Where(r => !minDate.HasValue || (DateTime.TryParse(r.Timestamp, out var dt) && dt >= minDate.Value))
                .OrderByDescending(r => r.Timestamp)
                .ToList();

            TxtTotalCount.Text = $"{_records.Count} çekim";
            TxtStatus.Text = $"Kasada toplam {_records.Count} kayıt listeleniyor.";
            PnlEmptyState.Visibility = _records.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            foreach (var record in _records)
            {
                var card = CreateCard(record, query);
                PnlGallery.Children.Add(card);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Kasa yüklenirken hata oluştu:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private Border CreateCard(HistoryRecord record, string activeQuery = "")
    {
        var card = new Border
        {
            Width = 220,
            Height = 270,
            Margin = new Thickness(8),
            Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1B, 0x1F)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x27, 0x27, 0x2E)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Cursor = Cursors.Hand
        };

        var stack = new StackPanel { Margin = new Thickness(8) };

        // Top row: Selection CheckBox + Tag + Favorite Toggle
        var topDock = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var chkSelect = new System.Windows.Controls.CheckBox
        {
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Toplu işlem için seç"
        };
        chkSelect.Checked += (s, e) => { _selectedRecords.Add(record); UpdateBulkActionBar(); };
        chkSelect.Unchecked += (s, e) => { _selectedRecords.Remove(record); UpdateBulkActionBar(); };
        DockPanel.SetDock(chkSelect, Dock.Left);
        topDock.Children.Add(chkSelect);

        var btnFav = new Button
        {
            Content = record.IsFavorite ? "★" : "☆",
            FontSize = 13,
            Padding = new Thickness(4, 0, 4, 0),
            Background = System.Windows.Media.Brushes.Transparent,
            Foreground = record.IsFavorite
                ? new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B))
                : new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x93)),
            BorderThickness = new Thickness(0),
            IsEnabled = record.Id > 0,
            ToolTip = record.Id > 0 ? "Favorilere ekle/çıkar" : "Yalnızca veritabanı kayıtları favorilenebilir"
        };
        btnFav.Click += (s, e) =>
        {
            record.IsFavorite = !record.IsFavorite;
            _vault.SetFavorite(record.Id, record.IsFavorite);
            btnFav.Content = record.IsFavorite ? "★" : "☆";
            btnFav.Foreground = record.IsFavorite
                ? new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B))
                : new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x93));
        };
        DockPanel.SetDock(btnFav, Dock.Right);
        topDock.Children.Add(btnFav);

        var btnTag = new Button
        {
            Content = string.IsNullOrWhiteSpace(record.Tags) ? "+ Etiket" : record.Tags,
            FontSize = 10,
            Padding = new Thickness(5, 1, 5, 1),
            Margin = new Thickness(4, 0, 4, 0),
            Background = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x27)),
            Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x93)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x27, 0x27, 0x2E)),
            BorderThickness = new Thickness(1),
            MaxWidth = 130,
            IsEnabled = record.Id > 0,
            ToolTip = "Etiket düzenle"
        };
        btnTag.Click += (s, e) => EditRecordTags(record, btnTag);
        topDock.Children.Add(btnTag);
        stack.Children.Add(topDock);

        // Thumbnail Container
        var thumbBorder = new Border
        {
            Height = 122,
            Background = new SolidColorBrush(Color.FromRgb(0x0D, 0x0D, 0x10)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x27, 0x27, 0x2E)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            ClipToBounds = true,
            Margin = new Thickness(0, 0, 0, 6)
        };

        var img = new Image
        {
            Stretch = Stretch.Uniform,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        try
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.UriSource = new Uri(record.FilePath);
            bi.DecodePixelWidth = 200;
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.EndInit();
            img.Source = bi;
        }
        catch { }

        thumbBorder.Child = img;
        stack.Children.Add(thumbBorder);

        // Date and Dimension
        var metaDock = new DockPanel { Margin = new Thickness(2, 0, 2, 6) };
        var txtDate = new TextBlock
        {
            Text = record.Timestamp,
            Foreground = System.Windows.Media.Brushes.LightGray,
            FontSize = 10,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(txtDate, Dock.Left);
        metaDock.Children.Add(txtDate);

        var fi = new FileInfo(record.FilePath);
        string sizeStr = fi.Exists ? $"{fi.Length / 1024} KB" : "";
        var txtDim = new TextBlock
        {
            Text = sizeStr,
            Foreground = System.Windows.Media.Brushes.Silver,
            FontSize = 10,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(txtDim, Dock.Right);
        metaDock.Children.Add(txtDim);

        stack.Children.Add(metaDock);

        // OCR Match Snippet (with keyword highlighting when searching)
        if (!string.IsNullOrWhiteSpace(activeQuery) && !string.IsNullOrWhiteSpace(record.OcrText))
        {
            var ocrTextBlock = BuildHighlightedSnippet(record.OcrText, activeQuery);
            stack.Children.Add(ocrTextBlock);
        }

        // Action Buttons Row (Clean Studio Dark, no emojis)
        var btnPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0)
        };

        var btnEdit = new Button
        {
            Content = "Düzenle",
            FontSize = 10.5,
            Padding = new Thickness(7, 3, 7, 3),
            Margin = new Thickness(2, 0, 2, 0),
            Background = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)),
            Foreground = System.Windows.Media.Brushes.White,
            BorderThickness = new Thickness(0)
        };
        btnEdit.Click += (s, e) => OpenInStudio(record.FilePath);

        var btnCopy = new Button
        {
            Content = "Kopyala",
            FontSize = 10.5,
            Padding = new Thickness(7, 3, 7, 3),
            Margin = new Thickness(2, 0, 2, 0),
            Background = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x27)),
            Foreground = System.Windows.Media.Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x34, 0x34, 0x3B)),
            BorderThickness = new Thickness(1)
        };
        btnCopy.Click += (s, e) => CopyFileImageToClipboard(record.FilePath);

        var btnFolder = new Button
        {
            Content = "Aç",
            FontSize = 10.5,
            Padding = new Thickness(7, 3, 7, 3),
            Margin = new Thickness(2, 0, 2, 0),
            Background = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x27)),
            Foreground = System.Windows.Media.Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x34, 0x34, 0x3B)),
            BorderThickness = new Thickness(1)
        };
        btnFolder.Click += (s, e) => ShowInExplorer(record.FilePath);

        var btnDelete = new Button
        {
            Content = "Sil",
            FontSize = 10.5,
            Padding = new Thickness(7, 3, 7, 3),
            Margin = new Thickness(2, 0, 2, 0),
            Background = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x27)),
            Foreground = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x34, 0x34, 0x3B)),
            BorderThickness = new Thickness(1)
        };
        btnDelete.Click += (s, e) => DeleteRecord(record);

        btnPanel.Children.Add(btnEdit);
        btnPanel.Children.Add(btnCopy);
        btnPanel.Children.Add(btnFolder);
        btnPanel.Children.Add(btnDelete);

        stack.Children.Add(btnPanel);
        card.Child = stack;

        // Hover Effect (Single Neutral/Blue Token)
        card.MouseEnter += (s, e) => card.BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
        card.MouseLeave += (s, e) => card.BorderBrush = new SolidColorBrush(Color.FromRgb(0x27, 0x27, 0x2E));

        // Double Click to Open in Studio
        card.MouseLeftButtonDown += (s, e) =>
        {
            if (e.ClickCount == 2)
            {
                OpenInStudio(record.FilePath);
            }
        };

        return card;
    }

    private void OpenInStudio(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            using var bmp = WhoShot.Core.Converters.QuickFormatConverter.LoadAndOrientBitmap(path);
            var editor = new ImageEditorWindow(bmp);
            editor.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Görsel stüdyoda açılamadı: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CopyFileImageToClipboard(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.UriSource = new Uri(path);
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.EndInit();
            Clipboard.SetImage(bi);
            MessageBox.Show("Görsel panoya kopyalandı!", "WhoShot Kasa", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Kopyalanamadı: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ShowInExplorer(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                Process.Start("explorer.exe", $"/select,\"{path}\"");
            }
            else
            {
                string dir = Path.GetDirectoryName(path) ?? "";
                if (Directory.Exists(dir)) Process.Start("explorer.exe", dir);
            }
        }
        catch { }
    }

    private void DeleteRecord(HistoryRecord record)
    {
        var res = MessageBox.Show("Bu ekran görüntüsünü kasadan ve diskten kalıcı olarak silmek istiyor musunuz?", "Silme Onayı", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (res == MessageBoxResult.Yes)
        {
            try
            {
                if (record.Id > 0)
                {
                    _vault.DeleteEntry(record.Id);
                }
                if (File.Exists(record.FilePath))
                {
                    File.Delete(record.FilePath);
                }
                LoadRecords(TxtSearch.Text);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Silinemedi: {ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (TxtSearchPlaceholder != null)
        {
            TxtSearchPlaceholder.Visibility = string.IsNullOrEmpty(TxtSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
        }
        LoadRecords(TxtSearch.Text);
    }

    private void BtnClearSearch_Click(object sender, RoutedEventArgs e)
    {
        TxtSearch.Text = string.Empty;
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        LoadRecords(TxtSearch.Text);
    }

    private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string defaultSaveDir = string.IsNullOrWhiteSpace(AppSettings.Current.SaveDir)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "WhoShot")
                : AppSettings.Current.SaveDir;
            if (!Directory.Exists(defaultSaveDir)) Directory.CreateDirectory(defaultSaveDir);
            Process.Start("explorer.exe", defaultSaveDir);
        }
        catch { }
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return;
        LoadRecords(TxtSearch?.Text);
    }

    private void UpdateBulkActionBar()
    {
        if (PnlBulkActions == null || TxtSelectedCount == null) return;
        if (_selectedRecords.Count > 0)
        {
            TxtSelectedCount.Text = $"{_selectedRecords.Count} öğe seçildi";
            PnlBulkActions.Visibility = Visibility.Visible;
        }
        else
        {
            PnlBulkActions.Visibility = Visibility.Collapsed;
        }
    }

    private void BtnClearSelection_Click(object sender, RoutedEventArgs e)
    {
        LoadRecords(TxtSearch?.Text);
    }

    private void BtnBulkExport_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedRecords.Count == 0) return;
        using var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Seçilen görsellerin dışa aktarılacağı klasörü seçin"
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && Directory.Exists(dlg.SelectedPath))
        {
            int count = 0;
            foreach (var rec in _selectedRecords)
            {
                if (File.Exists(rec.FilePath))
                {
                    string dest = Path.Combine(dlg.SelectedPath, Path.GetFileName(rec.FilePath));
                    File.Copy(rec.FilePath, dest, overwrite: true);
                    count++;
                }
            }
            MessageBox.Show($"{count} görsel dışa aktarıldı.", "WhoShot Vault", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnBulkDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedRecords.Count == 0) return;
        var res = MessageBox.Show($"Seçilen {_selectedRecords.Count} ekran görüntüsünü kalıcı olarak silmek istiyor musunuz?",
            "Toplu Silme Onayı", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (res != MessageBoxResult.Yes) return;

        foreach (var rec in _selectedRecords.ToList())
        {
            try
            {
                if (rec.Id > 0) _vault.DeleteEntry(rec.Id);
                if (File.Exists(rec.FilePath)) File.Delete(rec.FilePath);
            }
            catch { }
        }
        LoadRecords(TxtSearch?.Text);
    }

    private void EditRecordTags(HistoryRecord record, Button btnTag)
    {
        string? input = Microsoft.VisualBasic.Interaction.InputBox(
            "Bu kayıt için virgülle ayrılmış etiketler girin (örn: hata, fatura, tasarım):",
            "Etiket Düzenle",
            record.Tags ?? "");
        if (input != null)
        {
            record.Tags = input.Trim();
            _vault.SetTags(record.Id, record.Tags);
            btnTag.Content = string.IsNullOrWhiteSpace(record.Tags) ? "+ Etiket" : record.Tags;
        }
    }

    private static TextBlock BuildHighlightedSnippet(string ocrText, string query)
    {
        var tb = new TextBlock
        {
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x93)),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(2, 0, 2, 4),
            MaxHeight = 16
        };

        string clean = ocrText.Replace('\r', ' ').Replace('\n', ' ').Trim();
        int idx = clean.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
        {
            tb.Text = clean.Length > 45 ? clean[..45] + "..." : clean;
            return tb;
        }

        int start = Math.Max(0, idx - 12);
        int end = Math.Min(clean.Length, idx + query.Length + 20);
        string prefix = (start > 0 ? "..." : "") + clean[start..idx];
        string match = clean.Substring(idx, query.Length);
        string suffix = clean[(idx + query.Length)..end] + (end < clean.Length ? "..." : "");

        tb.Inlines.Add(new System.Windows.Documents.Run(prefix));
        tb.Inlines.Add(new System.Windows.Documents.Run(match)
        {
            Foreground = new SolidColorBrush(Color.FromRgb(0x60, 0xA5, 0xFA)),
            FontWeight = FontWeights.SemiBold,
            Background = new SolidColorBrush(Color.FromArgb(45, 59, 130, 246))
        });
        tb.Inlines.Add(new System.Windows.Documents.Run(suffix));
        return tb;
    }
}
