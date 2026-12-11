using System;
using System.Collections.Generic;
using System.Windows.Input;
using WhoShot.Core.Native;

namespace WhoShot.UI.Helpers;

/// <summary>
/// Global klavye kısayollarını (Hotkeys) parse eden, biçimlendiren ve Win32 API'ye bağlayan yardımcı yönetici.
/// </summary>
public static class HotkeyManager
{
    public const int HOTKEY_ID_REGION = 9001;
    public const int HOTKEY_ID_FULL = 9002;
    public const int HOTKEY_ID_LAST = 9003;
    public const int HOTKEY_ID_WINDOW = 9004;
    public const int HOTKEY_ID_RECORD = 9005;
    public const int HOTKEY_ID_OCR = 9006;
    public const int HOTKEY_ID_AIVISION = 9007;
    public const int HOTKEY_ID_PIN = 9008;
    public const int HOTKEY_ID_FALLBACK_REGION = 9009;
    public const int HOTKEY_ID_COMMAND_PALETTE = 9010;

    /// <summary>
    /// Hotkey dizesini (örn: "Ctrl + Shift + S" veya "PrtScn") Win32 RegisterHotKey formatına çevirir.
    /// </summary>
    public static (uint modifiers, uint vk, bool success) ParseHotkey(string? hotkeyStr)
    {
        if (string.IsNullOrWhiteSpace(hotkeyStr))
            return (0, 0, false);

        string[] parts = hotkeyStr.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        uint modifiers = (uint)Win32.MOD_NOREPEAT;
        uint vk = 0;
        bool hasKey = false;

        foreach (var part in parts)
        {
            string p = part.ToLowerInvariant();
            if (p is "ctrl" or "control")
            {
                modifiers |= (uint)Win32.MOD_CONTROL;
            }
            else if (p is "shift")
            {
                modifiers |= (uint)Win32.MOD_SHIFT;
            }
            else if (p is "alt" or "menu")
            {
                modifiers |= (uint)Win32.MOD_ALT;
            }
            else if (p is "win" or "windows")
            {
                modifiers |= (uint)Win32.MOD_WIN;
            }
            else
            {
                vk = ParseVirtualKey(part);
                if (vk != 0) hasKey = true;
            }
        }

        return (modifiers, vk, hasKey);
    }

    private static uint ParseVirtualKey(string keyName)
    {
        string k = keyName.Trim().ToLowerInvariant();

        if (k is "prtsc" or "prtscn" or "printscreen" or "snapshot")
            return (uint)Win32.VK_SNAPSHOT;

        if (k.Length == 1)
        {
            char c = char.ToUpperInvariant(k[0]);
            if (c >= 'A' && c <= 'Z') return (uint)c;
            if (c >= '0' && c <= '9') return (uint)c;
        }

        if (k.StartsWith("f") && int.TryParse(k[1..], out int fNum) && fNum >= 1 && fNum <= 24)
        {
            return (uint)(0x70 + (fNum - 1));
        }

        if (k == "space") return 0x20;
        if (k == "tab") return 0x09;
        if (k is "insert" or "ins") return 0x2D;
        if (k is "delete" or "del") return 0x2E;
        if (k == "home") return 0x24;
        if (k == "end") return 0x23;
        if (k is "pageup" or "pgup") return 0x21;
        if (k is "pagedown" or "pgdn") return 0x22;

        if (Enum.TryParse<Key>(keyName, true, out var wpfKey))
        {
            int virtualKey = KeyInterop.VirtualKeyFromKey(wpfKey);
            if (virtualKey > 0) return (uint)virtualKey;
        }

        return 0;
    }

    /// <summary>
    /// WPF KeyEventArgs içinden basılan tuş kombinasyonunu standart metne dönüştürür (örn: "Ctrl + Shift + S").
    /// </summary>
    public static string FormatHotkey(Key key, ModifierKeys modifiers)
    {
        // Eğer basılan tuş salt bir niteleyici (Ctrl, Shift, Alt, Windows) ise kombinasyon henüz tamamlanmamıştır
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or
                   Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.System)
        {
            return string.Empty;
        }

        var parts = new List<string>();

        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");

        string keyText = key switch
        {
            Key.Snapshot or Key.PrintScreen => "PrtScn",
            Key.Return => "Enter",
            Key.Escape => "Esc",
            Key.Back => "Backspace",
            _ => key.ToString()
        };

        // D0-D9 sayılarını sadeleştir (örn: D1 -> 1)
        if (keyText.Length == 2 && keyText[0] == 'D' && char.IsDigit(keyText[1]))
            keyText = keyText[1].ToString();

        // NumPad sayıları
        if (keyText.StartsWith("NumPad") && keyText.Length == 7 && char.IsDigit(keyText[6]))
            keyText = "Num " + keyText[6];

        parts.Add(keyText);
        return string.Join(" + ", parts);
    }
}

