using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WhoShot.UI.Views;

public class CommandItem
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Icon { get; set; } = "⚡";
    public string Shortcut { get; set; } = "";
    public Action Action { get; set; } = () => { };
}

public partial class CommandPaletteWindow : Window
{
    private readonly List<CommandItem> _allCommands = new();

    public CommandPaletteWindow(List<CommandItem> commands)
    {
        InitializeComponent();
        _allCommands = commands;
        FilterCommands("");
        Loaded += (s, e) =>
        {
            TxtSearch.Focus();
        };
    }

    private void FilterCommands(string query)
    {
        var q = query.Trim().ToLowerInvariant();
        List<CommandItem> filtered;

        if (string.IsNullOrWhiteSpace(q))
        {
            filtered = _allCommands.ToList();
        }
        else
        {
            filtered = _allCommands
                .Where(c => c.Title.ToLowerInvariant().Contains(q) ||
                            c.Description.ToLowerInvariant().Contains(q) ||
                            c.Shortcut.ToLowerInvariant().Contains(q))
                .ToList();
        }

        ListCommands.ItemsSource = filtered;
        if (filtered.Count > 0)
        {
            ListCommands.SelectedIndex = 0;
        }
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        FilterCommands(TxtSearch.Text);
    }

    private void TxtSearch_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Down)
        {
            if (ListCommands.SelectedIndex < ListCommands.Items.Count - 1)
            {
                ListCommands.SelectedIndex++;
                ListCommands.ScrollIntoView(ListCommands.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            if (ListCommands.SelectedIndex > 0)
            {
                ListCommands.SelectedIndex--;
                ListCommands.ScrollIntoView(ListCommands.SelectedItem);
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            ExecuteSelectedCommand();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void ListCommands_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        ExecuteSelectedCommand();
    }

    private void ExecuteSelectedCommand()
    {
        if (ListCommands.SelectedItem is CommandItem cmd)
        {
            Close();
            cmd.Action?.Invoke();
        }
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        Close();
    }
}

