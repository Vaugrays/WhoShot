using System;
using System.IO;
using Microsoft.Win32;

namespace WhoShot.UI.Helpers;

public static class ShellIntegrationHelper
{
    private static readonly string[] AssociationRoots = new[]
    {
        @"Software\Classes\SystemFileAssociations\image\shell\WhoShotConvert",
        @"Software\Classes\SystemFileAssociations\video\shell\WhoShotConvert",
        @"Software\Classes\SystemFileAssociations\.webp\shell\WhoShotConvert",
        @"Software\Classes\SystemFileAssociations\.mkv\shell\WhoShotConvert"
    };

    public static void UpdateShellIntegration(bool enable)
    {
        try
        {
            if (enable)
            {
                string processPath = Environment.ProcessPath ?? "";
                string commandLine;
                string iconPath;

                if (processPath.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
                {
                    string dllPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WhoShot.dll");
                    commandLine = $"\"{processPath}\" \"{dllPath}\" --convert \"%1\"";
                    iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "icons", "whoshot.ico");
                }
                else
                {
                    commandLine = $"\"{processPath}\" --convert \"%1\"";
                    iconPath = processPath;
                }

                foreach (var rootPath in AssociationRoots)
                {
                    using var key = Registry.CurrentUser.CreateSubKey(rootPath);
                    if (key != null)
                    {
                        key.SetValue("", "⚡ WhoShot ile Dönüştür & Optimize Et...");
                        if (File.Exists(iconPath))
                        {
                            key.SetValue("Icon", $"\"{iconPath}\"");
                        }

                        using var cmdKey = key.CreateSubKey("command");
                        cmdKey?.SetValue("", commandLine);
                    }
                }
            }
            else
            {
                foreach (var rootPath in AssociationRoots)
                {
                    Registry.CurrentUser.DeleteSubKeyTree(rootPath, false);
                }
            }
        }
        catch { }
    }
}
