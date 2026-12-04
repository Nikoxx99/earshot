using System.Drawing.Text;
using Microsoft.Win32;
using Windows.UI.ViewManagement;

namespace Earshot.UI;

/// <summary>Colors and fonts that follow the Windows 11 light/dark mode and accent color.</summary>
internal sealed class Theme
{
    public bool Dark { get; }
    public Color Background { get; }
    public Color Surface { get; }
    public Color SurfaceHover { get; }
    public Color Border { get; }
    public Color Text { get; }
    public Color TextSecondary { get; }
    public Color TextDisabled { get; }
    public Color Accent { get; }
    public Color OnAccent { get; }
    public Color Success { get; }
    public Color Warning { get; }
    public Color Danger { get; }
    /// <summary>Battery ring fill (Apple's system green).</summary>
    public Color BatteryOk { get; }
    public Color BatteryLow { get; }

    public static string IconFont { get; } = Installed("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    public static string TextFont { get; } = Installed("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
    public static string DisplayFont { get; } = Installed("Segoe UI Variable Display") ? "Segoe UI Variable Display" : "Segoe UI";

    private Theme(bool dark)
    {
        Dark = dark;
        Color accent;
        try
        {
            var ui = new UISettings();
            var c = ui.GetColorValue(dark ? UIColorType.AccentLight2 : UIColorType.AccentDark1);
            accent = Color.FromArgb(c.R, c.G, c.B);
        }
        catch
        {
            accent = dark ? Color.FromArgb(0x60, 0xCD, 0xFF) : Color.FromArgb(0x00, 0x5F, 0xB8);
        }
        Accent = accent;
        OnAccent = dark ? Color.Black : Color.White;

        if (dark)
        {
            Background = Color.FromArgb(0x20, 0x20, 0x20);
            Surface = Color.FromArgb(0x2B, 0x2B, 0x2B);
            SurfaceHover = Color.FromArgb(0x34, 0x34, 0x34);
            Border = Color.FromArgb(0x3A, 0x3A, 0x3A);
            Text = Color.FromArgb(0xFF, 0xFF, 0xFF);
            TextSecondary = Color.FromArgb(0xC5, 0xC5, 0xC5);
            TextDisabled = Color.FromArgb(0x78, 0x78, 0x78);
            Success = Color.FromArgb(0x6C, 0xCB, 0x5F);
            Warning = Color.FromArgb(0xFC, 0xE1, 0x00);
            Danger = Color.FromArgb(0xFF, 0x99, 0xA4);
            BatteryOk = Color.FromArgb(0x30, 0xD1, 0x58);
            BatteryLow = Color.FromArgb(0xFF, 0x45, 0x3A);
        }
        else
        {
            Background = Color.FromArgb(0xF3, 0xF3, 0xF3);
            Surface = Color.FromArgb(0xFF, 0xFF, 0xFF);
            SurfaceHover = Color.FromArgb(0xF7, 0xF7, 0xF7);
            Border = Color.FromArgb(0xE0, 0xE0, 0xE0);
            Text = Color.FromArgb(0x1A, 0x1A, 0x1A);
            TextSecondary = Color.FromArgb(0x5D, 0x5D, 0x5D);
            TextDisabled = Color.FromArgb(0xA0, 0xA0, 0xA0);
            Success = Color.FromArgb(0x0F, 0x7B, 0x0F);
            Warning = Color.FromArgb(0x9D, 0x5D, 0x00);
            Danger = Color.FromArgb(0xC4, 0x2B, 0x1C);
            BatteryOk = Color.FromArgb(0x24, 0xA1, 0x48);
            BatteryLow = Color.FromArgb(0xE5, 0x2E, 0x24);
        }
    }

    public static Theme Current() => new(IsSystemDark());

    /// <summary>The taskbar and its flyouts follow the "system" mode, not the apps mode.</summary>
    public static bool IsSystemDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int v ? v == 0 : true;
    }

    private static bool Installed(string family)
    {
        using var fonts = new InstalledFontCollection();
        return fonts.Families.Any(f => f.Name.Equals(family, StringComparison.OrdinalIgnoreCase));
    }
}

internal static class Glyphs
{
    public const string Bluetooth = "";
    public const string Headphones = "";
    public const string Settings = "";
    public const string Add = "";
    public const string Sync = "";
    public const string Mouse = "";
    public const string Keyboard = "";
    public const string Device = "";
    public const string Speaker = "";
    public const string Charging = "";
    public const string ChevronDown = "";
    public const string ChevronUp = "";
    public const string Sound = "";
}
