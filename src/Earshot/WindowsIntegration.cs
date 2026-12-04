using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Earshot;

/// <summary>Small touches with the rest of Windows: autostart, the built-in Bluetooth tray icon, settings pages.</summary>
internal static class WindowsIntegration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "Earshot";

    public static void SetStartWithWindows(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(RunValue, $"\"{Environment.ProcessPath}\" --startup");
        else key.DeleteValue(RunValue, throwOnMissingValue: false);
    }

    public static bool IsStartWithWindows()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunValue) is string s && s.Contains(Environment.ProcessPath ?? "\0", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Same switch as "Show the Bluetooth icon in the notification area" in the classic
    /// Bluetooth settings dialog. Explorer picks it up after the settings broadcast.
    /// </summary>
    public static void SetWindowsBluetoothIconVisible(bool visible)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Control Panel\Bluetooth");
        key.SetValue("Notification Area Icon", visible ? 1 : 0, RegistryValueKind.DWord);
        SendMessageTimeout(new IntPtr(0xFFFF), 0x001A /* WM_SETTINGCHANGE */, IntPtr.Zero, "Bluetooth", 0x0002, 1000, out _);
    }

    /// <summary>
    /// Windows 11 hides new tray icons in the overflow. Since Earshot replaces the Bluetooth icon,
    /// show it on the taskbar once (the user can hide it again from taskbar settings).
    /// </summary>
    public static bool PromoteTrayIcon()
    {
        using var root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings");
        if (root is null) return false;
        foreach (var name in root.GetSubKeyNames())
        {
            using var key = root.OpenSubKey(name, writable: true);
            if (key?.GetValue("ExecutablePath") is string path &&
                string.Equals(ExpandKnownFolder(path), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
            {
                key.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                return true;
            }
        }
        return false;
    }

    public static void OpenBluetoothSettings() => Shell("ms-settings:bluetooth");

    public static void OpenAddDevice() => Shell("ms-settings:connecteddevices");

    public static void OpenSoundSettings() => Shell("ms-settings:sound");

    public static void SendOrReceiveFiles() => Shell("fsquirt.exe");

    private static void Shell(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch { }
    }

    /// <summary>Explorer stores paths like "{F1B32785-...}\Programs\Earshot\Earshot.exe" (known folder id + rest).</summary>
    private static string ExpandKnownFolder(string path)
    {
        if (path.Length < 39 || path[0] != '{' || path[37] != '}' || !Guid.TryParse(path[..38], out var folder))
            return path;
        if (SHGetKnownFolderPath(folder, 0, IntPtr.Zero, out var ptr) != 0) return path;
        try { return Path.Combine(Marshal.PtrToStringUni(ptr)!, path[39..]); }
        finally { Marshal.FreeCoTaskMem(ptr); }
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint flags, IntPtr token, out IntPtr path);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);
}
