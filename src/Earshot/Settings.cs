using System.Text.Json;
using Earshot.Core;

namespace Earshot;

public sealed class Settings
{
    /// <summary>MAC of the headphones Earshot manages (hex, no separators). Empty = auto-detect AirPods.</summary>
    public string MainDevice { get; set; } = "";

    /// <summary>Apple model id as it appears in BLE advertisements (e.g. 0x2420), learned automatically.</summary>
    public int AppleModel { get; set; }

    /// <summary>Windows never connects the headphones by itself (boot, wake-up); only when you ask.</summary>
    public bool ManualConnectOnly { get; set; } = true;

    /// <summary>Reconnect automatically when the link drops while you are using them.</summary>
    public bool AutoReconnect { get; set; } = true;

    /// <summary>Turn off the hands-free profile so Windows never drops to low-quality mono.</summary>
    public bool HighQualityOnly { get; set; }

    /// <summary>Pause media when you take an AirPod out of your ear, resume when you put it back.</summary>
    public bool PauseOnEarRemoval { get; set; } = true;

    public bool StartWithWindows { get; set; } = true;

    public bool HideWindowsBluetoothIcon { get; set; }

    public bool LowBatteryAlerts { get; set; } = true;

    /// <summary>"es" or "en"; empty follows the Windows display language.</summary>
    public string Language { get; set; } = "";

    public bool FirstRunDone { get; set; }

    /// <summary>Install location whose tray icon was already moved out of the overflow.</summary>
    public string PromotedPath { get; set; } = "";

    private static string FilePath => Path.Combine(AppPaths.DataDir, "settings.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { }
        return new Settings();
    }

    public void Save()
    {
        Directory.CreateDirectory(AppPaths.DataDir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }
}
